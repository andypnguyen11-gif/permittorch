namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>One roof-leads market: the homes whose county (or, where the row has none, city) is listed.
/// Adding an area is configuration (RoofLeads:Markets) plus a task for its source.</summary>
public sealed class RoofMarket
{
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Counties { get; set; } = [];
    public List<string> Cities { get; set; } = [];
}

public static class RoofLeadMarkets
{
    public static readonly IReadOnlyList<RoofMarket> Defaults =
    [
        new() { Slug = "houston-tx", Name = "Houston & Harris County", Counties = ["HARRIS"], Cities = ["HOUSTON"] },
        new() { Slug = "galveston-tx", Name = "Galveston County", Counties = ["GALVESTON"], Cities = ["GALVESTON"] },
    ];

    public static IReadOnlyList<RoofMarket> From(IConfiguration configuration)
    {
        var section = configuration.GetSection("RoofLeads:Markets");
        if (!section.Exists()) return Defaults;
        var markets = section.Get<List<RoofMarket>>() ?? [];
        return markets
            .Where(m => !string.IsNullOrWhiteSpace(m.Slug) && !string.IsNullOrWhiteSpace(m.Name))
            .Select(m => new RoofMarket
            {
                Slug = m.Slug.Trim().ToLowerInvariant(), Name = m.Name.Trim(),
                Counties = m.Counties.Select(Upper).Where(c => c.Length > 0).ToList(),
                Cities = m.Cities.Select(Upper).Where(c => c.Length > 0).ToList(),
            })
            .ToList();
    }

    /// <summary>The market a row belongs to: by its county, else by its city (Houston's permits
    /// carry no county). Null when no market covers it; such a row is not stored.</summary>
    public static string? Resolve(IReadOnlyList<RoofMarket> markets, string? county, string? city)
    {
        var c = Upper(county);
        if (c.Length > 0)
            return markets.FirstOrDefault(m => m.Counties.Contains(c, StringComparer.Ordinal))?.Slug;
        var town = Upper(city);
        return town.Length == 0 ? null : markets.FirstOrDefault(m => m.Cities.Contains(town, StringComparer.Ordinal))?.Slug;
    }

    private static string Upper(string? value) => value?.Trim().ToUpperInvariant() ?? "";
}

/// <summary>The roofing actors' Apify tasks. All three share one row shape; an empty setting turns
/// that source off.</summary>
public static class RoofLeadTasks
{
    public const string TdiSetting = "APIFY_ROOFLEADS_TDI_TASK_ID";
    public const string HoustonSetting = "APIFY_ROOFLEADS_HOUSTON_TASK_ID";
    public const string HcadSetting = "APIFY_ROOFLEADS_HCAD_TASK_ID";
    public static readonly string[] Settings = [TdiSetting, HoustonSetting, HcadSetting];

    public static IReadOnlyList<string> From(IConfiguration configuration) =>
        Settings.Select(s => configuration[s]?.Trim())
            .Where(id => !string.IsNullOrEmpty(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
}

/// <summary>Who may open roof leads: PermitTorch staff, everyone during the free pilot, and the
/// accounts listed in RoofLeads:AllowedEmails (comma-separated). Checked on every request.</summary>
public static class RoofLeadAccess
{
    public static bool IsAllowed(Data.AppUser user, bool freeForAll, IConfiguration configuration)
    {
        if (user.Role == Data.UserRole.SuperAdmin || freeForAll) return true;
        var allowed = configuration["RoofLeads:AllowedEmails"];
        if (string.IsNullOrWhiteSpace(allowed)) return false;
        return allowed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(user.Email, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>Bound from "RoofLeadScoring". Defaults are the weights; configuration only overrides.</summary>
public sealed class RoofLeadScoringOptions
{
    public Dictionary<string, int> Weights { get; set; } = new()
    {
        [RoofSignals.Base] = 20,
        [RoofSignals.RoofAge20Plus] = 40,
        [RoofSignals.RoofAge15To19] = 25,
        [RoofSignals.DocumentedDate] = 15,
        [RoofSignals.YearBuiltOnly] = 5,
        [RoofSignals.NeighborReroof] = 15,
        [RoofSignals.RecentEntireReroof] = -60,
        [RoofSignals.NoRecordsArea] = -15,
        [RoofSignals.NewerPartialReroof] = -5,
    };

    public int NeighborDays { get; set; } = 90;
    public int RecentReroofYears { get; set; } = 10;
}

public static class RoofSignals
{
    public const string Base = "BASE";
    public const string RoofAge20Plus = "ROOF_AGE_20_PLUS";
    public const string RoofAge15To19 = "ROOF_AGE_15_19";
    public const string DocumentedDate = "DOCUMENTED_DATE";
    public const string YearBuiltOnly = "YEAR_BUILT_ONLY";
    public const string NeighborReroof = "NEIGHBOR_REROOF";
    public const string RecentEntireReroof = "RECENT_ENTIRE_REROOF";
    public const string NoRecordsArea = "NO_RECORDS_AREA";
    public const string NewerPartialReroof = "NEWER_PARTIAL_REROOF";
}
