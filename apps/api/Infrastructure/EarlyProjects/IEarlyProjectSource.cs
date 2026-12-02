using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PermitTorch.Api.Infrastructure.EarlyProjects;

/// <summary>The early-project feed's provider: the oldest SUCCEEDED run of its own Apify task that
/// is not yet in scraper_runs, or null when caught up. Separate from the fire feed's locked
/// IPermitSourceProvider: the feeds never share records.</summary>
public interface IEarlyProjectSource
{
    Task<EarlyProjectRunResult?> FetchNextRunAsync(CancellationToken ct);
}

public sealed record EarlyProjectRunResult(string RunId, string Status, DateTime StartedAt,
    DateTime? FinishedAt, IReadOnlyList<RawEarlyProject> Projects, EarlyProjectCoverage? Coverage);
