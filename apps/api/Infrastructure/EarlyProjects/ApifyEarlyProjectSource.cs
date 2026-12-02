using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.Apify;

namespace PermitTorch.Api.Infrastructure.EarlyProjects;

/// <summary>Reads the early-project Apify task (APIFY_EARLY_PROJECTS_TASK_ID) with the fire feed's
/// run selection: succeeded runs only, never one already in scraper_runs, oldest first.</summary>
public sealed class ApifyEarlyProjectSource(
    IHttpClientFactory httpClients, IConfiguration configuration, AppDbContext db,
    ILoggerFactory loggers) : IEarlyProjectSource
{
    public const string TaskIdSetting = "APIFY_EARLY_PROJECTS_TASK_ID";
    public const string HttpClientName = "apify-early-projects";
    public const string FetchFailedStatus = "FAILED";

    private readonly ILogger _logger = loggers.CreateLogger<ApifyEarlyProjectSource>();

    public async Task<EarlyProjectRunResult?> FetchNextRunAsync(CancellationToken ct)
    {
        var client = ApifyClient.ForTask(httpClients.CreateClient(HttpClientName),
            configuration["APIFY_TOKEN"], configuration[TaskIdSetting] ?? "", TaskIdSetting,
            loggers.CreateLogger<ApifyClient>());

        var runs = await client.GetTaskRunsAsync(ct);
        var succeeded = runs
            .Where(r => string.Equals(r.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (succeeded.Count == 0) return null;

        var candidateIds = succeeded.Select(r => r.Id).ToList();
        var ingestedIds = await db.ScraperRuns
            .Where(r => candidateIds.Contains(r.ApifyRunId))
            .Select(r => r.ApifyRunId)
            .ToListAsync(ct);
        var run = succeeded
            .Where(r => !ingestedIds.Contains(r.Id))
            .OrderBy(r => r.StartedAt)
            .FirstOrDefault();
        if (run is null) return null;

        try
        {
            var projects = await client.GetDatasetItemsAsync<RawEarlyProject>(run.DefaultDatasetId, ct);
            EarlyProjectCoverage? coverage = null;
            try
            {
                coverage = EarlyProjectCoverage.Parse(
                    await client.GetKeyValueRecordTextAsync(run.DefaultKeyValueStoreId, "COVERAGE_REPORT", ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Without coverage the projects are still stored; only source health waits for a
                // run whose report can be read.
                _logger.LogError(ex, "Could not read COVERAGE_REPORT of early-project run {RunId}", run.Id);
            }
            return new EarlyProjectRunResult(run.Id, run.Status, run.StartedAt, run.FinishedAt, projects, coverage);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not fetch the dataset of early-project run {RunId}; reporting it as {Status}",
                run.Id, FetchFailedStatus);
            return new EarlyProjectRunResult(run.Id, FetchFailedStatus, run.StartedAt, run.FinishedAt,
                Array.Empty<RawEarlyProject>(), null);
        }
    }
}
