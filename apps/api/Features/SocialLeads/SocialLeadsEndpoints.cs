using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Account;
using PermitTorch.Api.Features.Shared;

namespace PermitTorch.Api.Features.SocialLeads;

/// <summary>/api/social-leads: public social posts that read as leads, for any signed-in user and
/// never on a public page. A personal author is never named: the lead links to the post.</summary>
public static class SocialLeadsEndpoints
{
    public static IEndpointRouteBuilder MapSocialLeadsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/social-leads").RequireAuthorization("User")
            .AddEndpointFilter<TermsAcceptedFilter>();
        group.MapGet("", List);
        endpoints.MapDelete("/api/admin/social-leads/{id:guid}", Remove).RequireAuthorization("SuperAdmin");
        return endpoints;
    }

    /// <summary>The area wall and the freshness window: only the trade's configured areas, and only
    /// posts from the last Days days.</summary>
    public static IQueryable<SocialLead> Apply(IQueryable<SocialLead> query, SocialLeadFilters f,
        IReadOnlyList<SocialArea> areas, DateTime nowUtc)
    {
        var slugs = areas.Where(a => a.Trades.Contains(f.Trade)).Select(a => a.Slug).ToList();
        var since = nowUtc.AddDays(-f.Days);
        query = query.Where(l => l.Trade == f.Trade && slugs.Contains(l.AreaSlug) && l.PublishedAt >= since);
        if (f.Kind is { } kind) query = query.Where(l => l.Kind == kind);
        if (f.LikePattern is { } like)
            query = query.Where(l => EF.Functions.ILike(l.Message, like) || EF.Functions.ILike(l.Place, like)
                || (l.GroupName != null && EF.Functions.ILike(l.GroupName, like)));
        return query;
    }

    private static async Task<IResult> List(AppDbContext db, IConfiguration configuration, string? trade, string? area,
        string? kind, string? source, int? days, string? q, string? sort, int? page, int? pageSize, CancellationToken ct)
    {
        if (!SocialLeadFilters.TryParse(trade, area, kind, source, days, q, sort, page, pageSize, out var f, out var error))
            return ApiErrors.BadRequest(error);
        var areas = SocialAreas.From(configuration);
        var scoped = Apply(db.SocialLeads, f, areas, DateTime.UtcNow);

        // Each menu is counted without its own filter, so it always shows every choice's count.
        var bySource = f.Source is { } only ? scoped.Where(l => l.Source == only) : scoped;
        var counts = await bySource.GroupBy(l => l.AreaSlug).Select(g => new { Slug = g.Key, Leads = g.Count() })
            .ToDictionaryAsync(g => g.Slug, g => g.Leads, ct);
        var areaDtos = areas.Where(a => a.Trades.Contains(f.Trade))
            .Select(a => new SocialAreaDto(a.Slug, a.Name, counts.GetValueOrDefault(a.Slug))).ToList();
        var byArea = f.Area is { } inArea ? scoped.Where(l => l.AreaSlug == inArea) : scoped;
        var sourceCounts = await byArea.GroupBy(l => l.Source).Select(g => new { Source = g.Key, Leads = g.Count() })
            .ToDictionaryAsync(g => g.Source, g => g.Leads, ct);
        // Only the networks this trade is read on, or already has posts from, are offered.
        var read = SocialLeadTasks.From(configuration).Where(t => t.Trade == f.Trade).Select(t => t.Source)
            .Concat(sourceCounts.Keys).Distinct().OrderBy(s => s).ToList();
        var sourceDtos = read.Select(s => new SocialSourceDto(s, SocialLabels.Source(s), sourceCounts.GetValueOrDefault(s))).ToList();

        var query = f.Area is { } slug ? bySource.Where(l => l.AreaSlug == slug) : bySource;
        var total = await query.CountAsync(ct);
        var ordered = f.Sort == SocialSort.Score
            ? query.OrderByDescending(l => l.Score).ThenByDescending(l => l.PublishedAt).ThenBy(l => l.Id)
            : query.OrderByDescending(l => l.PublishedAt).ThenBy(l => l.Id);
        var leads = await ordered.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).Include(l => l.Signals)
            .AsSplitQuery().AsNoTracking().ToListAsync(ct);

        var tasks = SocialLeadTasks.From(configuration).Where(t => t.Trade == f.Trade).Select(t => t.TaskId).ToList();
        var lastChecked = await db.ScraperRuns
            .Where(r => r.Feed == SourceFeed.SocialLeads && r.Status != SocialLeadIngestionJob.FailedRunStatus
                && r.ApifyTaskId != null && tasks.Contains(r.ApifyTaskId))
            .MaxAsync(r => (DateTime?)(r.FinishedAt ?? r.StartedAt), ct);
        return Results.Ok(new SocialLeadsResponse(leads.Select(ToDto).ToList(), total, f.Page, f.PageSize, areaDtos, sourceDtos, lastChecked));
    }

    /// <summary>Staff only: someone asked for their post to be taken down. The post id is kept, so a
    /// later run cannot bring it back, and the lead is deleted now.</summary>
    private static async Task<IResult> Remove(Guid id, [Microsoft.AspNetCore.Mvc.FromBody] SocialRemovalRequest? body,
        AppDbContext db, CancellationToken ct)
    {
        var lead = await db.SocialLeads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null) return ApiErrors.NotFound("Lead not found");
        var note = body?.Note?.Trim();
        if (note is { Length: > 500 }) return ApiErrors.BadRequest("note must be at most 500 characters");
        if (!await db.SocialLeadRemovals.AnyAsync(r => r.PostId == lead.PostId, ct))
            db.Add(new SocialLeadRemoval
            {
                Id = Guid.NewGuid(), PostId = lead.PostId, Note = string.IsNullOrEmpty(note) ? null : note, CreatedAt = DateTime.UtcNow,
            });
        db.Remove(lead);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    public static SocialLeadDto ToDto(SocialLead l) => new(
        l.Id, l.Trade, l.Kind, SocialLabels.Kind(l.Trade, l.Kind), l.Source, SocialLabels.Source(l.Source), SocialLabels.Tags(l), l.Url, l.Message, l.PublishedAt, l.AuthorKind,
        SocialLabels.Author(l), l.GroupName, l.AreaSlug, l.Place, l.CommentsCount, l.Score, l.FirstSeenAt,
        l.Signals.OrderByDescending(s => s.Weight).ThenBy(s => s.SignalType, StringComparer.Ordinal)
            .Select(s => new SocialSignalDto(s.SignalType, s.Description, s.Weight)).ToList());
}
