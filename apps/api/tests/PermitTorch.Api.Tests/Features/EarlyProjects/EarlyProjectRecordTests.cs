using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Infrastructure.EarlyProjects;
using static PermitTorch.Api.Tests.Features.EarlyProjects.EarlyProjectTestData;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

public class EarlyProjectRecordTests
{
    [Fact]
    public void A_dataset_item_parses_from_the_scrapers_json()
    {
        const string json = """
            {"recordId":"livonia-planning-agenda:Petition 2026-11-08-07","sourceId":"livonia-planning-agenda",
             "kind":"planning_case","caseType":"site_plan","caseNumber":"Petition 2026-11-08-07",
             "title":"Site plan approval","description":"Petition text","status":null,"statusDate":null,
             "filedDate":null,"meetingDate":"2026-12-08","meetingBody":"Planning Commission","propertyUse":null,
             "address":{"street":"19900 Test Road","city":"Livonia","state":"MI","zip":null,"latitude":null,"longitude":null},
             "jurisdiction":{"city":"Livonia","county":"Wayne","state":"MI"},
             "parties":[{"role":"applicant","name":"Test Applicant"}],
             "recordUrl":"https://example.gov/event/1","documentUrl":null,"portalUrl":"https://example.gov",
             "scrapedAt":"2026-12-02T06:30:00.000Z","somethingNew":true}
            """;
        var raw = System.Text.Json.JsonSerializer.Deserialize<RawEarlyProject>(json,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        var record = EarlyProjectRecord.From(raw, out var problem);

        Assert.Null(problem);
        Assert.Equal(EarlyProjectKind.PlanningCase, record!.Kind);
        Assert.Equal(EarlyProjectCaseType.SitePlan, record.CaseType);
        Assert.Equal(new DateOnly(2026, 12, 8), record.MeetingOn);
        Assert.Equal("19900 Test Road", record.Street);
        Assert.Equal([new EarlyProjectParty("applicant", "Test Applicant")], record.Parties);
    }

    [Fact]
    public void A_parcel_taxpayer_keeps_its_own_role_and_an_unknown_role_becomes_other()
    {
        var record = EarlyProjectRecord.From(Application("s", "1", parties:
        [
            new RawEarlyProjectParty { Role = "Taxpayer", Name = "TEST HOLDINGS LLC", SourceUrl = "https://example.gov/parcel/1" },
            new RawEarlyProjectParty { Role = "architect", Name = "Test Architects", SourceUrl = "javascript:alert(1)" },
            new RawEarlyProjectParty { Role = "contractor", Name = "Test Electric Inc", Note = " Electrical Permit ELE-1, issued 2026-10-06 " },
            new RawEarlyProjectParty { Role = "contractor", Name = "Test Electric Inc", Note = "Fire Alarm Permit FA-2, issued 2026-11-01" },
        ]), out _);

        Assert.Equal(
        [
            new EarlyProjectParty("taxpayer", "TEST HOLDINGS LLC", "https://example.gov/parcel/1"),
            new EarlyProjectParty("other", "Test Architects"),       // an unsafe link is dropped
            // One contractor on two permits is kept once per permit.
            new EarlyProjectParty("contractor", "Test Electric Inc", null, "Electrical Permit ELE-1, issued 2026-10-06"),
            new EarlyProjectParty("contractor", "Test Electric Inc", null, "Fire Alarm Permit FA-2, issued 2026-11-01"),
        ], record!.Parties);
        Assert.False(record.Parties[2].OnRecord);
        // What is stored is the role, the name and the link: no derived field.
        var stored = EarlyProjectRecord.WriteParties(record.Parties, PermitTorch.Api.Domain.Removals.RemovalSet.Empty);
        Assert.DoesNotContain("onRecord", stored);
        Assert.Equal(record.Parties, EarlyProjectRecord.ReadParties(stored));
        Assert.False(record.Parties[0].OnRecord);
        Assert.True(record.Parties[1].OnRecord);
    }

    [Fact]
    public void Missing_ids_or_title_are_refused_with_a_reason()
    {
        Assert.Null(EarlyProjectRecord.From(Application("s", "1") with { SourceId = null }, out var noSource));
        Assert.Equal("no sourceId", noSource);
        Assert.Null(EarlyProjectRecord.From(Application("s", "1") with { RecordId = " " }, out var noId));
        Assert.Equal("no recordId", noId);
        Assert.Null(EarlyProjectRecord.From(Application("s", "1") with { Title = null }, out var noTitle));
        Assert.Equal("no title", noTitle);
    }

    [Fact]
    public void Only_web_links_are_kept_and_an_unknown_case_type_is_other()
    {
        var record = EarlyProjectRecord.From(Application("s", "1", caseType: "mystery") with
        {
            RecordUrl = "javascript:alert(1)", DocumentUrl = "ftp://example.gov/a.pdf", PortalUrl = "https://example.gov",
        }, out _);

        Assert.Null(record!.RecordUrl);
        Assert.Null(record.DocumentUrl);
        Assert.Equal("https://example.gov", record.PortalUrl);
        Assert.Equal(EarlyProjectCaseType.Other, record.CaseType);
    }

    [Fact]
    public void City_falls_back_to_the_publishing_municipality_and_zero_coordinates_are_dropped()
    {
        var record = EarlyProjectRecord.From(Application("s", "1") with
        {
            Address = new RawEarlyProjectAddress { Street = "1 Test St", Latitude = 0, Longitude = 0 },
        }, out _);

        Assert.Equal("Detroit", record!.City);
        Assert.Equal("MI", record.State);
        Assert.Null(record.Latitude);
        Assert.Null(record.Longitude);
    }

    [Fact]
    public void Long_text_is_cut_and_blank_or_duplicate_parties_are_dropped()
    {
        var record = EarlyProjectRecord.From(Application("s", "1", description: new string('x', 5000), parties:
        [
            new RawEarlyProjectParty { Role = "owner", Name = "Test Owner LLC" },
            new RawEarlyProjectParty { Role = "owner", Name = "Test Owner LLC" },
            new RawEarlyProjectParty { Role = "architect", Name = "Test Architects" },
            new RawEarlyProjectParty { Role = "applicant", Name = "  " },
        ]), out _);

        Assert.Equal(EarlyProjectRecord.MaxDescription, record!.Description!.Length);
        Assert.Equal(
            [new EarlyProjectParty("owner", "Test Owner LLC"), new EarlyProjectParty("other", "Test Architects")],
            record.Parties);
    }

    [Fact]
    public void Coverage_trusts_only_ok_and_empty()
    {
        var coverage = Coverage(("a", "ok"), ("b", "empty"), ("c", "failed"), ("d", "weird"));

        Assert.Equal([true, true, false, false], coverage.Sources.Select(s => s.Ok));
        Assert.Null(EarlyProjectCoverage.Parse("  "));
    }
}
