using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

public class EarlyProjectLookupsTests
{
    private static readonly DateOnly Today = new(2026, 12, 2);

    private static EarlyProject Project(EarlyProjectKind kind, string parties = "[]", string? street = "100 Test St",
        string state = "MI", string? documentUrl = null, DateOnly? meetingOn = null)
    {
        var market = TestSeed.Market("Detroit", state);
        var project = EarlyProjectTestData.Stored(EarlyProjectTestData.Source(market, "test-early"), "1", kind,
            city: "Livonia", parties: parties, activityOn: meetingOn);
        project.Source = EarlyProjectTestData.Source(market, "test-early");
        project.Street = street;
        project.State = state;
        project.DocumentUrl = documentUrl;
        return project;
    }

    private static List<string> Labels(EarlyProject project) =>
        EarlyProjectLookups.For(project, Today).Select(l => l.Label).ToList();

    [Fact]
    public void A_named_applicant_gets_a_web_search_the_state_registry_and_the_owner_search()
    {
        var lookups = EarlyProjectLookups.For(Project(EarlyProjectKind.PlanningCase,
            """[{"role":"applicant","name":"Test & Sons \"Builders\" LLC"}]""",
            documentUrl: "https://example.gov/agenda/1.pdf", meetingOn: Today.AddDays(6)), Today);

        Assert.Equal(
        [
            "Search the web for Test & Sons \"Builders\" LLC",
            "Look a company up in the Michigan business registry",
            "Read the agenda document",
            "Search for the owner of 100 Test St",
            "See what is at 100 Test St",
            "Ask the Planning Commission's office",
        ], lookups.Select(l => l.Label));
        // The name is encoded, never spliced into the URL.
        Assert.Equal("https://www.google.com/search?q=%22Test%20%26%20Sons%20%22Builders%22%20LLC%22%20Livonia%20MI", lookups[0].Url);
        Assert.Equal("https://www.michigan.gov/corpentitysearch", lookups[1].Url);
        Assert.Equal("https://example.gov/agenda/1.pdf", lookups[2].Url);
        Assert.Contains("usually attends the Dec 8, 2026 meeting", lookups[^1].Hint);
        Assert.All(lookups, l => Assert.StartsWith("https://", l.Url));
    }

    [Fact]
    public void A_parcel_taxpayer_is_searched_as_that_and_no_second_owner_search_is_offered()
    {
        var lookups = EarlyProjectLookups.For(Project(EarlyProjectKind.BuildingApplication,
            """[{"role":"taxpayer","name":"TEST HOLDINGS LLC"}]"""), Today);

        Assert.Equal(
        [
            "Search the web for TEST HOLDINGS LLC",
            "Look a company up in the Michigan business registry",
            "See what is at 100 Test St",
        ], lookups.Select(l => l.Label));
        Assert.Contains("name on the parcel file", lookups[0].Hint);
    }

    [Fact]
    public void A_trade_permit_contractor_is_searched_once_after_the_taxpayer_with_its_own_caveat()
    {
        var lookups = EarlyProjectLookups.For(Project(EarlyProjectKind.BuildingApplication,
            """[{"role":"contractor","name":"Test Electric Inc","note":"Electrical Permit ELE-1"},{"role":"contractor","name":"Test Electric Inc","note":"Fire Alarm Permit FA-2"},{"role":"taxpayer","name":"TEST HOLDINGS LLC"}]"""), Today);

        Assert.Equal(
        [
            "Search the web for TEST HOLDINGS LLC",
            "Search the web for Test Electric Inc",
            "Look a company up in the Michigan business registry",
            "See what is at 100 Test St",
        ], lookups.Select(l => l.Label));
        Assert.Contains("may be for a different job", lookups[1].Hint);
    }

    [Fact]
    public void A_contractor_alone_still_leaves_the_owner_search()
    {
        Assert.Contains("Search for the owner of 100 Test St", Labels(Project(EarlyProjectKind.BuildingApplication,
            """[{"role":"contractor","name":"Test Electric Inc"}]""")));
    }

    [Fact]
    public void A_record_with_no_name_still_gets_the_address_lookups()
    {
        Assert.Equal(["Search for the owner of 100 Test St", "See what is at 100 Test St"],
            Labels(Project(EarlyProjectKind.BuildingApplication)));
    }

    [Fact]
    public void A_record_with_no_name_and_no_street_offers_only_the_planning_office()
    {
        Assert.Empty(Labels(Project(EarlyProjectKind.BuildingApplication, street: null)));
        Assert.Equal(["Ask the Planning Commission's office"],
            Labels(Project(EarlyProjectKind.PlanningCase, street: null, meetingOn: Today.AddDays(-30))));
    }

    [Fact]
    public void A_past_meeting_is_not_offered_and_an_unsafe_document_link_is_dropped()
    {
        var lookups = EarlyProjectLookups.For(Project(EarlyProjectKind.PlanningCase, street: null,
            documentUrl: "javascript:alert(1)", meetingOn: Today.AddDays(-30)), Today);

        var office = Assert.Single(lookups);
        Assert.DoesNotContain("attends", office.Hint);
    }

    [Fact]
    public void Ohio_points_at_its_own_registry_and_names_are_capped()
    {
        var lookups = EarlyProjectLookups.For(Project(EarlyProjectKind.BuildingApplication,
            """[{"role":"taxpayer","name":"T"},{"role":"applicant","name":"A"},{"role":"owner","name":"B"},{"role":"other","name":"C"}]""",
            state: "OH"), Today);

        // Names the record states come before the parcel taxpayer.
        Assert.Equal(["Search the web for A", "Search the web for B", "Search the web for C", "Search the web for T"],
            lookups.Take(4).Select(l => l.Label));
        Assert.Equal("https://businesssearch.ohiosos.gov/", lookups[4].Url);
        Assert.Equal(EarlyProjectLookups.MaxNames, EarlyProjectLookups.For(Project(EarlyProjectKind.BuildingApplication,
            """[{"role":"other","name":"A"},{"role":"other","name":"B"},{"role":"other","name":"C"},{"role":"other","name":"D"},{"role":"other","name":"E"},{"role":"other","name":"F"}]""",
            street: null, state: "XX"), Today).Count);
    }
}
