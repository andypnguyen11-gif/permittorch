using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

public class EarlyProjectContactsTests
{
    private static EarlyProject Project(string parties)
    {
        var market = TestSeed.Market("Detroit", "MI");
        var project = EarlyProjectTestData.Stored(EarlyProjectTestData.Source(market, "test-early"), "1",
            EarlyProjectKind.BuildingApplication, city: "Detroit", parties: parties);
        project.Source = EarlyProjectTestData.Source(market, "test-early");
        return project;
    }

    private static List<string> Names(string parties, bool listings = true) =>
        EarlyProjectContacts.For(Project(parties), listings).Select(c => c.Name).ToList();

    [Fact]
    public void A_name_on_the_record_comes_before_a_trade_contractor_and_the_parcel_taxpayer_comes_last()
    {
        var contacts = EarlyProjectContacts.For(Project("""
            [{"role":"taxpayer","name":"TEST HOLDINGS LLC","sourceUrl":"https://example.gov/parcel/1"},
             {"role":"contractor","name":"Test Electric Inc","note":"Electrical Permit ELE2026-00002, issued 2026-10-06","sourceUrl":"https://example.gov/permit/1"},
             {"role":"applicant","name":"Test Builders LLC"}]
            """), businessListings: true);

        Assert.Equal(["Test Builders LLC", "Test Electric Inc", "TEST HOLDINGS LLC"], contacts.Select(c => c.Name));
        Assert.Equal(["applicant", "contractor", "taxpayer"], contacts.Select(c => c.Role));
        Assert.Equal("Electrical Permit ELE2026-00002, issued 2026-10-06", contacts[1].Note);
        Assert.Equal("https://example.gov/permit/1", contacts[1].SourceUrl);
        Assert.All(contacts, c => Assert.True(c.CanFindListing));
    }

    [Fact]
    public void Each_contact_says_what_the_record_shows_about_them()
    {
        var contacts = EarlyProjectContacts.For(Project("""
            [{"role":"applicant","name":"Test Builders LLC"},
             {"role":"contractor","name":"Test Electric Inc","note":"Electrical Permit ELE2026-00002, issued 2026-10-06"},
             {"role":"taxpayer","name":"TEST HOLDINGS LLC"}]
            """), businessListings: true);

        Assert.Equal("This record names them.", contacts[0].Reason);
        Assert.Equal("Named on a trade permit issued at this address, which may be for a different job there. A contractor on site can usually say who is running the work.",
            contacts[1].Reason);
        Assert.Equal("The name on the city's parcel file. It may be a holding company rather than the party behind the project.",
            contacts[2].Reason);
    }

    [Fact]
    public void The_contractor_on_the_newest_trade_permit_comes_first_and_a_repeated_name_is_listed_once()
    {
        Assert.Equal(["Newer Mechanical LLC", "Older Plumbing Inc"], Names("""
            [{"role":"contractor","name":"Older Plumbing Inc","note":"Plumbing Permit PLM2026-00001, issued 2026-03-01"},
             {"role":"contractor","name":"Newer Mechanical LLC","note":"Mechanical Permit MEC2026-00009, issued 2026-11-19"},
             {"role":"contractor","name":"OLDER PLUMBING INC","note":"Plumbing Permit PLM2025-00001, issued 2025-12-20"}]
            """));
    }

    [Fact]
    public void A_contractor_on_a_fire_permit_is_never_offered_as_someone_to_call()
    {
        Assert.Equal(["TEST HOLDINGS LLC"], Names("""
            [{"role":"contractor","name":"Rival Fire Systems","note":"Fire Alarm Permit FAP2026-00121, issued 2026-11-01"},
             {"role":"taxpayer","name":"TEST HOLDINGS LLC"}]
            """));
    }

    [Fact]
    public void At_most_three_are_offered()
    {
        Assert.Equal(EarlyProjectContacts.Max, Names("""
            [{"role":"applicant","name":"A LLC"},{"role":"owner","name":"B LLC"},
             {"role":"contractor","name":"C Inc","note":"Electrical Permit E1, issued 2026-10-06"},
             {"role":"taxpayer","name":"D LLC"}]
            """).Count);
    }

    [Fact]
    public void A_person_is_listed_but_never_offered_a_business_lookup()
    {
        var contacts = EarlyProjectContacts.For(Project("""[{"role":"applicant","name":"Jane Smith"},{"role":"owner","name":"Test Towers LLC"}]"""),
            businessListings: true);

        Assert.False(contacts[0].CanFindListing);
        Assert.True(contacts[1].CanFindListing);
    }

    [Fact]
    public void No_lookup_is_offered_when_no_directory_is_configured()
    {
        Assert.All(EarlyProjectContacts.For(Project("""[{"role":"owner","name":"Test Towers LLC"}]"""), businessListings: false),
            c => Assert.False(c.CanFindListing));
    }

    [Fact]
    public void A_record_that_names_no_one_has_no_one_to_call()
    {
        Assert.Empty(Names("[]"));
    }
}
