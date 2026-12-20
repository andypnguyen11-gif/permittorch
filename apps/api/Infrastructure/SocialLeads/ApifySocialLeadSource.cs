using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.Apify;

namespace PermitTorch.Api.Infrastructure.SocialLeads;

/// <summary>Reads the social-leads tasks under APIFY_TOKEN: finished runs not yet in scraper_runs,
/// oldest first. A run that timed out or was aborted is read too: every row is a whole post, and a
/// run stopped at its cost or time cap still holds posts the next run may no longer reach.</summary>
public sealed class ApifySocialLeadSource(IHttpClientFactory httpClients, IConfiguration configuration,
    AppDbContext db, ILoggerFactory loggers) : ISocialLeadSource
{
    public const string HttpClientName = "apify-social-leads";
    public static readonly string[] ReadableStatuses = ["SUCCEEDED", "TIMED-OUT", "ABORTED"];

    private ApifyClient Client(string taskId) => ApifyClient.ForTask(httpClients.CreateClient(HttpClientName),
        configuration["APIFY_TOKEN"], taskId, "APIFY_SOCIALLEADS_*_TASK_ID", loggers.CreateLogger<ApifyClient>());

    public static bool IsReadable(string? status) =>
        status is not null && ReadableStatuses.Contains(status, StringComparer.OrdinalIgnoreCase);

    public async Task<SocialRun?> FindNextRunAsync(string taskId, CancellationToken ct)
    {
        var runs = (await Client(taskId).GetTaskRunsAsync(ct)).Where(r => IsReadable(r.Status)).ToList();
        if (runs.Count == 0) return null;
        var ids = runs.Select(r => r.Id).ToList();
        var ingested = await db.ScraperRuns.Where(r => ids.Contains(r.ApifyRunId)).Select(r => r.ApifyRunId)
            .ToListAsync(ct);
        var run = runs.Where(r => !ingested.Contains(r.Id)).OrderBy(r => r.StartedAt).FirstOrDefault();
        return run is null
            ? null
            : new SocialRun(taskId, run.Id, run.Status, run.StartedAt, run.FinishedAt, run.DefaultDatasetId);
    }

    public Task<IReadOnlyList<RawSocialPost>> ReadPageAsync(SocialRun run, int offset, int limit, CancellationToken ct)
        => Client(run.TaskId).GetDatasetItemsPageAsync<RawSocialPost>(run.DatasetId, offset, limit, ct);
}
