namespace PermitTorch.Api.Infrastructure.SocialLeads;

/// <summary>The social-leads provider: one Apify task per trade, all writing one row shape.</summary>
public interface ISocialLeadSource
{
    /// <summary>The oldest finished run of the task that is not yet in scraper_runs, or null when
    /// caught up.</summary>
    Task<SocialRun?> FindNextRunAsync(string taskId, CancellationToken ct);

    Task<IReadOnlyList<RawSocialPost>> ReadPageAsync(SocialRun run, int offset, int limit, CancellationToken ct);
}

public sealed record SocialRun(string TaskId, string RunId, string Status, DateTime StartedAt, DateTime? FinishedAt,
    string DatasetId);
