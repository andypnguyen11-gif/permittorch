using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.EarlyProjects;

// Subscriber wire shapes. Labels are worked out here, so the web app holds no rule about them.
// A party is a name the record itself states, or (role "taxpayer") the taxpayer on the city's
// parcel file for the project's parcel. Only a role "contact" from the state's housing list has a
// phone, and it is sent with the contacts on the detail response only.
// SourceUrl: the parcel record that states a taxpayer's name; null for names on the project's own record.
// Note: for a contractor, the trade permit that names them.
// CanFindListing: the name reads as a company and a business directory is configured, so the
// subscriber may ask for its public listing. Never true for a person's name.
public sealed record EarlyProjectPartyDto(string Role, string Name, string? SourceUrl = null, string? Note = null,
    bool CanFindListing = false);

// Public business listings matching a company name on the project. Passed through, never stored.
public sealed record BusinessListingDto(string Name, string? Address, string? Phone, string? Website, string? MapsUrl);
public sealed record BusinessListingsDto(string SearchedFor, IReadOnlyList<BusinessListingDto> Listings);

// A place the subscriber can look for a contact themselves; PermitTorch fetches none of them.
public sealed record EarlyProjectLookupDto(string Label, string Url, string Hint);

// A name on the project in the order to try it: Reason says what the record shows about it.
// Phone: the number the state's housing list prints for its contact.
public sealed record EarlyProjectContactDto(string Role, string Name, string Reason, string? SourceUrl = null,
    string? Note = null, bool CanFindListing = false, string? Phone = null);

public sealed record EarlyProjectSignalDto(string SignalType, string Description, int Weight);

public sealed record EarlyProjectDto(
    Guid Id, string MarketSlug, string MarketName, string SourceName,
    EarlyProjectKind Kind, string KindLabel, EarlyProjectCaseType CaseType, string CaseTypeLabel,
    string? CaseNumber, string Title, string? Description, string StageLabel,
    string? Status, DateOnly? StatusOn, DateOnly? FiledOn, DateOnly? MeetingOn, string? MeetingBody,
    string? PropertyUse, string? Street, string? City, string? State, string? Zip,
    IReadOnlyList<EarlyProjectPartyDto> Parties,
    string? RecordUrl, string? DocumentUrl, string? PortalUrl,
    int Score, string Reason, bool IsNew, DateTime FirstSeenAt, DateTime LastSeenAt,
    IReadOnlyList<EarlyProjectSignalDto>? Signals = null,
    IReadOnlyList<EarlyProjectLookupDto>? Lookups = null,
    IReadOnlyList<EarlyProjectContactDto>? Contacts = null);

public sealed record EarlyProjectCityDto(string City, string? State, int Count);

// LastCheckedAt: the latest successful read of any early-project source in view.
public sealed record EarlyProjectsResponseDto(
    IReadOnlyList<EarlyProjectDto> Items, int Total, int Page, int PageSize,
    IReadOnlyList<EarlyProjectCityDto> Cities, DateTime? LastCheckedAt);
