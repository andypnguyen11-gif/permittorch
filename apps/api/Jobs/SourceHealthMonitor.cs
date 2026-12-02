using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EmailDigests;

namespace PermitTorch.Api.Jobs;

// PRD §37/§61, Architecture §7: staleness must be detected and surfaced, never hidden.
public sealed class SourceHealthMonitor : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SourceHealthMonitor> _logger;
    private readonly TimeSpan _checkInterval;
    private readonly TimeSpan _staleThreshold;
    // The pre-sprinkler task runs weekly, so its sources go stale on a week's clock, not a day's.
    private readonly TimeSpan _preSprinklerStaleThreshold;
    /// <summary>How long a source stays stale before the operator is emailed.</summary>
    public static readonly TimeSpan AlertGrace = TimeSpan.FromHours(12);

    public SourceHealthMonitor(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<SourceHealthMonitor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _checkInterval = TimeSpan.FromMinutes(
            configuration.GetValue<int?>("SourceHealth:CheckIntervalMinutes") ?? 60);
        _staleThreshold = TimeSpan.FromHours(
            configuration.GetValue<int?>("SourceHealth:StaleAfterHours") ?? 24);
        _preSprinklerStaleThreshold = TimeSpan.FromHours(
            configuration.GetValue<int?>("SourceHealth:PreSprinklerStaleAfterHours") ?? 8 * 24);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Source health monitor started; checking every {Interval}, stale after {Threshold}",
            _checkInterval, _staleThreshold);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckOnceAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Source health check failed");
            }

            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // Returns the number of sources transitioned. Disabled and inactive sources are never touched.
    public async Task<int> CheckOnceAsync(DateTime nowUtc, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var cutoff = nowUtc - _staleThreshold;
        var preSprinklerCutoff = nowUtc - _preSprinklerStaleThreshold;
        // Healthy and Warning (e.g. truncated) sources both go Stale once their data ages out.
        var staleSources = await db.Set<Source>()
            .Where(s => s.Active
                && (s.HealthStatus == HealthStatus.Healthy || s.HealthStatus == HealthStatus.Warning)
                && s.LastSuccessfulRunAt != null
                && (s.Feed == SourceFeed.PreSprinkler
                    ? s.LastSuccessfulRunAt < preSprinklerCutoff
                    : s.LastSuccessfulRunAt < cutoff))
            .ToListAsync(ct);

        foreach (var source in staleSources)
        {
            source.HealthStatus = HealthStatus.Stale;
            _logger.LogWarning(
                "Source {Name} ({Jurisdiction}) is stale: last successful run at {LastRun:u} is older than {Threshold}",
                source.Name, source.Jurisdiction, source.LastSuccessfulRunAt,
                source.Feed == SourceFeed.PreSprinkler ? _preSprinklerStaleThreshold : _staleThreshold);
        }

        // An active source that has never produced a successful run must not look Healthy.
        // Source has no creation timestamp, so it is flagged Warning (not Stale) for an operator.
        var neverRunSources = await db.Set<Source>()
            .Where(s => s.Active
                && s.LastSuccessfulRunAt == null
                && s.HealthStatus == HealthStatus.Healthy)
            .ToListAsync(ct);

        foreach (var source in neverRunSources)
        {
            source.HealthStatus = HealthStatus.Warning;
            _logger.LogWarning(
                "Source {Name} ({Jurisdiction}) is active but has never had a successful run",
                source.Name, source.Jurisdiction);
        }

        await db.SaveChangesAsync(ct);
        // A daily run that finishes a little later than yesterday's leaves its sources stale for a
        // few minutes every morning, so going stale is not worth an email. Staying stale is: the
        // alert goes out for sources whose last success crossed the grace line during this check
        // interval, which is once per outage and needs no stored state.
        var alertFrom = nowUtc - AlertGrace - _checkInterval;
        var alertTo = nowUtc - AlertGrace;
        var overdue = await db.Set<Source>()
            .Where(s => s.Active && s.HealthStatus == HealthStatus.Stale && s.LastSuccessfulRunAt != null
                && (s.Feed == SourceFeed.PreSprinkler
                    ? s.LastSuccessfulRunAt >= alertFrom - _preSprinklerStaleThreshold
                        && s.LastSuccessfulRunAt < alertTo - _preSprinklerStaleThreshold
                    : s.LastSuccessfulRunAt >= alertFrom - _staleThreshold
                        && s.LastSuccessfulRunAt < alertTo - _staleThreshold))
            .ToListAsync(ct);
        if (overdue.Count > 0)
            await NotifyStaleAsync(scope.ServiceProvider, overdue, nowUtc, ct);
        return staleSources.Count + neverRunSources.Count;
    }

    // Ingestion once stopped for two weeks with nothing but a log line to show for it. The operator
    // is now emailed when sources stay stale past AlertGrace: one email per check, sent to FEEDBACK_NOTIFY_EMAIL. A
    // failed send is logged and never fails the check; the sources stay marked Stale either way.
    private async Task NotifyStaleAsync(IServiceProvider services, IReadOnlyList<Source> stale,
        DateTime nowUtc, CancellationToken ct)
    {
        var options = services.GetService<IOptions<EmailOptions>>()?.Value;
        var resend = services.GetService<ResendEmailClient>();
        if (resend is null || options is null || string.IsNullOrWhiteSpace(options.FeedbackNotifyEmail)) return;
        try
        {
            await resend.SendAsync(StaleSourcesEmail.Build(stale, options.FeedbackNotifyEmail, nowUtc), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Stale-source alert email failed for {Count} sources", stale.Count);
        }
    }
}

/// <summary>The operator alert for sources that just went stale. Pure, so it is unit-tested.</summary>
public static class StaleSourcesEmail
{
    public static EmailMessage Build(IReadOnlyList<Source> stale, string to, DateTime nowUtc)
    {
        var html = new System.Text.StringBuilder();
        html.Append("<h1>").Append(stale.Count).Append(stale.Count == 1 ? " source has" : " sources have")
            .Append(" stopped updating</h1><p>No successful run inside the expected window. ")
            .Append("Check the scraper task and its API token.</p><ul>");
        foreach (var source in stale.OrderBy(s => s.Jurisdiction, StringComparer.Ordinal).Take(50))
            html.Append("<li>").Append(System.Net.WebUtility.HtmlEncode(source.Name)).Append(" (")
                .Append(System.Net.WebUtility.HtmlEncode(source.Jurisdiction)).Append("): last successful run ")
                .Append(source.LastSuccessfulRunAt?.ToString("u", System.Globalization.CultureInfo.InvariantCulture) ?? "never")
                .Append("</li>");
        html.Append("</ul>");
        if (stale.Count > 50) html.Append("<p>and ").Append(stale.Count - 50).Append(" more.</p>");
        var subject = stale.Count == 1
            ? $"PermitTorch: {stale[0].Jurisdiction} has stopped updating"
            : $"PermitTorch: {stale.Count} sources have stopped updating";
        return new EmailMessage(to, subject, html.ToString(), $"stale-sources:{nowUtc:yyyyMMddHH}");
    }
}
