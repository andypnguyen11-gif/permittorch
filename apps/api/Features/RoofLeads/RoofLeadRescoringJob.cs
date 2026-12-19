using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Rescores every home once a day: a roof turns 15 or 20 with the calendar, and a
/// neighbour's re-roof leaves the 90-day window, without any new record arriving.</summary>
public sealed class RoofLeadRescoringJob(IServiceScopeFactory scopeFactory, ILogger<RoofLeadRescoringJob> logger)
    : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the API finish booting and the first ingestion pass run first.
        try { await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken); }
        catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rescorer = scope.ServiceProvider.GetRequiredService<RoofLeadRescorer>();
                var count = await rescorer.RescoreAsync(db, db.RoofProperties, DateTime.UtcNow, stoppingToken);
                logger.LogInformation("Rescored {Count} roof-lead homes", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Roof-lead rescoring failed"); }
            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
