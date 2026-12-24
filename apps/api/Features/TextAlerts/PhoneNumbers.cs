using System.Security.Cryptography;
using System.Text;

namespace PermitTorch.Api.Features.TextAlerts;

/// <summary>A user's own mobile number: read as typed, kept in E.164 form, shown masked.</summary>
public static class PhoneNumbers
{
    /// <summary>"(713) 555-0142", "713.555.0142" or "+1 713 555 0142" as "+17135550142"; null for
    /// anything that is not a US number. Area code and exchange each start 2 to 9.</summary>
    public static string? Normalize(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed) || typed.Length > 32) return null;
        if (typed.Any(c => !char.IsAsciiDigit(c) && " ()-.+".IndexOf(c) < 0)) return null;
        var digits = new string(typed.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 11 && digits[0] == '1') digits = digits[1..];
        if (digits.Length != 10 || digits[0] < '2' || digits[3] < '2') return null;
        return "+1" + digits;
    }

    /// <summary>All but the last four digits hidden: "(•••) •••-0142".</summary>
    public static string Mask(string e164) => $"(•••) •••-{e164[^4..]}";

    /// <summary>"+18335550100" as "(833) 555-0100"; anything else (a messaging service id) as null.</summary>
    public static string? Display(string from) =>
        from.Length == 12 && from.StartsWith("+1", StringComparison.Ordinal) && from[2..].All(char.IsAsciiDigit)
            ? $"({from[2..5]}) {from[5..8]}-{from[8..]}"
            : null;

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    /// <summary>What is stored for a pending code: bound to the user, so one user's code is no use
    /// to another.</summary>
    public static string HashCode(Guid userId, string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId:N}:{code}")));
}

/// <summary>The texts that are not alerts. Plain ASCII, one segment each.</summary>
public static class TextMessages
{
    public static string Code(string code) =>
        $"PermitTorch code: {code}. It expires in 10 minutes. If you did not ask for it, ignore this text.";

    public const string Welcome =
        "PermitTorch: you are set up for roofing lead texts. Msg frequency varies. Msg & data rates may apply. Reply HELP for help, STOP to stop.";
}
