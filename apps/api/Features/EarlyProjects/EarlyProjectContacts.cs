using System.Globalization;
using System.Text.RegularExpressions;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>The names on an early project in the order a subscriber should try them, each with
/// what the record shows about it. A name the project's own record states comes first, then the
/// contractor on the newest trade permit at the address, then the parcel taxpayer. A contractor
/// on a fire permit is left out: that is the trade the subscriber is in. Nothing is looked up
/// here; a company name may carry the offer of its public listing, a person's name never does.</summary>
public static partial class EarlyProjectContacts
{
    public const int Max = 3;

    public const string OnRecordReason = "This record names them.";
    public const string ContractorReason =
        "Named on a trade permit issued at this address, which may be for a different job there. A contractor on site can usually say who is running the work.";
    public const string TaxpayerReason =
        "The name on the city's parcel file. It may be a holding company rather than the party behind the project.";

    public static IReadOnlyList<EarlyProjectContactDto> For(EarlyProject project, bool businessListings) =>
        EarlyProjectRecord.ReadParties(project.Parties)
            .Where(p => !p.IsFirePermitContractor)
            .Select((party, index) => (party, index))
            .OrderBy(x => Rank(x.party))
            .ThenByDescending(x => x.party.Role == EarlyProjectParty.Contractor ? IssuedOn(x.party.Note) : null)
            .ThenBy(x => x.index)
            .Select(x => x.party)
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Max)
            .Select(p => new EarlyProjectContactDto(p.Role, p.Name, Reason(p), p.SourceUrl, p.Note,
                businessListings && BusinessNames.LooksLikeBusiness(p.Name)))
            .ToList();

    private static int Rank(EarlyProjectParty party) =>
        party.OnRecord ? 0 : party.Role == EarlyProjectParty.Contractor ? 1 : 2;

    private static string Reason(EarlyProjectParty party) =>
        party.OnRecord ? OnRecordReason : party.Role == EarlyProjectParty.Contractor ? ContractorReason : TaxpayerReason;

    // The note ends "issued 2026-11-19" when the permit gives a date.
    private static DateOnly? IssuedOn(string? note) =>
        note is not null && Issued().Match(note) is { Success: true } m
        && DateOnly.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
            ? on : null;

    [GeneratedRegex(@"\bissued (\d{4}-\d{2}-\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex Issued();
}
