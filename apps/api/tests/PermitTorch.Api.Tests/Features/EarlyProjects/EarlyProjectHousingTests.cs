using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Infrastructure.EarlyProjects;
using static PermitTorch.Api.Tests.Features.EarlyProjects.EarlyProjectTestData;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

// Projects on Michigan's housing tax credit lists: how they are read, scored, labelled and tied
// to a building application at the same address.
public class EarlyProjectHousingTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly EarlyProjectScoringEngine Engine = new(new EarlyProjectScoringOptions());

    private static EarlyProject Housing(string status = "On the award list for the April 1, 2026 funding round",
        DateOnly? listedOn = null, string? address = null)
    {
        var record = EarlyProjectRecord.From(HousingCredit("mshda", "Q1", status: status,
            address: address ?? "7225, 7226, 7251 and 7263 Sample Street", statusDate: (listedOn ?? new DateOnly(2026, 6, 18)).ToString("yyyy-MM-dd")), out _)!;
        return new EarlyProject
        {
            Id = Guid.NewGuid(), Kind = record.Kind, CaseType = record.CaseType, Title = record.Title, Description = record.Description,
            Status = record.Status, StatusOn = record.StatusOn, FiledOn = record.FiledOn, ActivityOn = record.StatusOn,
            Street = record.Street, City = record.City, State = record.State, RecordUrl = record.RecordUrl,
            Parties = EarlyProjectRecord.WriteParties(record.Parties, PermitTorch.Api.Domain.Removals.RemovalSet.Empty),
        };
    }

    private static string[] Types(EarlyProjectScore score) => score.Signals.Select(s => s.SignalType).ToArray();

    [Fact]
    public void A_housing_record_keeps_the_contact_with_the_phone_the_list_prints()
    {
        var record = EarlyProjectRecord.From(HousingCredit("mshda", "Q1"), out var problem)!;

        Assert.Null(problem);
        Assert.Equal(EarlyProjectKind.HousingCredit, record.Kind);
        Assert.Equal(EarlyProjectCaseType.AffordableHousing, record.CaseType);
        Assert.Equal("contact", record.Parties[0].Role);
        Assert.Equal("(555) 010-0002", record.Parties[0].Phone);
        Assert.Null(record.Parties[1].Phone);
    }

    [Fact]
    public void A_phone_is_kept_for_a_listed_contact_only()
    {
        var record = EarlyProjectRecord.From(Application("detroit", "1", parties:
            [new RawEarlyProjectParty { Role = "taxpayer", Name = "TEST LLC", Phone = "(555) 010-0009" }]), out _)!;

        Assert.Null(record.Parties[0].Phone);
    }

    [Fact]
    public void An_awarded_project_outranks_an_applicant_and_does_not_go_stale_in_six_months()
    {
        var awarded = Engine.Score(Housing(), Today);
        var applied = Engine.Score(Housing("Applied in the October 1, 2026 funding round", new DateOnly(2026, 10, 7)), Today);

        Assert.Equal(EarlyProjectStanding.Open, awarded.Standing);
        Assert.Equal(EarlyProjectStanding.Open, applied.Standing);
        Assert.Contains(EarlyProjectSignals.HousingAwarded, Types(awarded));
        Assert.Contains(EarlyProjectSignals.HousingApplied, Types(applied));
        Assert.Contains(EarlyProjectSignals.LargeProject, Types(awarded));
        Assert.DoesNotContain(EarlyProjectSignals.Stale, Types(awarded));
        Assert.True(awarded.Score > applied.Score);
        Assert.Equal(Math.Clamp(awarded.Signals.Sum(s => s.Weight), 0, 100), awarded.Score);
    }

    [Fact]
    public void A_project_left_off_the_award_list_is_not_listed_and_an_old_award_ages_out()
    {
        Assert.Equal(EarlyProjectStanding.LowRelevance,
            Engine.Score(Housing("Not on the award list for the April 1, 2026 funding round"), Today).Standing);
        Assert.Equal(EarlyProjectStanding.Aged, Engine.Score(Housing(listedOn: Today.AddDays(-541)), Today).Standing);
    }

    [Theory]
    [InlineData("On the award list for the April 1, 2026 funding round", "On the state's housing award list")]
    [InlineData("Applied in the October 1, 2026 funding round", "Applied for state housing credits")]
    public void The_stage_says_what_the_list_shows(string status, string stage) =>
        Assert.Equal(stage, EarlyProjectLabels.Stage(EarlyProjectKind.HousingCredit, status, null, null, Today));

    [Fact]
    public void The_reason_gives_the_lists_date() =>
        Assert.Equal("On the award list for the April 1, 2026 funding round, published Jun 18, 2026.",
            EarlyProjectScoringEngine.Reason(Housing(), Today));

    [Theory]
    [InlineData("7251 Sample St", true)]
    [InlineData("7225 SAMPLE STREET", true)]
    [InlineData("7263 Sample", true)]
    [InlineData("725 Sample St", false)]         // part of a number is not the number
    [InlineData("7252 Sample St", false)]        // between two listed numbers, not listed
    [InlineData("7251 Other St", false)]
    [InlineData("Sample St", false)]
    [InlineData(null, false)]
    public void An_address_matches_only_a_house_number_the_list_prints(string? street, bool covers) =>
        Assert.Equal(covers, EarlyProjectHousing.Covers(Housing().Description, street));

    [Theory]
    [InlineData("14230 E. Jefferson Avenue", "14230 E Jefferson Ave", true)]
    [InlineData("14230 E. Jefferson Avenue", "14230 W Jefferson Ave", false)]
    [InlineData("14230 E. Jefferson Avenue", "14230 Jefferson Ave", true)]
    [InlineData("2148 Field Street and 1745 Baldwin Street", "1745 Baldwin St", true)]
    [InlineData("2148 Field Street and 1745 Baldwin Street", "2148 Baldwin St", false)]
    [InlineData("2401 20th Street", "2401 20th St", true)]
    public void Directions_and_second_streets_are_respected(string listed, string street, bool covers) =>
        Assert.Equal(covers, EarlyProjectHousing.Covers(Housing(address: listed).Description, street));

    [Fact]
    public void A_listed_project_with_an_open_application_at_its_address_is_shown_there_and_comes_back_when_that_closes()
    {
        var housing = Housing();
        var application = Stored(Source(TestInfra.TestSeed.Market("Detroit", "MI"), "detroit"), "1", description: "Construct a new apartment building.");
        application.Street = "7251 Sample St";

        EarlyProjectHousing.MarkListedElsewhere([housing, application]);
        Assert.Equal(EarlyProjectStanding.ListedElsewhere, housing.Standing);
        Assert.Equal(EarlyProjectStanding.Open, application.Standing);

        application.Standing = EarlyProjectStanding.Aged;
        EarlyProjectHousing.MarkListedElsewhere([housing, application]);
        Assert.Equal(EarlyProjectStanding.Open, housing.Standing);
    }

    // One address can hold two projects: a stadium's permits and the apartments planned beside it.
    [Theory]
    [InlineData("Phase III Superstructure Permit & Site Work to Code for proposed Test Stadium per plans.", false)]
    [InlineData("Interior alterations to Code per plans.", false)]
    [InlineData("Install unit heaters per plans.", false)]
    [InlineData("Construction of a new assisted senior living facility.", true)]
    [InlineData("Construct New 3 Story Townhouses per plans.", true)]
    [InlineData("New 4-story multi-family building", true)]
    [InlineData("Construct a 53 unit building per plans.", true)]
    [InlineData("Renovate Test Senior Apartments per plans.", true)]
    public void An_application_at_the_address_is_the_same_project_only_when_it_describes_housing(string description, bool same)
    {
        var housing = Housing();
        var application = Stored(Source(TestInfra.TestSeed.Market("Detroit", "MI"), "detroit"), "1", title: description, description: description);
        application.Street = "7251 Sample St";

        Assert.Equal(same, EarlyProjectHousing.SameProject(housing, application));
        EarlyProjectHousing.MarkListedElsewhere([housing, application]);
        Assert.Equal(same ? EarlyProjectStanding.ListedElsewhere : EarlyProjectStanding.Open, housing.Standing);
    }

    [Theory]
    [InlineData("Livonia", "MI")]
    [InlineData("Detroit", "TX")]
    public void The_same_street_in_another_city_or_state_is_another_project(string city, string state)
    {
        var housing = Housing();
        var application = Stored(Source(TestInfra.TestSeed.Market("Detroit", "MI"), "detroit"), "1", city: city,
            description: "Construct a new apartment building.");
        application.Street = "7251 Sample St";
        application.State = state;

        EarlyProjectHousing.MarkListedElsewhere([housing, application]);

        Assert.Equal(EarlyProjectStanding.Open, housing.Standing);
    }

    [Fact]
    public void The_listed_contact_comes_first_with_their_phone_and_is_never_offered_a_lookup()
    {
        var contacts = EarlyProjectContacts.For(Housing(), businessListings: true);

        Assert.Equal("Robin Q. Example", contacts[0].Name);
        Assert.Equal("(555) 010-0002", contacts[0].Phone);
        Assert.Equal("Michigan's housing tax credit list names them as the owner's contact for this project.", contacts[0].Reason);
        Assert.False(contacts[0].CanFindListing);
    }

    [Fact]
    public void An_application_at_a_listed_address_leads_with_the_listed_contact_and_says_where_the_name_is_from()
    {
        var application = Stored(Source(TestInfra.TestSeed.Market("Detroit", "MI"), "detroit"), "1",
            parties: """[{"role":"taxpayer","name":"TEST LAND BANK"}]""");

        var contacts = EarlyProjectContacts.For(application, businessListings: true, [Housing()]);

        Assert.Equal(["Robin Q. Example", "TEST LAND BANK"], contacts.Select(c => c.Name));
        Assert.Equal("(555) 010-0002", contacts[0].Phone);
        Assert.Equal("Michigan's housing tax credit list names them as the owner's contact for Test Senior Apartments, 53 units, which lists this address.",
            contacts[0].Reason);
    }

    [Fact]
    public void A_listed_contact_with_a_phone_needs_no_web_search()
    {
        var housing = Housing();
        housing.Source = Source(TestInfra.TestSeed.Market("Detroit", "MI"), "mshda");

        Assert.DoesNotContain(EarlyProjectLookups.For(housing, Today), l => l.Label.Contains("Robin"));
    }
}
