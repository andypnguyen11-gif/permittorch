namespace PermitTorch.Api.Infrastructure.Sms;

public sealed class SmsOptions
{
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";
    /// <summary>The sending number in E.164 form, or a Messaging Service SID (starts "MG").</summary>
    public string From { get; set; } = "";
    /// <summary>Alert texts go out only between these local hours; a confirmation code any time.</summary>
    public string TimeZone { get; set; } = "America/Chicago";
    public int SendFromHour { get; set; } = 8;
    public int SendUntilHour { get; set; } = 20;

    public bool Configured => AccountSid.Length > 0 && AuthToken.Length > 0 && From.Length > 0;
}

/// <summary>The provider refused a text. <see cref="OptedOut"/>: the number has replied STOP.
/// <see cref="BadNumber"/>: the number cannot receive texts.</summary>
public sealed class SmsSendException(string message, int? providerCode = null, bool optedOut = false, bool badNumber = false)
    : Exception(message)
{
    public int? ProviderCode { get; } = providerCode;
    public bool OptedOut { get; } = optedOut;
    public bool BadNumber { get; } = badNumber;
}

/// <summary>Sends one text message. Provider code stays behind this, in Infrastructure.</summary>
public interface ISmsSender
{
    /// <summary>False until the provider's credentials and sending number are set: nothing is
    /// offered or sent.</summary>
    bool Configured { get; }
    Task SendAsync(string to, string body, CancellationToken ct);
}

/// <summary>Whether alert texts may go out at an instant: inside the local daytime window.</summary>
public static class SmsHours
{
    public static bool IsOpen(DateTime nowUtc, SmsOptions options)
    {
        var hour = Local(nowUtc, options.TimeZone).Hour;
        return hour >= options.SendFromHour && hour < options.SendUntilHour;
    }

    private static DateTime Local(DateTime nowUtc, string timeZone)
    {
        try
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc),
                TimeZoneInfo.FindSystemTimeZoneById(timeZone));
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return nowUtc.AddHours(-6);   // no zone data on this host: US Central standard time
        }
    }
}
