using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Features.SocialLeads;
using PermitTorch.Api.Infrastructure.Sms;

namespace PermitTorch.Api.Features.RoofAlerts;

/// <summary>One roofing alert sweep, email then text. Each user is processed alone: a failure is logged and the sweep
/// moves on; the email and the text keep separate places, so one failing never holds the other back. An alert covers leads first seen after the last one and at least Settle ago, so a lead
/// stamped while its run was still being saved is neither missed nor sent twice. Logs carry ids
/// only, never email addresses or phone numbers.</summary>
public sealed class RoofAlertService(
    AppDbContext db, EntitlementService entitlements, ResendEmailClient email, UnsubscribeTokens unsubscribe,
    IOptions<EmailOptions> options, IConfiguration configuration, ILogger<RoofAlertService> logger,
    ISmsSender sms, IOptions<SmsOptions> smsOptions)
{
    public static readonly TimeSpan Settle = TimeSpan.FromMinutes(15);

    /// <summary>The value LastSentAt takes when alerts are switched on at <paramref name="nowUtc"/>:
    /// only leads found from then on are sent.</summary>
    public static DateTime Baseline(DateTime nowUtc) => nowUtc - Settle;

    public static string IdempotencyKey(Guid userId, DateTime instant) => $"roof-alert:{userId}:{instant:o}";

    public async Task RunOnceAsync(DateTime nowUtc, CancellationToken ct)
    {
        var ids = await db.RoofAlertPreferences
            .Where(p => p.Frequency != RoofAlertFrequency.None || p.Text)
            .OrderBy(p => p.UserId)
            .Select(p => p.Id)
            .ToListAsync(ct);
        foreach (var id in ids)
        {
            try
            {
                await ProcessAsync(id, nowUtc, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();   // drop this user's unsaved state; keep sweeping
                logger.LogError(exception, "Roofing alert failed for preference {PreferenceId}; will retry next sweep", id);
            }
            try
            {
                await ProcessTextAsync(id, nowUtc, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();
                // The exception itself is left out: an HTTP failure can carry the request, and so the number.
                logger.LogError("Roofing text failed for preference {PreferenceId} ({Error}); will retry next sweep",
                    id, exception is SmsSendException ? exception.Message : exception.GetType().Name);
            }
        }
    }

    /// <summary>Whether an alert may go out now, and the instant that names this send.</summary>
    public static bool IsDue(RoofAlertFrequency frequency, DateTime lastSentAt, DateTime nowUtc, out DateTime instant)
    {
        instant = default;
        if (frequency == RoofAlertFrequency.AsFound)
        {
            instant = new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, 0, 0, DateTimeKind.Utc);
            return true;
        }
        var digest = frequency == RoofAlertFrequency.Daily ? DigestFrequency.Daily : DigestFrequency.Weekly;
        // LastSentAt trails the sweep that set it by Settle.
        if (!DigestSchedule.IsDue(digest, lastSentAt + Settle, nowUtc)) return false;
        instant = DigestSchedule.LastScheduledInstant(digest, nowUtc)!.Value;
        return true;
    }

    private async Task ProcessAsync(Guid preferenceId, DateTime nowUtc, CancellationToken ct)
    {
        var preference = await db.RoofAlertPreferences.FirstOrDefaultAsync(p => p.Id == preferenceId, ct);
        if (preference is null || preference.Frequency == RoofAlertFrequency.None) return;
        var until = nowUtc - Settle;
        if (preference.LastSentAt is not { } since)
        {
            preference.LastSentAt = until;
            await db.SaveChangesAsync(CancellationToken.None);
            return;
        }
        if (until <= since || !IsDue(preference.Frequency, since, nowUtc, out var instant)) return;

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == preference.UserId, ct);
        if (user is null) return;
        // No verified address on file: nothing to send to. LastSentAt is left alone, so the first
        // alert after the address is verified covers what was missed.
        if (CurrentUserService.IsPlaceholder(user.Email)) return;

        var posts = new List<AlertPost>();
        var postTotal = 0;
        if (preference.Posts)
        {
            var query = NewPosts(db.SocialLeads, SocialAreas.From(configuration), since, until, nowUtc);
            postTotal = await query.CountAsync(ct);
            if (postTotal > 0)
                posts = (await query.OrderByDescending(l => l.PublishedAt).ThenBy(l => l.Id).Take(RoofAlertEmailBuilder.Shown)
                        .Include(l => l.Signals).AsSplitQuery().AsNoTracking().ToListAsync(ct))
                    .Select(l => new AlertPost(l.Score, SocialLabels.Kind(l.Trade, l.Kind), l.Place,
                        SocialLabels.Source(l.Source), SocialLabels.Tags(l), l.PublishedAt))
                    .ToList();
        }

        var homes = new List<AlertHome>();
        var homeTotal = 0;
        // The same wall as the roof-leads list: a saved choice never opens it.
        if (preference.Homes && RoofLeadAccess.IsAllowed(user, entitlements.FreeForAll, configuration))
        {
            var today = DateOnly.FromDateTime(nowUtc);
            var query = NewHomes(RoofLeadsEndpoints.Scoped(db, configuration), preference.Zips, since, until, today);
            homeTotal = await query.CountAsync(ct);
            if (homeTotal > 0)
                homes = (await RoofLeadsEndpoints.OrderHomes(query).Take(RoofAlertEmailBuilder.Shown).AsNoTracking().ToListAsync(ct))
                    .Select(h => new AlertHome(h.Score, h.Address, h.City, h.Zip, RoofLabels.Evidence(h),
                        RoofLabels.Age(h.RoofDate, today)))
                    .ToList();
        }

        if (postTotal == 0 && homeTotal == 0)
        {
            preference.LastSentAt = until;
            await db.SaveChangesAsync(CancellationToken.None);
            return;
        }

        var unsubscribeUrl = unsubscribe.BuildUrl(UnsubscribeTokens.RoofKind, user.Id);
        await email.SendAsync(new EmailMessage(
            user.Email,
            RoofAlertEmailBuilder.Subject(postTotal, homeTotal),
            RoofAlertEmailBuilder.BuildHtml(posts, postTotal, homes, homeTotal, options.Value.WebOrigin, unsubscribeUrl),
            IdempotencyKey(user.Id, instant),
            unsubscribeUrl), ct);
        logger.LogInformation("Roofing alert sent to user {UserId}: {Posts} posts, {Homes} homes", user.Id, postTotal, homeTotal);

        // The email is out: persist progress even if the sweep is being cancelled.
        preference.LastSentAt = until;
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>The same leads as the email, counted, as one text to the user's confirmed number.
    /// Sent only in the daytime window: outside it the alert keeps its place, so the morning text
    /// covers the night.</summary>
    private async Task ProcessTextAsync(Guid preferenceId, DateTime nowUtc, CancellationToken ct)
    {
        if (!sms.Configured) return;
        var preference = await db.RoofAlertPreferences.FirstOrDefaultAsync(p => p.Id == preferenceId, ct);
        if (preference is null || !preference.Text) return;
        var until = nowUtc - Settle;
        if (preference.TextLastSentAt is not { } since)
        {
            preference.TextLastSentAt = until;
            await db.SaveChangesAsync(CancellationToken.None);
            return;
        }
        if (until <= since || !SmsHours.IsOpen(nowUtc, smsOptions.Value)) return;

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == preference.UserId, ct);
        if (user is null) return;
        var phone = await db.UserPhones.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        var posts = 0;
        var homes = 0;
        // A number that is unconfirmed or has replied STOP gets nothing, now or as a backlog later.
        if (phone is { VerifiedAt: not null, OptedOutAt: null })
        {
            if (preference.Posts)
                posts = await NewPosts(db.SocialLeads, SocialAreas.From(configuration), since, until, nowUtc).CountAsync(ct);
            if (preference.Homes && RoofLeadAccess.IsAllowed(user, entitlements.FreeForAll, configuration))
                homes = await NewHomes(RoofLeadsEndpoints.Scoped(db, configuration), preference.Zips, since, until,
                    DateOnly.FromDateTime(nowUtc)).CountAsync(ct);
        }
        if (posts > 0 || homes > 0)
        {
            try
            {
                await sms.SendAsync(phone!.Phone, RoofAlertTextBuilder.Body(posts, homes, options.Value.WebOrigin), ct);
                logger.LogInformation("Roofing text sent to user {UserId}: {Posts} posts, {Homes} homes", user.Id, posts, homes);
            }
            catch (SmsSendException exception) when (exception.OptedOut)
            {
                // The carrier knows of a STOP we were not told about: record it and send no more.
                phone!.OptedOutAt = nowUtc;
                logger.LogInformation("Roofing text refused for user {UserId}: the number has opted out", user.Id);
            }
        }
        // The text is out (or there was nothing to send): persist progress even if the sweep is being cancelled.
        preference.TextLastSentAt = until;
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>Posts asking for a roofer, in the roofing areas, first seen in (since, until] and inside
    /// the window the list opens on, so every post an alert counts is on the page it links to.</summary>
    public static IQueryable<SocialLead> NewPosts(IQueryable<SocialLead> query, IReadOnlyList<SocialArea> areas,
        DateTime since, DateTime until, DateTime nowUtc)
    {
        var slugs = areas.Where(a => a.Trades.Contains(SocialTrade.Roofing)).Select(a => a.Slug).ToList();
        var oldest = nowUtc.AddDays(-SocialLeadFilters.DefaultDays);
        return query.Where(l => l.Trade == SocialTrade.Roofing && l.Kind == SocialLeadKind.Request
            && slugs.Contains(l.AreaSlug) && l.PublishedAt >= oldest
            && l.FirstSeenAt > since && l.FirstSeenAt <= until);
    }

    /// <summary>Homes first seen in (since, until] that the aging-roofs list shows by default, in the
    /// chosen ZIP codes when any are chosen.</summary>
    public static IQueryable<RoofProperty> NewHomes(IQueryable<RoofProperty> scoped, IReadOnlyList<string> zips,
        DateTime since, DateTime until, DateOnly today)
    {
        var cutoff = today.AddYears(-RoofLeadFilters.DefaultMinAge);
        var query = scoped.Where(h => h.RoofDate != null && h.RoofDate <= cutoff
            && h.FirstSeenAt > since && h.FirstSeenAt <= until);
        if (zips.Count > 0) query = query.Where(h => h.Zip != null && zips.Contains(h.Zip));
        return query;
    }
}
