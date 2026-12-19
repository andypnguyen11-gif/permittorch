using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.RoofLeads;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Polls the roofing tasks (APIFY_ROOFLEADS_*_TASK_ID) and stores their rows in the roof_*
/// tables only. Each pass takes, per task, the oldest succeeded run not yet in scraper_runs and reads
/// its dataset a page at a time. Events are upserted and never deleted for being left out: a TDI run
/// re-checks only stale addresses, so every run is a partial update. The scraper_runs row is written
/// last, so a run stopped halfway is read again (the upserts make that harmless).</summary>
public sealed class RoofLeadIngestionJob : BackgroundService
{
    public const string FailedRunStatus = "FAILED";
    public const int PageSize = 1000;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RoofLeadIngestionJob> _logger;
    private readonly TimeSpan _interval;
    private readonly int _maxRunFailures;
    private readonly IReadOnlyList<string> _taskIds;
    private readonly Dictionary<string, int> _runFailures = new(StringComparer.Ordinal);

    public RoofLeadIngestionJob(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<RoofLeadIngestionJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _interval = TimeSpan.FromMinutes(configuration.GetValue<int?>("Ingestion:IntervalMinutes") ?? 15);
        _maxRunFailures = Math.Max(1, configuration.GetValue<int?>("Ingestion:MaxRunFailures") ?? 3);
        _taskIds = RoofLeadTasks.From(configuration);
    }

    public bool Enabled => _taskIds.Count > 0;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            _logger.LogInformation("Roof-leads ingestion is off: no APIFY_ROOFLEADS_*_TASK_ID is set");
            return;
        }
        _logger.LogInformation("Roof-leads ingestion started for {Count} tasks; polling every {Interval}", _taskIds.Count, _interval);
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
                _logger.LogError(ex, "Roof-leads ingestion pass failed");
            }
            try { await Task.Delay(_interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>One pass: at most one run per task. Returns the runs recorded.</summary>
    public async Task<IReadOnlyList<ScraperRun>> RunOnceAsync(CancellationToken ct)
    {
        var recorded = new List<ScraperRun>();
        foreach (var taskId in _taskIds)
        {
            using var scope = _scopeFactory.CreateScope();
            var source = scope.ServiceProvider.GetRequiredService<IRoofLeadSource>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rescorer = scope.ServiceProvider.GetRequiredService<RoofLeadRescorer>();
            var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

            RoofRun? run;
            try { run = await source.FindNextRunAsync(taskId, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Could not list the runs of roof task {TaskId}", taskId);
                continue;
            }
            if (run is null) continue;

            var ingestStart = DateTime.UtcNow;
            try
            {
                recorded.Add(await IngestRunAsync(db, source, rescorer, RoofLeadMarkets.From(configuration), run, ingestStart, ct));
                _runFailures.Remove(run.RunId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (await HandleRunFailureAsync(db, run, ingestStart, ex, ct) is { } failed) recorded.Add(failed);
            }
        }
        return recorded;
    }

    private async Task<ScraperRun?> HandleRunFailureAsync(AppDbContext db, RoofRun run, DateTime ingestStart,
        Exception exception, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var attempts = _runFailures.TryGetValue(run.RunId, out var previous) ? previous + 1 : 1;
        if (attempts < _maxRunFailures)
        {
            _runFailures[run.RunId] = attempts;
            _logger.LogWarning(exception, "Roof run {RunId} of task {TaskId} failed; attempt {Attempt} of {Max}, retrying next pass",
                run.RunId, run.TaskId, attempts, _maxRunFailures);
            return null;
        }
        _runFailures.Remove(run.RunId);
        _logger.LogError(exception, "Roof run {RunId} of task {TaskId} failed {Attempts} times; recording it as {Status}",
            run.RunId, run.TaskId, attempts, FailedRunStatus);
        var failed = NewRun(run, FailedRunStatus, ingestStart);
        failed.Failures = 1;
        db.Add(failed);
        await db.SaveChangesAsync(ct);
        return failed;
    }

    private static ScraperRun NewRun(RoofRun run, string status, DateTime ingestStart) => new()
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
        Feed = SourceFeed.RoofLeads,
    };

    private async Task<ScraperRun> IngestRunAsync(AppDbContext db, IRoofLeadSource source, RoofLeadRescorer rescorer,
        IReadOnlyList<RoofMarket> markets, RoofRun run, DateTime ingestStart, CancellationToken ct)
    {
        var record = NewRun(run, run.Status, ingestStart);
        var now = DateTime.UtcNow;
        var seenAt = run.FinishedAt is { } f && f < now ? f : now;
        var optOuts = (await db.RoofOptOuts.AsNoTracking().Select(o => o.AddressKey).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var touched = new HashSet<Guid>();
        var streets = new HashSet<(string Zip, string Street)>();
        var problems = new Dictionary<string, int>(StringComparer.Ordinal);
        var neighbourSince = DateOnly.FromDateTime(now).AddDays(-90);
        int unmatched = 0, optedOut = 0;

        for (var offset = 0; ; offset += PageSize)
        {
            var page = await source.ReadPageAsync(run, offset, PageSize, ct);
            if (page.Count == 0) break;

            var rows = new List<RoofRow>(page.Count);
            foreach (var raw in page)
            {
                if (raw is null) { record.Failures++; continue; }
                var row = RoofRow.From(raw, now, out var problem);
                if (row is null)
                {
                    problems[problem!] = problems.GetValueOrDefault(problem!) + 1;
                    record.Failures++;
                    continue;
                }
                rows.Add(row);
            }

            var keys = rows.Select(r => r.AddressKey).Distinct(StringComparer.Ordinal).ToList();
            var homes = await db.RoofProperties.Where(h => keys.Contains(h.AddressKey))
                .Include(h => h.Events)
                .ToDictionaryAsync(h => h.AddressKey, StringComparer.Ordinal, ct);

            foreach (var row in rows)
            {
                if (optOuts.Contains(row.AddressKey)) { optedOut++; continue; }
                if (!homes.TryGetValue(row.AddressKey, out var home))
                {
                    var market = RoofLeadMarkets.Resolve(markets, row.County, row.City);
                    if (market is null) { unmatched++; continue; }
                    home = new RoofProperty
                    {
                        Id = Guid.NewGuid(), AddressKey = row.AddressKey, MarketSlug = market, Address = row.Address,
                        Street = RoofAddressKey.Street(row.AddressKey), FirstSeenAt = seenAt,
                    };
                    db.Add(home);
                    homes[row.AddressKey] = home;
                }
                home.City ??= row.City;
                home.Zip ??= row.Zip;
                home.County ??= row.County;
                home.LastSeenAt = home.LastSeenAt > seenAt ? home.LastSeenAt : seenAt;

                var ev = home.Events.FirstOrDefault(e => e.Source == row.Source && e.Kind == row.Kind
                    && e.SourceRecordId == row.SourceRecordId);
                if (ev is null)
                {
                    ev = new RoofEventRecord
                    {
                        Id = Guid.NewGuid(), PropertyId = home.Id, Source = row.Source, Kind = row.Kind,
                        SourceRecordId = row.SourceRecordId, FirstSeenAt = seenAt,
                    };
                    home.Events.Add(ev);
                    db.Add(ev);
                    record.RecordsImported++;
                }
                else
                {
                    record.DuplicatesSkipped++;   // already stored: updated in place
                }
                ev.EventDate = row.EventDate;
                ev.Address = row.Address;
                ev.RecordsArea = row.RecordsArea;
                ev.ScrapedAt = row.ScrapedAt;
                if (row.BuildingType is not null) ev.BuildingType = row.BuildingType;
                if (row.Contractor is not null) ev.Contractor = row.Contractor;
                if (row.Valuation is not null) ev.Valuation = row.Valuation;
                if (row.RecordUrl is not null) ev.RecordUrl = row.RecordUrl;

                touched.Add(home.Id);
                record.Classified++;
                if (row.Kind == RoofEventKind.EntireReroof && row.EventDate >= neighbourSince
                    && home is { Zip: { } zip, Street: { } street })
                    streets.Add((zip, street));
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            if (page.Count < PageSize) break;
        }

        // Merged and scored once the whole run is stored, with the street neighbours of any fresh
        // re-roof, whose neighbour signal it changes.
        var neighbourIds = new HashSet<Guid>();
        foreach (var group in streets.GroupBy(s => s.Zip))
        {
            var names = group.Select(s => s.Street).ToList();
            neighbourIds.UnionWith(await db.RoofProperties
                .Where(h => h.Zip == group.Key && h.Street != null && names.Contains(h.Street))
                .Select(h => h.Id).ToListAsync(ct));
        }
        var rescore = touched.Union(neighbourIds).ToList();
        await rescorer.RescoreAsync(db, db.RoofProperties.Where(h => rescore.Contains(h.Id)), now, ct);

        db.Add(record);
        await db.SaveChangesAsync(ct);

        foreach (var (problem, count) in problems)
            _logger.LogWarning("Roof run {RunId}: skipped {Count} rows: {Problem}", run.RunId, count, problem);
        if (unmatched > 0)
            _logger.LogWarning("Roof run {RunId}: skipped {Count} rows outside every RoofLeads market", run.RunId, unmatched);
        _logger.LogInformation(
            "Ingested roof run {RunId} of task {TaskId}: {New} new events, {Updated} updated, {Homes} homes rescored, {OptedOut} opted out, {Failures} invalid",
            run.RunId, run.TaskId, record.RecordsImported, record.DuplicatesSkipped, rescore.Count, optedOut, record.Failures);
        return record;
    }
}
