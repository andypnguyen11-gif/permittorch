using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Scoring;

namespace PermitTorch.Api.Features.SocialLeads;

public sealed record SocialScore(int Score, IReadOnlyList<ScoredSignal> Signals);

/// <summary>Deterministic, rule-based 0-100 score for a social lead. Weights come from configuration
/// and every point is a stored signal that says what the post itself says. Age is not scored: the
/// list is ordered and filtered by the post's date instead, so a score never goes stale.</summary>
public sealed class SocialLeadScoringEngine(SocialLeadScoringOptions options)
{
    public SocialScore Score(SocialLead lead)
    {
        var signals = new List<ScoredSignal>();
        void Add(string type, string description)
        {
            if (options.Weights.TryGetValue(type, out var weight) && weight != 0)
                signals.Add(new ScoredSignal(type, description, weight));
        }
        var text = SocialPostClassifier.Normalize(lead.Message);
        var trade = lead.Trade == SocialTrade.Roofing ? "a roofer" : "a fire-protection contractor";

        Add(SocialSignals.Base, lead.Source == SocialSource.Nextdoor
            ? "Baseline for a public post from a neighbor in this area"
            : "Baseline for a public post that names a place in this area");
        if (lead.Kind == SocialLeadKind.Request)
        {
            Add(SocialSignals.AsksForContractor, $"The post asks for {trade}");
            if (SocialPostClassifier.UrgentWords.IsMatch(text)) Add(SocialSignals.Urgent, "The post describes a leak or asks for someone quickly");
            if (lead.Trade == SocialTrade.Roofing)
            {
                if (SocialPostClassifier.ReplacementWords.IsMatch(text)) Add(SocialSignals.FullReplacement, "The post mentions a new roof or a replacement");
                if (SocialPostClassifier.InsuranceWords.IsMatch(text)) Add(SocialSignals.InsuranceClaim, "The post mentions insurance, hail or storm damage");
                if (SocialPostClassifier.QuoteWords.IsMatch(text)) Add(SocialSignals.AsksForQuote, "The post asks about a quote, an estimate or the cost");
            }
            if (SocialPostClassifier.CommercialWords.IsMatch(text)) Add(SocialSignals.CommercialProperty, "The post mentions a commercial property");
            if (lead.GroupName is not null) Add(SocialSignals.LocalGroup, "Posted in a public group");
            if (lead.CommentsCount >= options.ManyRepliesAt)
                Add(SocialSignals.ManyReplies, $"{lead.CommentsCount} comments already: others have likely answered");
        }
        else
        {
            Add(SocialSignals.OpeningAnnounced, "The post announces an opening or a new location");
            if (SocialPostClassifier.ConstructionWords.IsMatch(text)) Add(SocialSignals.ConstructionUnderway, "The post mentions construction, a build-out or permits");
            if (SocialPostClassifier.FoodWords.IsMatch(text)) Add(SocialSignals.FoodService, "The post mentions a restaurant, bar or kitchen");
            if (SocialPostClassifier.LargeWords.IsMatch(text)) Add(SocialSignals.LargeOccupancy, "The post mentions a hotel, apartments, a warehouse or a large building");
        }
        return new SocialScore(Math.Clamp(signals.Sum(s => s.Weight), 0, 100), signals);
    }

    /// <summary>Scores the lead and replaces its stored signals. When the weights sum outside 0-100
    /// the score is clamped and one balancing signal keeps the signals adding up to it.</summary>
    public void Apply(AppDbContext db, SocialLead lead)
    {
        var result = Score(lead);
        db.RemoveRange(lead.Signals);
        lead.Signals.Clear();
        var signals = result.Signals.ToList();
        var gap = result.Score - signals.Sum(s => s.Weight);
        if (gap != 0) signals.Add(new ScoredSignal("SCORE_LIMIT", "Scores run from 0 to 100", gap));
        foreach (var s in signals)
        {
            var row = new SocialLeadSignal
            {
                Id = Guid.NewGuid(), SocialLeadId = lead.Id, SignalType = s.SignalType, Description = s.Description, Weight = s.Weight,
            };
            lead.Signals.Add(row);
            db.Add(row);
        }
        lead.Score = result.Score;
    }
}
