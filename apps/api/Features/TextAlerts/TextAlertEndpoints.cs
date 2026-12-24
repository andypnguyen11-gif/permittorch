using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Account;
using PermitTorch.Api.Features.Auth;
using PermitTorch.Api.Features.Shared;
using PermitTorch.Api.Infrastructure.Sms;

namespace PermitTorch.Api.Features.TextAlerts;

/// <summary>Available: text messages are switched on for this deployment. Phone is masked.
/// From: the number texts come from, when it is a plain number.</summary>
public sealed record TextPhoneDto(bool Available, string? Phone, bool Verified, bool OptedOut, string? From);

/// <summary>Consent must be true: the user ticked the box beside the text-message terms.</summary>
public sealed record SetTextPhoneRequest(string? Phone, bool? Consent);

public sealed record VerifyTextPhoneRequest(string? Code);

/// <summary>/api/text-alerts/phone: a signed-in user's own mobile number for text alerts. It is
/// used only after the user enters the code texted to it. Logs carry user ids, never numbers.</summary>
public static class TextAlertEndpoints
{
    public const int CodesPerHour = 3;
    public const int MaxAttempts = 5;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CodeWindow = TimeSpan.FromHours(1);

    public static IEndpointRouteBuilder MapTextAlertEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/text-alerts/phone").RequireAuthorization("User")
            .AddEndpointFilter<TermsAcceptedFilter>();
        group.MapGet("", Get);
        group.MapPut("", Put);
        group.MapPost("/verify", Verify);
        group.MapDelete("", Delete);
        return endpoints;
    }

    private static TextPhoneDto Dto(UserPhone? phone, ISmsSender sms, SmsOptions options) => new(
        sms.Configured,
        phone is null ? null : PhoneNumbers.Mask(phone.Phone),
        phone?.VerifiedAt is not null,
        phone?.OptedOutAt is not null,
        sms.Configured ? PhoneNumbers.Display(options.From) : null);

    private static async Task<IResult> Get(HttpContext http, AppDbContext db, CurrentUserService currentUser,
        ISmsSender sms, IOptions<SmsOptions> options, CancellationToken ct)
    {
        var user = await currentUser.RequireAsync(http.User, ct);
        var phone = await db.UserPhones.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        return Results.Ok(Dto(phone, sms, options.Value));
    }

    private static async Task<IResult> Put(SetTextPhoneRequest body, HttpContext http, AppDbContext db,
        CurrentUserService currentUser, ISmsSender sms, IOptions<SmsOptions> options, ILoggerFactory loggers,
        CancellationToken ct)
    {
        if (!sms.Configured) return ApiErrors.Unavailable("Text alerts are not available yet");
        if (body.Consent != true) return ApiErrors.BadRequest("consent is required");
        if (PhoneNumbers.Normalize(body.Phone) is not { } number)
            return ApiErrors.BadRequest("Enter a 10-digit US mobile number");

        var user = await currentUser.RequireAsync(http.User, ct);
        var now = DateTime.UtcNow;
        var phone = await db.UserPhones.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (phone is not null && phone.Phone == number && phone.VerifiedAt is not null)
            return Results.Ok(Dto(phone, sms, options.Value));

        if (phone is null)
        {
            phone = new UserPhone { Id = Guid.NewGuid(), UserId = user.Id, Phone = number };
            db.UserPhones.Add(phone);
        }
        if (phone.CodeWindowStartedAt is not { } started || now - started >= CodeWindow)
        {
            phone.CodeWindowStartedAt = now;
            phone.CodesInWindow = 0;
        }
        if (phone.CodesInWindow >= CodesPerHour)
            return ApiErrors.TooManyRequests("Too many codes. Try again in an hour.");

        if (phone.Phone != number)
        {
            // A different number has agreed to nothing and has stopped nothing: texts wait for its code.
            phone.Phone = number;
            phone.OptedOutAt = null;
            await TurnTextsOffAsync(db, user.Id, now, ct);
        }
        var code = PhoneNumbers.NewCode();
        phone.VerifiedAt = null;
        phone.ConsentAt = now;
        phone.CodeHash = PhoneNumbers.HashCode(user.Id, code);
        phone.CodeExpiresAt = now + CodeLifetime;
        phone.CodeAttempts = 0;
        phone.CodesInWindow++;
        phone.UpdatedAt = now;
        await db.SaveChangesAsync(ct);   // before the send, so a failed send still counts against the limit

        try
        {
            await sms.SendAsync(number, TextMessages.Code(code), ct);
        }
        catch (SmsSendException exception)
        {
            loggers.CreateLogger("TextAlerts").LogWarning(
                "Confirmation code not sent for user {UserId}: provider code {Code}", user.Id, exception.ProviderCode);
            if (exception.OptedOut)
                return ApiErrors.Conflict("That number has replied STOP. Text START to our number, then try again.");
            return exception.BadNumber
                ? ApiErrors.BadRequest("We could not text that number. Check it is a US mobile number.")
                : ApiErrors.Unavailable("We could not send the code just now. Try again in a few minutes.");
        }
        return Results.Ok(Dto(phone, sms, options.Value));
    }

    private static async Task<IResult> Verify(VerifyTextPhoneRequest body, HttpContext http, AppDbContext db,
        CurrentUserService currentUser, ISmsSender sms, IOptions<SmsOptions> options, ILoggerFactory loggers,
        CancellationToken ct)
    {
        var code = body.Code?.Trim() ?? "";
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) return ApiErrors.BadRequest("Enter the 6-digit code");

        var user = await currentUser.RequireAsync(http.User, ct);
        var now = DateTime.UtcNow;
        var phone = await db.UserPhones.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (phone is null) return ApiErrors.BadRequest("Add a mobile number first");
        if (phone.VerifiedAt is not null) return Results.Ok(Dto(phone, sms, options.Value));
        if (phone.CodeHash is null || phone.CodeExpiresAt is not { } expires || expires <= now)
            return ApiErrors.BadRequest("That code has expired. Ask for a new one.");
        if (phone.CodeAttempts >= MaxAttempts)
            return ApiErrors.TooManyRequests("Too many tries. Ask for a new code.");

        var matches = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(PhoneNumbers.HashCode(user.Id, code)), Encoding.UTF8.GetBytes(phone.CodeHash));
        if (!matches)
        {
            phone.CodeAttempts++;
            await db.SaveChangesAsync(ct);
            return ApiErrors.BadRequest("That code is not right");
        }
        phone.VerifiedAt = now;
        phone.CodeHash = null;
        phone.CodeExpiresAt = null;
        phone.CodeAttempts = 0;
        phone.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        try
        {
            await sms.SendAsync(phone.Phone, TextMessages.Welcome, ct);
        }
        catch (Exception exception) when (exception is SmsSendException or HttpRequestException)
        {
            // The number is confirmed either way; the welcome is a courtesy.
            loggers.CreateLogger("TextAlerts").LogWarning("Welcome text not sent for user {UserId}", user.Id);
        }
        return Results.Ok(Dto(phone, sms, options.Value));
    }

    private static async Task<IResult> Delete(HttpContext http, AppDbContext db, CurrentUserService currentUser,
        ISmsSender sms, IOptions<SmsOptions> options, CancellationToken ct)
    {
        var user = await currentUser.RequireAsync(http.User, ct);
        var phone = await db.UserPhones.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (phone is not null) db.UserPhones.Remove(phone);
        await TurnTextsOffAsync(db, user.Id, DateTime.UtcNow, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Dto(null, sms, options.Value));
    }

    /// <summary>Marks every alert of this user as not texted. Saved by the caller.</summary>
    private static async Task TurnTextsOffAsync(AppDbContext db, Guid userId, DateTime now, CancellationToken ct)
    {
        var alert = await db.RoofAlertPreferences.FirstOrDefaultAsync(p => p.UserId == userId && p.Text, ct);
        if (alert is null) return;
        alert.Text = false;
        alert.UpdatedAt = now;
    }
}
