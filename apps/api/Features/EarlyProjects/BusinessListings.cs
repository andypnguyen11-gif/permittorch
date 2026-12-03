using System.Text.RegularExpressions;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>A public business listing that matches a company name printed on a record. It is
/// what the directory publishes for a business of that name near the project: it may be a
/// different business, and the web says so. Never stored (the directory's terms forbid it).</summary>
public sealed record BusinessListing(string Name, string? Address, string? Phone, string? Website, string? MapsUrl);

/// <summary>A directory of businesses' own public listings. Used for company names only, on a
/// subscriber's request (owner decision, 2026-12-02): never for a person's name.</summary>
public interface IBusinessDirectory
{
    /// <summary>False when no directory is configured: the web then offers no lookup.</summary>
    bool Enabled { get; }

    Task<IReadOnlyList<BusinessListing>> SearchAsync(string name, string? city, string? state,
        double? latitude, double? longitude, CancellationToken ct);
}

public static partial class BusinessNames
{
    /// <summary>True when the name reads as a company or institution, not a person. A name that
    /// could be a person ("GLUCK, ALAN", "Jane Smith", "Smith Family Trust") is never looked up.</summary>
    public static bool LooksLikeBusiness(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) return false;
        if (PersonalHolding().IsMatch(name)) return false;
        return BusinessWord().IsMatch(name);
    }

    [GeneratedRegex(@"\b(?:trust|trustee|estate of|revocable|living)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PersonalHolding();

    [GeneratedRegex(@"(?:\b(?:l\.?l\.?c|inc|incorporated|corp|corporation|co|company|ltd|l\.?l\.?p|l\.?p|p\.?l\.?l\.?c|p\.?c|group|holdings?|properties|investments?|enterprises?|partners|associates|architects?|architecture|engineers?|engineering|construction|contractors?|contracting|builders?|electric|electrical|plumbing|heating|cooling|mechanical|hvac|services?|development|developers?|realty|management|church|ministries|bank|schools?|university|college|hospital|health|authority|foundation|center|centre|restaurant|market|hotel|motors?|industries|solutions|systems|signs?|design|studio|homes|apartments|city of|county of)\b|\w&\w)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BusinessWord();
}

/// <summary>A daily ceiling on paid directory lookups, across all users. Held in memory: a
/// restart resets it, which only ever allows a few more.</summary>
public sealed class BusinessLookupBudget(int dailyLimit, TimeProvider clock)
{
    /// <summary>30 a day is at most 930 a month: inside the directory's 1,000 free requests.</summary>
    public const int DefaultDailyLimit = 30;

    private readonly object _gate = new();
    private DateOnly _day;
    private int _used;

    public bool TrySpend()
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        lock (_gate)
        {
            if (today != _day) { _day = today; _used = 0; }
            if (_used >= dailyLimit) return false;
            _used++;
            return true;
        }
    }
}
