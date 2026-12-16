using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Removals;
using PermitTorch.Api.Infrastructure.EarlyProjects;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>Polls the early-project Apify task (APIFY_EARLY_PROJECTS_TASK_ID) and stores its
/// records in the early_project* tables only. Off while that setting is unset. Each run is stored
/// in one transaction: its projects, source health and the scraper_runs row. The scraper sends a
/// project again only when its status or meeting date moves, so a project a run leaves out is
/// simply unchanged.</summary>
public sealed class EarlyProjectIngestionJob : BackgroundService
{
    public const string FailedRunStatus = "FAILED";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EarlyProjectScoringEngine _scoring;
    private readonly ILogger<EarlyProjectIngestionJob> _logger;
    private readonly TimeSpan _interval;
    private readonly int _maxRunFailures;
    private readonly string? _taskId;
    // Consecutive run-level failures per Apify run id, as in the fire ingestion: a transient error
    // is retried, and a run that keeps failing is recorded FAILED so newer runs are not blocked.
    private readonly Dictionary<string, int> _runFailures = new(StringComparer.Ordinal);

    public EarlyProjectIngestionJob(IServiceScopeFactory scopeFactory, EarlyProjectScoringEngine scoring,
        IConfiguration configuration, ILogger<EarlyProjectIngestionJob> logger)
    {
        _scopeFactory = scopeFactory;
        _scoring = scoring;
        _logger = logger;
        _interval = TimeSpan.FromMinutes(configuration.GetValue<int?>("Ingestion:IntervalMinutes") ?? 15);
        _maxRunFailures = Math.Max(1, configuration.GetValue<int?>("Ingestion:MaxRunFailures") ?? 3);
        var taskId = configuration[ApifyEarlyProjectSource.TaskIdSetting];
        _taskId = string.IsNullOrWhiteSpace(taskId) ? null : taskId.Trim();
    }

    public bool Enabled => _taskId is not null;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            _logger.LogInformation("Early-project ingestion is off: {Setting} is not set",
                ApifyEarlyProjectSource.TaskIdSetting);
            return;
        }
        _logger.LogInformation("Early-project ingestion started; polling every {Interval}", _interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Early-project ingestion pass failed");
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

    public async Task<ScraperRun?> RunOnceAsync(CancellationToken ct)
    {
        if (!Enabled) return null;

        using var scope = _scopeFactory.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<IEarlyProjectSource>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var run = await source.FetchNextRunAsync(ct);
        if (run is null) return null;
        var ingestStart = DateTime.UtcNow;

        if (!string.Equals(run.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase) && run.Projects.Count == 0)
            return await HandleRunFailureAsync(db, run, ingestStart, null, ct);

        try
        {
            var stored = await IngestRunAsync(db, run, ingestStart, ct);
            _runFailures.Remove(run.RunId);
            return stored;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return await HandleRunFailureAsync(db, run, ingestStart, ex, ct);
        }
    }

    private async Task<ScraperRun?> HandleRunFailureAsync(AppDbContext db, EarlyProjectRunResult run,
        DateTime ingestStart, Exception? exception, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var attempts = _runFailures.TryGetValue(run.RunId, out var previous) ? previous + 1 : 1;
        if (attempts < _maxRunFailures)
        {
            _runFailures[run.RunId] = attempts;
            _logger.LogWarning(exception,
                "Early-project run {RunId} failed (status {Status}); attempt {Attempt} of {Max}, retrying on the next pass",
                run.RunId, run.Status, attempts, _maxRunFailures);
            return null;
        }

        _runFailures.Remove(run.RunId);
        _logger.LogError(exception,
            "Early-project run {RunId} failed {Attempts} times in a row; recording it as {Status}",
            run.RunId, attempts, FailedRunStatus);
        var failed = NewRun(run, FailedRunStatus, ingestStart, coverageJson: null);
        failed.Failures = 1;
        db.Add(failed);
        await db.SaveChangesAsync(ct);
        return failed;
    }

    private static ScraperRun NewRun(EarlyProjectRunResult run, string status, DateTime ingestStart, string? coverageJson) => new()
    {
        Id = Guid.NewGuid(),
        SourceId = null,
        ApifyRunId = run.RunId,
        Status = status,
        StartedAt = run.StartedAt,
        FinishedAt = run.FinishedAt,
        DurationSeconds = run.FinishedAt.HasValue
            ? (run.FinishedAt.Value - run.StartedAt).TotalSeconds
            : (DateTime.UtcNow - ingestStart).TotalSeconds,
        CoverageReportJson = coverageJson,
        Feed = SourceFeed.EarlyProjects,
    };

    private async Task<ScraperRun> IngestRunAsync(AppDbContext db, EarlyProjectRunResult run,
        DateTime ingestStart, CancellationToken ct)
    {
        var sources = await db.Sources.ToListAsync(ct);
        var bySourceId = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in sources.Where(s => !string.IsNullOrEmpty(s.Jurisdiction)))
            bySourceId[s.Jurisdiction] = s;

        // The first read is not guarded: no party name may be stored unfiltered.
        var removals = new RemovalSet(await db.Removals.AsNoTracking().ToListAsync(ct));

        var records = new List<EarlyProjectRecord>();
        var scraperRun = NewRun(run, run.Status, ingestStart, run.Coverage?.RawJson);
        db.Add(scraperRun);
        foreach (var raw in run.Projects)
        {
            if (raw is null) { scraperRun.Failures++; continue; }
            var record = EarlyProjectRecord.From(raw, out var problem);
            if (record is null)
            {
                _logger.LogWarning("Early-project run {RunId}: skipped item {RecordId}: {Problem}",
                    run.RunId, raw.RecordId, problem);
                scraperRun.Failures++;
                continue;
            }
            records.Add(record);
        }

        // Only the projects this run names are loaded: a daily run carries a few dozen.
        var externalIds = records.Select(r => r.ExternalId).Distinct().ToList();
        var existing = await db.EarlyProjects
            .Include(p => p.Signals)
            .Where(p => externalIds.Contains(p.ExternalId))
            .ToListAsync(ct);
        var byKey = existing.ToDictionary(p => (p.SourceId, p.ExternalId));

        var now = DateTime.UtcNow;
        // A project is dated from the run that found it, never from when it was ingested.
        var seenAt = Earliest(run.FinishedAt ?? run.StartedAt, now);
        var recordsPerSource = new Dictionary<Guid, int>();
        var unknown = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var wrongFeed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var touched = new List<EarlyProject>();
        var removed = 0;

        foreach (var record in records)
        {
            ct.ThrowIfCancellationRequested();
            if (!bySourceId.TryGetValue(record.SourceId, out var source))
            {
                Increment(unknown, record.SourceId);
                scraperRun.Failures++;
                continue;
            }
            // Defence: another feed's records never become early projects.
            if (source.Feed != SourceFeed.EarlyProjects)
            {
                Increment(wrongFeed, record.SourceId);
                scraperRun.Failures++;
                continue;
            }
            if (!source.Active || source.HealthStatus == HealthStatus.Disabled) continue;

            recordsPerSource[source.Id] = recordsPerSource.GetValueOrDefault(source.Id) + 1;
            byKey.TryGetValue((source.Id, record.ExternalId), out var project);

            if (removals.IsRemovedRecordId(source.Id, record.ExternalId))
            {
                removed++;
                if (project is not null)
                {
                    db.Remove(project);
                    byKey.Remove((source.Id, record.ExternalId));
                }
                continue;
            }

            if (project is null)
            {
                project = new EarlyProject
                {
                    Id = Guid.NewGuid(), SourceId = source.Id, ExternalId = record.ExternalId,
                    Title = record.Title, FirstSeenAt = seenAt,
                };
                db.Add(project);
                byKey[(source.Id, record.ExternalId)] = project;
                scraperRun.RecordsImported++;
            }
            else
            {
                scraperRun.DuplicatesSkipped++;   // already stored: updated in place
            }

            Merge(project, record, removals);
            project.LastSeenAt = Latest(project.LastSeenAt, seenAt);
            project.LastRunId = scraperRun.Id;
            scraperRun.Classified++;
            if (!touched.Contains(project)) touched.Add(project);
        }

        foreach (var project in touched) _scoring.Apply(db, project, now);
        // A housing project is listed once: on the application or case at its address when one is open.
        await db.EarlyProjects.Where(p => p.Standing == EarlyProjectStanding.Open
            || p.Standing == EarlyProjectStanding.ListedElsewhere).LoadAsync(ct);
        EarlyProjectHousing.MarkListedElsewhere(db.EarlyProjects.Local.ToList());

        UpdateSourceHealth(run, bySourceId, recordsPerSource, seenAt);

        foreach (var (id, count) in unknown)
            _logger.LogError("Early-project run {RunId}: skipped {Count} items for unknown sourceId '{SourceId}'",
                run.RunId, count, id);
        foreach (var (id, count) in wrongFeed)
            _logger.LogError("Early-project run {RunId}: rejected {Count} items for '{SourceId}', which is not an early-project source",
                run.RunId, count, id);

        await db.SaveChangesAsync(ct);
        _logger.LogInformation(
            "Ingested early-project run {RunId}: {New} new, {Updated} updated, {Removed} removed on request, {Failures} failures",
            run.RunId, scraperRun.RecordsImported, scraperRun.DuplicatesSkipped, removed, scraperRun.Failures);
        return scraperRun;
    }

    private void UpdateSourceHealth(EarlyProjectRunResult run, Dictionary<string, Source> bySourceId,
        Dictionary<Guid, int> recordsPerSource, DateTime runTime)
    {
        foreach (var source in bySourceId.Values.Where(s => recordsPerSource.ContainsKey(s.Id)))
            source.LastRecordSeenAt = Latest(source.LastRecordSeenAt, runTime);
        if (run.Coverage is null) return;

        foreach (var outcome in run.Coverage.Sources)
        {
            if (!bySourceId.TryGetValue(outcome.SourceId, out var source)) continue;
            if (source.Feed != SourceFeed.EarlyProjects || source.HealthStatus == HealthStatus.Disabled || !source.Active)
                continue;
            if (outcome.Ok)
            {
                source.HealthStatus = HealthStatus.Healthy;
                source.LastSuccessfulRunAt = Latest(source.LastSuccessfulRunAt, runTime);
                source.RecordsLastRun = recordsPerSource.GetValueOrDefault(source.Id);
            }
            else
            {
                source.HealthStatus = HealthStatus.Failed;
                _logger.LogWarning("Early-project source {SourceId} failed in run {RunId}", outcome.SourceId, run.RunId);
            }
        }
    }

    // Null-safe merge: a value the record leaves out keeps the stored one. A meeting date moves
    // forward only: an older agenda read again never pulls a case back.
    private static void Merge(EarlyProject project, EarlyProjectRecord r, RemovalSet removals)
    {
        project.Kind = r.Kind;
        project.CaseType = r.CaseType;
        project.Title = r.Title;
        if (r.CaseNumber is not null) project.CaseNumber = r.CaseNumber;
        if (r.Description is not null) project.Description = r.Description;
        if (r.Status is not null) project.Status = r.Status;
        if (r.StatusOn is not null) project.StatusOn = r.StatusOn;
        if (r.FiledOn is not null) project.FiledOn = r.FiledOn;
        if (r.MeetingOn is { } meeting && (project.MeetingOn is null || meeting >= project.MeetingOn))
        {
            project.MeetingOn = meeting;
            if (r.MeetingBody is not null) project.MeetingBody = r.MeetingBody;
        }
        project.MeetingBody ??= r.MeetingBody;
        if (r.PropertyUse is not null) project.PropertyUse = r.PropertyUse;
        if (r.Street is not null) project.Street = r.Street;
        if (r.City is not null) project.City = r.City;
        if (r.State is not null) project.State = r.State;
        if (r.Zip is not null) project.Zip = r.Zip;
        if (r.Latitude is not null) project.Latitude = r.Latitude;
        if (r.Longitude is not null) project.Longitude = r.Longitude;
        if (r.RecordUrl is not null) project.RecordUrl = r.RecordUrl;
        if (r.DocumentUrl is not null) project.DocumentUrl = r.DocumentUrl;
        if (r.PortalUrl is not null) project.PortalUrl = r.PortalUrl;
        // A record that names nobody says nothing about who is behind it: keep who was named before.
        var parties = r.Parties.Count > 0 ? r.Parties : EarlyProjectRecord.ReadParties(project.Parties);
        project.Parties = EarlyProjectRecord.WriteParties(parties, removals);
        project.ActivityOn = EarlyProjectRecord.Activity(project.FiledOn, project.StatusOn, project.MeetingOn);
    }

    private static void Increment(Dictionary<string, int> counts, string key)
        => counts[key] = counts.TryGetValue(key, out var n) ? n + 1 : 1;

    private static DateTime Earliest(DateTime a, DateTime b) => a < b ? a : b;

    private static DateTime Latest(DateTime? existing, DateTime candidate)
        => existing.HasValue && existing.Value > candidate ? existing.Value : candidate;
}
