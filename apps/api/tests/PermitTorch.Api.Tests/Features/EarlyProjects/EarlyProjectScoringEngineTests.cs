using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

public class EarlyProjectScoringEngineTests
{
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly EarlyProjectScoringEngine Engine = new(new EarlyProjectScoringOptions());

    private static EarlyProject Application(string description, string? propertyUse = null, DateOnly? filedOn = null,
        EarlyProjectCaseType caseType = EarlyProjectCaseType.Other, string parties = "[]") => new()
    {
        Id = Guid.NewGuid(), Kind = EarlyProjectKind.BuildingApplication, CaseType = caseType,
        Title = description.Length > 60 ? description[..60] : description, Description = description,
        PropertyUse = propertyUse, Status = "Routed for Electronic Review",
        FiledOn = filedOn ?? Today.AddDays(-1), StatusOn = filedOn ?? Today.AddDays(-1),
        ActivityOn = filedOn ?? Today.AddDays(-1), Parties = parties,
    };

    private static EarlyProject Case(string description, EarlyProjectCaseType caseType, DateOnly? meetingOn = null,
        string parties = "[]") => new()
    {
        Id = Guid.NewGuid(), Kind = EarlyProjectKind.PlanningCase, CaseType = caseType,
        Title = description.Length > 60 ? description[..60] : description, Description = description,
        MeetingOn = meetingOn ?? Today.AddDays(6), MeetingBody = "Planning Commission",
        ActivityOn = meetingOn ?? Today.AddDays(6), Parties = parties,
    };

    private static string[] Types(EarlyProjectScore score) => score.Signals.Select(s => s.SignalType).ToArray();

    [Fact]
    public void Score_is_the_sum_of_its_signals_and_every_signal_has_a_description()
    {
        var score = Engine.Score(Application("Change of Use to Restaurant & interior alterations to Code per plans."), Today);

        Assert.Equal(Math.Clamp(score.Signals.Sum(s => s.Weight), 0, 100), score.Score);
        Assert.All(score.Signals, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
        Assert.Contains(EarlyProjectSignals.Base, Types(score));
    }

    [Fact]
    public void A_change_of_use_to_a_restaurant_is_open_and_says_what_the_record_describes()
    {
        var score = Engine.Score(Application("Change of Use to Restaurant & interior alterations to Code per plans."), Today);

        Assert.Equal(EarlyProjectStanding.Open, score.Standing);
        Assert.Contains(EarlyProjectSignals.ChangeOfUse, Types(score));
        Assert.Contains(EarlyProjectSignals.BuildOut, Types(score));
        Assert.Contains(EarlyProjectSignals.AssemblyOrInstitutional, Types(score));
        Assert.Contains(EarlyProjectSignals.Fresh, Types(score));
        Assert.Equal(20 + 20 + 15 + 15 + 10, score.Score);
    }

    [Theory]
    [InlineData("RE-ROOF. NO STRUCTUAL CHANGES WILL BE MADE")]
    [InlineData("Remove and replace (2) 2 story bays with James Hardie 8 1/4 siding. Remove and replace EPDM roofing")]
    [InlineData("Install footer and masonry walls")]
    [InlineData("Install 12 ft illuminated wall sign")]
    public void Exterior_only_work_is_low_relevance(string description)
    {
        var score = Engine.Score(Application(description), Today);

        Assert.Equal(EarlyProjectStanding.LowRelevance, score.Standing);
        Assert.Contains(EarlyProjectSignals.MinorWork, Types(score));
    }

    [Theory]
    [InlineData("Added new bedroom and a half bathroom. Fully gutted renovation with licensed contractors")]
    [InlineData("Construct new single family dwelling with attached garage")]
    [InlineData("Interior alterations to existing two-family dwelling")]
    public void A_house_is_low_relevance_even_when_the_work_is_new_or_a_renovation(string description)
    {
        var score = Engine.Score(Application(description), Today);

        Assert.Equal(EarlyProjectStanding.LowRelevance, score.Standing);
        Assert.Contains(EarlyProjectSignals.SingleFamily, Types(score));
    }

    [Fact]
    public void The_citys_property_class_settles_a_description_that_does_not_say()
    {
        const string text = "Interior alterations to Code per plans. Subject to Field Approval.";

        var house = Engine.Score(Application(text, propertyUse: "RESIDENTIAL-IMPROVED · SINGLE FAMILY"), Today);
        var shop = Engine.Score(Application(text, propertyUse: "COMMERCIAL-IMPROVED · RETAIL STORE"), Today);
        var unknown = Engine.Score(Application(text), Today);

        Assert.Equal(EarlyProjectStanding.LowRelevance, house.Standing);
        Assert.Equal(EarlyProjectStanding.Open, shop.Standing);
        Assert.Contains(EarlyProjectSignals.CommercialOrIndustrial, Types(shop));
        // With no property class the build-out still shows, on the description alone.
        Assert.Equal(EarlyProjectStanding.Open, unknown.Standing);
    }

    [Fact]
    public void A_roof_on_a_factory_is_still_exterior_only_work()
    {
        var score = Engine.Score(Application("Exterior alteration (replacing roof) as per attached documents.",
            propertyUse: "INDUSTRIAL-IMPROVED · FACTORY"), Today);

        Assert.Equal(EarlyProjectStanding.LowRelevance, score.Standing);
        Assert.Contains(EarlyProjectSignals.MinorWork, Types(score));
    }

    [Fact]
    public void A_sign_on_a_new_restaurant_build_does_not_make_the_build_minor()
    {
        var score = Engine.Score(Application("Construct new restaurant with drive-thru and monument sign."), Today);

        Assert.Equal(EarlyProjectStanding.Open, score.Standing);
        Assert.DoesNotContain(EarlyProjectSignals.MinorWork, Types(score));
    }

    [Fact]
    public void A_record_that_says_nothing_about_the_work_is_low_relevance()
    {
        Assert.Equal(EarlyProjectStanding.LowRelevance, Engine.Score(Application("see attachment"), Today).Standing);
    }

    [Fact]
    public void A_large_multi_unit_build_scores_above_a_small_build_out()
    {
        var large = Engine.Score(Application(
            "Construct new 5 story mixed-use building with 182 units and ground floor retail to Code per plans."), Today);
        var small = Engine.Score(Application("Interior alterations for tenant build-out of office suite."), Today);

        Assert.Contains(EarlyProjectSignals.NewConstruction, Types(large));
        Assert.Contains(EarlyProjectSignals.MultiUnitHousing, Types(large));
        Assert.Contains(EarlyProjectSignals.LargeProject, Types(large));
        Assert.Contains("182 units", large.Signals.Single(s => s.SignalType == EarlyProjectSignals.LargeProject).Description);
        Assert.True(large.Score > small.Score);
    }

    [Fact]
    public void A_parcel_taxpayer_is_not_a_name_on_the_record_and_earns_no_points()
    {
        const string text = "Change of use from retail to restaurant with interior build-out";
        var bare = Engine.Score(Application(text, caseType: EarlyProjectCaseType.ChangeOfUse), Today);
        var withTaxpayer = Engine.Score(Application(text, caseType: EarlyProjectCaseType.ChangeOfUse,
            parties: """[{"role":"taxpayer","name":"TEST HOLDINGS LLC"}]"""), Today);

        Assert.DoesNotContain(EarlyProjectSignals.PartyNamed, Types(withTaxpayer));
        Assert.Equal(bare.Score, withTaxpayer.Score);
    }

    [Fact]
    public void A_contractor_on_a_trade_permit_at_the_address_raises_the_score()
    {
        const string text = "Interior alterations to existing office to Code per plans";
        var bare = Engine.Score(Application(text), Today);
        var withElectrician = Engine.Score(Application(text,
            parties: """[{"role":"contractor","name":"Test Electric Inc","note":"Electrical Permit ELE-1, issued 2026-10-06"}]"""), Today);

        var signal = Assert.Single(withElectrician.Signals, s => s.SignalType == EarlyProjectSignals.TradeContractorNamed);
        Assert.Equal(10, signal.Weight);
        Assert.DoesNotContain("Test Electric", signal.Description);
        Assert.DoesNotContain(EarlyProjectSignals.PartyNamed, Types(withElectrician));
        Assert.Equal(bare.Score + 10, withElectrician.Score);
    }

    [Fact]
    public void A_fire_alarm_permit_already_at_the_address_lowers_the_score_whoever_else_is_named()
    {
        const string text = "Interior alterations to existing office to Code per plans";
        var bare = Engine.Score(Application(text), Today);
        var withFireAlarm = Engine.Score(Application(text,
            parties: """[{"role":"contractor","name":"Test Electric Inc","note":"Electrical Permit ELE-1, issued 2026-10-06"},{"role":"contractor","name":"Test Alarm Co","note":"Fire Alarm Permit FA-2, issued 2026-11-01"}]"""), Today);

        Assert.Contains(EarlyProjectSignals.FirePermitAtAddress, Types(withFireAlarm));
        Assert.DoesNotContain(EarlyProjectSignals.TradeContractorNamed, Types(withFireAlarm));
        Assert.Equal(bare.Score - 15, withFireAlarm.Score);
        Assert.Equal(bare.Standing, withFireAlarm.Standing);
    }

    [Fact]
    public void A_new_business_moving_in_is_not_new_construction()
    {
        var score = Engine.Score(Case(
            "Administrative Site Plan Review - SPR #26-40 By: Church without walls 4075 E. Atherton Rd., Burton MI, zoned C-2 General Business, For: New Business, Church Without Walls",
            EarlyProjectCaseType.SitePlan), Today);

        Assert.DoesNotContain(EarlyProjectSignals.NewConstruction, Types(score));
        // The church is still read as an assembly occupancy, and the case stays listed.
        Assert.Contains(EarlyProjectSignals.AssemblyOrInstitutional, Types(score));
        Assert.Equal(EarlyProjectStanding.Open, score.Standing);
    }

    [Theory]
    [InlineData("Construct a new 6,090 square foot multi-tenant retail building")]
    [InlineData("Site plan approval for a new church at 100 Test Rd")]
    [InlineData("New two-story medical office building, parking and landscaping")]
    public void New_construction_is_still_read_within_one_phrase(string text)
    {
        Assert.Contains(EarlyProjectSignals.NewConstruction, Types(Engine.Score(Case(text, EarlyProjectCaseType.SitePlan), Today)));
    }

    [Fact]
    public void A_site_plan_with_an_upcoming_meeting_and_a_named_applicant()
    {
        var score = Engine.Score(Case(
            "Petition requesting site plan approval to renovate the existing office into a multi-tenant retail building at 100 Test Rd",
            EarlyProjectCaseType.SitePlan, parties: """[{"role":"applicant","name":"Test Applicant"}]"""), Today);

        Assert.Equal(EarlyProjectStanding.Open, score.Standing);
        Assert.Contains(EarlyProjectSignals.SitePlan, Types(score));
        Assert.Contains(EarlyProjectSignals.UpcomingMeeting, Types(score));
        Assert.Contains(EarlyProjectSignals.PartyNamed, Types(score));
        // A meeting still ahead is not "updated recently".
        Assert.DoesNotContain(EarlyProjectSignals.Fresh, Types(score));
        Assert.DoesNotContain("Test Applicant", string.Join(" ", score.Signals.Select(s => s.Description)));
        Assert.StartsWith("On the Planning Commission agenda for Dec 8, 2026: site plan.", score.Reason);
    }

    [Fact]
    public void A_site_condominium_of_house_lots_and_a_house_variance_are_low_relevance()
    {
        Assert.Equal(EarlyProjectStanding.LowRelevance, Engine.Score(Case(
            "Site Condominium Subdivision Plan - Test Estates; Petitioner, Test Building, LLC.",
            EarlyProjectCaseType.SubdivisionCondo), Today).Standing);
        Assert.Equal(EarlyProjectStanding.LowRelevance, Engine.Score(Case(
            "Variance to allow a 6 ft fence in the front yard of a dwelling", EarlyProjectCaseType.Variance), Today).Standing);
    }

    [Fact]
    public void A_rezoning_to_a_commercial_district_stays_listed_with_a_low_score()
    {
        var score = Engine.Score(Case(
            "Zone Change from RM36 Multi-Dwelling Residential to CM Mixed Commercial Residential for 2030 Test Avenue",
            EarlyProjectCaseType.Rezoning, meetingOn: Today.AddDays(-20)), Today);

        Assert.Equal(EarlyProjectStanding.Open, score.Standing);
        Assert.Contains(EarlyProjectSignals.Rezoning, Types(score));
        Assert.StartsWith("Was on the Planning Commission agenda of Nov 12, 2026: rezoning.", score.Reason);
    }

    [Fact]
    public void Old_records_lose_points_then_leave_the_list()
    {
        const string text = "Change of Use to Restaurant to Code per plans.";
        var stale = Engine.Score(Application(text, filedOn: Today.AddDays(-150)), Today);
        var aged = Engine.Score(Application(text, filedOn: Today.AddDays(-300)), Today);

        Assert.Equal(EarlyProjectStanding.Open, stale.Standing);
        Assert.Contains(EarlyProjectSignals.Stale, Types(stale));
        Assert.Equal(EarlyProjectStanding.Aged, aged.Standing);
    }

    [Fact]
    public void A_building_application_reason_gives_the_filing_date_and_the_citys_own_status()
    {
        var project = Application("Change of Use to Restaurant to Code per plans.", filedOn: new DateOnly(2026, 11, 30));

        Assert.Equal("Building application filed Nov 30, 2026. Status on Nov 30, 2026: Routed for Electronic Review.",
            Engine.Score(project, Today).Reason);
    }

    [Fact]
    public void A_weight_of_zero_drops_the_signal()
    {
        var options = new EarlyProjectScoringOptions();
        options.Weights[EarlyProjectSignals.Fresh] = 0;

        var score = new EarlyProjectScoringEngine(options).Score(
            Application("Change of Use to Restaurant to Code per plans."), Today);

        Assert.DoesNotContain(EarlyProjectSignals.Fresh, Types(score));
    }
}

public class EarlyProjectLabelsTests
{
    private static readonly DateOnly Today = new(2026, 12, 2);

    [Theory]
    [InlineData(null, "Application filed")]
    [InlineData("Accepted - Document Review Required", "In plan review")]
    [InlineData("Routed for Electronic Review", "In plan review")]
    [InlineData("Plans Approved", "Plans approved")]
    [InlineData("Plans Not Approved", "Plans Not Approved")]
    [InlineData("On Hold", "On Hold")]
    public void A_building_applications_stage_comes_from_the_citys_status(string? status, string expected) =>
        Assert.Equal(expected, EarlyProjectLabels.Stage(EarlyProjectKind.BuildingApplication, status, null, null, Today));

    [Fact]
    public void A_planning_cases_stage_comes_from_its_meeting_date()
    {
        Assert.Equal("On the Planning Commission agenda for Dec 8, 2026",
            EarlyProjectLabels.Stage(EarlyProjectKind.PlanningCase, null, new DateOnly(2026, 12, 8), "Planning Commission", Today));
        Assert.Equal("Was on the Plan Commission agenda of Nov 5, 2026",
            EarlyProjectLabels.Stage(EarlyProjectKind.PlanningCase, null, new DateOnly(2026, 11, 5), "Plan Commission", Today));
        Assert.Equal("On a planning agenda",
            EarlyProjectLabels.Stage(EarlyProjectKind.PlanningCase, null, null, null, Today));
    }
}
