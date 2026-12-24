using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Features.RoofAlerts;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Infrastructure.Sms;
using PermitTorch.Api.Tests.Features.EmailDigests;
using PermitTorch.Api.Tests.Features.RoofLeads;
using PermitTorch.Api.Tests.Features.SocialLeads;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.RoofAlerts;

[Collection("api")]
public class RoofAlertServiceTests(ApiFactory factory)
{
    private const string Area = "greater-houston-tx";

    // An hour of its own for each test, years from any other test's rows: the Postgres fixture is
    // shared, and an alert reads every lead first seen in its window. 14:30 UTC on a Wednesday.
    private readonly DateTime _now = new DateTime(2040, 1, 4, 14, 30, 0, DateTimeKind.Utc).AddDays(7 * Random.Shared.Next(1, 4000));

    private DateTime Since => _now.AddHours(-2);
    private DateTime Seen => _now.AddHours(-1);

    private readonly RecordingSms _sms = new();

    private async Task<RecordingResend> RunAsync(DateTime? now = null, bool freeForAll = true)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resend = new RecordingResend();
        var tokens = new UnsubscribeTokens(Microsoft.Extensions.Options.Options.Create(DigestServiceTests.EmailOptions));
        var service = new RoofAlertService(db, new EntitlementService(db, TestAccess.For(freeForAll)), resend, tokens,
            Microsoft.Extensions.Options.Options.Create(DigestServiceTests.EmailOptions),
            new ConfigurationBuilder().Build(), NullLogger<RoofAlertService>.Instance, _sms,
            Microsoft.Extensions.Options.Options.Create(new SmsOptions()));
        await service.RunOnceAsync(now ?? _now, CancellationToken.None);
        return resend;
    }

    private async Task<(AppUser User, RoofAlertPreference Alert)> SeedUserAsync(RoofAlertFrequency frequency,
        DateTime? lastSentAt, bool posts = true, bool homes = true, string[]? zips = null, string? email = null,
        DateTime? textSince = null, string? phone = null, bool verified = true, bool optedOut = false)
    {
        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, email ?? $"{sub}@example.com");
        var alert = new RoofAlertPreference
        {
            Id = Guid.NewGuid(), UserId = user.Id, Frequency = frequency, Posts = posts, Homes = homes,
            Zips = [.. zips ?? []], LastSentAt = lastSentAt, UpdatedAt = _now,
            Text = phone is not null, TextLastSentAt = textSince,
        };
        await factory.SeedAsync(db => db.AddRange(org, user, pref, alert));
        if (phone is not null)
            await factory.SeedAsync(db => db.Add(new UserPhone
            {
                Id = Guid.NewGuid(), UserId = user.Id, Phone = phone, ConsentAt = _now, UpdatedAt = _now,
                VerifiedAt = verified ? _now : null, OptedOutAt = optedOut ? _now : null,
            }));
        return (user, alert);
    }

    private SocialLead Post(DateTime firstSeen, string message = SocialTestData.RoofRequest,
        SocialTrade trade = SocialTrade.Roofing, SocialLeadKind kind = SocialLeadKind.Request, string place = "Katy, TX")
    {
        var lead = SocialTestData.Lead(trade, kind, message, Area, place, 70, firstSeen.AddDays(-2), source: SocialSource.Nextdoor);
        lead.FirstSeenAt = firstSeen;
        lead.Signals.Add(new SocialLeadSignal { Id = Guid.NewGuid(), SignalType = "URGENT", Description = "Says leak", Weight = 10 });
        return lead;
    }

    private RoofProperty Home(DateTime firstSeen, string zip, int score, string roofDate = "2004-08-15")
    {
        var home = RoofTestData.Home(RoofTestData.Event(RoofEventKind.EntireReroof, roofDate, recordId: "608877"));
        var street = RoofTestData.Street();
        home.AddressKey = $"{score} {street}|{zip}";
        home.Zip = zip;
        RoofMerge.Apply(home);
        home.Address = $"{score} {street}";
        home.Score = score;
        home.FirstSeenAt = firstSeen;
        return home;
    }

    private async Task<DateTime?> LastSentAsync(Guid id) =>
        (await factory.QueryAsync(db => db.RoofAlertPreferences.AsNoTracking().SingleAsync(p => p.Id == id))).LastSentAt;

    [Fact]
    public async Task New_posts_and_homes_are_emailed_once_without_the_post_text_or_its_link()
    {
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since);
        var post = Post(Seen);
        var home = Home(Seen, "77550", 75);
        await factory.SeedAsync(db => db.AddRange(post, home));

        var resend = await RunAsync();

        var sent = Assert.Single(resend.Messages, m => m.To == user.Email);
        Assert.Equal("1 new post asking for a roofer and 1 home newly listed with an older roof", sent.Subject);
        Assert.Contains("70: Asks for a roofer", sent.Html);
        Assert.Contains("Katy, TX · Nextdoor", sent.Html);
        Assert.Contains("Leak or urgent", sent.Html);
        Assert.DoesNotContain("Looking for a good roofer", sent.Html);
        Assert.DoesNotContain(post.Url, sent.Html);
        Assert.Contains(home.Address, sent.Html);
        Assert.Contains("Re-roof certificate 2004-08-15 (TDI windstorm 608877)", sent.Html);
        Assert.Contains("k=roof", sent.UnsubscribeUrl);
        Assert.Equal(_now - RoofAlertService.Settle, await LastSentAsync(alert.Id));

        // The next sweep finds nothing newer.
        var again = await RunAsync(_now.AddHours(1));
        Assert.DoesNotContain(again.Messages, m => m.To == user.Email);
    }

    [Fact]
    public async Task Nothing_new_sends_nothing()
    {
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since);
        await factory.SeedAsync(db => db.AddRange(Post(Since.AddMinutes(-1)), Home(Since.AddMinutes(-1), "77550", 75)));

        var resend = await RunAsync();

        Assert.DoesNotContain(resend.Messages, m => m.To == user.Email);
        Assert.Equal(_now - RoofAlertService.Settle, await LastSentAsync(alert.Id));
    }

    [Fact]
    public async Task Other_trades_openings_ads_areas_and_young_roofs_are_never_alerted()
    {
        var (user, _) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since);
        var elsewhere = Post(Seen);
        elsewhere.AreaSlug = "metro-detroit-mi";
        var recent = DateOnly.FromDateTime(_now).AddYears(-3).ToString("yyyy-MM-dd");
        var foreign = Home(Seen, "77550", 99);
        foreign.MarketSlug = "nowhere-xx";
        await factory.SeedAsync(db => db.AddRange(
            Post(Seen, SocialTestData.FireRequest, SocialTrade.Fire),
            Post(Seen, SocialTestData.Opening, SocialTrade.Roofing, SocialLeadKind.Opening),
            elsewhere, Home(Seen, "77550", 10, recent), foreign));

        var resend = await RunAsync();

        Assert.DoesNotContain(resend.Messages, m => m.To == user.Email);
    }

    [Fact]
    public async Task A_lead_stamped_inside_the_settle_window_waits_for_the_next_sweep_and_is_sent_once()
    {
        var (user, _) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since);
        await factory.SeedAsync(db => db.Add(Post(_now.AddMinutes(-5))));

        Assert.DoesNotContain((await RunAsync()).Messages, m => m.To == user.Email);
        Assert.Single((await RunAsync(_now.AddHours(1))).Messages, m => m.To == user.Email);
        Assert.DoesNotContain((await RunAsync(_now.AddHours(2))).Messages, m => m.To == user.Email);
    }

    [Fact]
    public async Task Daily_waits_for_noon_utc_and_weekly_for_monday()
    {
        // 14:30 on a Wednesday: an alert that last went out this morning is not due; yesterday's is.
        var (sentToday, _) = await SeedUserAsync(RoofAlertFrequency.Daily, _now.Date.AddHours(12).AddMinutes(10));
        var (sentYesterday, _) = await SeedUserAsync(RoofAlertFrequency.Daily, _now.Date.AddDays(-1).AddHours(12).AddMinutes(10));
        var (weeklyThisWeek, _) = await SeedUserAsync(RoofAlertFrequency.Weekly, _now.Date.AddDays(-2).AddHours(12).AddMinutes(10));
        var (weeklyLastWeek, _) = await SeedUserAsync(RoofAlertFrequency.Weekly, _now.Date.AddDays(-6));
        var (off, _) = await SeedUserAsync(RoofAlertFrequency.None, Since);
        await factory.SeedAsync(db => db.Add(Post(Seen)));

        var resend = await RunAsync();

        Assert.DoesNotContain(resend.Messages, m => m.To == sentToday.Email);
        var daily = Assert.Single(resend.Messages, m => m.To == sentYesterday.Email);
        Assert.Equal(RoofAlertService.IdempotencyKey(sentYesterday.Id, _now.Date.AddHours(12)), daily.IdempotencyKey);
        Assert.DoesNotContain(resend.Messages, m => m.To == weeklyThisWeek.Email);
        Assert.Single(resend.Messages, m => m.To == weeklyLastWeek.Email);
        Assert.DoesNotContain(resend.Messages, m => m.To == off.Email);
    }

    [Fact]
    public async Task Only_the_chosen_kinds_and_zip_codes_are_sent()
    {
        var zip = Random.Shared.Next(10000, 99999).ToString();
        var (homesOnly, _) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since, posts: false, zips: [zip]);
        var (postsOnly, _) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since, homes: false);
        var inZip = Home(Seen, zip, 60);
        var best = Home(Seen, zip, 90);
        var other = Home(Seen, "77551", 80);
        await factory.SeedAsync(db => db.AddRange(Post(Seen), inZip, best, other));

        var resend = await RunAsync();

        var homes = Assert.Single(resend.Messages, m => m.To == homesOnly.Email);
        Assert.Equal("2 homes newly listed with an older roof", homes.Subject);
        Assert.DoesNotContain(other.Address, homes.Html);
        Assert.True(homes.Html.IndexOf(best.Address, StringComparison.Ordinal) < homes.Html.IndexOf(inZip.Address, StringComparison.Ordinal));
        var posts = Assert.Single(resend.Messages, m => m.To == postsOnly.Email);
        Assert.Equal("1 new post asking for a roofer", posts.Subject);
    }

    [Fact]
    public async Task Homes_are_not_sent_to_an_account_roof_leads_are_closed_to()
    {
        var (user, _) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since, posts: false);
        await factory.SeedAsync(db => db.Add(Home(Seen, "77550", 75)));

        var resend = await RunAsync(freeForAll: false);

        Assert.DoesNotContain(resend.Messages, m => m.To == user.Email);
    }

    [Fact]
    public async Task An_account_with_no_verified_email_is_skipped_and_keeps_its_place()
    {
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since,
            email: $"{Guid.NewGuid():N}{CurrentUserService.PlaceholderDomain}");
        await factory.SeedAsync(db => db.Add(Post(Seen)));

        var resend = await RunAsync();

        Assert.DoesNotContain(resend.Messages, m => m.To == user.Email);
        Assert.Equal(Since, await LastSentAsync(alert.Id));
    }

    [Fact]
    public async Task An_alert_with_no_baseline_starts_from_now_without_sending()
    {
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.AsFound, null);
        await factory.SeedAsync(db => db.Add(Post(Seen)));

        var resend = await RunAsync();

        Assert.DoesNotContain(resend.Messages, m => m.To == user.Email);
        Assert.Equal(_now - RoofAlertService.Settle, await LastSentAsync(alert.Id));
    }

    private static string NewPhone() => $"+1{Random.Shared.Next(200, 1000)}555{Random.Shared.Next(0, 10000):D4}";

    private async Task<DateTime?> TextSentAsync(Guid id) =>
        (await factory.QueryAsync(db => db.RoofAlertPreferences.AsNoTracking().SingleAsync(p => p.Id == id))).TextLastSentAt;

    [Fact]
    public async Task New_leads_are_texted_once_as_counts_with_no_post_text_link_or_address()
    {
        var phone = NewPhone();
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.None, null, textSince: Since, phone: phone);
        var post = Post(Seen);
        var home = Home(Seen, "77550", 75);
        await factory.SeedAsync(db => db.AddRange(post, home));

        var resend = await RunAsync();

        var text = Assert.Single(_sms.Sent, m => m.To == phone);
        Assert.Equal("PermitTorch: 1 new post asking for a roofer and 1 home newly listed with an older roof. "
            + "https://web.test/app/social-leads Reply STOP to stop.", text.Body);
        Assert.DoesNotContain(post.Url, text.Body);
        Assert.DoesNotContain(home.Address, text.Body);
        Assert.DoesNotContain(resend.Messages, m => m.To == user.Email);   // the email is off
        Assert.Equal(_now - RoofAlertService.Settle, await TextSentAsync(alert.Id));

        await RunAsync(_now.AddHours(1));
        Assert.Single(_sms.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task A_text_waits_for_the_daytime_window_and_then_covers_the_night()
    {
        var phone = NewPhone();
        var night = _now.Date.AddHours(9);   // 09:00 UTC is 3 or 4 am in Chicago
        var (_, alert) = await SeedUserAsync(RoofAlertFrequency.None, null, homes: false, textSince: night.AddHours(-3), phone: phone);
        await factory.SeedAsync(db => db.Add(Post(night.AddHours(-1))));

        await RunAsync(night);
        Assert.DoesNotContain(_sms.Sent, m => m.To == phone);
        Assert.Equal(night.AddHours(-3), await TextSentAsync(alert.Id));

        await RunAsync(night.AddHours(6));   // 15:00 UTC: mid-morning
        Assert.Single(_sms.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task An_unconfirmed_or_stopped_number_is_never_texted_and_gets_no_backlog()
    {
        var unconfirmed = NewPhone();
        var stopped = NewPhone();
        var (_, first) = await SeedUserAsync(RoofAlertFrequency.None, null, textSince: Since, phone: unconfirmed, verified: false);
        var (_, second) = await SeedUserAsync(RoofAlertFrequency.None, null, textSince: Since, phone: stopped, optedOut: true);
        await factory.SeedAsync(db => db.Add(Post(Seen)));

        await RunAsync();

        Assert.DoesNotContain(_sms.Sent, m => m.To == unconfirmed || m.To == stopped);
        Assert.Equal(_now - RoofAlertService.Settle, await TextSentAsync(first.Id));
        Assert.Equal(_now - RoofAlertService.Settle, await TextSentAsync(second.Id));
    }

    [Fact]
    public async Task A_carrier_refusal_for_a_stopped_number_is_recorded_as_a_stop()
    {
        var phone = NewPhone();
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.None, null, textSince: Since, phone: phone);
        await factory.SeedAsync(db => db.Add(Post(Seen)));
        _sms.Fail = to => to == phone ? new SmsSendException("refused", 21610, optedOut: true) : null;

        await RunAsync();

        Assert.NotNull((await factory.QueryAsync(db => db.UserPhones.AsNoTracking().SingleAsync(p => p.UserId == user.Id))).OptedOutAt);
        Assert.Equal(_now - RoofAlertService.Settle, await TextSentAsync(alert.Id));
    }

    [Fact]
    public async Task A_failed_text_keeps_its_place_and_does_not_hold_back_the_email()
    {
        var phone = NewPhone();
        var (user, alert) = await SeedUserAsync(RoofAlertFrequency.AsFound, Since, textSince: Since, phone: phone);
        await factory.SeedAsync(db => db.Add(Post(Seen)));
        _sms.Fail = to => to == phone ? new SmsSendException("Twilio refused the message: HTTP 500, code none") : null;

        var resend = await RunAsync();

        Assert.Single(resend.Messages, m => m.To == user.Email);
        Assert.Equal(Since, await TextSentAsync(alert.Id));

        _sms.Fail = null;
        await RunAsync(_now.AddHours(1));
        Assert.Single(_sms.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task Nothing_is_texted_while_text_messages_are_not_configured()
    {
        var phone = NewPhone();
        var (_, alert) = await SeedUserAsync(RoofAlertFrequency.None, null, textSince: Since, phone: phone);
        await factory.SeedAsync(db => db.Add(Post(Seen)));
        _sms.Configured = false;

        await RunAsync();

        Assert.DoesNotContain(_sms.Sent, m => m.To == phone);
        Assert.Equal(Since, await TextSentAsync(alert.Id));
    }
}
