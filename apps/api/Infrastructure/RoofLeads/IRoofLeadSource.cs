namespace PermitTorch.Api.Infrastructure.RoofLeads;

/// <summary>The roof-leads provider. Each roofing actor has its own Apify task, and all three write
/// the same row shape, so one source serves them all by task id. Runs are read a page at a time.</summary>
public interface IRoofLeadSource
{
    /// <summary>The oldest SUCCEEDED run of the task that is not yet in scraper_runs, or null when
    /// caught up.</summary>
    Task<RoofRun?> FindNextRunAsync(string taskId, CancellationToken ct);

    Task<IReadOnlyList<RawRoofRow>> ReadPageAsync(RoofRun run, int offset, int limit, CancellationToken ct);
}

public sealed record RoofRun(string TaskId, string RunId, string Status, DateTime StartedAt, DateTime? FinishedAt,
    string DatasetId);
