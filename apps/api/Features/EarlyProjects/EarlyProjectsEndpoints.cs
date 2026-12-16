using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Account;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.Leads;
using PermitTorch.Api.Features.Shared;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>Validated query filters for /api/early-projects. All user input is whitelisted here
/// at the API boundary.</summary>
public sealed record EarlyProjectFilters(string? MarketSlug, EarlyProjectKind? Kind, string? City, string? Q,
    int Page, int PageSize)
{
    public const int MaxPageSize = 100;

    public static bool TryParse(string? market, string? kind, string? city, string? q, int? page, int? pageSize,
        out EarlyProjectFilters filters, out string error)
    {
        filters = null!;
        error = "";

        EarlyProjectKind? parsedKind = null;
        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!Wire.TryParse<EarlyProjectKind>(kind.Trim(), out var value))
            {
                error = "kind must be BUILDING_APPLICATION, PLANNING_CASE or HOUSING_CREDIT";
                return false;
            }
            parsedKind = value;
        }

        var parsedPage = page ?? 1;
        var parsedPageSize = pageSize ?? 25;
        if (parsedPage is < 1 or > LeadFilters.MaxPage) { error = $"page must be between 1 and {LeadFilters.MaxPage}"; return false; }
        if (parsedPageSize is < 1 or > MaxPageSize) { error = $"pageSize must be between 1 and {MaxPageSize}"; return false; }

        var trimmedMarket = string.IsNullOrWhiteSpace(market) ? null : market.Trim().ToLowerInvariant();
        if (trimmedMarket is { Length: > 100 }) { error = "market slug too long"; return false; }
        var trimmedCity = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
        if (trimmedCity is { Length: > 100 }) { error = "city must be at most 100 characters"; return false; }
        var trimmedQ = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        if (trimmedQ is { Length: > 200 }) { error = "q must be at most 200 characters"; return false; }

        filters = new EarlyProjectFilters(trimmedMarket, parsedKind, trimmedCity, trimmedQ, parsedPage, parsedPageSize);
        return true;
    }
}

/// <summary>/api/early-projects: projects found before any fire-protection permit, for the
/// signed-in user's entitled markets only. Projects standing LowRelevance or Aged are never
/// served.</summary>
public static class EarlyProjectsEndpoints
{
    /// <summary>A project first seen this recently is marked new.</summary>
    public static readonly TimeSpan NewFor = TimeSpan.FromHours(72);

    public static IEndpointRouteBuilder MapEarlyProjectsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/early-projects").RequireAuthorization("User")
            .AddEndpointFilter<TermsAcceptedFilter>();
        group.MapGet("", List);
        group.MapGet("/{id:guid}", Detail);
        group.MapGet("/{id:guid}/business-listings", BusinessListings);
        return endpoints;
    }

    /// <summary>The entitlement wall: every subscriber read starts here.</summary>
    public static IQueryable<EarlyProject> ForEntitledMarkets(AppDbContext db, IReadOnlyCollection<Guid> marketIds) =>
        db.EarlyProjects.Where(p => p.Source.Feed == SourceFeed.EarlyProjects
            && marketIds.Contains(p.Source.MarketId)
            && p.Standing == EarlyProjectStanding.Open);

    public static IQueryable<EarlyProject> Apply(IQueryable<EarlyProject> query, EarlyProjectFilters f)
    {
        if (f.MarketSlug is { } market) query = query.Where(p => p.Source.Market.Slug == market);
        if (f.Kind is { } kind) query = query.Where(p => p.Kind == kind);
        if (f.City is { } city) query = query.Where(p => p.City != null && EF.Functions.ILike(p.City, LikeExact(city)));
        if (f.Q is { } q)
        {
            var pattern = $"%{EscapeLike(q)}%";
            query = query.Where(p =>
                EF.Functions.ILike(p.Title, pattern)
                || EF.Functions.ILike(p.Description!, pattern)
                || EF.Functions.ILike(p.Street!, pattern)
                || EF.Functions.ILike(p.City!, pattern)
                || EF.Functions.ILike(p.CaseNumber!, pattern));
        }
        return query;
    }

    // Best score first, then the most recent date on the record; unknown dates go last.
    public static IOrderedQueryable<EarlyProject> Order(IQueryable<EarlyProject> query) =>
        query.OrderByDescending(p => p.Score)
            .ThenBy(p => p.ActivityOn == null)
            .ThenByDescending(p => p.ActivityOn)
            .ThenBy(p => p.Id);

    private static async Task<IResult> List(
        HttpContext http, AppDbContext db, CurrentUserService currentUser, EntitlementService entitlements,
        string? market, string? kind, string? city, string? q, int? page, int? pageSize, CancellationToken ct)
    {
        if (!EarlyProjectFilters.TryParse(market, kind, city, q, page, pageSize, out var filters, out var error))
            return ApiErrors.BadRequest(error);

        var user = await currentUser.RequireAsync(http.User, ct);
        var marketIds = await entitlements.GetEntitledMarketIdsAsync(user, ct);
        var nowUtc = DateTime.UtcNow;

        var entitled = ForEntitledMarkets(db, marketIds);
        var query = Apply(entitled, filters);
        var total = await query.CountAsync(ct);
        var projects = await Order(query)
            .Skip((filters.Page - 1) * filters.PageSize).Take(filters.PageSize)
            .Include(p => p.Source).ThenInclude(s => s.Market)
            .AsNoTracking()
            .ToListAsync(ct);

        // The city list ignores the city filter itself, so the picker always shows every choice.
        var cities = await Apply(entitled, filters with { City = null })
            .Where(p => p.City != null)
            .GroupBy(p => new { p.City, p.State })
            .Select(g => new EarlyProjectCityDto(g.Key.City!, g.Key.State, g.Count()))
            .ToListAsync(ct);

        var lastChecked = await db.Sources
            .Where(s => s.Feed == SourceFeed.EarlyProjects && s.Active && marketIds.Contains(s.MarketId)
                && (filters.MarketSlug == null || s.Market.Slug == filters.MarketSlug))
            .MaxAsync(s => s.LastSuccessfulRunAt, ct);

        return Results.Ok(new EarlyProjectsResponseDto(
            projects.Select(p => ToDto(p, nowUtc, withSignals: false)).ToList(), total, filters.Page, filters.PageSize,
            cities.OrderBy(c => c.City, StringComparer.OrdinalIgnoreCase).ToList(), lastChecked));
    }

    private static async Task<IResult> Detail(Guid id, HttpContext http, AppDbContext db,
        CurrentUserService currentUser, EntitlementService entitlements, IBusinessDirectory directory, CancellationToken ct)
    {
        var user = await currentUser.RequireAsync(http.User, ct);
        var marketIds = await entitlements.GetEntitledMarketIdsAsync(user, ct);
        var project = await ForEntitledMarkets(db, marketIds)
            .Include(p => p.Signals).Include(p => p.Source).ThenInclude(s => s.Market)
            .AsSplitQuery().AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, ct);
        // Includes "outside entitlement": a project in another market is not found.
        if (project is null) return ApiErrors.NotFound("Project not found");
        return Results.Ok(ToDto(project, DateTime.UtcNow, withSignals: true, businessListings: directory.Enabled,
            housing: await HousingAtAsync(db, marketIds, project, ct)));
    }

    /// <summary>State housing projects in the caller's markets that this application or case is for.</summary>
    private static async Task<IReadOnlyList<EarlyProject>> HousingAtAsync(AppDbContext db,
        IReadOnlyCollection<Guid> marketIds, EarlyProject project, CancellationToken ct)
    {
        if (project.Kind == EarlyProjectKind.HousingCredit || project.City is null || project.Street is null) return [];
        var listed = await db.EarlyProjects.AsNoTracking()
            .Where(p => p.Kind == EarlyProjectKind.HousingCredit && p.City == project.City
                && p.Source.Feed == SourceFeed.EarlyProjects && marketIds.Contains(p.Source.MarketId)
                && (p.Standing == EarlyProjectStanding.Open || p.Standing == EarlyProjectStanding.ListedElsewhere))
            .OrderByDescending(p => p.StatusOn).ThenBy(p => p.Id)
            .ToListAsync(ct);
        return listed.Where(p => EarlyProjectHousing.SameProject(p, project)).ToList();
    }

    /// <summary>The public listing of a company named on the project, fetched from the business
    /// directory when the subscriber asks. Only a name on this project that reads as a company is
    /// looked up; nothing is stored.</summary>
    private static async Task<IResult> BusinessListings(Guid id, string? name, HttpContext http, AppDbContext db,
        CurrentUserService currentUser, EntitlementService entitlements, IBusinessDirectory directory,
        BusinessLookupBudget budget, ILoggerFactory loggers, CancellationToken ct)
    {
        var user = await currentUser.RequireAsync(http.User, ct);
        var marketIds = await entitlements.GetEntitledMarketIdsAsync(user, ct);
        var project = await ForEntitledMarkets(db, marketIds).Include(p => p.Source).AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, ct);
        if (project is null) return ApiErrors.NotFound("Project not found");

        var party = EarlyProjectRecord.ReadParties(project.Parties)
            .FirstOrDefault(x => string.Equals(x.Name, name?.Trim(), StringComparison.Ordinal));
        if (party is null) return ApiErrors.BadRequest("name must be a name on this project");
        if (!BusinessNames.LooksLikeBusiness(party.Name)) return ApiErrors.BadRequest("Only a company name can be looked up");
        if (!directory.Enabled) return ApiErrors.Unavailable("Business listings are not available");
        if (!budget.TrySpend()) return ApiErrors.TooManyRequests("Business listings have reached today's limit. Try again tomorrow.");

        try
        {
            var listings = await directory.SearchAsync(party.Name, project.City ?? project.Source.City,
                project.State ?? project.Source.State, project.Latitude, project.Longitude, ct);
            return Results.Ok(new BusinessListingsDto(party.Name,
                listings.Select(l => new BusinessListingDto(l.Name, l.Address, l.Phone, l.Website, l.MapsUrl)).ToList()));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
            && !ct.IsCancellationRequested)
        {
            loggers.CreateLogger("BusinessListings").LogWarning("Business directory lookup failed: {Error}", ex.GetType().Name);
            return ApiErrors.Unavailable("The business directory did not answer. Try again in a minute.");
        }
    }

    public static EarlyProjectDto ToDto(EarlyProject p, DateTime nowUtc, bool withSignals, bool businessListings = false,
        IReadOnlyCollection<EarlyProject>? housing = null)
    {
        var today = DateOnly.FromDateTime(nowUtc);
        return new EarlyProjectDto(
            p.Id, p.Source.Market.Slug, p.Source.Market.Name, p.Source.Name,
            p.Kind, EarlyProjectLabels.Kind(p.Kind), p.CaseType, EarlyProjectLabels.CaseType(p.CaseType),
            p.CaseNumber, p.Title, p.Description,
            EarlyProjectLabels.Stage(p.Kind, p.Status, p.MeetingOn, p.MeetingBody, today),
            p.Status, p.StatusOn, p.FiledOn, p.MeetingOn, p.MeetingBody, p.PropertyUse,
            p.Street, p.City ?? p.Source.City, p.State ?? p.Source.State, p.Zip,
            EarlyProjectRecord.ReadParties(p.Parties).Select(x => new EarlyProjectPartyDto(x.Role, x.Name, x.SourceUrl, x.Note,
                businessListings && BusinessNames.LooksLikeBusiness(x.Name))).ToList(),
            p.RecordUrl, p.DocumentUrl, p.PortalUrl,
            p.Score, p.Reason, nowUtc - p.FirstSeenAt <= NewFor, p.FirstSeenAt, p.LastSeenAt,
            withSignals
                ? p.Signals.OrderByDescending(s => s.Weight).ThenBy(s => s.SignalType, StringComparer.Ordinal)
                    .Select(s => new EarlyProjectSignalDto(s.SignalType, s.Description, s.Weight)).ToList()
                : null,
            withSignals ? EarlyProjectLookups.For(p, today) : null,
            withSignals ? EarlyProjectContacts.For(p, businessListings, housing) : null);
    }

    // The user's text is matched literally: % and _ are not wildcards.
    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

    private static string LikeExact(string value) => EscapeLike(value);
}
