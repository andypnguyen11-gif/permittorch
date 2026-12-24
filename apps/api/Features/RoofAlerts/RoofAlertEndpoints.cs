using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Account;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Features.Shared;
using PermitTorch.Api.Infrastructure.Sms;

namespace PermitTorch.Api.Features.RoofAlerts;

/// <summary>HomesAvailable: whether roof leads are open to this account, so homes can be alerted on.
/// Text: the same leads also go to the user's confirmed mobile number as a text message.</summary>
public sealed record RoofAlertDto(RoofAlertFrequency Frequency, bool Posts, bool Homes, IReadOnlyList<string> Zips,
    bool HomesAvailable, bool Text = false);

/// <summary>Frequency is nullable so `{}` is a 400. Posts, Homes, Zips and Text left out keep what is saved.</summary>
public sealed record UpdateRoofAlertRequest(RoofAlertFrequency? Frequency, bool? Posts = null, bool? Homes = null,
    string?[]? Zips = null, bool? Text = null);

/// <summary>/api/roof-alerts: a signed-in user's own roofing alert, by email, by text or both.</summary>
public static class RoofAlertEndpoints
{
    public const int MaxZips = 25;
    private static readonly Regex Zip5 = new(@"^\d{5}$", RegexOptions.CultureInvariant);

    public static IEndpointRouteBuilder MapRoofAlertEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/roof-alerts").RequireAuthorization("User")
            .AddEndpointFilter<TermsAcceptedFilter>();
        group.MapGet("", Get);
        group.MapPut("", Put);
        return endpoints;
    }

    private static async Task<IResult> Get(HttpContext http, AppDbContext db, CurrentUserService currentUser,
        EntitlementService entitlements, IConfiguration configuration, CancellationToken ct)
    {
        var user = await currentUser.RequireAsync(http.User, ct);
        var homesAvailable = RoofLeadAccess.IsAllowed(user, entitlements.FreeForAll, configuration);
        var saved = await db.RoofAlertPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        return Results.Ok(saved is null
            ? new RoofAlertDto(RoofAlertFrequency.None, true, homesAvailable, [], homesAvailable)
            : new RoofAlertDto(saved.Frequency, saved.Posts, saved.Homes && homesAvailable, saved.Zips.Order().ToList(),
                homesAvailable, saved.Text));
    }

    private static async Task<IResult> Put(UpdateRoofAlertRequest body, HttpContext http, AppDbContext db,
        CurrentUserService currentUser, EntitlementService entitlements, IConfiguration configuration, ISmsSender sms,
        CancellationToken ct)
    {
        if (body.Frequency is not { } frequency) return ApiErrors.BadRequest("frequency is required");
        if (!Enum.IsDefined(frequency)) return ApiErrors.BadRequest("frequency must be NONE, AS_FOUND, DAILY or WEEKLY");
        List<string>? zips = null;
        if (body.Zips is { } raw)
        {
            if (raw.Any(z => z is null)) return ApiErrors.BadRequest("zips must not contain null entries");
            zips = raw.Select(z => z!.Trim()).Distinct(StringComparer.Ordinal).Order().ToList();
            if (zips.Any(z => !Zip5.IsMatch(z))) return ApiErrors.BadRequest("each zip must be 5 digits");
            if (zips.Count > MaxZips) return ApiErrors.BadRequest($"at most {MaxZips} zips");
        }

        var user = await currentUser.RequireAsync(http.User, ct);
        var homesAvailable = RoofLeadAccess.IsAllowed(user, entitlements.FreeForAll, configuration);
        if (body.Homes == true && !homesAvailable) return ApiErrors.Forbidden("Roof leads are not open to this account");

        if (body.Text == true)
        {
            // A text goes only to a number its owner has confirmed and has not stopped.
            if (!sms.Configured) return ApiErrors.Conflict("Text alerts are not available yet");
            var phone = await db.UserPhones.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
            if (phone?.VerifiedAt is null) return ApiErrors.Conflict("Add and confirm a mobile number first");
            if (phone.OptedOutAt is not null) return ApiErrors.Conflict("That number has replied STOP. Text START to our number first.");
        }

        var now = DateTime.UtcNow;
        var preference = await db.RoofAlertPreferences.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (preference is null)
        {
            preference = new RoofAlertPreference { Id = Guid.NewGuid(), UserId = user.Id, Posts = true, Homes = homesAvailable };
            db.RoofAlertPreferences.Add(preference);
        }
        var posts = body.Posts ?? preference.Posts;
        var homes = (body.Homes ?? preference.Homes) && homesAvailable;
        var text = body.Text ?? preference.Text;
        if ((frequency != RoofAlertFrequency.None || text) && !posts && !homes)
            return ApiErrors.BadRequest("choose posts, homes or both");

        // Switched on: start from now, so the first alert is not a backlog of everything on the list.
        if (frequency != RoofAlertFrequency.None && (preference.Frequency == RoofAlertFrequency.None || preference.LastSentAt is null))
            preference.LastSentAt = RoofAlertService.Baseline(now);
        if (text && (!preference.Text || preference.TextLastSentAt is null))
            preference.TextLastSentAt = RoofAlertService.Baseline(now);
        preference.Text = text;
        preference.Frequency = frequency;
        preference.Posts = posts;
        preference.Homes = homes;
        if (zips is not null) preference.Zips = zips;
        preference.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new RoofAlertDto(preference.Frequency, preference.Posts, preference.Homes,
            preference.Zips, homesAvailable, preference.Text));
    }
}
