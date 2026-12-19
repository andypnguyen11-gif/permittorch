using System.Globalization;
using System.Text.RegularExpressions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.RoofLeads;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>A roofing row validated at the API boundary (the actors validate too; this trusts none
/// of it). Scraper-side roof age and confidence are not carried: both are worked out here.</summary>
public sealed record RoofRow(
    string AddressKey, string Address, string? City, string? Zip, string? County,
    RoofEventKind Kind, DateOnly EventDate, RoofSource Source, string SourceRecordId,
    string? BuildingType, string? Contractor, decimal? Valuation, DateTime ScrapedAt, bool RecordsArea,
    string? RecordUrl)
{
    private static readonly Regex Zip5 = new(@"^\d{5}$", RegexOptions.CultureInvariant);

    public static RoofEventKind? ParseKind(string? value) => value switch
    {
        "entire_reroof" => RoofEventKind.EntireReroof,
        "partial_reroof" => RoofEventKind.PartialReroof,
        "new_build" => RoofEventKind.NewBuild,
        "year_built" => RoofEventKind.YearBuilt,
        "checked" => RoofEventKind.Checked,
        _ => null,
    };

    public static RoofSource? ParseSource(string? value) => value switch
    {
        "tdi_windstorm" => RoofSource.TdiWindstorm,
        "houston_sold_permits" => RoofSource.HoustonSoldPermits,
        "hcad" => RoofSource.Hcad,
        "hcad_permits" => RoofSource.HcadPermits,
        _ => null,
    };

    public static RoofRow? From(RawRoofRow raw, DateTime nowUtc, out string? problem)
    {
        problem = null;
        string? Fail(string why) { return why; }

        var key = Clean(raw.AddressKey);
        if (key is null || key.Length > 300 || !key.Contains('|'))
        { problem = Fail("no address_key (an actor build older than the PermitTorch contract)"); return null; }
        var address = Clean(raw.Address);
        if (address is null || address.Length > 200) { problem = Fail("address missing or longer than 200"); return null; }
        if (ParseKind(raw.RoofEvent) is not { } kind) { problem = Fail($"unknown roof_event '{raw.RoofEvent}'"); return null; }
        if (ParseSource(raw.Source) is not { } source) { problem = Fail($"unknown source '{raw.Source}'"); return null; }
        var recordId = Clean(raw.SourceRecordId);
        if (recordId is null || recordId.Length > 100) { problem = Fail("source_record_id missing or longer than 100"); return null; }
        if (!DateOnly.TryParseExact(raw.RoofEventDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date.Year < 1800 || date > DateOnly.FromDateTime(nowUtc).AddDays(2))
        { problem = Fail($"roof_event_date '{raw.RoofEventDate}' is not a plausible date"); return null; }
        var zip = Clean(raw.Zip);
        if (zip is not null && !Zip5.IsMatch(zip)) { problem = Fail("zip is not 5 digits"); return null; }
        if (raw.RecordsArea is not { } recordsArea) { problem = Fail("records_area missing"); return null; }
        if (raw.Valuation is < 0) { problem = Fail("negative valuation"); return null; }
        if (!DateTime.TryParse(raw.ScrapedAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var scrapedAt))
        { problem = Fail("scraped_at is not a date and time"); return null; }

        return new RoofRow(key, address, Short(raw.City, 80), zip, Short(raw.County, 80)?.ToUpperInvariant(),
            kind, date, source, recordId, Short(raw.BuildingType, 80), Short(raw.Contractor, 200),
            raw.Valuation is 0 ? null : raw.Valuation,
            DateTime.SpecifyKind(scrapedAt, DateTimeKind.Utc), recordsArea, SafeUrl(raw.RecordUrl));
    }

    /// <summary>Only an absolute http(s) link is kept; anything else is dropped, never shown.</summary>
    public static string? SafeUrl(string? value)
    {
        var url = Clean(value);
        if (url is null || url.Length > 500) return null;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;
    }

    private static string? Clean(string? value)
    {
        if (value is null) return null;
        var trimmed = Regex.Replace(value, @"\s+", " ").Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static string? Short(string? value, int max) => Clean(value) is { } v ? (v.Length <= max ? v : v[..max]) : null;
}
