using System.Globalization;
using System.Text.Json;
using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Removals;
using PermitTorch.Api.Infrastructure.EarlyProjects;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>A party as the record itself names it. Two roles come from a different public record
/// of the same city, joined on the project's parcel (owner decisions, 2026-12-02), and are always
/// labelled as such: <see cref="Taxpayer"/>, the taxpayer on the parcel file, and
/// <see cref="Contractor"/>, the contractor named on a trade permit issued at the parcel.</summary>
/// <param name="SourceUrl">The parcel or permit record that states a taxpayer's or contractor's name.</param>
/// <param name="Note">For a contractor, the permit that names them.</param>
/// <param name="Phone">For a <see cref="Contact"/>, the phone the same government list prints beside
/// them (owner decision, 2026-12-15). Null for every other role.</param>
public sealed record EarlyProjectParty(string Role, string Name, string? SourceUrl = null, string? Note = null,
    string? Phone = null)
{
    public const string Applicant = "applicant";
    public const string Owner = "owner";
    public const string Other = "other";
    public const string Taxpayer = "taxpayer";
    public const string Contractor = "contractor";
    /// <summary>The owner's contact person as the state's housing tax credit list prints them.</summary>
    public const string Contact = "contact";

    /// <summary>True when the project's own record states this name.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool OnRecord => Role is not (Taxpayer or Contractor);

    /// <summary>True for a contractor named on a fire permit. The note opens with the city's own
    /// permit type ("Fire Alarm Permit FA2026-…").</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFirePermitContractor =>
        Role == Contractor && Note is not null && Note.StartsWith("Fire", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A dataset item, checked and in the stored project's terms. Null fields mean the
/// record did not say; a merge never overwrites a stored value with one.</summary>
public sealed record EarlyProjectRecord(
    string SourceId, string ExternalId, EarlyProjectKind Kind, EarlyProjectCaseType CaseType,
    string? CaseNumber, string Title, string? Description, string? Status,
    DateOnly? StatusOn, DateOnly? FiledOn, DateOnly? MeetingOn, string? MeetingBody, string? PropertyUse,
    string? Street, string? City, string? State, string? Zip, double? Latitude, double? Longitude,
    IReadOnlyList<EarlyProjectParty> Parties, string? RecordUrl, string? DocumentUrl, string? PortalUrl)
{
    public const int MaxTitle = 200;
    public const int MaxDescription = 4000;
    public const int MaxParties = 8;
    public const int MaxNote = 200;
    public const int MaxPhone = 40;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Null with a reason when the item cannot be stored as a project.</summary>
    public static EarlyProjectRecord? From(RawEarlyProject raw, out string? problem)
    {
        problem = null;
        var sourceId = Clean(raw.SourceId);
        var externalId = Clean(raw.RecordId);
        var title = Clean(raw.Title);
        if (sourceId is null) { problem = "no sourceId"; return null; }
        if (externalId is null) { problem = "no recordId"; return null; }
        if (title is null) { problem = "no title"; return null; }

        EarlyProjectKind kind;
        switch (Clean(raw.Kind)?.ToLowerInvariant())
        {
            case "building_application": kind = EarlyProjectKind.BuildingApplication; break;
            case "planning_case": kind = EarlyProjectKind.PlanningCase; break;
            case "housing_credit": kind = EarlyProjectKind.HousingCredit; break;
            default: problem = $"unknown kind '{raw.Kind}'"; return null;
        }

        var parties = (raw.Parties ?? [])
            .Where(p => p is not null && Clean(p.Name) is { Length: <= 200 })
            .Select(p => new EarlyProjectParty(ParseRole(p.Role), Clean(p.Name)!, Url(p.SourceUrl),
                Clean(p.Note) is { } note ? (note.Length > MaxNote ? note[..MaxNote] : note) : null,
                ParseRole(p.Role) == EarlyProjectParty.Contact && Clean(p.Phone) is { Length: <= MaxPhone } phone ? phone : null))
            .DistinctBy(p => (p.Role, p.Name, p.Note))
            .Take(MaxParties)
            .ToList();

        return new EarlyProjectRecord(
            sourceId, externalId, kind, ParseCaseType(raw.CaseType), Clean(raw.CaseNumber),
            Cut(title, MaxTitle)!, Cut(Clean(raw.Description), MaxDescription), Clean(raw.Status),
            Date(raw.StatusDate), Date(raw.FiledDate), Date(raw.MeetingDate), Clean(raw.MeetingBody),
            Clean(raw.PropertyUse),
            Clean(raw.Address?.Street), Clean(raw.Address?.City) ?? Clean(raw.Jurisdiction?.City),
            Clean(raw.Address?.State) ?? Clean(raw.Jurisdiction?.State), Clean(raw.Address?.Zip),
            Coordinate(raw.Address?.Latitude, 90), Coordinate(raw.Address?.Longitude, 180),
            parties, Url(raw.RecordUrl), Url(raw.DocumentUrl), Url(raw.PortalUrl));
    }

    /// <summary>The latest of the record's own dates: what "recent" means for a project.</summary>
    public static DateOnly? Activity(DateOnly? filed, DateOnly? status, DateOnly? meeting)
    {
        DateOnly? latest = null;
        foreach (var d in new[] { filed, status, meeting })
            if (d is { } value && (latest is null || value > latest)) latest = value;
        return latest;
    }

    public static IReadOnlyList<EarlyProjectParty> ReadParties(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<EarlyProjectParty>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>The parties that may be stored: a name on the removal list is dropped, and a phone
    /// on it is blanked.</summary>
    public static string WriteParties(IEnumerable<EarlyProjectParty> parties, RemovalSet removals) =>
        JsonSerializer.Serialize(parties.Where(p => !removals.IsRemovedName(p.Name))
            .Select(p => removals.IsRemovedPhone(p.Phone) ? p with { Phone = null } : p).ToList(), Json);

    private static EarlyProjectCaseType ParseCaseType(string? value) => Clean(value)?.ToLowerInvariant() switch
    {
        "site_plan" => EarlyProjectCaseType.SitePlan,
        "special_land_use" => EarlyProjectCaseType.SpecialLandUse,
        "rezoning" => EarlyProjectCaseType.Rezoning,
        "planned_development" => EarlyProjectCaseType.PlannedDevelopment,
        "subdivision_condo" => EarlyProjectCaseType.SubdivisionCondo,
        "variance" => EarlyProjectCaseType.Variance,
        "new_construction" => EarlyProjectCaseType.NewConstruction,
        "addition" => EarlyProjectCaseType.Addition,
        "alteration" => EarlyProjectCaseType.Alteration,
        "change_of_use" => EarlyProjectCaseType.ChangeOfUse,
        "affordable_housing" => EarlyProjectCaseType.AffordableHousing,
        _ => EarlyProjectCaseType.Other,
    };

    private static string ParseRole(string? role) => Clean(role)?.ToLowerInvariant() switch
    {
        EarlyProjectParty.Applicant => EarlyProjectParty.Applicant,
        EarlyProjectParty.Owner => EarlyProjectParty.Owner,
        EarlyProjectParty.Taxpayer => EarlyProjectParty.Taxpayer,
        EarlyProjectParty.Contractor => EarlyProjectParty.Contractor,
        EarlyProjectParty.Contact => EarlyProjectParty.Contact,
        _ => EarlyProjectParty.Other,
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Cut(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max].TrimEnd();

    // Only http(s) links are ever stored: they are rendered as links.
    private static string? Url(string? value) =>
        Clean(value) is { } text && Uri.TryCreate(text, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? text : null;

    private static double? Coordinate(double? value, double limit) =>
        value is { } v && !double.IsNaN(v) && v != 0 && Math.Abs(v) <= limit ? v : null;

    // "2026-08-21", or the date part of an ISO timestamp.
    private static DateOnly? Date(string? value)
    {
        var text = Clean(value);
        if (text is null) return null;
        if (text.Length >= 10 && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            return date;
        return null;
    }
}
