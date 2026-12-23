using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.SocialLeads;

/// <summary>One area a trade is served in: a post belongs to it when one of its place names stands
/// in the post or in its group's name. Adding an area is configuration (SocialLeads:Areas) plus
/// search queries in the trade's Apify task.</summary>
public sealed class SocialArea
{
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public List<SocialTrade> Trades { get; set; } = [];
    public List<string> Places { get; set; } = [];
}

public static class SocialAreas
{
    // Names that are also common words or other cities carry their state ("Spring TX").
    public static readonly IReadOnlyList<SocialArea> Defaults =
    [
        new()
        {
            Slug = "greater-houston-tx", Name = "Greater Houston", Trades = [SocialTrade.Roofing, SocialTrade.Fire],
            Places = ["Houston", "Katy", "Cypress TX", "Pearland", "Sugar Land", "Tomball", "Baytown", "The Woodlands",
                "Conroe", "Missouri City", "Pasadena TX", "Humble TX", "Spring TX", "Harris County", "Fort Bend",
                "Richmond TX", "Rosenberg", "Fulshear", "Stafford TX", "Bellaire TX", "Kingwood", "Atascocita", "Crosby TX",
                "Channelview", "Deer Park TX", "La Porte TX", "Webster TX", "Seabrook TX", "Alvin TX", "Manvel", "Rosharon",
                "Magnolia TX", "Porter TX", "New Caney"],
        },
        new()
        {
            Slug = "galveston-county-tx", Name = "Galveston County", Trades = [SocialTrade.Roofing, SocialTrade.Fire],
            Places = ["Galveston", "League City", "Texas City", "Friendswood", "Dickinson TX", "La Marque", "Kemah",
                "Santa Fe TX", "Hitchcock TX", "Bacliff", "San Leon", "Bayou Vista", "Jamaica Beach", "Crystal Beach"],
        },
        new()
        {
            Slug = "metro-detroit-mi", Name = "Metro Detroit", Trades = [SocialTrade.Fire],
            Places = ["Detroit", "Dearborn", "Southfield", "Royal Oak", "Ferndale", "Hamtramck", "Livonia",
                "Sterling Heights", "Warren MI", "Troy MI", "Wayne County", "Oakland County", "Macomb"],
        },
    ];

    public static IReadOnlyList<SocialArea> From(IConfiguration configuration)
    {
        var section = configuration.GetSection("SocialLeads:Areas");
        if (!section.Exists()) return Defaults;
        return (section.Get<List<SocialArea>>() ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.Slug) && !string.IsNullOrWhiteSpace(a.Name))
            .Select(a => new SocialArea
            {
                Slug = a.Slug.Trim().ToLowerInvariant(), Name = a.Name.Trim(), Trades = a.Trades.Distinct().ToList(),
                Places = a.Places.Select(p => p.Trim()).Where(p => p.Length > 0).ToList(),
            })
            .ToList();
    }
}

/// <summary>One Apify task: the trade its posts are read for and the network it reads.</summary>
public sealed record SocialLeadTask(string TaskId, SocialTrade Trade, SocialSource Source);

/// <summary>The social posts actors' Apify tasks, one per trade and network. An empty setting turns
/// that task's ingestion off.</summary>
public static class SocialLeadTasks
{
    public const string RoofingSetting = "APIFY_SOCIALLEADS_ROOFING_TASK_ID";
    public const string FireSetting = "APIFY_SOCIALLEADS_FIRE_TASK_ID";
    public const string NextdoorRoofingSetting = "APIFY_SOCIALLEADS_NEXTDOOR_ROOFING_TASK_ID";

    public static IReadOnlyList<SocialLeadTask> From(IConfiguration configuration)
    {
        var tasks = new List<SocialLeadTask>();
        void Add(string setting, SocialTrade trade, SocialSource source)
        {
            var id = configuration[setting]?.Trim();
            if (!string.IsNullOrEmpty(id) && tasks.All(t => t.TaskId != id)) tasks.Add(new SocialLeadTask(id, trade, source));
        }
        Add(RoofingSetting, SocialTrade.Roofing, SocialSource.Facebook);
        Add(FireSetting, SocialTrade.Fire, SocialSource.Facebook);
        Add(NextdoorRoofingSetting, SocialTrade.Roofing, SocialSource.Nextdoor);
        return tasks;
    }
}

/// <summary>Bound from "SocialLeadScoring". Defaults are the weights; configuration only overrides.</summary>
public sealed class SocialLeadScoringOptions
{
    public Dictionary<string, int> Weights { get; set; } = new()
    {
        [SocialSignals.Base] = 30,
        [SocialSignals.AsksForContractor] = 25,
        [SocialSignals.Urgent] = 15,
        [SocialSignals.FullReplacement] = 10,
        [SocialSignals.InsuranceClaim] = 5,
        [SocialSignals.AsksForQuote] = 5,
        [SocialSignals.CommercialProperty] = 10,
        [SocialSignals.LocalGroup] = 5,
        [SocialSignals.ManyReplies] = -15,
        [SocialSignals.OpeningAnnounced] = 15,
        [SocialSignals.ConstructionUnderway] = 20,
        [SocialSignals.FoodService] = 15,
        [SocialSignals.LargeOccupancy] = 15,
    };

    /// <summary>At this many comments a request has usually been answered many times over.</summary>
    public int ManyRepliesAt { get; set; } = 40;
}

public static class SocialSignals
{
    public const string Base = "BASE";
    public const string AsksForContractor = "ASKS_FOR_CONTRACTOR";
    public const string Urgent = "URGENT";
    public const string FullReplacement = "FULL_REPLACEMENT";
    public const string InsuranceClaim = "INSURANCE_CLAIM";
    public const string AsksForQuote = "ASKS_FOR_QUOTE";
    public const string CommercialProperty = "COMMERCIAL_PROPERTY";
    public const string LocalGroup = "LOCAL_GROUP";
    public const string ManyReplies = "MANY_REPLIES";
    public const string OpeningAnnounced = "OPENING_ANNOUNCED";
    public const string ConstructionUnderway = "CONSTRUCTION_UNDERWAY";
    public const string FoodService = "FOOD_SERVICE";
    public const string LargeOccupancy = "LARGE_OCCUPANCY";
}

/// <summary>How long a post is kept. A request goes stale in days, and a post about a person is not
/// held longer than it is useful.</summary>
public static class SocialLeadRetention
{
    public const int DefaultDays = 60;
    public static int Days(IConfiguration configuration) =>
        Math.Clamp(configuration.GetValue<int?>("SocialLeads:RetentionDays") ?? DefaultDays, 7, 365);
}
