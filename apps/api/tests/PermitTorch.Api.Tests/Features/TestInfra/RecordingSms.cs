using PermitTorch.Api.Infrastructure.Sms;

namespace PermitTorch.Api.Tests.Features.TestInfra;

/// <summary>An ISmsSender that keeps what it is asked to send. <see cref="Fail"/> may return an
/// exception to throw for a number, to stand in for a provider refusal.</summary>
public sealed class RecordingSms : ISmsSender
{
    public const string AuthToken = "twilio_test_token";
    public readonly List<(string To, string Body)> Sent = [];
    public Func<string, Exception?>? Fail { get; set; }
    public bool Configured { get; set; } = true;

    public Task SendAsync(string to, string body, CancellationToken ct)
    {
        if (Fail?.Invoke(to) is { } exception) throw exception;
        lock (Sent) Sent.Add((to, body));
        return Task.CompletedTask;
    }

    /// <summary>The 6-digit code in the last confirmation text sent to a number.</summary>
    public string CodeFor(string to)
    {
        lock (Sent)
            return System.Text.RegularExpressions.Regex.Match(Sent.Last(m => m.To == to && m.Body.Contains("code:")).Body, @"\d{6}").Value;
    }
}
