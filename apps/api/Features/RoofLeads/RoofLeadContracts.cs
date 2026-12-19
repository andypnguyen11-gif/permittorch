using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.RoofLeads;

// Wire shapes. Every label is worded here, so the web app holds no rule about roofs.
public sealed record RoofEventDto(Guid Id, RoofSource Source, string SourceLabel, RoofEventKind Kind, string KindLabel,
    DateOnly EventDate, string Description, string SourceRecordId, string? Contractor, decimal? Valuation,
    string? BuildingType, string? RecordUrl, DateTime FirstSeenAt);

public sealed record RoofSignalDto(string SignalType, string Description, int Weight);

public sealed record RoofHomeDto(
    Guid Id, string MarketSlug, string Address, string? City, string? Zip, string? County, string? BuildingType,
    DateOnly? RoofDate, int? RoofAgeYears, RoofEventKind? RoofEvent, RoofConfidence? Confidence, string ConfidenceLabel,
    string Evidence, bool RecordsArea, DateOnly? PartialReroofDate, DateOnly? LastCheckedOn, DateOnly? LatestWorkOn,
    int Score, RoofOutcomeKind? MyOutcome, string? MyOutcomeLabel, DateTime FirstSeenAt,
    IReadOnlyList<RoofEventDto>? Events = null, IReadOnlyList<RoofSignalDto>? Signals = null);

public sealed record NewRoofDto(Guid EventId, Guid HomeId, string Address, string? City, string? Zip,
    RoofEventKind Kind, string KindLabel, DateOnly EventDate, RoofSource Source, string SourceLabel,
    string SourceRecordId, string Description, string? Contractor, decimal? Valuation, string? RecordUrl,
    DateTime FirstSeenAt);

public sealed record RoofZipDto(string Zip, int Homes);
public sealed record RoofMarketDto(string Slug, string Name, int Homes, IReadOnlyList<RoofZipDto> Zips);
public sealed record RoofSourceDto(RoofSource Source, string Label, DateOnly? NewestRecordOn, DateTime? LastUpdatedAt);
public sealed record RoofOverviewDto(IReadOnlyList<RoofMarketDto> Markets, IReadOnlyList<RoofSourceDto> Sources,
    DateTime? LastUpdatedAt);

public sealed record RoofOutcomeRequest(string? Outcome);
public sealed record RoofOptOutRequest(string? Note);
