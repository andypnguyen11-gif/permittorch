using System.Text.Json.Serialization;

namespace PermitTorch.Api.Infrastructure.RoofLeads;

// One dataset item of the roofing actors (roofing-tdi-windstorm, roofing-houston-permits,
// roofing-hcad-loader). All three write this one shape. It is the scraper's shape: Features/RoofLeads
// validates and maps it, and nothing else reads it. Init-only and all nullable, so a field the actors
// add later never breaks parsing.
public sealed record RawRoofRow
{
    [JsonPropertyName("address")] public string? Address { get; init; }
    [JsonPropertyName("city")] public string? City { get; init; }
    [JsonPropertyName("zip")] public string? Zip { get; init; }
    [JsonPropertyName("county")] public string? County { get; init; }
    [JsonPropertyName("roof_event")] public string? RoofEvent { get; init; }
    [JsonPropertyName("roof_event_date")] public string? RoofEventDate { get; init; }
    // Computed at scrape time: never read. Roof age is worked out from the date when it is shown.
    [JsonPropertyName("roof_age_years")] public int? RoofAgeYears { get; init; }
    // Row-level: never read. Confidence is worked out per home by RoofMerge.
    [JsonPropertyName("confidence")] public string? Confidence { get; init; }
    [JsonPropertyName("source")] public string? Source { get; init; }
    [JsonPropertyName("source_record_id")] public string? SourceRecordId { get; init; }
    [JsonPropertyName("building_type")] public string? BuildingType { get; init; }
    [JsonPropertyName("contractor")] public string? Contractor { get; init; }
    [JsonPropertyName("valuation")] public decimal? Valuation { get; init; }
    [JsonPropertyName("scraped_at")] public string? ScrapedAt { get; init; }
    [JsonPropertyName("records_area")] public bool? RecordsArea { get; init; }
    [JsonPropertyName("record_url")] public string? RecordUrl { get; init; }
    // The scrapers' normalized "HOUSENUMBER STREET UNIT|ZIP": the home's key. Never recomputed here.
    [JsonPropertyName("address_key")] public string? AddressKey { get; init; }
}
