using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.SocialLeads;
using PermitTorch.Api.Infrastructure.SocialLeads;
using PermitTorch.Api.Tests.Infrastructure;
using static PermitTorch.Api.Tests.Features.SocialLeads.SocialTestData;

namespace PermitTorch.Api.Tests.Features.SocialLeads;

public sealed class FakeSocialLeadSource : ISocialLeadSource
{
    private readonly Dictionary<string, Queue<SocialRun>> _runs = new();
    private readonly Dictionary<string, IReadOnlyList<RawSocialPost>> _datasets = new();
    public bool FailReads { get; set; }

    public SocialRun Add(string taskId, params RawSocialPost[] rows)
    {
        var run = new SocialRun(taskId, $"run-{Guid.NewGuid():N}", "SUCCEEDED", DateTime.UtcNow.AddMinutes(-20),
            DateTime.UtcNow.AddMinutes(-5), $"ds-{Guid.NewGuid():N}");
        if (!_runs.TryGetValue(taskId, out var queue)) _runs[taskId] = queue = new();
        queue.Enqueue(run);
        _datasets[run.DatasetId] = rows;
        return run;
    }

    public Task<SocialRun?> FindNextRunAsync(string taskId, CancellationToken ct) =>
        Task.FromResult(_runs.TryGetValue(taskId, out var q) && q.Count > 0 ? q.Peek() : null);

    public Task<IReadOnlyList<RawSocialPost>> ReadPageAsync(SocialRun run, int offset, int limit, CancellationToken ct)
    {
        if (FailReads) throw new HttpRequestException("apify down");
        return Task.FromResult<IReadOnlyList<RawSocialPost>>(_datasets[run.DatasetId].Skip(offset).Take(limit).ToList());
    }

    public void Done(string taskId) => _runs[taskId].Dequeue();
}

[Collection("postgres")]
public class SocialLeadIngestionJobTests(PostgresFixture fixture)
{
    private async Task<IReadOnlyList<ScraperRun>> IngestAsync(FakeSocialLeadSource fake, Dictionary<string, string?>? settings = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new()
        {
            [SocialLeadTasks.RoofingSetting] = "roof-task", [SocialLeadTasks.FireSetting] = "fire-task",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        services.AddScoped<ISocialLeadSource>(_ => fake);
        services.AddSingleton(new SocialLeadScoringEngine(new SocialLeadScoringOptions()));
        await using var sp = services.BuildServiceProvider();
        var job = new SocialLeadIngestionJob(sp.GetRequiredService<IServiceScopeFactory>(), config,
            NullLogger<SocialLeadIngestionJob>.Instance);
        return await job.RunOnceAsync(CancellationToken.None);
    }

    private async Task<SocialLead?> LeadAsync(string postId)
    {
        await using var db = fixture.CreateContext();
        return await db.SocialLeads.Include(l => l.Signals).FirstOrDefaultAsync(l => l.PostId == postId);
    }

    [Fact]
    public void Ingestion_is_off_without_a_task()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        Assert.False(new SocialLeadIngestionJob(null!, config, NullLogger<SocialLeadIngestionJob>.Instance).Enabled);
    }

    [Fact]
    public async Task Only_posts_that_read_as_leads_are_stored_each_under_its_tasks_trade_with_explained_scores()
    {
        var request = Post(RoofRequest, group: "Houston Contractors");
        var ad = Post(RoofAd, "page", name: "Some Roofing Co");
        var opening = Post(Opening, "page", name: "Crafthouse Katy");
        var fake = new FakeSocialLeadSource();
        fake.Add("roof-task", request, ad);
        fake.Add("fire-task", opening);

        var runs = await IngestAsync(fake);

        Assert.Equal(2, runs.Count);
        Assert.All(runs, r => Assert.Equal(SourceFeed.SocialLeads, r.Feed));
        var roof = runs.Single(r => r.ApifyTaskId == "roof-task");
        Assert.Equal((1, 1), (roof.RecordsImported, roof.Classified));

        var lead = (await LeadAsync(request.PostId!))!;
        Assert.Equal((SocialTrade.Roofing, SocialLeadKind.Request), (lead.Trade, lead.Kind));
        Assert.Equal(("greater-houston-tx", "Houston"), (lead.AreaSlug, lead.Place));
        Assert.Equal(SocialAuthorKind.Person, lead.AuthorKind);
        Assert.Null(lead.PageName);                                    // a person is never named
        Assert.Equal(lead.Score, lead.Signals.Sum(s => s.Weight));
        Assert.True(lead.Score > 0);
        Assert.Null(await LeadAsync(ad.PostId!));

        var fireLead = (await LeadAsync(opening.PostId!))!;
        Assert.Equal((SocialTrade.Fire, SocialLeadKind.Opening), (fireLead.Trade, fireLead.Kind));
        Assert.Equal("Crafthouse Katy", fireLead.PageName);
    }

    private static readonly Dictionary<string, string?> WithNextdoor = new()
    {
        [SocialLeadTasks.RoofingSetting] = "roof-task", [SocialLeadTasks.NextdoorRoofingSetting] = "nextdoor-task",
    };

    [Fact]
    public async Task A_nextdoor_task_stores_its_leads_as_nextdoor_posts_in_the_area_of_their_place_label()
    {
        var request = NextdoorPost("I got a leaky roof. Who knows someone that repairs this type of stuff?", "League City, TX");
        var praise = NextdoorPost("I highly recommend Invented Roofing, great job on our roof", "Katy, TX");
        var elsewhere = NextdoorPost("Looking for a roofer, any recommendations?", "Denton, TX");
        var fake = new FakeSocialLeadSource();
        fake.Add("nextdoor-task", request, praise, elsewhere);

        var run = Assert.Single(await IngestAsync(fake, WithNextdoor));

        Assert.Equal((1, 0), (run.RecordsImported, run.Failures));
        var lead = (await LeadAsync($"nd:{request.PostId}"))!;
        Assert.Equal((SocialSource.Nextdoor, SocialTrade.Roofing, SocialLeadKind.Request), (lead.Source, lead.Trade, lead.Kind));
        Assert.Equal(("galveston-county-tx", "League City"), (lead.AreaSlug, lead.Place));
        Assert.StartsWith("https://nextdoor.com/", lead.Url);
        Assert.Null(lead.PageName);
        Assert.Equal(lead.Score, lead.Signals.Sum(s => s.Weight));
        Assert.Null(await LeadAsync($"nd:{praise.PostId}"));
        Assert.Null(await LeadAsync($"nd:{elsewhere.PostId}"));
    }

    [Fact]
    public async Task A_facebook_post_and_a_nextdoor_post_with_the_same_number_are_two_leads()
    {
        var number = PostId();
        var fake = new FakeSocialLeadSource();
        fake.Add("roof-task", Post(RoofRequest, postId: number));
        fake.Add("nextdoor-task", NextdoorPost("Need a roofer for a leak", "Houston, TX", postId: number));

        await IngestAsync(fake, WithNextdoor);

        Assert.Equal(SocialSource.Facebook, (await LeadAsync(number))!.Source);
        Assert.Equal(SocialSource.Nextdoor, (await LeadAsync($"nd:{number}"))!.Source);

        // A later Nextdoor run that refuses its post withdraws that one only.
        fake.Done("roof-task");
        fake.Done("nextdoor-task");
        fake.Add("nextdoor-task", NextdoorPost("Found a roofer, thanks everyone. I highly recommend them", "Houston, TX", postId: number));
        await IngestAsync(fake, WithNextdoor);
        Assert.NotNull(await LeadAsync(number));
        Assert.Null(await LeadAsync($"nd:{number}"));
    }

    [Fact]
    public async Task A_row_from_the_wrong_network_is_counted_invalid_and_not_stored()
    {
        var facebookRow = Post(RoofRequest);
        var fake = new FakeSocialLeadSource();
        fake.Add("nextdoor-task", facebookRow);

        var run = Assert.Single(await IngestAsync(fake, WithNextdoor));

        Assert.Equal((0, 1), (run.RecordsImported, run.Failures));
        Assert.Null(await LeadAsync(facebookRow.PostId!));
        Assert.Null(await LeadAsync($"nd:{facebookRow.PostId}"));
    }

    [Fact]
    public async Task A_post_seen_again_is_updated_in_place_never_duplicated()
    {
        var id = PostId();
        var fake = new FakeSocialLeadSource();
        fake.Add("roof-task", Post(RoofRequest, postId: id, comments: 2), Post(RoofRequest, postId: id, comments: 2));
        await IngestAsync(fake);
        fake.Done("roof-task");
        fake.Add("roof-task", Post(RoofRequest, postId: id, comments: 90));

        var run = Assert.Single(await IngestAsync(fake));

        Assert.Equal((0, 1), (run.RecordsImported, run.DuplicatesSkipped));
        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.SocialLeads.CountAsync(l => l.PostId == id));
        var lead = (await LeadAsync(id))!;
        Assert.Equal(90, lead.CommentsCount);
        Assert.Contains(lead.Signals, s => s.SignalType == SocialSignals.ManyReplies);
        Assert.Equal(lead.Score, lead.Signals.Sum(s => s.Weight));
    }

    [Fact]
    public async Task A_stored_lead_a_later_run_refuses_is_withdrawn()
    {
        var id = PostId();
        var fake = new FakeSocialLeadSource();
        fake.Add("roof-task", Post(RoofRequest, postId: id));
        await IngestAsync(fake);
        fake.Done("roof-task");
        Assert.NotNull(await LeadAsync(id));

        // The author rewrote the post into an advertisement.
        fake.Add("roof-task", Post(RoofAd, postId: id));
        await IngestAsync(fake);

        Assert.Null(await LeadAsync(id));
    }

    [Fact]
    public async Task Invalid_rows_old_posts_and_posts_taken_down_are_not_stored()
    {
        var invalid = Post(RoofRequest) with { Url = "https://example.com/x" };
        var old = Post(RoofRequest, published: DateTime.UtcNow.AddDays(-200));
        var takenDown = Post(RoofRequest);
        await using (var db = fixture.CreateContext())
        {
            db.Add(new SocialLeadRemoval { Id = Guid.NewGuid(), PostId = takenDown.PostId!, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var fake = new FakeSocialLeadSource();
        fake.Add("roof-task", invalid, old, takenDown);

        var run = Assert.Single(await IngestAsync(fake));

        Assert.Equal((0, 1), (run.RecordsImported, run.Failures));
        Assert.Null(await LeadAsync(old.PostId!));
        Assert.Null(await LeadAsync(takenDown.PostId!));
    }

    [Fact]
    public async Task Leads_past_the_retention_window_are_deleted_on_every_pass()
    {
        var stale = Lead(SocialTrade.Roofing, SocialLeadKind.Request, RoofRequest, "greater-houston-tx", "Houston", 55,
            DateTime.UtcNow.AddDays(-90));
        var fresh = Lead(SocialTrade.Roofing, SocialLeadKind.Request, RoofRequest, "greater-houston-tx", "Houston", 55,
            DateTime.UtcNow.AddDays(-5));
        await using (var db = fixture.CreateContext())
        {
            db.AddRange(stale, fresh);
            await db.SaveChangesAsync();
        }

        await IngestAsync(new FakeSocialLeadSource());

        Assert.Null(await LeadAsync(stale.PostId));
        Assert.NotNull(await LeadAsync(fresh.PostId));
    }

    [Fact]
    public async Task A_run_whose_dataset_keeps_failing_is_retried_then_recorded_failed()
    {
        var fake = new FakeSocialLeadSource { FailReads = true };
        fake.Add("roof-task", Post(RoofRequest));
        var settings = new Dictionary<string, string?> { [SocialLeadTasks.RoofingSetting] = "roof-task", ["Ingestion:MaxRunFailures"] = "1" };

        var run = Assert.Single(await IngestAsync(fake, settings));

        Assert.Equal(SocialLeadIngestionJob.FailedRunStatus, run.Status);
    }
}
