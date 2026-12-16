using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Infrastructure.EarlyProjects;
using PermitTorch.Api.Tests.Infrastructure;
using static PermitTorch.Api.Tests.Features.EarlyProjects.EarlyProjectTestData;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

[Collection("postgres")]
public class EarlyProjectIngestionJobTests(PostgresFixture fixture)
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static IConfiguration Config(string? taskId = "early-projects-task") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ApifyEarlyProjectSource.TaskIdSetting] = taskId,
        }).Build();

    private async Task<Source> SeedSourceAsync(SourceFeed feed = SourceFeed.EarlyProjects, bool active = true)
    {
        await using var db = fixture.CreateContext();
        var market = new Market
        {
            Id = Guid.NewGuid(), Name = "Metro Detroit", City = "Detroit", State = "MI",
            Slug = $"detroit-{Guid.NewGuid():N}", Active = true,
        };
        var source = EarlyProjectTestData.Source(market, $"early-{Guid.NewGuid():N}", feed);
        source.Active = active;
        db.AddRange(market, source);
        await db.SaveChangesAsync();
        return source;
    }

    private Task<ScraperRun?> IngestAsync(EarlyProjectCoverage? coverage, params RawEarlyProject[] projects) =>
        IngestRunAsync(new EarlyProjectRunResult($"run-{Guid.NewGuid():N}", "SUCCEEDED",
            DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(-5), projects, coverage));

    private async Task<ScraperRun?> IngestRunAsync(EarlyProjectRunResult? result, IConfiguration? config = null,
        FakeEarlyProjectSource? fake = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        fake ??= new FakeEarlyProjectSource(result);
        services.AddScoped<IEarlyProjectSource>(_ => fake);
        await using var sp = services.BuildServiceProvider();
        var job = new EarlyProjectIngestionJob(sp.GetRequiredService<IServiceScopeFactory>(),
            new EarlyProjectScoringEngine(new EarlyProjectScoringOptions()), config ?? Config(),
            NullLogger<EarlyProjectIngestionJob>.Instance);
        return await job.RunOnceAsync(None);
    }

    private async Task<EarlyProject?> ProjectAsync(Source source, string number)
    {
        await using var db = fixture.CreateContext();
        return await db.EarlyProjects.AsNoTracking().Include(p => p.Signals)
            .SingleOrDefaultAsync(p => p.SourceId == source.Id && p.ExternalId == $"{source.Jurisdiction}:{number}");
    }

    [Fact]
    public async Task Unset_task_id_means_the_job_is_off_and_never_asks_for_a_run()
    {
        var source = await SeedSourceAsync();
        var run = new EarlyProjectRunResult("run-off", "SUCCEEDED", DateTime.UtcNow, DateTime.UtcNow,
            [Application(source.Jurisdiction, "BLD-OFF-1")], null);

        foreach (var taskId in new string?[] { null, "", "   " })
        {
            var fake = new FakeEarlyProjectSource(run);
            Assert.Null(await IngestRunAsync(run, Config(taskId), fake));
            Assert.Equal(0, fake.Calls);
        }
        Assert.Null(await ProjectAsync(source, "BLD-OFF-1"));
    }

    [Fact]
    public async Task A_new_project_is_stored_scored_and_recorded_as_an_early_projects_run()
    {
        var source = await SeedSourceAsync();
        var run = await IngestAsync(Coverage((source.Jurisdiction, "ok")),
            Application(source.Jurisdiction, "BLD-NEW-1", propertyUse: "COMMERCIAL-IMPROVED · RESTAURANT"));

        Assert.NotNull(run);
        Assert.Equal(SourceFeed.EarlyProjects, run!.Feed);
        Assert.Equal(1, run.RecordsImported);
        Assert.Equal(0, run.Failures);
        var project = await ProjectAsync(source, "BLD-NEW-1");
        Assert.NotNull(project);
        Assert.Equal(EarlyProjectKind.BuildingApplication, project!.Kind);
        Assert.Equal(EarlyProjectCaseType.ChangeOfUse, project.CaseType);
        Assert.Equal("Routed for Electronic Review", project.Status);
        Assert.Equal(new DateOnly(2026, 12, 1), project.FiledOn);
        Assert.Equal(new DateOnly(2026, 12, 1), project.ActivityOn);
        Assert.Equal("COMMERCIAL-IMPROVED · RESTAURANT", project.PropertyUse);
        Assert.Equal("Detroit", project.City);
        Assert.Equal(run.Id, project.LastRunId);
        Assert.Equal(EarlyProjectStanding.Open, project.Standing);
        Assert.False(string.IsNullOrWhiteSpace(project.Reason));
        // Explainable: the score is the sum of the stored signals.
        Assert.Equal(Math.Clamp(project.Signals.Sum(s => s.Weight), 0, 100), project.Score);
        Assert.Contains(project.Signals, s => s.SignalType == EarlyProjectSignals.ChangeOfUse);

        // Never in the fire tables.
        await using var db = fixture.CreateContext();
        Assert.False(await db.Permits.AnyAsync(p => p.SourceId == source.Id));
        var stored = await db.Sources.AsNoTracking().SingleAsync(s => s.Id == source.Id);
        Assert.Equal(HealthStatus.Healthy, stored.HealthStatus);
        Assert.Equal(1, stored.RecordsLastRun);
        Assert.NotNull(stored.LastSuccessfulRunAt);
    }

    [Fact]
    public async Task A_planning_case_keeps_the_parties_the_record_names()
    {
        var source = await SeedSourceAsync();
        await IngestAsync(null, PlanningCase(source.Jurisdiction, "Petition 2026-11-08-07"));

        var project = await ProjectAsync(source, "Petition 2026-11-08-07");
        Assert.Equal(EarlyProjectKind.PlanningCase, project!.Kind);
        Assert.Equal(new DateOnly(2026, 12, 8), project.MeetingOn);
        Assert.Equal("Planning Commission", project.MeetingBody);
        Assert.Equal(
            [new EarlyProjectParty("applicant", "Test Applicant"), new EarlyProjectParty("owner", "Test Towers LLC")],
            EarlyProjectRecord.ReadParties(project.Parties));
        Assert.Contains(project.Signals, s => s.SignalType == EarlyProjectSignals.PartyNamed);
        Assert.Equal("https://meetings.example.gov/agenda/1.pdf", project.DocumentUrl);
    }

    [Fact]
    public async Task A_status_change_updates_the_project_in_place_and_never_overwrites_with_null()
    {
        var source = await SeedSourceAsync();
        await IngestAsync(null, Application(source.Jurisdiction, "BLD-MERGE-1",
            parties: [new RawEarlyProjectParty { Role = "applicant", Name = "Test Applicant" }]));
        var first = await ProjectAsync(source, "BLD-MERGE-1");

        var second = await IngestAsync(null, Application(source.Jurisdiction, "BLD-MERGE-1",
            description: null, status: "Plans Approved", statusDate: "2026-12-20", filedDate: null, street: null));

        Assert.Equal(0, second!.RecordsImported);
        Assert.Equal(1, second.DuplicatesSkipped);
        var project = await ProjectAsync(source, "BLD-MERGE-1");
        Assert.Equal(first!.Id, project!.Id);
        Assert.Equal(first.FirstSeenAt, project.FirstSeenAt);
        Assert.Equal("Plans Approved", project.Status);
        Assert.Equal(new DateOnly(2026, 12, 20), project.StatusOn);
        Assert.Equal(new DateOnly(2026, 12, 20), project.ActivityOn);
        Assert.Equal(new DateOnly(2026, 12, 1), project.FiledOn);
        Assert.Equal("100 Test St", project.Street);
        Assert.Equal(first.Description, project.Description);
        Assert.Equal([new EarlyProjectParty("applicant", "Test Applicant")], EarlyProjectRecord.ReadParties(project.Parties));
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.EarlyProjects.CountAsync(p => p.SourceId == source.Id));
    }

    [Fact]
    public async Task A_case_moved_to_a_later_meeting_follows_it_and_an_older_agenda_never_pulls_it_back()
    {
        var source = await SeedSourceAsync();
        await IngestAsync(null, PlanningCase(source.Jurisdiction, "SPR-1", meetingDate: "2026-11-10"));
        await IngestAsync(null, PlanningCase(source.Jurisdiction, "SPR-1", meetingDate: "2026-12-08"));
        await IngestAsync(null, PlanningCase(source.Jurisdiction, "SPR-1", meetingDate: "2026-11-10"));

        Assert.Equal(new DateOnly(2026, 12, 8), (await ProjectAsync(source, "SPR-1"))!.MeetingOn);
    }

    [Fact]
    public async Task Low_relevance_work_is_stored_but_does_not_stand_open()
    {
        var source = await SeedSourceAsync();
        await IngestAsync(null, Application(source.Jurisdiction, "BLD-ROOF-1",
            description: "RE-ROOF. NO STRUCTURAL CHANGES WILL BE MADE", caseType: "alteration"));

        Assert.Equal(EarlyProjectStanding.LowRelevance, (await ProjectAsync(source, "BLD-ROOF-1"))!.Standing);
    }

    [Fact]
    public async Task Items_for_an_unknown_source_or_another_feeds_source_are_refused()
    {
        var fireSource = await SeedSourceAsync(SourceFeed.Fire);
        var run = await IngestAsync(null,
            Application("no-such-source", "BLD-UNKNOWN-1"),
            Application(fireSource.Jurisdiction, "BLD-FIRE-1"));

        Assert.Equal(0, run!.RecordsImported);
        Assert.Equal(2, run.Failures);
        Assert.Null(await ProjectAsync(fireSource, "BLD-FIRE-1"));
    }

    [Fact]
    public async Task An_item_with_no_title_or_an_unknown_kind_is_skipped_and_the_rest_are_stored()
    {
        var source = await SeedSourceAsync();
        var run = await IngestAsync(null,
            Application(source.Jurisdiction, "BLD-BAD-1") with { Title = "  " },
            Application(source.Jurisdiction, "BLD-BAD-2") with { Kind = "something_else" },
            Application(source.Jurisdiction, "BLD-GOOD-1"));

        Assert.Equal(1, run!.RecordsImported);
        Assert.Equal(2, run.Failures);
        Assert.NotNull(await ProjectAsync(source, "BLD-GOOD-1"));
    }

    [Fact]
    public async Task An_inactive_source_stores_nothing()
    {
        var source = await SeedSourceAsync(active: false);
        await IngestAsync(null, Application(source.Jurisdiction, "BLD-INACTIVE-1"));

        Assert.Null(await ProjectAsync(source, "BLD-INACTIVE-1"));
    }

    [Fact]
    public async Task A_source_the_report_says_failed_is_marked_failed_and_an_empty_one_stays_healthy()
    {
        var failed = await SeedSourceAsync();
        var empty = await SeedSourceAsync();
        await IngestAsync(Coverage((failed.Jurisdiction, "failed"), (empty.Jurisdiction, "empty")));

        await using var db = fixture.CreateContext();
        Assert.Equal(HealthStatus.Failed, (await db.Sources.AsNoTracking().SingleAsync(s => s.Id == failed.Id)).HealthStatus);
        var emptyStored = await db.Sources.AsNoTracking().SingleAsync(s => s.Id == empty.Id);
        Assert.Equal(HealthStatus.Healthy, emptyStored.HealthStatus);
        Assert.NotNull(emptyStored.LastSuccessfulRunAt);
    }

    [Fact]
    public async Task A_removed_name_is_never_stored_and_a_removed_record_is_deleted()
    {
        var source = await SeedSourceAsync();
        var name = $"Removed Person {Guid.NewGuid():N}";
        await using (var db = fixture.CreateContext())
        {
            db.Add(new Removal
            {
                Id = Guid.NewGuid(), Kind = RemovalKind.Name, Value = name,
                MatchKey = PermitTorch.Api.Domain.Removals.RemovalKeys.Name(name)!, CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        await IngestAsync(null, PlanningCase(source.Jurisdiction, "SPR-REMOVED-1", parties:
        [
            new RawEarlyProjectParty { Role = "applicant", Name = name },
            new RawEarlyProjectParty { Role = "owner", Name = "Test Towers LLC" },
        ]));

        var project = await ProjectAsync(source, "SPR-REMOVED-1");
        Assert.Equal([new EarlyProjectParty("owner", "Test Towers LLC")], EarlyProjectRecord.ReadParties(project!.Parties));
    }

    [Fact]
    public async Task A_run_whose_dataset_could_not_be_read_is_retried_then_recorded_failed()
    {
        var result = new EarlyProjectRunResult($"run-{Guid.NewGuid():N}", ApifyEarlyProjectSource.FetchFailedStatus,
            DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(-5), [], null);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        services.AddScoped<IEarlyProjectSource>(_ => new FakeEarlyProjectSource(result));
        await using var sp = services.BuildServiceProvider();
        var job = new EarlyProjectIngestionJob(sp.GetRequiredService<IServiceScopeFactory>(),
            new EarlyProjectScoringEngine(new EarlyProjectScoringOptions()), Config(),
            NullLogger<EarlyProjectIngestionJob>.Instance);

        Assert.Null(await job.RunOnceAsync(None));
        Assert.Null(await job.RunOnceAsync(None));
        var recorded = await job.RunOnceAsync(None);

        Assert.Equal(EarlyProjectIngestionJob.FailedRunStatus, recorded!.Status);
        Assert.Equal(SourceFeed.EarlyProjects, recorded.Feed);
    }

    [Fact]
    public async Task A_housing_award_with_an_application_at_its_address_is_listed_once_whichever_came_first()
    {
        var detroit = await SeedSourceAsync();
        var housing = await SeedSourceAsync();
        // A street of its own: other tests share this database.
        var street = $"Q{Guid.NewGuid():N}"[..10];
        var award = HousingCredit(housing.Jurisdiction, "Q1", address: $"7225, 7251 and 7263 {street} Street");

        await IngestAsync(null, award);
        Assert.Equal(EarlyProjectStanding.Open, (await ProjectAsync(housing, "Q1"))!.Standing);

        await IngestAsync(null, Application(detroit.Jurisdiction, "BLD-H-1", street: $"7251 {street} St",
            description: "Construct a new senior living facility per plans."));
        Assert.Equal(EarlyProjectStanding.ListedElsewhere, (await ProjectAsync(housing, "Q1"))!.Standing);
        Assert.Equal(EarlyProjectStanding.Open, (await ProjectAsync(detroit, "BLD-H-1"))!.Standing);

        // Reading the award again must not list it a second time.
        await IngestAsync(null, award);
        Assert.Equal(EarlyProjectStanding.ListedElsewhere, (await ProjectAsync(housing, "Q1"))!.Standing);
    }

    [Fact]
    public async Task A_phone_on_the_removal_list_is_never_stored()
    {
        var source = await SeedSourceAsync();
        var phone = $"(555) {Random.Shared.Next(200, 999)}-{Random.Shared.Next(1000, 9999)}";
        await using (var db = fixture.CreateContext())
        {
            db.Add(new Removal
            {
                Id = Guid.NewGuid(), Kind = RemovalKind.Phone, Value = phone,
                MatchKey = PermitTorch.Api.Domain.Removals.RemovalKeys.Phone(phone)!, CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        var raw = HousingCredit(source.Jurisdiction, "Q2");
        await IngestAsync(null, raw with { Parties = [raw.Parties![0] with { Phone = phone }] });

        var party = Assert.Single(EarlyProjectRecord.ReadParties((await ProjectAsync(source, "Q2"))!.Parties));
        Assert.Equal("Robin Q. Example", party.Name);
        Assert.Null(party.Phone);
    }
}

[Collection("postgres")]
public class EarlyProjectRescoringJobTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Rescoring_ages_out_a_project_with_nothing_new_and_keeps_scores_explainable()
    {
        await using var db = fixture.CreateContext();
        var market = new Market { Id = Guid.NewGuid(), Name = "Metro Detroit", City = "Detroit", State = "MI", Slug = $"detroit-{Guid.NewGuid():N}", Active = true };
        var source = EarlyProjectTestData.Source(market, $"early-{Guid.NewGuid():N}");
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var recent = Stored(source, "BLD-RECENT", activityOn: new DateOnly(2026, 12, 1));
        var old = Stored(source, "BLD-OLD", activityOn: new DateOnly(2026, 1, 5));
        old.FiledOn = old.StatusOn = new DateOnly(2026, 1, 5);
        db.AddRange(market, source, recent, old);
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        await using var sp = services.BuildServiceProvider();
        var job = new EarlyProjectRescoringJob(sp.GetRequiredService<IServiceScopeFactory>(),
            new EarlyProjectScoringEngine(new EarlyProjectScoringOptions()), new ConfigurationBuilder().Build(),
            NullLogger<EarlyProjectRescoringJob>.Instance);
        await job.RescoreOnceAsync(now, CancellationToken.None);

        await using var read = fixture.CreateContext();
        var stored = await read.EarlyProjects.AsNoTracking().Include(p => p.Signals)
            .Where(p => p.SourceId == source.Id).ToListAsync();
        var storedRecent = stored.Single(p => p.CaseNumber == "BLD-RECENT");
        Assert.Equal(EarlyProjectStanding.Open, storedRecent.Standing);
        Assert.Equal(Math.Clamp(storedRecent.Signals.Sum(s => s.Weight), 0, 100), storedRecent.Score);
        Assert.Contains(storedRecent.Signals, s => s.SignalType == EarlyProjectSignals.Fresh);
        Assert.Equal(EarlyProjectStanding.Aged, stored.Single(p => p.CaseNumber == "BLD-OLD").Standing);
    }

    [Fact]
    public async Task A_phone_removed_after_it_was_stored_is_blanked_on_the_next_pass()
    {
        var phone = $"(555) {Random.Shared.Next(200, 999)}-{Random.Shared.Next(1000, 9999)}";
        await using var db = fixture.CreateContext();
        var market = new Market { Id = Guid.NewGuid(), Name = "Metro Detroit", City = "Detroit", State = "MI", Slug = $"detroit-{Guid.NewGuid():N}", Active = true };
        var source = EarlyProjectTestData.Source(market, $"early-{Guid.NewGuid():N}");
        var housing = Stored(source, "Q-REMOVED", EarlyProjectKind.HousingCredit, parties:
            $$"""[{"role":"contact","name":"Robin Q. Example","phone":"{{phone}}"}]""");
        db.AddRange(market, source, housing, new Removal
        {
            Id = Guid.NewGuid(), Kind = RemovalKind.Phone, Value = phone,
            MatchKey = PermitTorch.Api.Domain.Removals.RemovalKeys.Phone(phone)!, CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        await using var sp = services.BuildServiceProvider();
        await new EarlyProjectRescoringJob(sp.GetRequiredService<IServiceScopeFactory>(),
            new EarlyProjectScoringEngine(new EarlyProjectScoringOptions()), new ConfigurationBuilder().Build(),
            NullLogger<EarlyProjectRescoringJob>.Instance).RescoreOnceAsync(DateTime.UtcNow, CancellationToken.None);

        await using var read = fixture.CreateContext();
        var stored = await read.EarlyProjects.AsNoTracking().SingleAsync(p => p.Id == housing.Id);
        Assert.Null(Assert.Single(EarlyProjectRecord.ReadParties(stored.Parties)).Phone);
    }
}
