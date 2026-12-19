using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.Apify;

namespace PermitTorch.Api.Infrastructure.RoofLeads;

/// <summary>Reads the roofing tasks under APIFY_TOKEN: finished runs never already in scraper_runs,
/// oldest first. Unlike the other feeds, a run that timed out or was aborted is read too. Every roof
/// run is a partial update of rows the actor validated one by one, and the TDI actor marks an
/// address checked as soon as its rows are written, so skipping such a run would lose those rows
/// until the address goes stale (90 days).</summary>
public sealed class ApifyRoofLeadSource(IHttpClientFactory httpClients, IConfiguration configuration,
    AppDbContext db, ILoggerFactory loggers) : IRoofLeadSource
{
    public const string HttpClientName = "apify-roof-leads";

    private ApifyClient Client(string taskId) => ApifyClient.ForTask(httpClients.CreateClient(HttpClientName),
        configuration["APIFY_TOKEN"], taskId, "APIFY_ROOFLEADS_*_TASK_ID", loggers.CreateLogger<ApifyClient>());

    public async Task<RoofRun?> FindNextRunAsync(string taskId, CancellationToken ct)
    {
        var runs = await Client(taskId).GetTaskRunsAsync(ct);
        var succeeded = runs.Where(r => IsReadable(r.Status)).ToList();
        if (succeeded.Count == 0) return null;
        var ids = succeeded.Select(r => r.Id).ToList();
        var ingested = await db.ScraperRuns.Where(r => ids.Contains(r.ApifyRunId)).Select(r => r.ApifyRunId)
            .ToListAsync(ct);
        var run = succeeded.Where(r => !ingested.Contains(r.Id)).OrderBy(r => r.StartedAt).FirstOrDefault();
        return run is null
            ? null
            : new RoofRun(taskId, run.Id, run.Status, run.StartedAt, run.FinishedAt, run.DefaultDatasetId);
    }

    /// <summary>Finished runs whose rows can be stored: succeeded, timed out or aborted. A run still
    /// going, or one that failed to start, is not read.</summary>
    public static bool IsReadable(string? status) =>
        status is not null && ReadableStatuses.Contains(status, StringComparer.OrdinalIgnoreCase);

    public static readonly string[] ReadableStatuses = ["SUCCEEDED", "TIMED-OUT", "ABORTED"];

    public Task<IReadOnlyList<RawRoofRow>> ReadPageAsync(RoofRun run, int offset, int limit, CancellationToken ct)
        => Client(run.TaskId).GetDatasetItemsPageAsync<RawRoofRow>(run.DatasetId, offset, limit, ct);
}
