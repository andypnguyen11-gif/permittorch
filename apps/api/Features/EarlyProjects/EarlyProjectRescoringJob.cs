using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Removals;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>Once a day: freshness, upcoming meetings and ageing depend on today's date, so every
/// early project still listed is rescored, and the removal list is applied again to stored party
/// names so an opt-out takes effect within a day. Touches the early_project* tables only.</summary>
public sealed class EarlyProjectRescoringJob(
    IServiceScopeFactory scopeFactory, EarlyProjectScoringEngine scoring, IConfiguration configuration,
    ILogger<EarlyProjectRescoringJob> logger) : BackgroundService
{
    private readonly TimeSpan _interval =
        TimeSpan.FromHours(configuration.GetValue<int?>("EarlyProjects:RescoreIntervalHours") ?? 24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RescoreOnceAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Early-project rescoring failed");
            }

            try
            {
                await Task.Delay(_interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task<int> RescoreOnceAsync(DateTime nowUtc, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var removals = new RemovalSet(await db.Removals.AsNoTracking().ToListAsync(ct));
        // An aged project has nothing left that today's date can change.
        var projects = await db.EarlyProjects
            .Include(p => p.Signals)
            .Where(p => p.Standing != EarlyProjectStanding.Aged)
            .ToListAsync(ct);

        var count = 0;
        // Scoring opens every housing project again; MarkListedElsewhere then decides where it is listed.
        foreach (var project in projects)
        {
            if (removals.IsRemovedRecordId(project.SourceId, project.ExternalId))
            {
                db.Remove(project);
                continue;
            }
            count++;
            if (!removals.IsEmpty)
            {
                var parties = EarlyProjectRecord.ReadParties(project.Parties);
                if (parties.Any(p => removals.IsRemovedName(p.Name) || removals.IsRemovedPhone(p.Phone)))
                    project.Parties = EarlyProjectRecord.WriteParties(parties, removals);
            }
            scoring.Apply(db, project, nowUtc);
        }
        EarlyProjectHousing.MarkListedElsewhere(db.EarlyProjects.Local.ToList());
        await db.SaveChangesAsync(ct);
        return count;
    }
}
