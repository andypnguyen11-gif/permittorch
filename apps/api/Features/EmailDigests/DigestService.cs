using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Features.Leads;

namespace PermitTorch.Api.Features.EmailDigests;

/// <summary>One digest sweep: subscriber digests (PRD §19) then weekly sample-lead
/// upsell digests (PRD §69 funnel). Each recipient is processed in isolation: progress
/// (LastSentAt) is saved immediately after that recipient's send, a failure is logged and
/// the sweep moves on, and Resend receives an Idempotency-Key per recipient + scheduled
/// instant so a crash between send and save never produces a duplicate email.
/// Logs carry ids only — never email addresses.</summary>
public sealed class DigestService(
    AppDbContext db, EntitlementService entitlements, ResendEmailClient email, UnsubscribeTokens unsubscribe,
    IOptions<EmailOptions> options, ILogger<DigestService> logger)
{
    /// <summary>Sample-lead nurture stops this long after the request was captured.</summary>
    public static readonly TimeSpan SampleLifetime = TimeSpan.FromDays(28);

    // Leads a digest may carry: open fire work, and fire-work permits that name no contractor.
    // For a subscriber, a lead not yet scored by this release is kept, so the first digest after a
    // deploy is not emptied while the full rescore runs. The free sample goes to prospects, so it
    // carries only scored leads. The feed's order (LeadQueries.OrderForFeed) decides.
    private static IQueryable<FireOpportunity> Digestible(IQueryable<FireOpportunity> query, bool keepUnscored) =>
        query.Where(o => (keepUnscored && o.Standing == null)
            || o.Standing == LeadStanding.FireWorkAhead
            || o.Standing == LeadStanding.FireWorkMentioned
            || o.Standing == LeadStanding.FireWorkPermitNoContractor);

    public async Task RunOnceAsync(DateTime nowUtc, CancellationToken ct)
    {
        await RunSubscriberDigestsAsync(nowUtc, ct);
        await RunSampleDigestsAsync(nowUtc, ct);
    }

    public static string SubscriberIdempotencyKey(Guid userId, DateTime scheduledInstant) =>
        $"digest:{userId}:{scheduledInstant:o}";

    public static string SampleIdempotencyKey(Guid requestId, DateTime scheduledInstant) =>
        $"sample:{requestId}:{scheduledInstant:o}";

    private async Task RunSubscriberDigestsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var preferenceIds = await db.EmailPreferences
            .Where(p => p.Frequency != DigestFrequency.None)
            .OrderBy(p => p.UserId)
            .Select(p => p.Id)
            .ToListAsync(ct);

        foreach (var preferenceId in preferenceIds)
        {
            try
            {
                await ProcessSubscriberAsync(preferenceId, nowUtc, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();   // drop this recipient's unsaved state; keep sweeping
                logger.LogError(exception,
                    "Digest failed for email preference {PreferenceId}; will retry next tick", preferenceId);
            }
        }
    }

    private async Task ProcessSubscriberAsync(Guid preferenceId, DateTime nowUtc, CancellationToken ct)
    {
        var preference = await db.EmailPreferences.FirstOrDefaultAsync(p => p.Id == preferenceId, ct);
        if (preference is null || preference.Frequency == DigestFrequency.None) return;

        if (preference.LastSentAt is null)
        {
            preference.LastSentAt = nowUtc;   // baseline: first digest waits for the next scheduled instant
            await db.SaveChangesAsync(CancellationToken.None);
            return;
        }
        if (!DigestSchedule.IsDue(preference.Frequency, preference.LastSentAt, nowUtc)) return;
        var scheduledInstant = DigestSchedule.LastScheduledInstant(preference.Frequency, nowUtc)!.Value;

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == preference.UserId, ct);
        if (user is null) return;
        // No verified address on file: nothing to send to. LastSentAt is left alone, so the first
        // digest after the address is verified covers what was missed.
        if (PermitTorch.Api.Features.Auth.CurrentUserService.IsPlaceholder(user.Email)) return;

        var marketIds = await DigestMarketIdsAsync(preference, user, ct);
        if (marketIds is null)
        {
            // Free pilot: every active market is entitled, so a digest goes out only for markets the
            // user picked. Advance like an empty digest so the sweep does not retry every tick.
            logger.LogInformation("No digest markets chosen for user {UserId}; skipping send", user.Id);
            preference.LastSentAt = nowUtc;
            await db.SaveChangesAsync(CancellationToken.None);
            return;
        }
        var since = preference.LastSentAt.Value;
        var leads = preference.Content == DigestContent.EarlyProjects ? [] : await LeadQueries.OrderForFeed(Digestible(db.FireOpportunities
                .Where(o => marketIds.Contains(o.Permit.Source.MarketId) && o.FirstDetectedAt > since), keepUnscored: true))
            .Take(10)
            .Select(o => new DigestLead(o.LeadScore, o.Category, o.Permit.Description,
                o.Permit.PermitType, o.Permit.City, o.Permit.State, o.Permit.FiledDate,
                o.Permit.EstimatedValue, o.Permit.Source.Market.Name, o.Permit.IssuedDate))
            .ToListAsync(ct);
        var projects = preference.Content == DigestContent.FireLeads
            ? [] : await NewEarlyProjectsAsync(marketIds, since, nowUtc, ct);

        if (leads.Count == 0 && projects.Count == 0)
        {
            logger.LogInformation("No new digest leads for user {UserId}; skipping send", user.Id);
            preference.LastSentAt = nowUtc;
            await db.SaveChangesAsync(CancellationToken.None);
            return;
        }

        var marketNames = leads.Select(l => l.MarketName).Concat(projects.Select(p => p.MarketName)).Distinct().ToList();
        var unsubscribeUrl = unsubscribe.BuildUrl(UnsubscribeTokens.SubscriberKind, user.Id);
        await email.SendAsync(new EmailMessage(
            user.Email,
            DigestEmailBuilder.Subject(leads.Count, projects.Count, marketNames.Count == 1 ? marketNames[0] : null),
            DigestEmailBuilder.BuildHtml(leads, projects, options.Value.WebOrigin, unsubscribeUrl),
            SubscriberIdempotencyKey(user.Id, scheduledInstant),
            unsubscribeUrl), ct);

        // The email is out: persist progress even if the sweep is being cancelled.
        preference.LastSentAt = nowUtc;
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>Early projects first seen since the last digest, in the digest's markets: open ones
    /// only, best score first, at most 10. Same entitlement wall as the early-projects list.</summary>
    private async Task<IReadOnlyList<DigestProject>> NewEarlyProjectsAsync(IReadOnlyList<Guid> marketIds,
        DateTime since, DateTime nowUtc, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(nowUtc);
        var rows = await EarlyProjectsEndpoints.Order(
                EarlyProjectsEndpoints.ForEntitledMarkets(db, marketIds).Where(p => p.FirstSeenAt > since))
            .Take(10)
            .Select(p => new
            {
                p.Score, p.Kind, p.Status, p.MeetingOn, p.MeetingBody, p.Title, p.Street, p.City, p.State,
                p.Parties, MarketName = p.Source.Market.Name,
            })
            .ToListAsync(ct);
        return rows.Select(p => new DigestProject(p.Score,
                EarlyProjectLabels.Stage(p.Kind, p.Status, p.MeetingOn, p.MeetingBody, today), p.Title,
                p.Street, p.City, p.State,
                EarlyProjectRecord.ReadParties(p.Parties).Where(x => x.OnRecord).Select(x => x.Name).ToList(), p.MarketName,
                EarlyProjectRecord.ReadParties(p.Parties).Where(x => x.Role == EarlyProjectParty.Taxpayer).Select(x => x.Name).ToList()))
            .ToList();
    }

    /// <summary>The markets a subscriber digest covers: the user's chosen markets that they are
    /// entitled to. With no choice saved, a paid user gets every entitled market (unchanged
    /// behaviour); during the free pilot it is null, meaning send nothing.</summary>
    private async Task<IReadOnlyList<Guid>?> DigestMarketIdsAsync(EmailPreference preference, AppUser user, CancellationToken ct)
    {
        var entitled = await entitlements.GetEntitledMarketIdsAsync(user, ct);
        var chosen = await db.EmailPreferenceMarkets
            .Where(pm => pm.EmailPreferenceId == preference.Id)
            .Select(pm => pm.MarketId)
            .ToListAsync(ct);
        if (chosen.Count == 0) return entitlements.FreeForAll ? null : entitled;
        return entitled.Intersect(chosen).ToList();
    }

    private async Task RunSampleDigestsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var cutoff = nowUtc - SampleLifetime;
        var requestIds = await db.SampleLeadRequests
            .Where(r => r.CreatedAt >= cutoff)
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToListAsync(ct);

        foreach (var requestId in requestIds)
        {
            try
            {
                await ProcessSampleAsync(requestId, nowUtc, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();
                logger.LogError(exception,
                    "Sample digest failed for request {SampleLeadRequestId}; will retry next tick", requestId);
            }
        }
    }

    private async Task ProcessSampleAsync(Guid requestId, DateTime nowUtc, CancellationToken ct)
    {
        var request = await db.SampleLeadRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null || !DigestSchedule.IsSampleDue(request.LastSentAt, nowUtc)) return;
        var scheduledInstant = DigestSchedule.LastScheduledInstant(DigestFrequency.Weekly, nowUtc)!.Value;

        var leads = await LeadQueries.OrderForFeed(Digestible(db.FireOpportunities
                .Where(o => o.Permit.Source.Market.Slug == request.MarketSlug), keepUnscored: false))
            .Take(5)
            .Select(o => new DigestLead(o.LeadScore, o.Category, o.Permit.Description,
                o.Permit.PermitType, o.Permit.City, o.Permit.State, o.Permit.FiledDate,
                o.Permit.EstimatedValue, o.Permit.Source.Market.Name, o.Permit.IssuedDate))
            .ToListAsync(ct);

        if (leads.Count == 0)
        {
            // Nothing was sent, so nothing is recorded as sent: the request stays due and goes
            // out on the first sweep that finds leads, not a week after it.
            logger.LogInformation(
                "No sample leads for request {SampleLeadRequestId} in market {MarketSlug}; nothing sent, trying again next sweep",
                request.Id, request.MarketSlug);
            return;
        }

        var unsubscribeUrl = unsubscribe.BuildUrl(UnsubscribeTokens.SampleKind, request.Id);
        await email.SendAsync(new EmailMessage(
            request.Email,
            DigestEmailBuilder.SampleSubject(leads.Count, leads[0].MarketName),
            DigestEmailBuilder.BuildSampleHtml(leads[0].MarketName, leads, options.Value.WebOrigin, unsubscribeUrl),
            SampleIdempotencyKey(request.Id, scheduledInstant),
            unsubscribeUrl), ct);

        request.LastSentAt = nowUtc;
        await db.SaveChangesAsync(CancellationToken.None);
    }
}
