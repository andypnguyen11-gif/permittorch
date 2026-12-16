using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PermitTorch.Api.Infrastructure.EarlyProjects;

// One dataset item of the private early-project-signals actor. This is the scraper's shape;
// Features/EarlyProjects maps it to the stored project and nothing else reads it. Init-only
// properties so a field the actor adds later never breaks parsing.
public sealed record RawEarlyProject
{
    public string? RecordId { get; init; }                 // "{sourceId}:{caseKey}", stable across runs
    public string? SourceId { get; init; }
    public string? Kind { get; init; }                     // building_application | planning_case | housing_credit
    public string? CaseType { get; init; }                 // site_plan | special_land_use | … | other
    public string? CaseNumber { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Status { get; init; }
    public string? StatusDate { get; init; }               // yyyy-MM-dd
    public string? FiledDate { get; init; }
    public string? MeetingDate { get; init; }
    public string? MeetingBody { get; init; }
    public string? PropertyUse { get; init; }              // the city's own property class for the parcel
    public RawEarlyProjectAddress? Address { get; init; }
    public RawEarlyProjectJurisdiction? Jurisdiction { get; init; }
    public IReadOnlyList<RawEarlyProjectParty>? Parties { get; init; }
    public string? RecordUrl { get; init; }
    public string? DocumentUrl { get; init; }
    public string? PortalUrl { get; init; }
    public string? ScrapedAt { get; init; }
}

public sealed record RawEarlyProjectAddress
{
    public string? Street { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? Zip { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}

public sealed record RawEarlyProjectJurisdiction
{
    public string? City { get; init; }
    public string? County { get; init; }
    public string? State { get; init; }
}

public sealed record RawEarlyProjectParty
{
    public string? Role { get; init; }                     // applicant | owner | other | taxpayer | contractor | contact
    public string? Name { get; init; }
    public string? SourceUrl { get; init; }                // taxpayer, contractor: the record that states the name
    public string? Note { get; init; }                     // contractor: the permit that names them
    public string? Phone { get; init; }                    // contact: the phone the same record prints
}

/// <summary>What the run's COVERAGE_REPORT says about each source. A source is trusted only when
/// its status is "ok" or "empty"; anything else, or a missing status, counts as failed.</summary>
public sealed record EarlyProjectCoverage(IReadOnlyList<EarlyProjectSourceOutcome> Sources, string RawJson)
{
    public static EarlyProjectCoverage? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        var sources = new List<EarlyProjectSourceOutcome>();
        if (root.TryGetProperty("sources", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (!item.TryGetProperty("sourceId", out var id) || id.ValueKind != JsonValueKind.String) continue;
                var sourceId = id.GetString();
                if (string.IsNullOrWhiteSpace(sourceId)) continue;
                var status = item.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String
                    ? s.GetString() : null;
                var ok = string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(status, "empty", StringComparison.OrdinalIgnoreCase);
                sources.Add(new EarlyProjectSourceOutcome(sourceId, ok));
            }
        }
        return new EarlyProjectCoverage(sources, raw);
    }
}

public sealed record EarlyProjectSourceOutcome(string SourceId, bool Ok);
