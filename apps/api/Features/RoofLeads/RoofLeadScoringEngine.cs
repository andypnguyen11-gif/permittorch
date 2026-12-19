using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Scoring;

namespace PermitTorch.Api.Features.RoofLeads;

public sealed record RoofScore(int Score, IReadOnlyList<ScoredSignal> Signals);

/// <summary>Deterministic, rule-based 0-100 score for a home. Weights come from configuration and
/// every point is a stored signal. The scraper's own roof age and confidence are never read.</summary>
public sealed class RoofLeadScoringEngine(RoofLeadScoringOptions options)
{
    public RoofLeadScoringOptions Options => options;

    /// <param name="recentNeighborReroofs">Entire re-roofs on the same street and ZIP, at other homes,
    /// in the last NeighborDays days.</param>
    public RoofScore Score(RoofProperty home, DateOnly today, int recentNeighborReroofs)
    {
        var signals = new List<ScoredSignal>();
        void Add(string type, string description)
        {
            if (options.Weights.TryGetValue(type, out var weight) && weight != 0)
                signals.Add(new ScoredSignal(type, description, weight));
        }

        Add(RoofSignals.Base, "Baseline for a home with a public roofing or building record");

        var age = RoofLabels.Age(home.RoofDate, today);
        if (home is { RoofDate: { } date, RoofEvent: { } kind } && age is { } years)
        {
            var dated = date.ToString("yyyy-MM-dd");
            if (years >= 20) Add(RoofSignals.RoofAge20Plus, $"Roof dated {dated}: {years} years old");
            else if (years >= 15) Add(RoofSignals.RoofAge15To19, $"Roof dated {dated}: {years} years old");

            if (kind is RoofEventKind.EntireReroof or RoofEventKind.NewBuild)
                Add(RoofSignals.DocumentedDate, kind == RoofEventKind.EntireReroof
                    ? "The roof date is a dated re-roof record"
                    : "The roof date is a new-build certificate");
            else if (kind == RoofEventKind.YearBuilt)
                Add(RoofSignals.YearBuiltOnly, "Dated by year built: no later roofing record found");

            if (kind == RoofEventKind.EntireReroof && years < options.RecentReroofYears)
                Add(RoofSignals.RecentEntireReroof, $"Entire re-roof {dated}, less than {options.RecentReroofYears} years ago");

            if (kind == RoofEventKind.YearBuilt && !home.RecordsArea)
                Add(RoofSignals.NoRecordsArea, "Roofing work here leaves no public record, so a missing record does not prove an old roof");
        }

        if (home.PartialReroofDate is { } partial && home.RoofDate is not null)
            Add(RoofSignals.NewerPartialReroof, $"Partial re-roof {partial:yyyy-MM-dd}, newer than the roof date");

        if (recentNeighborReroofs > 0 && home.Street is { } street)
            Add(RoofSignals.NeighborReroof, recentNeighborReroofs == 1
                ? $"A neighbour on {street} had an entire re-roof in the last {options.NeighborDays} days"
                : $"{recentNeighborReroofs} neighbours on {street} had entire re-roofs in the last {options.NeighborDays} days");

        return new RoofScore(Math.Clamp(signals.Sum(s => s.Weight), 0, 100), signals);
    }

    /// <summary>Replaces a tracked home's signals, so its score is always the sum of its signals.</summary>
    public void Apply(AppDbContext db, RoofProperty home, DateTime nowUtc, int recentNeighborReroofs)
    {
        var score = Score(home, DateOnly.FromDateTime(nowUtc), recentNeighborReroofs);
        if (home.Signals.Count > 0)
        {
            db.RemoveRange(home.Signals);
            home.Signals.Clear();
        }
        foreach (var signal in score.Signals)
        {
            var row = new RoofLeadSignal
            {
                Id = Guid.NewGuid(), PropertyId = home.Id, SignalType = signal.SignalType,
                Description = signal.Description, Weight = signal.Weight,
            };
            home.Signals.Add(row);
            db.Add(row);
        }
        home.Score = score.Score;
        home.ScoredAt = nowUtc;
    }
}
