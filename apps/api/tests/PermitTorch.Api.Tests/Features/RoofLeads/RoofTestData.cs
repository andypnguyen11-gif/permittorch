using System.Text.Json;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.RoofLeads;

namespace PermitTorch.Api.Tests.Features.RoofLeads;

/// <summary>Fixtures/RoofLeads/roof-rows.json: rows from the roofing actors' Apify runs of 2026-12-18
/// and 2026-12-19, with the TDI application ids replaced and the contract's address_key, record_url
/// and "checked" row added by hand as the actors now write them.</summary>
public static class RoofTestData
{
    public static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
    public static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    public static IReadOnlyList<RawRoofRow> FixtureRows()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "RoofLeads", "roof-rows.json"));
        return JsonSerializer.Deserialize<List<RawRoofRow>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    public static RawRoofRow Row(string addressKey, string kind = "entire_reroof", string date = "2006-05-05",
        string source = "tdi_windstorm", string? recordId = null, string? county = "GALVESTON", string? city = "GALVESTON",
        bool recordsArea = true, string? contractor = null, string? recordUrl = null)
    {
        var parts = addressKey.Split('|');
        return new RawRoofRow
        {
            Address = parts[0], City = city, Zip = parts[1], County = county, RoofEvent = kind, RoofEventDate = date,
            RoofAgeYears = 99, Confidence = "high", Source = source,
            SourceRecordId = recordId ?? $"{kind}-{date}-{addressKey.GetHashCode():x}",
            BuildingType = null, Contractor = contractor, Valuation = null, ScrapedAt = "2026-12-19T05:16:00Z",
            RecordsArea = recordsArea, RecordUrl = recordUrl, AddressKey = addressKey,
        };
    }

    public static RoofEventRecord Event(RoofEventKind kind, string date, RoofSource source = RoofSource.TdiWindstorm,
        bool recordsArea = true, string recordId = "1") => new()
    {
        Id = Guid.NewGuid(), Kind = kind, EventDate = DateOnly.Parse(date), Source = source, SourceRecordId = recordId,
        Address = "1 TEST ST", RecordsArea = recordsArea, ScrapedAt = Now, FirstSeenAt = Now,
    };

    public static RoofProperty Home(params RoofEventRecord[] events)
    {
        var home = new RoofProperty
        {
            Id = Guid.NewGuid(), AddressKey = $"1 TEST ST|{Guid.NewGuid():N}", MarketSlug = "galveston-tx",
            Address = "1 TEST ST", Street = "TEST ST", Zip = "77550", FirstSeenAt = Now, LastSeenAt = Now,
        };
        foreach (var e in events) { e.PropertyId = home.Id; home.Events.Add(e); }
        return home;
    }

    /// <summary>A unique street per test: the Postgres fixture is shared, and neighbours are by street.</summary>
    public static string Street() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant() + " ST";
}
