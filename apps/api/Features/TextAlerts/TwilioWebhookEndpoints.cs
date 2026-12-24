using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Features.Shared;
using PermitTorch.Api.Infrastructure.Sms;

namespace PermitTorch.Api.Features.TextAlerts;

/// <summary>POST /api/webhooks/twilio/sms: Twilio calls this when someone replies to a text.
/// STOP (and its synonyms) ends texts to that number at once; START brings them back. The
/// carrier's own STOP handling answers the person; this keeps our record in step. The signature
/// is checked before anything is read.</summary>
public static class TwilioWebhookEndpoints
{
    public const string Path = "/api/webhooks/twilio/sms";
    private static readonly string[] Stop = ["STOP", "STOPALL", "UNSUBSCRIBE", "CANCEL", "END", "QUIT", "REVOKE", "OPTOUT"];
    private static readonly string[] Start = ["START", "UNSTOP", "YES"];

    public static IEndpointRouteBuilder MapTwilioWebhookEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Path, Handle).DisableAntiforgery();
        return endpoints;
    }

    /// <summary>True for a stop word, false for a start word, null for anything else.</summary>
    public static bool? OptOut(string? optOutType, string? body)
    {
        var word = (string.IsNullOrWhiteSpace(optOutType) ? body : optOutType)?.Trim().ToUpperInvariant() ?? "";
        if (Stop.Contains(word)) return true;
        return Start.Contains(word) ? false : null;
    }

    private static async Task<IResult> Handle(HttpRequest request, AppDbContext db, IOptions<SmsOptions> sms,
        IOptions<EmailOptions> email, ILoggerFactory loggers, CancellationToken ct)
    {
        var logger = loggers.CreateLogger("TwilioWebhook");
        // Fail closed: with no auth token there is nothing to check a signature against.
        if (!sms.Value.Configured) return ApiErrors.Unavailable("Text messages are not configured");
        if (!request.HasFormContentType) return ApiErrors.BadRequest("Expected a form post");

        var form = await request.ReadFormAsync(ct);
        var fields = form.Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value.ToString())).ToList();
        // Twilio signs the public address it called, which the proxy in front of this app rewrites.
        var url = email.Value.ApiPublicUrl.TrimEnd('/') + request.Path + request.QueryString;
        if (!TwilioSignature.IsValid(sms.Value.AuthToken, url, fields, request.Headers["X-Twilio-Signature"].ToString()))
        {
            logger.LogWarning("Rejected Twilio webhook with a missing or invalid signature");
            return ApiErrors.Forbidden("Invalid Twilio signature");
        }

        var from = form["From"].ToString();
        if (OptOut(form["OptOutType"].ToString(), form["Body"].ToString()) is { } stopped && from.Length > 0)
        {
            var now = DateTime.UtcNow;
            var phones = await db.UserPhones.Where(p => p.Phone == from).ToListAsync(ct);
            foreach (var phone in phones)
            {
                phone.OptedOutAt = stopped ? now : null;
                phone.UpdatedAt = now;
            }
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Text {Change} recorded for {Count} account(s)", stopped ? "stop" : "start", phones.Count);
        }
        return Results.Content("<Response/>", "text/xml");
    }
}
