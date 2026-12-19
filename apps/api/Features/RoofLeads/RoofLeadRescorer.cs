using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Merges and scores homes in batches. Used after each run for the homes it touched (and
/// their street neighbours), and daily for every home, since roof ages and the neighbour window move
/// with the calendar.</summary>
public sealed class RoofLeadRescorer(RoofLeadScoringEngine engine)
{
    public const int BatchSize = 500;

    /// <summary>Homes with an entire re-roof in the neighbour window, by ZIP and street.</summary>
    public async Task<Dictionary<(string Zip, string Street), HashSet<Guid>>> RecentReroofsAsync(
        AppDbContext db, DateOnly today, CancellationToken ct)
    {
        var since = today.AddDays(-engine.Options.NeighborDays);
        var rows = await db.RoofEvents
            .Where(e => e.Kind == RoofEventKind.EntireReroof && e.EventDate >= since && e.EventDate <= today)
            .Join(db.RoofProperties, e => e.PropertyId, p => p.Id, (e, p) => new { p.Id, p.Zip, p.Street })
            .Where(x => x.Zip != null && x.Street != null)
            .Distinct()
            .AsNoTracking()
            .ToListAsync(ct);
        var map = new Dictionary<(string, string), HashSet<Guid>>();
        foreach (var r in rows)
        {
            var key = (r.Zip!, r.Street!);
            if (!map.TryGetValue(key, out var set)) map[key] = set = [];
            set.Add(r.Id);
        }
        return map;
    }

    public static int NeighbourCount(RoofProperty home, Dictionary<(string Zip, string Street), HashSet<Guid>> recent) =>
        home.Zip is { } zip && home.Street is { } street && recent.TryGetValue((zip, street), out var ids)
            ? ids.Count(id => id != home.Id)
            : 0;

    /// <summary>Merges and scores the homes the query selects, a batch at a time, and saves each batch.</summary>
    public async Task<int> RescoreAsync(AppDbContext db, IQueryable<RoofProperty> homes, DateTime nowUtc, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(nowUtc);
        var recent = await RecentReroofsAsync(db, today, ct);
        var ids = await homes.OrderBy(h => h.Id).Select(h => h.Id).ToListAsync(ct);
        var done = 0;
        foreach (var chunk in ids.Chunk(BatchSize))
        {
            var batch = await db.RoofProperties.Where(h => chunk.Contains(h.Id))
                .Include(h => h.Events).Include(h => h.Signals)
                .AsSplitQuery()
                .ToListAsync(ct);
            foreach (var home in batch)
            {
                RoofMerge.Apply(home);
                engine.Apply(db, home, nowUtc, NeighbourCount(home, recent));
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            done += batch.Count;
        }
        return done;
    }
}
