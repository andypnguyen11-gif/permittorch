using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Tests.Features.EarlyProjects;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.EmailDigests;

[Collection("api")]
public class DigestEarlyProjectsTests(ApiFactory factory)
{
    // Wednesday 12:30 UTC: daily digests are due.
    private static readonly DateTime Now = new(2026, 8, 19, 12, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime LastSent = Now.Date.AddDays(-1).AddHours(12).AddMinutes(5);

    private async Task<RecordingResend> RunOnceAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resend = new RecordingResend();
        var service = new DigestService(db, new PermitTorch.Api.Features.Auth.EntitlementService(db, TestAccess.For(false)),
            resend, new UnsubscribeTokens(Microsoft.Extensions.Options.Options.Create(DigestServiceTests.EmailOptions)),
            Microsoft.Extensions.Options.Options.Create(DigestServiceTests.EmailOptions), NullLogger<DigestService>.Instance);
        await service.RunOnceAsync(Now, CancellationToken.None);
        return resend;
    }

    private async Task<(AppUser User, Market Market, Source EarlySource)> SeedSubscriberAsync(bool withFireLead,
        DigestContent content = DigestContent.All)
    {
        var market = TestSeed.Market("Metroville", "MI");
        var early = EarlyProjectTestData.Source(market, $"metroville-early-{Guid.NewGuid():N}");
        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com");
        pref.Frequency = DigestFrequency.Daily;
        pref.Content = content;
        pref.LastSentAt = LastSent;
        var subscription = TestSeed.Subscription(org, PlanTier.Pro, "active", market);
        await factory.SeedAsync(db =>
        {
            db.AddRange(market, early, org, user, pref, subscription);
            if (withFireLead)
            {
                var source = TestSeed.Source(market, Now);
                var permit = TestSeed.Permit(source);
                db.AddRange(source, permit, TestSeed.Opportunity(permit, 90, firstDetectedAt: Now.AddHours(-3)));
            }
        });
        return (user, market, early);
    }

    private static EarlyProject Project(Source source, string number, int score, DateTime firstSeenAt,
        EarlyProjectStanding standing = EarlyProjectStanding.Open, string? title = null)
    {
        var project = EarlyProjectTestData.Stored(source, number, EarlyProjectKind.PlanningCase, standing, score,
            title: title ?? $"Site plan for apartments {number}", city: "Livonia",
            activityOn: new DateOnly(2026, 8, 25),
            parties: """[{"role":"applicant","name":"Test Applicant"},{"role":"owner","name":"Test Towers LLC"}]""");
        project.FirstSeenAt = firstSeenAt;
        return project;
    }

    [Fact]
    public async Task A_digest_with_only_early_projects_is_sent_and_names_what_the_record_names()
    {
        var (user, market, early) = await SeedSubscriberAsync(withFireLead: false);
        await factory.SeedAsync(db => db.AddRange(
            Project(early, "SPR-NEW", 70, Now.AddHours(-2)),
            Project(early, "SPR-BEFORE", 99, LastSent.AddHours(-1)),                               // already sent
            Project(early, "SPR-LOW", 98, Now.AddHours(-2), EarlyProjectStanding.LowRelevance)));   // never listed

        var resend = await RunOnceAsync();

        var sent = Assert.Single(resend.Sent, s => s.To == user.Email);
        Assert.Equal($"1 Early {market.Name} Project Before Any Fire Permit", sent.Subject);
        Assert.Contains("Site plan for apartments SPR-NEW", sent.Html);
        Assert.Contains("On the Planning Commission agenda for Aug 25, 2026", sent.Html);
        Assert.Contains("Named on the record: Test Applicant; Test Towers LLC", sent.Html);
        Assert.Contains("https://web.test/app/early-projects", sent.Html);
        Assert.DoesNotContain("SPR-BEFORE", sent.Html);
        Assert.DoesNotContain("SPR-LOW", sent.Html);
        Assert.Contains("Unsubscribe", sent.Html);
    }

    [Fact]
    public async Task A_parcel_taxpayer_is_named_as_that_and_not_as_a_name_on_the_record()
    {
        var (user, _, early) = await SeedSubscriberAsync(withFireLead: false);
        var project = Project(early, "BLD-TAXPAYER", 70, Now.AddHours(-2));
        project.Parties = """[{"role":"taxpayer","name":"TEST HOLDINGS LLC"},{"role":"contractor","name":"Test Electric Inc"}]""";
        await factory.SeedAsync(db => db.Add(project));

        var resend = await RunOnceAsync();

        var sent = Assert.Single(resend.Sent, s => s.To == user.Email);
        Assert.Contains("Taxpayer on the city parcel file: TEST HOLDINGS LLC", sent.Html);
        Assert.DoesNotContain("Named on the record", sent.Html);
        Assert.DoesNotContain("Test Electric Inc", sent.Html);
    }

    [Fact]
    public async Task An_early_projects_only_digest_leaves_the_fire_leads_out()
    {
        var (user, market, early) = await SeedSubscriberAsync(withFireLead: true, DigestContent.EarlyProjects);
        await factory.SeedAsync(db => db.Add(Project(early, "SPR-ONLY", 70, Now.AddHours(-2))));

        var resend = await RunOnceAsync();

        var sent = Assert.Single(resend.Sent, s => s.To == user.Email);
        Assert.Equal($"1 Early {market.Name} Project Before Any Fire Permit", sent.Subject);
        Assert.Contains("SPR-ONLY", sent.Html);
        Assert.DoesNotContain("🔥 90", sent.Html);
        Assert.DoesNotContain("/app/leads", sent.Html);
    }

    [Fact]
    public async Task An_early_projects_only_digest_is_not_sent_for_fire_leads_alone()
    {
        var (user, _, _) = await SeedSubscriberAsync(withFireLead: true, DigestContent.EarlyProjects);

        var resend = await RunOnceAsync();

        Assert.DoesNotContain(resend.Sent, s => s.To == user.Email);
    }

    [Fact]
    public async Task A_fire_leads_only_digest_leaves_the_early_projects_out()
    {
        var (user, _, early) = await SeedSubscriberAsync(withFireLead: true, DigestContent.FireLeads);
        await factory.SeedAsync(db => db.Add(Project(early, "SPR-HIDDEN", 70, Now.AddHours(-2))));

        var resend = await RunOnceAsync();

        var sent = Assert.Single(resend.Sent, s => s.To == user.Email);
        Assert.Contains("🔥 90", sent.Html);
        Assert.DoesNotContain("SPR-HIDDEN", sent.Html);
        Assert.DoesNotContain("/app/early-projects", sent.Html);
    }

    [Fact]
    public async Task No_digest_goes_to_an_account_with_no_verified_address_and_nothing_is_marked_sent()
    {
        var (user, _, early) = await SeedSubscriberAsync(withFireLead: true);
        await factory.SeedAsync(db => db.Add(Project(early, "SPR-UNVERIFIED", 70, Now.AddHours(-2))));
        await factory.QueryAsync(async db =>
        {
            var stored = await db.AppUsers.SingleAsync(u => u.Id == user.Id);
            stored.Email = $"{stored.FirebaseUid}@unknown.permittorch.invalid";
            return await db.SaveChangesAsync();
        });

        var resend = await RunOnceAsync();

        Assert.DoesNotContain(resend.Sent, s => s.To.EndsWith("permittorch.invalid"));
        var preference = await factory.QueryAsync(db => db.EmailPreferences.SingleAsync(p => p.UserId == user.Id));
        Assert.Equal(LastSent, preference.LastSentAt);
    }

    [Fact]
    public async Task A_digest_with_both_lists_early_projects_before_fire_leads()
    {
        var (user, market, early) = await SeedSubscriberAsync(withFireLead: true);
        await factory.SeedAsync(db => db.Add(Project(early, "SPR-BOTH", 70, Now.AddHours(-2))));

        var resend = await RunOnceAsync();

        var sent = Assert.Single(resend.Sent, s => s.To == user.Email);
        Assert.Equal($"1 Early {market.Name} Project and 1 New Fire Opportunity", sent.Subject);
        Assert.True(sent.Html.IndexOf("SPR-BOTH", StringComparison.Ordinal) < sent.Html.IndexOf("🔥 90", StringComparison.Ordinal));
        Assert.Contains("https://web.test/app/leads", sent.Html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(sent.Html, "Unsubscribe"));
    }

    [Fact]
    public async Task Early_projects_in_a_market_the_user_is_not_entitled_to_are_never_sent()
    {
        var (user, _, _) = await SeedSubscriberAsync(withFireLead: false);
        var elsewhere = TestSeed.Market("Elsewhere", "OH");
        var elsewhereSource = EarlyProjectTestData.Source(elsewhere, $"elsewhere-early-{Guid.NewGuid():N}");
        await factory.SeedAsync(db => db.AddRange(elsewhere, elsewhereSource,
            Project(elsewhereSource, "SPR-ELSEWHERE", 99, Now.AddHours(-2))));

        var resend = await RunOnceAsync();

        Assert.DoesNotContain(resend.Sent, s => s.To == user.Email);
    }
}

public class DigestEarlyProjectsBuilderTests
{
    [Fact]
    public void A_fire_lead_with_no_filed_date_shows_its_issue_date()
    {
        var lead = new DigestLead(80, FireCategory.FireAlarm, "Fire alarm system", "fire_alarm", "Detroit", "MI",
            null, null, "Detroit", new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc));

        var html = DigestEmailBuilder.BuildHtml([lead], "https://web.test");

        Assert.Contains("Issued Nov 30", html);
        Assert.DoesNotContain("Filed", html);
    }

    [Fact]
    public void Project_text_is_html_encoded_and_cut()
    {
        var project = new DigestProject(60, "In plan review", "<script>x</script> " + new string('a', 300),
            "1 Test St", "Detroit", "MI", ["A & B LLC"], "Metro Detroit");

        var html = DigestEmailBuilder.BuildHtml([], [project], "https://web.test/");

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("A &amp; B LLC", html);
        Assert.Contains("1 Test St, Detroit, MI", html);
        Assert.DoesNotContain(new string('a', 200), html);
        Assert.Contains("https://web.test/app/early-projects", html);
    }

    [Theory]
    [InlineData(3, 0, "Metro Detroit", "3 New Metro Detroit Fire Opportunities")]
    [InlineData(0, 2, "Metro Detroit", "2 Early Metro Detroit Projects Before Any Fire Permit")]
    [InlineData(2, 5, null, "5 Early Projects and 2 New Fire Opportunities")]
    public void Subject_says_what_is_inside(int leads, int projects, string? market, string expected) =>
        Assert.Equal(expected, DigestEmailBuilder.Subject(leads, projects, market));
}
