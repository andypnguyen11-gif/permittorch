using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.SocialLeads;

namespace PermitTorch.Api.Features.SocialLeads;

/// <summary>Polls the social-leads tasks (APIFY_SOCIALLEADS_*_TASK_ID), each reading one network for one
/// trade, and stores, in social_leads only, the posts SocialPostClassifier accepts for the task's trade. Each pass takes, per task, the
/// oldest finished run not yet in scraper_runs. A post is keyed by its post id and updated in place
/// when a later run sees it again, and withdrawn when a later run's reading of it is refused. Posts past the retention window are deleted on every pass.</summary>
public sealed class SocialLeadIngestionJob : BackgroundService
{
    public const string FailedRunStatus = "FAILED";
    public const int PageSize = 500;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SocialLeadIngestionJob> _logger;
    private readonly TimeSpan _interval;
    private readonly int _maxRunFailures;
    private readonly int _retentionDays;
    private readonly IReadOnlyList<SocialLeadTask> _tasks;
    private readonly IReadOnlyList<SocialArea> _areas;
    private readonly Dictionary<string, int> _runFailures = new(StringComparer.Ordinal);

    public SocialLeadIngestionJob(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<SocialLeadIngestionJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _interval = TimeSpan.FromMinutes(configuration.GetValue<int?>("Ingestion:IntervalMinutes") ?? 15);
        _maxRunFailures = Math.Max(1, configuration.GetValue<int?>("Ingestion:MaxRunFailures") ?? 3);
        _retentionDays = SocialLeadRetention.Days(configuration);
        _tasks = SocialLeadTasks.From(configuration);
        _areas = SocialAreas.From(configuration);
    }

    public bool Enabled => _tasks.Count > 0;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            _logger.LogInformation("Social-leads ingestion is off: no APIFY_SOCIALLEADS_*_TASK_ID is set");
            return;
        }
        _logger.LogInformation("Social-leads ingestion started for {Count} tasks; polling every {Interval}", _tasks.Count, _interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogError(ex, "Social-leads ingestion pass failed"); }
            try { await Task.Delay(_interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>One pass: at most one run per task, then the retention sweep. Returns the runs recorded.</summary>
    public async Task<IReadOnlyList<ScraperRun>> RunOnceAsync(CancellationToken ct)
    {
        var recorded = new List<ScraperRun>();
        foreach (var task in _tasks)
        {
            var taskId = task.TaskId;
            using var scope = _scopeFactory.CreateScope();
            var source = scope.ServiceProvider.GetRequiredService<ISocialLeadSource>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var engine = scope.ServiceProvider.GetRequiredService<SocialLeadScoringEngine>();

            SocialRun? run;
            try { run = await source.FindNextRunAsync(taskId, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Could not list the runs of social task {TaskId}", taskId);
                continue;
            }
            if (run is null) continue;

            var ingestStart = DateTime.UtcNow;
            try
            {
                recorded.Add(await IngestRunAsync(db, source, engine, task, run, ingestStart, ct));
                _runFailures.Remove(run.RunId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (await HandleRunFailureAsync(db, run, ingestStart, ex, ct) is { } failed) recorded.Add(failed);
            }
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);
            var expired = await db.SocialLeads.Where(l => l.PublishedAt < cutoff).ExecuteDeleteAsync(ct);
            if (expired > 0) _logger.LogInformation("Deleted {Count} social leads older than {Days} days", expired, _retentionDays);
        }
        return recorded;
    }

    private async Task<ScraperRun?> HandleRunFailureAsync(AppDbContext db, SocialRun run, DateTime ingestStart,
        Exception exception, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var attempts = _runFailures.TryGetValue(run.RunId, out var previous) ? previous + 1 : 1;
        if (attempts < _maxRunFailures)
        {
            _runFailures[run.RunId] = attempts;
            _logger.LogWarning(exception, "Social run {RunId} of task {TaskId} failed; attempt {Attempt} of {Max}, retrying next pass",
                run.RunId, run.TaskId, attempts, _maxRunFailures);
            return null;
        }
        _runFailures.Remove(run.RunId);
        _logger.LogError(exception, "Social run {RunId} of task {TaskId} failed {Attempts} times; recording it as {Status}",
            run.RunId, run.TaskId, attempts, FailedRunStatus);
        var failed = NewRun(run, FailedRunStatus, ingestStart);
        failed.Failures = 1;
        db.Add(failed);
        await db.SaveChangesAsync(ct);
        return failed;
    }

    private static ScraperRun NewRun(SocialRun run, string status, DateTime ingestStart) => new()
    {
        Id = Guid.NewGuid(),
        ApifyRunId = run.RunId,
        ApifyTaskId = run.TaskId,
        Status = status,
        StartedAt = run.StartedAt,
        FinishedAt = run.FinishedAt,
        DurationSeconds = run.FinishedAt.HasValue
            ? (run.FinishedAt.Value - run.StartedAt).TotalSeconds
            : (DateTime.UtcNow - ingestStart).TotalSeconds,
        Feed = SourceFeed.SocialLeads,
    };

    private async Task<ScraperRun> IngestRunAsync(AppDbContext db, ISocialLeadSource source, SocialLeadScoringEngine engine,
        SocialLeadTask task, SocialRun run, DateTime ingestStart, CancellationToken ct)
    {
        var trade = task.Trade;
        var record = NewRun(run, run.Status, ingestStart);
        var now = DateTime.UtcNow;
        var oldest = now.AddDays(-_retentionDays);
        var removed = (await db.SocialLeadRemovals.AsNoTracking().Select(r => r.PostId).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var problems = new Dictionary<string, int>(StringComparer.Ordinal);
        int notLeads = 0, tooOld = 0, takenDown = 0, withdrawn = 0;

        for (var offset = 0; ; offset += PageSize)
        {
            var page = await source.ReadPageAsync(run, offset, PageSize, ct);
            if (page.Count == 0) break;

            var accepted = new Dictionary<string, (SocialRow Row, SocialClassification Class)>(StringComparer.Ordinal);
            var refused = new List<string>();
            foreach (var raw in page)
            {
                if (raw is null) { record.Failures++; continue; }
                var row = SocialRow.From(raw, task.Source, now, out var problem);
                if (row is null)
                {
                    problems[problem!] = problems.GetValueOrDefault(problem!) + 1;
                    record.Failures++;
                    continue;
                }
                if (row.PublishedAt < oldest) { tooOld++; continue; }
                if (removed.Contains(row.PostId)) { takenDown++; continue; }
                var classified = SocialPostClassifier.Classify(trade, row.Message, row.GroupName, row.AuthorKind, _areas, row.PlaceLabel);
                if (classified is null) { notLeads++; refused.Add(row.PostId); continue; }
                accepted[row.PostId] = (row, classified);   // one search can return a post twice
            }

            var ids = accepted.Keys.ToList();
            var stored = await db.SocialLeads.Where(l => ids.Contains(l.PostId)).Include(l => l.Signals)
                .ToDictionaryAsync(l => l.PostId, StringComparer.Ordinal, ct);
            foreach (var (row, classified) in accepted.Values)
            {
                if (!stored.TryGetValue(row.PostId, out var lead))
                {
                    lead = new SocialLead { Id = Guid.NewGuid(), PostId = row.PostId, Trade = trade, Source = row.Source, FirstSeenAt = now };
                    db.Add(lead);
                    record.RecordsImported++;
                }
                else
                {
                    // A post already stored for the other trade stays there: one post, one lead.
                    if (lead.Trade != trade) { record.DuplicatesSkipped++; continue; }
                    record.DuplicatesSkipped++;
                }
                lead.Kind = classified.Kind;
                lead.Url = row.Url;
                lead.Message = row.Message;
                lead.PublishedAt = row.PublishedAt;
                lead.AuthorKind = row.AuthorKind;
                lead.PageName = row.PageName;
                lead.GroupName = row.GroupName;
                lead.AreaSlug = classified.AreaSlug;
                lead.Place = classified.Place;
                lead.CommentsCount = row.CommentsCount;
                lead.ReactionsCount = row.ReactionsCount;
                lead.LastSeenAt = now;
                engine.Apply(db, lead);
                record.Classified++;
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            // A post stored earlier that the rules now refuse (the rules changed, or its author
            // rewrote it) is no longer a lead.
            if (refused.Count > 0)
                withdrawn += await db.SocialLeads.Where(l => l.Trade == trade && refused.Contains(l.PostId)).ExecuteDeleteAsync(ct);
            if (page.Count < PageSize) break;
        }

        db.Add(record);
        await db.SaveChangesAsync(ct);

        foreach (var (problem, count) in problems)
            _logger.LogWarning("Social run {RunId}: skipped {Count} rows: {Problem}", run.RunId, count, problem);
        _logger.LogInformation(
            "Ingested social run {RunId} of task {TaskId} ({Trade}): {New} new leads, {Updated} seen again, {NotLeads} posts that are not leads here, {TooOld} too old, {TakenDown} taken down, {Withdrawn} stored leads withdrawn, {Failures} invalid",
            run.RunId, run.TaskId, trade, record.RecordsImported, record.DuplicatesSkipped, notLeads, tooOld, takenDown, withdrawn, record.Failures);
        return record;
    }
}
