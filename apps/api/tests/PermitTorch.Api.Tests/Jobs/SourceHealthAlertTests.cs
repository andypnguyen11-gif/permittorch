using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Jobs;
using PermitTorch.Api.Tests.Features.EmailDigests;
using PermitTorch.Api.Tests.Infrastructure;
using Xunit;

namespace PermitTorch.Api.Tests.Jobs;

// Ingestion stopped for two weeks in November and nothing told the operator.
[Collection("postgres")]
public class SourceHealthAlertTests(PostgresFixture fixture)
{
    private async Task<Source> SeedSourceAsync(DateTime lastRun)
    {
        await using var db = fixture.CreateContext();
        var market = new Market { Id = Guid.NewGuid(), Name = "Alertville", City = "Alertville", State = "MI", Slug = $"alert-{Guid.NewGuid():N}", Active = true };
        var source = new Source
        {
            Id = Guid.NewGuid(), MarketId = market.Id, Name = "Alertville <Fire> Permits", City = "Alertville", State = "MI",
            PortalType = "arcgis", SourceUrl = "https://example.gov", Jurisdiction = $"alert-{Guid.NewGuid():N}",
            Active = true, HealthStatus = HealthStatus.Healthy, LastSuccessfulRunAt = lastRun,
        };
        db.AddRange(market, source);
        await db.SaveChangesAsync();
        return source;
    }

    private async Task<RecordingResend> CheckAsync(DateTime now, string notifyTo = "ops@example.com", RecordingResend? resend = null)
    {
        resend ??= new RecordingResend();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(fixture.ConnectionString));
        services.AddSingleton<ResendEmailClient>(resend);
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new EmailOptions { FeedbackNotifyEmail = notifyTo }));
        await using var sp = services.BuildServiceProvider();
        var monitor = new SourceHealthMonitor(sp.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(), NullLogger<SourceHealthMonitor>.Instance);
        await monitor.CheckOnceAsync(now, CancellationToken.None);
        return resend;
    }

    [Fact]
    public async Task The_operator_is_emailed_once_when_a_source_stays_stale_past_the_grace_period()
    {
        var now = DateTime.UtcNow;
        var source = await SeedSourceAsync(now.AddHours(-36.5));

        var first = await CheckAsync(now);
        var second = await CheckAsync(now.AddHours(1));

        var message = Assert.Single(first.Messages);
        Assert.Empty((await CheckAsync(now.AddHours(2))).Messages.Where(m => m.Html.Contains(source.Jurisdiction)));
        Assert.Equal("ops@example.com", message.To);
        Assert.Contains(source.Jurisdiction, message.Html);
        Assert.Contains("Alertville &lt;Fire&gt; Permits", message.Html);
        Assert.StartsWith("stale-sources:", message.IdempotencyKey);
        // Already Stale: nothing new to say.
        Assert.DoesNotContain(second.Messages, m => m.Html.Contains(source.Jurisdiction));
    }

    // A daily run that lands a little later than yesterday's is stale for minutes, not an outage.
    [Fact]
    public async Task A_source_that_has_only_just_gone_stale_is_marked_but_not_emailed_about()
    {
        var now = DateTime.UtcNow;
        var source = await SeedSourceAsync(now.AddHours(-25));

        var resend = await CheckAsync(now);

        Assert.DoesNotContain(resend.Messages, m => m.Html.Contains(source.Jurisdiction));
        await using var db = fixture.CreateContext();
        Assert.Equal(HealthStatus.Stale, (await db.Sources.AsNoTracking().SingleAsync(s => s.Id == source.Id)).HealthStatus);
    }

    [Fact]
    public async Task No_address_means_no_email_and_the_source_is_still_marked_stale()
    {
        var now = DateTime.UtcNow;
        var source = await SeedSourceAsync(now.AddHours(-36.5));

        var resend = await CheckAsync(now, notifyTo: "");

        Assert.Empty(resend.Messages);
        await using var db = fixture.CreateContext();
        Assert.Equal(HealthStatus.Stale, (await db.Sources.AsNoTracking().SingleAsync(s => s.Id == source.Id)).HealthStatus);
    }

    [Fact]
    public async Task A_failed_send_never_fails_the_check()
    {
        var now = DateTime.UtcNow;
        var source = await SeedSourceAsync(now.AddHours(-36.5));
        var failing = new RecordingResend { OnSend = _ => throw new HttpRequestException("resend down") };

        await CheckAsync(now, resend: failing);

        await using var db = fixture.CreateContext();
        Assert.Equal(HealthStatus.Stale, (await db.Sources.AsNoTracking().SingleAsync(s => s.Id == source.Id)).HealthStatus);
    }

    [Fact]
    public void The_subject_names_a_single_source_and_counts_several()
    {
        var now = new DateTime(2026, 12, 2, 7, 0, 0, DateTimeKind.Utc);
        Source Named(string id) => new() { Name = id, Jurisdiction = id, LastSuccessfulRunAt = now.AddDays(-2) };

        Assert.Equal("PermitTorch: a-source has stopped updating",
            StaleSourcesEmail.Build([Named("a-source")], "ops@example.com", now).Subject);
        var several = StaleSourcesEmail.Build([Named("b"), Named("a")], "ops@example.com", now);
        Assert.Equal("PermitTorch: 2 sources have stopped updating", several.Subject);
        Assert.Equal("stale-sources:2026120207", several.IdempotencyKey);
        Assert.True(several.Html.IndexOf("a (a)", StringComparison.Ordinal) < several.Html.IndexOf("b (b)", StringComparison.Ordinal));
    }
}
