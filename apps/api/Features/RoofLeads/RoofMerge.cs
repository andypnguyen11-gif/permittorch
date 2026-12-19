using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>The merge rules of the roofing scraper (src/merge/merge.ts), ported exactly:
/// the roof date is the newest entire re-roof, new build or year built, and on the same date an
/// entire re-roof beats a new build beats year built. A partial re-roof never resets roof age.
/// Confidence: entire re-roof high, new build medium, year built medium where roofing work is
/// recorded and low elsewhere.</summary>
public static class RoofMerge
{
    private static int Strength(RoofEventKind kind) => kind switch
    {
        RoofEventKind.EntireReroof => 3,
        RoofEventKind.NewBuild => 2,
        RoofEventKind.YearBuilt => 1,
        RoofEventKind.PartialReroof => 0,
        _ => -1,
    };

    public static bool ResetsAge(RoofEventKind kind) =>
        kind is RoofEventKind.EntireReroof or RoofEventKind.NewBuild or RoofEventKind.YearBuilt;

    public static bool IsWork(RoofEventKind kind) =>
        kind is RoofEventKind.EntireReroof or RoofEventKind.PartialReroof or RoofEventKind.NewBuild;

    /// <summary>Sets the home's roof date, confidence and partial re-roof from its events.</summary>
    public static void Apply(RoofProperty home)
    {
        var events = home.Events;
        RoofEventRecord? primary = null;
        foreach (var e in events.Where(e => ResetsAge(e.Kind)))
        {
            if (primary is null || e.EventDate > primary.EventDate
                || (e.EventDate == primary.EventDate && Strength(e.Kind) > Strength(primary.Kind)))
                primary = e;
        }

        home.RecordsArea = events.Any(e => e.RecordsArea);
        home.RoofEvent = primary?.Kind;
        home.RoofDate = primary?.EventDate;
        home.RoofSource = primary?.Source;
        home.RoofSourceRecordId = primary?.SourceRecordId;
        home.Confidence = primary is null ? null : primary.Kind switch
        {
            RoofEventKind.EntireReroof => RoofConfidence.High,
            RoofEventKind.NewBuild => RoofConfidence.Medium,
            _ => home.RecordsArea ? RoofConfidence.Medium : RoofConfidence.Low,
        };
        home.PartialReroofDate = events
            .Where(e => e.Kind == RoofEventKind.PartialReroof && (primary is null || e.EventDate > primary.EventDate))
            .Select(e => (DateOnly?)e.EventDate)
            .Max();
        home.LastCheckedOn = events.Where(e => e.Kind == RoofEventKind.Checked).Select(e => (DateOnly?)e.EventDate).Max();
        home.LatestWorkOn = events.Where(e => IsWork(e.Kind)).Select(e => (DateOnly?)e.EventDate).Max();
        if (primary is not null && primary.BuildingType is not null) home.BuildingType = primary.BuildingType;
        else home.BuildingType ??= events.Select(e => e.BuildingType).FirstOrDefault(b => b is not null);
        // The windstorm and appraisal files write the address as the home's own; a permit's
        // address line is often cut short.
        var named = events.FirstOrDefault(e => e.Source is RoofSource.TdiWindstorm or RoofSource.Hcad);
        if (named is not null) home.Address = named.Address;
    }
}
