using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PermitTorch.Api.Infrastructure.Sms;

/// <summary>Twilio Programmable Messaging: POST /2010-04-01/Accounts/{sid}/Messages.json with
/// basic auth (TWILIO_ACCOUNT_SID, TWILIO_AUTH_TOKEN). Errors carry Twilio's code and never the
/// number or the message.</summary>
public sealed class TwilioSmsClient(HttpClient http, IOptions<SmsOptions> options) : ISmsSender
{
    private const int Unsubscribed = 21610;
    private static readonly int[] BadNumbers = [21211, 21214, 21217, 21407, 21408, 21612, 21614];

    public bool Configured => options.Value.Configured;

    public async Task SendAsync(string to, string body, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.Configured) throw new SmsSendException("Text messages are not configured");
        var form = new Dictionary<string, string> { ["To"] = to, ["Body"] = body };
        form[o.From.StartsWith("MG", StringComparison.Ordinal) ? "MessagingServiceSid" : "From"] = o.From;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(o.AccountSid)}/Messages.json")
        {
            Content = new FormUrlEncodedContent(form),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.AccountSid}:{o.AuthToken}")));
        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return;

        int? code = null;
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (json.RootElement.TryGetProperty("code", out var value) && value.TryGetInt32(out var parsed)) code = parsed;
        }
        catch (JsonException)
        {
            // not a Twilio error body: the status alone is reported
        }
        throw new SmsSendException($"Twilio refused the message: HTTP {(int)response.StatusCode}, code {code?.ToString() ?? "none"}",
            code, optedOut: code == Unsubscribed, badNumber: code is { } c && BadNumbers.Contains(c));
    }
}

/// <summary>Twilio signs each webhook: base64 HMAC-SHA1, keyed with the auth token, over the full
/// URL followed by every POST field name and value, fields sorted by name.</summary>
public static class TwilioSignature
{
    public static string Compute(string authToken, string url, IEnumerable<KeyValuePair<string, string>> form)
    {
        var data = new StringBuilder(url);
        foreach (var (key, value) in form.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            data.Append(key).Append(value);
        return Convert.ToBase64String(HMACSHA1.HashData(Encoding.UTF8.GetBytes(authToken), Encoding.UTF8.GetBytes(data.ToString())));
    }

    public static bool IsValid(string authToken, string url, IEnumerable<KeyValuePair<string, string>> form, string? signature)
    {
        if (string.IsNullOrEmpty(authToken) || string.IsNullOrEmpty(signature)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Compute(authToken, url, form)), Encoding.UTF8.GetBytes(signature));
    }
}
