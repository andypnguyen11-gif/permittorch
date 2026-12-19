using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Account;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.Shared;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Refuses a signed-in user that roof leads are not open to (RoofLeadAccess). Server-side on
/// every route; the web app hiding its link is never the guard.</summary>
public sealed class RoofLeadAccessFilter(CurrentUserService currentUser, EntitlementService entitlements,
    IConfiguration configuration) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var user = await currentUser.RequireAsync(http.User, http.RequestAborted);
        if (!RoofLeadAccess.IsAllowed(user, entitlements.FreeForAll, configuration))
            return ApiErrors.Forbidden("Roof leads are not open to this account");
        http.Items[nameof(AppUser)] = user;
        return await next(context);
    }
}

/// <summary>/api/roof-leads: homes for roofers, signed-in only, never on a public page. Addresses
/// only: no owner, phone or email exists to serve.</summary>
public static class RoofLeadsEndpoints
{
    public const int ExportCap = 5000;

    public static IEndpointRouteBuilder MapRoofLeadsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/roof-leads").RequireAuthorization("User")
            .AddEndpointFilter<TermsAcceptedFilter>()
            .AddEndpointFilter<RoofLeadAccessFilter>();
        group.MapGet("", Overview);
        group.MapGet("/homes", Homes);
        group.MapGet("/homes/export.csv", ExportHomes);
        group.MapGet("/homes/{id:guid}", Home);
        group.MapPut("/homes/{id:guid}/outcome", SetOutcome);
        group.MapDelete("/homes/{id:guid}/outcome", ClearOutcome);
        group.MapGet("/new-roofs", NewRoofs);
        group.MapGet("/new-roofs/export.csv", ExportNewRoofs);

        endpoints.MapPost("/api/admin/roof-leads/homes/{id:guid}/opt-out", OptOut).RequireAuthorization("SuperAdmin");
        return endpoints;
    }

    private static AppUser UserOf(HttpContext http) => (AppUser)http.Items[nameof(AppUser)]!;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>The market wall: only configured markets are ever served.</summary>
    public static IQueryable<RoofProperty> Scoped(AppDbContext db, IConfiguration configuration)
    {
        var slugs = RoofLeadMarkets.From(configuration).Select(m => m.Slug).ToList();
        return db.RoofProperties.Where(h => slugs.Contains(h.MarketSlug));
    }

    /// <summary>The aging-roofs list: homes with a known roof date at least MinAge years old.</summary>
    public static IQueryable<RoofProperty> ApplyHomes(IQueryable<RoofProperty> query, RoofLeadFilters f, DateOnly today)
    {
        var cutoff = today.AddYears(-f.MinAge);
        query = query.Where(h => h.RoofDate != null && h.RoofDate <= cutoff);
        if (f.Market is { } market) query = query.Where(h => h.MarketSlug == market);
        if (f.Zip is { } zip) query = query.Where(h => h.Zip == zip);
        if (f.Confidence is { } confidence) query = query.Where(h => h.Confidence == confidence);
        if (f.LikePattern is { } like)
            query = query.Where(h => EF.Functions.ILike(h.Address, like) || EF.Functions.ILike(h.AddressKey, like));
        return query;
    }

    public static IOrderedQueryable<RoofProperty> OrderHomes(IQueryable<RoofProperty> query) =>
        query.OrderByDescending(h => h.Score).ThenBy(h => h.RoofDate).ThenBy(h => h.Id);

    private static async Task<IResult> Overview(AppDbContext db, IConfiguration configuration, CancellationToken ct)
    {
        var markets = RoofLeadMarkets.From(configuration);
        var slugs = markets.Select(m => m.Slug).ToList();
        var counts = await db.RoofProperties.Where(h => slugs.Contains(h.MarketSlug) && h.Zip != null)
            .GroupBy(h => new { h.MarketSlug, h.Zip })
            .Select(g => new { g.Key.MarketSlug, g.Key.Zip, Homes = g.Count() })
            .ToListAsync(ct);
        var marketDtos = markets.Select(m =>
        {
            var zips = counts.Where(c => c.MarketSlug == m.Slug).OrderBy(c => c.Zip)
                .Select(c => new RoofZipDto(c.Zip!, c.Homes)).ToList();
            return new RoofMarketDto(m.Slug, m.Name, zips.Sum(z => z.Homes), zips);
        }).ToList();

        var newest = await db.RoofEvents.Where(e => e.Kind != RoofEventKind.YearBuilt)
            .GroupBy(e => e.Source).Select(g => new { Source = g.Key, Newest = g.Max(e => e.EventDate) })
            .ToListAsync(ct);
        var scraped = await db.RoofEvents.GroupBy(e => e.Source)
            .Select(g => new { Source = g.Key, Last = g.Max(e => e.ScrapedAt) })
            .ToListAsync(ct);
        var lastRun = await db.ScraperRuns.Where(r => r.Feed == SourceFeed.RoofLeads && r.Status != RoofLeadIngestionJob.FailedRunStatus)
            .MaxAsync(r => (DateTime?)(r.FinishedAt ?? r.StartedAt), ct);
        var sources = Enum.GetValues<RoofSource>()
            .Where(s => scraped.Any(x => x.Source == s))
            .Select(s => new RoofSourceDto(s, RoofLabels.SourceLong(s),
                newest.FirstOrDefault(n => n.Source == s)?.Newest,
                scraped.First(x => x.Source == s).Last))
            .ToList();
        return Results.Ok(new RoofOverviewDto(marketDtos, sources, lastRun));
    }

    private static async Task<IResult> Homes(HttpContext http, AppDbContext db, IConfiguration configuration,
        string? market, string? zip, int? minAge, string? confidence, string? q, int? page, int? pageSize,
        CancellationToken ct)
    {
        if (!RoofLeadFilters.TryParse(market, zip, minAge, confidence, null, null, q, page, pageSize, out var f, out var error))
            return ApiErrors.BadRequest(error);
        var today = Today;
        var query = ApplyHomes(Scoped(db, configuration), f, today);
        var total = await query.CountAsync(ct);
        var homes = await OrderHomes(query).Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).AsNoTracking().ToListAsync(ct);
        var outcomes = await OutcomesAsync(db, UserOf(http), homes.Select(h => h.Id).ToList(), ct);
        return Results.Ok(new PagedResponse<RoofHomeDto>(
            homes.Select(h => ToDto(h, today, outcomes.GetValueOrDefault(h.Id))).ToList(), total, f.Page, f.PageSize));
    }

    private static async Task<IResult> ExportHomes(HttpContext http, AppDbContext db, IConfiguration configuration,
        string? market, string? zip, int? minAge, string? confidence, string? q, CancellationToken ct)
    {
        if (!RoofLeadFilters.TryParse(market, zip, minAge, confidence, null, null, q, null, null, out var f, out var error))
            return ApiErrors.BadRequest(error);
        var today = Today;
        var homes = await OrderHomes(ApplyHomes(Scoped(db, configuration), f, today)).Take(ExportCap + 1)
            .AsNoTracking().ToListAsync(ct);
        if (homes.Count > ExportCap)
        {
            homes.RemoveAt(homes.Count - 1);
            http.Response.Headers["X-Truncated"] = "true";
        }
        var outcomes = await OutcomesAsync(db, UserOf(http), homes.Select(h => h.Id).ToList(), ct);
        var csv = RoofLeadCsv.Homes(homes.Select(h => ToDto(h, today, outcomes.GetValueOrDefault(h.Id))));
        return Results.File(System.Text.Encoding.UTF8.GetBytes(csv), "text/csv", "permittorch-aging-roofs.csv");
    }

    private static async Task<IResult> Home(Guid id, HttpContext http, AppDbContext db, IConfiguration configuration,
        CancellationToken ct)
    {
        var home = await Scoped(db, configuration).Include(h => h.Events).Include(h => h.Signals)
            .AsSplitQuery().AsNoTracking().FirstOrDefaultAsync(h => h.Id == id, ct);
        if (home is null) return ApiErrors.NotFound("Home not found");
        var outcome = (await OutcomesAsync(db, UserOf(http), [home.Id], ct)).GetValueOrDefault(home.Id);
        return Results.Ok(ToDto(home, Today, outcome, withDetail: true));
    }

    private static async Task<IResult> SetOutcome(Guid id, RoofOutcomeRequest? body, HttpContext http, AppDbContext db,
        IConfiguration configuration, CancellationToken ct)
    {
        if (body?.Outcome is not { } value || !Wire.TryParse<RoofOutcomeKind>(value.Trim(), out var kind))
            return ApiErrors.BadRequest("outcome must be KNOCKED, APPOINTMENT, SOLD, NOT_INTERESTED or ROOF_ALREADY_NEW");
        var home = await Scoped(db, configuration).AsNoTracking().FirstOrDefaultAsync(h => h.Id == id, ct);
        if (home is null) return ApiErrors.NotFound("Home not found");
        var user = UserOf(http);
        var now = DateTime.UtcNow;
        var row = await db.RoofLeadOutcomes.FirstOrDefaultAsync(o => o.UserId == user.Id && o.PropertyId == id, ct);
        if (row is null)
        {
            row = new RoofLeadOutcome { Id = Guid.NewGuid(), UserId = user.Id, PropertyId = id, CreatedAt = now };
            db.Add(row);
        }
        row.Outcome = kind;
        row.ScoreAtTag = home.Score;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { outcome = kind, outcomeLabel = RoofLabels.Outcome(kind) });
    }

    private static async Task<IResult> ClearOutcome(Guid id, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        var user = UserOf(http);
        await db.RoofLeadOutcomes.Where(o => o.UserId == user.Id && o.PropertyId == id).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    private static IQueryable<NewRoofRow> NewRoofQuery(AppDbContext db, IConfiguration configuration, RoofLeadFilters f, DateOnly today)
    {
        var since = today.AddDays(-f.Days);
        var events = db.RoofEvents.Where(e =>
            (e.Kind == RoofEventKind.EntireReroof || e.Kind == RoofEventKind.PartialReroof || e.Kind == RoofEventKind.NewBuild)
            && e.EventDate >= since);
        if (f.Kind is { } kind) events = events.Where(e => e.Kind == kind);
        var homes = Scoped(db, configuration);
        if (f.Market is { } market) homes = homes.Where(h => h.MarketSlug == market);
        if (f.Zip is { } zip) homes = homes.Where(h => h.Zip == zip);
        if (f.LikePattern is { } like)
            homes = homes.Where(h => EF.Functions.ILike(h.Address, like) || EF.Functions.ILike(h.AddressKey, like));
        return events.Join(homes, e => e.PropertyId, h => h.Id, (e, h) => new NewRoofRow { Event = e, Home = h });
    }

    public sealed class NewRoofRow
    {
        public RoofEventRecord Event { get; init; } = null!;
        public RoofProperty Home { get; init; } = null!;
    }

    private static IOrderedQueryable<NewRoofRow> OrderNewRoofs(IQueryable<NewRoofRow> query) =>
        query.OrderByDescending(r => r.Event.EventDate).ThenBy(r => r.Event.Id);

    private static async Task<IResult> NewRoofs(AppDbContext db, IConfiguration configuration, string? market,
        string? zip, int? days, string? kind, string? q, int? page, int? pageSize, CancellationToken ct)
    {
        if (!RoofLeadFilters.TryParse(market, zip, 0, null, days, kind, q, page, pageSize, out var f, out var error))
            return ApiErrors.BadRequest(error);
        var query = NewRoofQuery(db, configuration, f, Today);
        var total = await query.CountAsync(ct);
        var rows = await OrderNewRoofs(query).Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).AsNoTracking().ToListAsync(ct);
        return Results.Ok(new PagedResponse<NewRoofDto>(rows.Select(ToDto).ToList(), total, f.Page, f.PageSize));
    }

    private static async Task<IResult> ExportNewRoofs(HttpContext http, AppDbContext db, IConfiguration configuration,
        string? market, string? zip, int? days, string? kind, string? q, CancellationToken ct)
    {
        if (!RoofLeadFilters.TryParse(market, zip, 0, null, days, kind, q, null, null, out var f, out var error))
            return ApiErrors.BadRequest(error);
        var rows = await OrderNewRoofs(NewRoofQuery(db, configuration, f, Today)).Take(ExportCap + 1).AsNoTracking().ToListAsync(ct);
        if (rows.Count > ExportCap)
        {
            rows.RemoveAt(rows.Count - 1);
            http.Response.Headers["X-Truncated"] = "true";
        }
        var csv = RoofLeadCsv.NewRoofs(rows.Select(ToDto));
        return Results.File(System.Text.Encoding.UTF8.GetBytes(csv), "text/csv", "permittorch-new-roofs.csv");
    }

    /// <summary>Staff only: an owner asked to be left off. The opt-out is kept by address_key, so the
    /// next run cannot bring the home back, and the home and its events are deleted now.</summary>
    private static async Task<IResult> OptOut(Guid id, RoofOptOutRequest? body, AppDbContext db, CancellationToken ct)
    {
        var home = await db.RoofProperties.FirstOrDefaultAsync(h => h.Id == id, ct);
        if (home is null) return ApiErrors.NotFound("Home not found");
        var note = body?.Note?.Trim();
        if (note is { Length: > 500 }) return ApiErrors.BadRequest("note must be at most 500 characters");
        if (!await db.RoofOptOuts.AnyAsync(o => o.AddressKey == home.AddressKey, ct))
            db.Add(new RoofOptOut
            {
                Id = Guid.NewGuid(), AddressKey = home.AddressKey, Note = string.IsNullOrEmpty(note) ? null : note,
                CreatedAt = DateTime.UtcNow,
            });
        db.Remove(home);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<Dictionary<Guid, RoofOutcomeKind>> OutcomesAsync(AppDbContext db, AppUser user,
        List<Guid> homeIds, CancellationToken ct) =>
        await db.RoofLeadOutcomes.Where(o => o.UserId == user.Id && homeIds.Contains(o.PropertyId))
            .ToDictionaryAsync(o => o.PropertyId, o => o.Outcome, ct);

    public static RoofHomeDto ToDto(RoofProperty h, DateOnly today, RoofOutcomeKind? outcome = null, bool withDetail = false) => new(
        h.Id, h.MarketSlug, h.Address, h.City, h.Zip, h.County, h.BuildingType,
        h.RoofDate, RoofLabels.Age(h.RoofDate, today), h.RoofEvent, h.Confidence, RoofLabels.Confidence(h.Confidence),
        RoofLabels.Evidence(h), h.RecordsArea, h.PartialReroofDate, h.LastCheckedOn, h.LatestWorkOn,
        h.Score, outcome, outcome is { } o ? RoofLabels.Outcome(o) : null, h.FirstSeenAt,
        withDetail
            ? h.Events.OrderByDescending(e => e.EventDate).ThenBy(e => e.Kind).Select(ToDto).ToList()
            : null,
        withDetail
            ? h.Signals.OrderByDescending(s => s.Weight).ThenBy(s => s.SignalType, StringComparer.Ordinal)
                .Select(s => new RoofSignalDto(s.SignalType, s.Description, s.Weight)).ToList()
            : null);

    public static RoofEventDto ToDto(RoofEventRecord e) => new(
        e.Id, e.Source, RoofLabels.Source(e.Source), e.Kind, RoofLabels.Kind(e.Kind), e.EventDate,
        RoofLabels.Event(e.Source, e.Kind, e.EventDate, e.SourceRecordId), e.SourceRecordId, e.Contractor, e.Valuation,
        e.BuildingType, e.RecordUrl, e.FirstSeenAt);

    private static NewRoofDto ToDto(NewRoofRow r) => new(
        r.Event.Id, r.Home.Id, r.Home.Address, r.Home.City, r.Home.Zip, r.Event.Kind, RoofLabels.Kind(r.Event.Kind),
        r.Event.EventDate, r.Event.Source, RoofLabels.Source(r.Event.Source), r.Event.SourceRecordId,
        RoofLabels.Event(r.Event.Source, r.Event.Kind, r.Event.EventDate, r.Event.SourceRecordId),
        r.Event.Contractor, r.Event.Valuation, r.Event.RecordUrl, r.Event.FirstSeenAt);
}
