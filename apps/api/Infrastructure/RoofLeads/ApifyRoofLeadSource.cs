using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.Apify;

namespace PermitTorch.Api.Infrastructure.RoofLeads;

/// <summary>Reads the roofing tasks under APIFY_TOKEN with the other feeds' run selection:
/// succeeded runs only, never one already in scraper_runs, oldest first.</summary>
public sealed class ApifyRoofLeadSource(IHttpClientFactory httpClients, IConfiguration configuration,
    AppDbContext db, ILoggerFactory loggers) : IRoofLeadSource
{
    public const string HttpClientName = "apify-roof-leads";

    private ApifyClient Client(string taskId) => ApifyClient.ForTask(httpClients.CreateClient(HttpClientName),
        configuration["APIFY_TOKEN"], taskId, "APIFY_ROOFLEADS_*_TASK_ID", loggers.CreateLogger<ApifyClient>());

    public async Task<RoofRun?> FindNextRunAsync(string taskId, CancellationToken ct)
    {
        var runs = await Client(taskId).GetTaskRunsAsync(ct);
        var succeeded = runs
            .Where(r => string.Equals(r.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (succeeded.Count == 0) return null;
        var ids = succeeded.Select(r => r.Id).ToList();
        var ingested = await db.ScraperRuns.Where(r => ids.Contains(r.ApifyRunId)).Select(r => r.ApifyRunId)
            .ToListAsync(ct);
        var run = succeeded.Where(r => !ingested.Contains(r.Id)).OrderBy(r => r.StartedAt).FirstOrDefault();
        return run is null
            ? null
            : new RoofRun(taskId, run.Id, run.Status, run.StartedAt, run.FinishedAt, run.DefaultDatasetId);
    }

    public Task<IReadOnlyList<RawRoofRow>> ReadPageAsync(RoofRun run, int offset, int limit, CancellationToken ct)
        => Client(run.TaskId).GetDatasetItemsPageAsync<RawRoofRow>(run.DatasetId, offset, limit, ct);
}
