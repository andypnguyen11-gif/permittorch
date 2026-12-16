using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.EarlyProjects;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

// Every value here is made up.
public static class EarlyProjectTestData
{
    public static RawEarlyProject Application(string sourceId, string number,
        string? description = "Change of Use to Restaurant & interior alterations to Code per plans.",
        string? status = "Routed for Electronic Review", string? statusDate = "2026-12-01",
        string? filedDate = "2026-12-01", string? street = "100 Test St", string? propertyUse = null,
        IReadOnlyList<RawEarlyProjectParty>? parties = null, string caseType = "change_of_use") => new()
    {
        RecordId = $"{sourceId}:{number}", SourceId = sourceId, Kind = "building_application",
        CaseType = caseType, CaseNumber = number,
        Title = description is { Length: > 60 } ? description[..60] : description ?? number,
        Description = description, Status = status, StatusDate = statusDate, FiledDate = filedDate,
        PropertyUse = propertyUse,
        Address = new RawEarlyProjectAddress { Street = street, City = "Detroit", State = "MI", Zip = "48201", Latitude = 42.35, Longitude = -83.06 },
        Jurisdiction = new RawEarlyProjectJurisdiction { City = "Detroit", County = "Wayne", State = "MI" },
        Parties = parties ?? [],
        RecordUrl = null, DocumentUrl = null, PortalUrl = "https://data.example.gov/plan-reviews",
        ScrapedAt = "2026-12-02T06:30:00.000Z",
    };

    public static RawEarlyProject PlanningCase(string sourceId, string caseNumber,
        string? description = "Petition submitted by Test Applicant on behalf of Test Towers LLC requesting site plan approval to convert an office building into a 120 unit apartment building at 200 Test Rd",
        string? meetingDate = "2026-12-08", string caseType = "site_plan", string? street = "200 Test Rd",
        IReadOnlyList<RawEarlyProjectParty>? parties = null) => new()
    {
        RecordId = $"{sourceId}:{caseNumber}", SourceId = sourceId, Kind = "planning_case",
        CaseType = caseType, CaseNumber = caseNumber,
        Title = "Site plan approval: convert an office building into apartments, 200 Test Rd",
        Description = description, MeetingDate = meetingDate, MeetingBody = "Planning Commission",
        Address = new RawEarlyProjectAddress { Street = street, City = "Livonia", State = "MI" },
        Jurisdiction = new RawEarlyProjectJurisdiction { City = "Livonia", County = "Wayne", State = "MI" },
        Parties = parties ??
        [
            new RawEarlyProjectParty { Role = "applicant", Name = "Test Applicant" },
            new RawEarlyProjectParty { Role = "owner", Name = "Test Towers LLC" },
        ],
        RecordUrl = "https://meetings.example.gov/event/1", DocumentUrl = "https://meetings.example.gov/agenda/1.pdf",
        PortalUrl = "https://meetings.example.gov", ScrapedAt = "2026-12-02T06:30:00.000Z",
    };

    public static RawEarlyProject HousingCredit(string sourceId, string number,
        string status = "On the award list for the April 1, 2026 funding round",
        string address = "7225, 7226, 7251 and 7263 Sample Street", string statusDate = "2026-06-18") => new()
    {
        RecordId = $"{sourceId}:{number}", SourceId = sourceId, Kind = "housing_credit", CaseType = "affordable_housing",
        CaseNumber = number, Title = "Test Senior Apartments, 53 units",
        Description = $"Test Senior Apartments. 53 units in 1 building. Target units: Elderly. Project address: {address}, Detroit, MI 48228. Low Income Housing Tax Credit awarded: $1,380,950.",
        Status = status, StatusDate = statusDate, FiledDate = "2026-04-01",
        Address = new RawEarlyProjectAddress { Street = "7225 Sample Street", City = "Detroit", State = "MI", Zip = "48228" },
        Jurisdiction = new RawEarlyProjectJurisdiction { City = "Detroit", County = "Wayne", State = "MI" },
        Parties =
        [
            new RawEarlyProjectParty { Role = "contact", Name = "Robin Q. Example", Phone = "(555) 010-0002",
                Note = "Owner contact for Test Senior LDHA LP", SourceUrl = "https://housing.example.gov/awards.pdf" },
            new RawEarlyProjectParty { Role = "owner", Name = "Test Senior LDHA LP" },
        ],
        RecordUrl = "https://housing.example.gov/awards.pdf", PortalUrl = "https://housing.example.gov",
        ScrapedAt = "2026-12-15T06:30:00.000Z",
    };

    public static EarlyProjectCoverage Coverage(params (string SourceId, string Status)[] sources) =>
        EarlyProjectCoverage.Parse(System.Text.Json.JsonSerializer.Serialize(new
        {
            sources = sources.Select(s => new { sourceId = s.SourceId, status = s.Status, fetched = 1, delivered = 1 }),
        }))!;

    public static Source Source(Market market, string jurisdiction, SourceFeed feed = SourceFeed.EarlyProjects) => new()
    {
        Id = Guid.NewGuid(), MarketId = market.Id, Name = $"{market.City} early projects {jurisdiction}",
        City = market.City, State = market.State, PortalType = "arcgis",
        SourceUrl = "https://data.example.gov", Jurisdiction = jurisdiction, Active = true,
        HealthStatus = HealthStatus.Healthy, RecordsLastRun = 0, Feed = feed,
    };

    /// <summary>A stored project, as ingestion would leave it.</summary>
    public static EarlyProject Stored(Source source, string number,
        EarlyProjectKind kind = EarlyProjectKind.BuildingApplication,
        EarlyProjectStanding standing = EarlyProjectStanding.Open, int score = 60,
        string title = "Change of use to restaurant", string? description = "Change of Use to Restaurant to Code per plans.",
        string city = "Detroit", DateOnly? activityOn = null, string parties = "[]")
    {
        var id = Guid.NewGuid();
        var on = activityOn ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2));
        return new EarlyProject
        {
            Id = id, SourceId = source.Id, ExternalId = $"{source.Jurisdiction}:{number}", Kind = kind,
            CaseType = kind == EarlyProjectKind.PlanningCase ? EarlyProjectCaseType.SitePlan : EarlyProjectCaseType.ChangeOfUse,
            CaseNumber = number, Title = title, Description = description,
            Status = kind == EarlyProjectKind.BuildingApplication ? "Routed for Electronic Review" : null,
            StatusOn = kind == EarlyProjectKind.BuildingApplication ? on : null,
            FiledOn = kind == EarlyProjectKind.BuildingApplication ? on : null,
            MeetingOn = kind == EarlyProjectKind.PlanningCase ? on : null,
            MeetingBody = kind == EarlyProjectKind.PlanningCase ? "Planning Commission" : null,
            Street = "100 Test St", City = city, State = "MI", Zip = "48201", Parties = parties,
            PortalUrl = "https://data.example.gov", ActivityOn = on, Score = score, Reason = "Building application.",
            Standing = standing, FirstSeenAt = DateTime.UtcNow.AddDays(-1), LastSeenAt = DateTime.UtcNow.AddDays(-1),
            Signals = [new EarlyProjectSignal { Id = Guid.NewGuid(), ProjectId = id, SignalType = "BASE", Description = "Baseline", Weight = score }],
        };
    }
}

public sealed class FakeEarlyProjectSource(EarlyProjectRunResult? result) : IEarlyProjectSource
{
    public int Calls { get; private set; }

    public Task<EarlyProjectRunResult?> FetchNextRunAsync(CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(result);
    }
}
