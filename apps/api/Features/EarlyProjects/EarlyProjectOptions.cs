namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>Bound from "EarlyProjectScoring". Defaults are the shipped weights, so configuration
/// only needs to override.</summary>
public sealed class EarlyProjectScoringOptions
{
    public Dictionary<string, int> Weights { get; set; } = new()
    {
        [EarlyProjectSignals.Base] = 20,
        [EarlyProjectSignals.NewConstruction] = 25,
        [EarlyProjectSignals.ChangeOfUse] = 20,
        [EarlyProjectSignals.BuildOut] = 15,
        [EarlyProjectSignals.Addition] = 10,
        [EarlyProjectSignals.SitePlan] = 20,
        [EarlyProjectSignals.PlannedDevelopment] = 15,
        [EarlyProjectSignals.SpecialLandUse] = 10,
        [EarlyProjectSignals.Rezoning] = 5,
        [EarlyProjectSignals.MultiUnitHousing] = 15,
        [EarlyProjectSignals.AssemblyOrInstitutional] = 15,
        [EarlyProjectSignals.CommercialOrIndustrial] = 10,
        [EarlyProjectSignals.LargeProject] = 10,
        [EarlyProjectSignals.Fresh] = 10,
        [EarlyProjectSignals.UpcomingMeeting] = 10,
        [EarlyProjectSignals.PartyNamed] = 5,
        [EarlyProjectSignals.TradeContractorNamed] = 10,
        [EarlyProjectSignals.FirePermitAtAddress] = -15,
        [EarlyProjectSignals.HousingAwarded] = 25,
        [EarlyProjectSignals.HousingApplied] = 10,
        [EarlyProjectSignals.SingleFamily] = -30,
        [EarlyProjectSignals.MinorWork] = -30,
        [EarlyProjectSignals.Stale] = -20,
    };

    /// <summary>A filing or status change this recent counts as fresh.</summary>
    public int FreshDays { get; set; } = 14;
    /// <summary>No date on the record for this long loses points.</summary>
    public int StaleAfterDays { get; set; } = 120;
    /// <summary>No date on the record for this long takes the project off the list.</summary>
    public int AgedAfterDays { get; set; } = 270;
    /// <summary>The same for a project on the state's housing lists, which come out twice a year and
    /// run well ahead of the building permits. Such a project never loses points for being idle.</summary>
    public int HousingAgedAfterDays { get; set; } = 540;
    public int LargeUnits { get; set; } = 20;
    public int LargeStories { get; set; } = 3;
    public int LargeSquareFeet { get; set; } = 10_000;
}

public static class EarlyProjectSignals
{
    public const string Base = "BASE";
    public const string NewConstruction = "NEW_CONSTRUCTION";
    public const string ChangeOfUse = "CHANGE_OF_USE";
    public const string BuildOut = "BUILD_OUT";
    public const string Addition = "ADDITION";
    public const string SitePlan = "SITE_PLAN";
    public const string PlannedDevelopment = "PLANNED_DEVELOPMENT";
    public const string SpecialLandUse = "SPECIAL_LAND_USE";
    public const string Rezoning = "REZONING";
    public const string MultiUnitHousing = "MULTI_UNIT_HOUSING";
    public const string AssemblyOrInstitutional = "ASSEMBLY_OR_INSTITUTIONAL";
    public const string CommercialOrIndustrial = "COMMERCIAL_OR_INDUSTRIAL";
    public const string LargeProject = "LARGE_PROJECT";
    public const string Fresh = "FRESH";
    public const string UpcomingMeeting = "UPCOMING_MEETING";
    public const string PartyNamed = "PARTY_NAMED";
    public const string TradeContractorNamed = "TRADE_CONTRACTOR_NAMED";
    public const string FirePermitAtAddress = "FIRE_PERMIT_AT_ADDRESS";
    public const string HousingAwarded = "HOUSING_AWARDED";
    public const string HousingApplied = "HOUSING_APPLIED";
    public const string SingleFamily = "SINGLE_FAMILY";
    public const string MinorWork = "MINOR_WORK";
    public const string Stale = "STALE";
}
