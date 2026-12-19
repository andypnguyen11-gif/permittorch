using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Infrastructure.RoofLeads;
using PermitTorch.Api.Tests.Infrastructure;
using static PermitTorch.Api.Tests.Features.RoofLeads.RoofTestData;

namespace PermitTorch.Api.Tests.Features.RoofLeads;

/// <summary>A dataset in memory, read a page at a time like Apify's.</summary>
public sealed class FakeRoofLeadSource : IRoofLeadSource
{
    public Dictionary<string, Queue<(RoofRun Run, IReadOnlyList<RawRoofRow> Rows)>> Runs { get; } = new();
    public List<(int Offset, int Limit)> PageReads { get; } = [];
    private readonly Dictionary<string, IReadOnlyList<RawRoofRow>> _datasets = new();
    public bool FailReads { get; set; }

    public RoofRun Add(string taskId, params RawRoofRow[] rows)
    {
        var run = new RoofRun(taskId, $"run-{Guid.NewGuid():N}", "SUCCEEDED", DateTime.UtcNow.AddMinutes(-20),
            DateTime.UtcNow.AddMinutes(-5), $"ds-{Guid.NewGuid():N}");
        if (!Runs.TryGetValue(taskId, out var queue)) Runs[taskId] = queue = new();
        queue.Enqueue((run, rows));
        _datasets[run.DatasetId] = rows;
        return run;
    }

    public Task<RoofRun?> FindNextRunAsync(string taskId, CancellationToken ct) =>
        Task.FromResult(Runs.TryGetValue(taskId, out var q) && q.Count > 0 ? q.Peek().Run : null);

    public Task<IReadOnlyList<RawRoofRow>> ReadPageAsync(RoofRun run, int offset, int limit, CancellationToken ct)
    {
        if (FailReads) throw new HttpRequestException("apify down");
        PageReads.Add((offset, limit));
        return Task.FromResult<IReadOnlyList<RawRoofRow>>(_datasets[run.DatasetId].Skip(offset).Take(limit).ToList());
    }

    /// <summary>What the real source does once a run is in scraper_runs.</summary>
    public void Done(string taskId) => Runs[taskId].Dequeue();
}

[Collection("postgres")]
public class RoofLeadIngestionJobTests(PostgresFixture fixture)
{
    private static readonly CancellationToken None = CancellationToken.None;

    private async Task<IReadOnlyList<ScraperRun>> IngestAsync(FakeRoofLeadSource fake, Dictionary<string, string?>? settings = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new()
        {
            [RoofLeadTasks.TdiSetting] = "tdi", [RoofLeadTasks.HcadSetting] = "hcad", [RoofLeadTasks.HoustonSetting] = "houston",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        services.AddScoped<IRoofLeadSource>(_ => fake);
        services.AddSingleton(new RoofLeadScoringEngine(new RoofLeadScoringOptions()));
        services.AddScoped<RoofLeadRescorer>();
        await using var sp = services.BuildServiceProvider();
        var job = new RoofLeadIngestionJob(sp.GetRequiredService<IServiceScopeFactory>(), config,
            NullLogger<RoofLeadIngestionJob>.Instance);
        return await job.RunOnceAsync(None);
    }

    private async Task<RoofProperty?> HomeAsync(string key)
    {
        await using var db = fixture.CreateContext();
        return await db.RoofProperties.Include(h => h.Events).Include(h => h.Signals).AsSplitQuery()
            .FirstOrDefaultAsync(h => h.AddressKey == key);
    }

    [Fact]
    public void Ingestion_is_off_without_a_task()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var job = new RoofLeadIngestionJob(null!, config, NullLogger<RoofLeadIngestionJob>.Instance);
        Assert.False(job.Enabled);
    }

    [Fact]
    public async Task Rows_from_three_sources_merge_into_one_home_keyed_by_the_scraper_address_key()
    {
        var street = Street();
        var key = $"5127 {street}|77023";
        var fake = new FakeRoofLeadSource();
        fake.Add("hcad", Row(key, "year_built", "1938-01-01", "hcad", "acct-1", county: "HARRIS", city: "HOUSTON"),
            Row(key, "entire_reroof", "2006-05-05", "hcad_permits", "061-1", county: "HARRIS", city: "HOUSTON"));
        fake.Add("houston", Row(key, "partial_reroof", "2025-03-01", "houston_sold_permits", "26111519", county: null,
            city: "HOUSTON", contractor: "APOLLO ROOFING"));

        var runs = await IngestAsync(fake);

        Assert.Equal(2, runs.Count);
        Assert.All(runs, r => Assert.Equal(SourceFeed.RoofLeads, r.Feed));
        Assert.Equal(["hcad", "houston"], runs.Select(r => r.ApifyTaskId).Order());
        var home = (await HomeAsync(key))!;
        Assert.Equal("houston-tx", home.MarketSlug);
        Assert.Equal(street, home.Street);
        Assert.Equal(3, home.Events.Count);
        Assert.Equal(new DateOnly(2006, 5, 5), home.RoofDate);          // the partial re-roof does not reset it
        Assert.Equal(new DateOnly(2025, 3, 1), home.PartialReroofDate);
        Assert.Equal(RoofConfidence.High, home.Confidence);
        Assert.Equal(home.Score, home.Signals.Sum(s => s.Weight));
        Assert.Equal("APOLLO ROOFING", home.Events.Single(e => e.Kind == RoofEventKind.PartialReroof).Contractor);
    }

    [Fact]
    public async Task A_large_run_is_read_a_page_at_a_time_until_exhausted()
    {
        var street = Street();
        var rows = Enumerable.Range(1, RoofLeadIngestionJob.PageSize + 5)
            .Select(n => Row($"{n} {street}|77023", "year_built", "1970-01-01", "hcad", $"acct-{n}", county: "HARRIS"))
            .ToArray();
        var fake = new FakeRoofLeadSource();
        fake.Add("hcad", rows);

        var run = Assert.Single(await IngestAsync(fake));

        Assert.Equal([(0, 1000), (1000, 1000)], fake.PageReads);
        Assert.Equal(rows.Length, run.RecordsImported);
        await using var db = fixture.CreateContext();
        Assert.Equal(rows.Length, await db.RoofProperties.CountAsync(h => h.Street == street));
    }

    [Fact]
    public async Task A_later_run_updates_events_in_place_and_never_deletes_what_it_left_out()
    {
        var street = Street();
        var key = $"2505 {street}|77550";
        var fake = new FakeRoofLeadSource();
        fake.Add("tdi", Row(key, "entire_reroof", "2010-02-22", recordId: "608877"),
            Row(key, "partial_reroof", "2004-08-15", recordId: "500001"));
        await IngestAsync(fake);
        fake.Done("tdi");

        // The next TDI run re-checks the address and finds no new certificate: only a checked row.
        fake.Add("tdi", Row(key, "entire_reroof", "2010-02-22", recordId: "608877", recordUrl: "https://example.com/608877"),
            Row(key, "checked", "2026-12-19", recordId: "address-77"));
        var run = Assert.Single(await IngestAsync(fake));

        Assert.Equal(1, run.RecordsImported);
        Assert.Equal(1, run.DuplicatesSkipped);
        var home = (await HomeAsync(key))!;
        Assert.Equal(3, home.Events.Count);
        Assert.Equal("https://example.com/608877", home.Events.Single(e => e.SourceRecordId == "608877").RecordUrl);
        Assert.Equal(new DateOnly(2026, 12, 19), home.LastCheckedOn);
        Assert.Equal(new DateOnly(2010, 2, 22), home.RoofDate);
    }

    [Fact]
    public async Task Invalid_rows_rows_without_address_key_and_rows_outside_every_market_are_not_stored()
    {
        var street = Street();
        var fake = new FakeRoofLeadSource();
        fake.Add("tdi",
            Row($"1 {street}|77550") with { AddressKey = null },
            Row($"2 {street}|77550") with { RoofEvent = "gutters" },
            Row($"3 {street}|77581", county: "BRAZORIA", city: "PEARLAND"),
            Row($"4 {street}|77550"));

        var run = Assert.Single(await IngestAsync(fake));

        Assert.Equal(2, run.Failures);
        await using var db = fixture.CreateContext();
        Assert.Equal([$"4 {street}|77550"], await db.RoofProperties.Where(h => h.Street == street).Select(h => h.AddressKey).ToListAsync());
    }

    [Fact]
    public async Task An_opted_out_address_is_never_stored_again()
    {
        var street = Street();
        var key = $"9 {street}|77550";
        await using (var db = fixture.CreateContext())
        {
            db.Add(new RoofOptOut { Id = Guid.NewGuid(), AddressKey = key, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var fake = new FakeRoofLeadSource();
        fake.Add("tdi", Row(key));

        await IngestAsync(fake);

        Assert.Null(await HomeAsync(key));
    }

    [Fact]
    public async Task A_fresh_entire_reroof_raises_the_score_of_homes_on_the_same_street()
    {
        var street = Street();
        var oldKey = $"10 {street}|77023";
        var fake = new FakeRoofLeadSource();
        fake.Add("hcad", Row(oldKey, "year_built", "1960-01-01", "hcad", "acct-10", county: "HARRIS"));
        await IngestAsync(fake);
        var before = (await HomeAsync(oldKey))!.Score;

        var recent = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3).ToString("yyyy-MM-dd");
        fake.Add("houston", Row($"12 {street}|77023", "entire_reroof", recent, "houston_sold_permits", "26000001",
            county: null, city: "HOUSTON"));
        await IngestAsync(fake);

        var after = (await HomeAsync(oldKey))!;
        Assert.Contains(after.Signals, s => s.SignalType == RoofSignals.NeighborReroof);
        Assert.Equal(before + 15, after.Score);
    }

    [Fact]
    public async Task A_run_whose_dataset_keeps_failing_is_retried_then_recorded_failed()
    {
        var fake = new FakeRoofLeadSource { FailReads = true };
        fake.Add("tdi", Row($"1 {Street()}|77550"));
        var settings = new Dictionary<string, string?> { [RoofLeadTasks.TdiSetting] = "tdi", ["Ingestion:MaxRunFailures"] = "1" };

        var run = Assert.Single(await IngestAsync(fake, settings));

        Assert.Equal(RoofLeadIngestionJob.FailedRunStatus, run.Status);
        Assert.Equal("tdi", run.ApifyTaskId);
    }
}
