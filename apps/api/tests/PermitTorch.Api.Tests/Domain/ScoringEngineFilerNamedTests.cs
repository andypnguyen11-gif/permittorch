using System;
using System.Linq;
using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Classification;
using PermitTorch.Api.Domain.Normalization;
using PermitTorch.Api.Domain.Scoring;
using Xunit;

namespace PermitTorch.Api.Tests.Domain;

// Detroit's trade-permit layers name whoever filed the permit and have no contractor column. A
// fire alarm permit a firm filed was being read as "no contractor listed", earned points for it,
// and went out in digests as an open job.
public class ScoringEngineFilerNamedTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    private static NormalizedPermit Permit(string? applicant = "Test Electric Company",
        bool sourceNamesFilerOnly = true, PermitScope? scope = PermitScope.FireWorkPermit,
        string? contractor = null)
        => new("detroit-bseed-fire-alarm-permits:FAP2026-00001", "detroit-bseed-fire-alarm-permits", "FAP2026-00001",
            "fire_alarm", "Install new fire alarm system | Fire Alarm Permit", PermitStatusKind.Active, null,
            "100 Test Ave", "Detroit", "MI", null, null, null, null, Now.AddDays(-2),
            null, null, null, contractor, "https://example.gov/record", "fp",
            RecordType: "permit", ApplicantName: applicant, Scope: scope,
            SourceNamesFilerOnly: sourceNamesFilerOnly);

    private static ScoreResult Score(NormalizedPermit permit) => new ScoringEngine(new ScoringOptions())
        .Score(permit, new ClassificationResult(FireCategory.FireAlarm, 0.9m, "fire_alarm"), Now);

    [Fact]
    public void A_fire_work_permit_with_a_named_filer_is_not_a_no_contractor_lead()
    {
        var result = Score(Permit());

        Assert.Equal(ContractorStatus.FilerNamed, result.ContractorStatus);
        Assert.Equal(LeadStanding.FireWorkPermitContractorNamed, result.Standing);
        Assert.DoesNotContain(result.Signals, s => s.SignalType == "NO_CONTRACTOR_LISTED");
        var signal = Assert.Single(result.Signals, s => s.SignalType == ScoringEngine.FilerNamedSignalType);
        Assert.Equal(-40, signal.Weight);
        Assert.Equal(Math.Clamp(result.Signals.Sum(s => s.Weight), 0, 100), result.Score);
    }

    [Fact]
    public void The_reason_says_what_the_record_shows_and_never_calls_the_filer_a_contractor()
    {
        var result = Score(Permit());

        Assert.StartsWith("This is the fire-alarm permit, and it names who filed it.", result.Reason);
        Assert.DoesNotContain("names a contractor", result.Reason);
        Assert.DoesNotContain("awarded", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void It_scores_below_the_same_permit_with_nobody_named()
    {
        Assert.True(Score(Permit()).Score < Score(Permit(applicant: null)).Score);
        Assert.Equal(ContractorStatus.NoContractorListed, Score(Permit(applicant: null)).ContractorStatus);
        Assert.Equal(LeadStanding.FireWorkPermitNoContractor, Score(Permit(applicant: null)).Standing);
    }

    // New York's job filings name the engineer who filed; that source is not marked filer-only
    // and its filings stay open leads.
    [Fact]
    public void A_source_not_marked_filer_only_is_read_exactly_as_before()
    {
        var result = Score(Permit(sourceNamesFilerOnly: false));

        Assert.Equal(ContractorStatus.NoContractorListed, result.ContractorStatus);
        Assert.Equal(LeadStanding.FireWorkPermitNoContractor, result.Standing);
    }

    [Fact]
    public void A_building_permit_from_a_filer_only_source_is_not_touched()
    {
        var result = Score(Permit(scope: PermitScope.BuildingPermit));

        Assert.Equal(ContractorStatus.NoContractorListed, result.ContractorStatus);
    }

    [Fact]
    public void A_named_contractor_still_wins_over_the_filer()
    {
        Assert.Equal(ContractorStatus.FireContractorNamed,
            Score(Permit(contractor: "Test Fire Protection")).ContractorStatus);
    }
}
