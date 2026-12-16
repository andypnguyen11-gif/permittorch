using System.Globalization;
using System.Text.RegularExpressions;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>The names on an early project in the order a subscriber should try them, each with
/// what the record shows about it. The contact the state's housing list prints with a phone comes
/// first, then a name the project's own record states, then the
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

    public const string ListedContactReason =
        "Michigan's housing tax credit list names them as the owner's contact for this project.";

    /// <param name="housing">Projects on the state's housing list that print this project's address.</param>
    public static IReadOnlyList<EarlyProjectContactDto> For(EarlyProject project, bool businessListings,
        IReadOnlyCollection<EarlyProject>? housing = null) =>
        (housing ?? [])
            .SelectMany(h => EarlyProjectRecord.ReadParties(h.Parties)
                .Where(p => p.Role == EarlyProjectParty.Contact)
                .Select(p => (party: p, reason: $"Michigan's housing tax credit list names them as the owner's contact for {h.Title}, which lists this address.")))
            .Concat(EarlyProjectRecord.ReadParties(project.Parties)
                .Where(p => !p.IsFirePermitContractor)
                .Select(p => (party: p, reason: Reason(p))))
            .Select((x, index) => (x.party, x.reason, index))
            .OrderBy(x => Rank(x.party))
            .ThenByDescending(x => x.party.Role == EarlyProjectParty.Contractor ? IssuedOn(x.party.Note) : null)
            .ThenBy(x => x.index)
            .DistinctBy(x => x.party.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Max)
            .Select(x => new EarlyProjectContactDto(x.party.Role, x.party.Name, x.reason, x.party.SourceUrl, x.party.Note,
                businessListings && x.party.Phone is null && BusinessNames.LooksLikeBusiness(x.party.Name), x.party.Phone))
            .ToList();

    private static int Rank(EarlyProjectParty party) =>
        party.Role == EarlyProjectParty.Contact ? 0 : party.OnRecord ? 1 : party.Role == EarlyProjectParty.Contractor ? 2 : 3;

    private static string Reason(EarlyProjectParty party) =>
        party.Role == EarlyProjectParty.Contact ? ListedContactReason
            : party.OnRecord ? OnRecordReason : party.Role == EarlyProjectParty.Contractor ? ContractorReason : TaxpayerReason;

    // The note ends "issued 2026-11-19" when the permit gives a date.
    private static DateOnly? IssuedOn(string? note) =>
        note is not null && Issued().Match(note) is { Success: true } m
        && DateOnly.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
            ? on : null;

    [GeneratedRegex(@"\bissued (\d{4}-\d{2}-\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex Issued();
}
