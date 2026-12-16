using System.Globalization;
using PermitTorch.Api.Data;
using PermitTorch.Api.Domain.Scoring;

namespace PermitTorch.Api.Features.EarlyProjects;

public sealed record EarlyProjectScore(int Score, EarlyProjectStanding Standing, string Reason,
    IReadOnlyList<ScoredSignal> Signals);

/// <summary>Deterministic, rule-based score for a project found before its fire-protection
/// permits. Weights come from configuration and every point is a signal row. A signal says what
/// the record shows, never that fire work is required or unassigned, and never carries a
/// person's name. Separate from the fire ScoringEngine: the two never mix.</summary>
public sealed class EarlyProjectScoringEngine(EarlyProjectScoringOptions options)
{
    public EarlyProjectScore Score(EarlyProject project, DateOnly today)
    {
        var reading = EarlyProjectReader.Read(project.Title, project.Description, project.PropertyUse);
        var signals = new List<ScoredSignal>();
        void Add(string type, string description)
        {
            if (options.Weights.TryGetValue(type, out var weight) && weight != 0)
                signals.Add(new ScoredSignal(type, description, weight));
        }

        Add(EarlyProjectSignals.Base, "Baseline for a project found before any fire-protection permit");

        switch (project.CaseType)
        {
            case EarlyProjectCaseType.SitePlan:
                Add(EarlyProjectSignals.SitePlan, "A site plan is up for review");
                break;
            case EarlyProjectCaseType.PlannedDevelopment:
                Add(EarlyProjectSignals.PlannedDevelopment, "A planned development is up for review");
                break;
            case EarlyProjectCaseType.SpecialLandUse:
                Add(EarlyProjectSignals.SpecialLandUse, "A special land use is requested");
                break;
            case EarlyProjectCaseType.Rezoning:
                Add(EarlyProjectSignals.Rezoning, "A rezoning is requested");
                break;
        }

        var newConstruction = reading.NewConstruction || project.CaseType == EarlyProjectCaseType.NewConstruction;
        var changeOfUse = reading.ChangeOfUse || project.CaseType == EarlyProjectCaseType.ChangeOfUse;
        var addition = reading.Addition || project.CaseType == EarlyProjectCaseType.Addition;
        if (newConstruction) Add(EarlyProjectSignals.NewConstruction, "The record describes new construction");
        if (changeOfUse) Add(EarlyProjectSignals.ChangeOfUse, "The record describes a change of use or occupancy");
        if (reading.BuildOut) Add(EarlyProjectSignals.BuildOut, "The record describes an interior build-out or renovation");
        if (addition && !newConstruction) Add(EarlyProjectSignals.Addition, "The record describes an addition or expansion");

        if (reading.MultiUnitHousing)
            Add(EarlyProjectSignals.MultiUnitHousing, "The record describes apartments, a hotel or other multi-unit housing");
        if (reading.AssemblyOrInstitutional)
            Add(EarlyProjectSignals.AssemblyOrInstitutional,
                "The record describes a restaurant, school, clinic, place of worship or similar occupancy");
        if (reading.CommercialOrIndustrial)
            Add(EarlyProjectSignals.CommercialOrIndustrial, "The record describes a commercial or industrial property");

        var housing = project.Kind == EarlyProjectKind.HousingCredit;
        if (housing && EarlyProjectHousing.HasStatus(project, EarlyProjectHousing.AwardedStatus))
            Add(EarlyProjectSignals.HousingAwarded, "The state's housing tax credit award list names this project");
        else if (housing && EarlyProjectHousing.HasStatus(project, EarlyProjectHousing.AppliedStatus))
            Add(EarlyProjectSignals.HousingApplied, "The project applied for state housing tax credits");

        if (LargeDescription(reading) is { } large) Add(EarlyProjectSignals.LargeProject, large);

        if (project.MeetingOn is { } meeting && meeting >= today)
            Add(EarlyProjectSignals.UpcomingMeeting, $"The meeting is on {EarlyProjectLabels.Date(meeting)}");

        // The newest filing or status date: a meeting date in the future is not "fresh" news.
        var lastChange = EarlyProjectRecord.Activity(project.FiledOn, project.StatusOn,
            project.MeetingOn is { } m && m <= today ? m : null);
        if (lastChange is { } changed)
        {
            var age = today.DayNumber - changed.DayNumber;
            if (age >= 0 && age <= options.FreshDays)
                Add(EarlyProjectSignals.Fresh, $"Filed or updated within the last {options.FreshDays} days");
        }

        var parties = EarlyProjectRecord.ReadParties(project.Parties);
        if (parties.Any(p => p.OnRecord))
            Add(EarlyProjectSignals.PartyNamed, "The record names the applicant or owner");
        // A fire alarm permit already at the address usually means the fire work has an installer,
        // so it never earns the contractor points and loses some instead.
        if (parties.Any(p => p.IsFirePermitContractor))
            Add(EarlyProjectSignals.FirePermitAtAddress, "A fire alarm permit was issued at this address in the last year");
        else if (parties.Any(p => p.Role == EarlyProjectParty.Contractor))
            Add(EarlyProjectSignals.TradeContractorNamed, "A trade permit issued at this address in the last year names a contractor");

        var occupancy = reading.NamesOccupancy;
        var describesWork = newConstruction || changeOfUse || reading.BuildOut || addition;
        var planningProject = project.CaseType is EarlyProjectCaseType.SitePlan
            or EarlyProjectCaseType.PlannedDevelopment or EarlyProjectCaseType.SpecialLandUse
            or EarlyProjectCaseType.Rezoning;

        var singleFamily = reading.SingleFamily && !occupancy;
        if (singleFamily)
            Add(EarlyProjectSignals.SingleFamily, "The record describes a house or other small residential work");
        // Exterior-only work stays minor whatever the building is: a new roof on a factory is still a roof.
        var minor = reading.MinorWork && !newConstruction && !changeOfUse && !reading.BuildOut && !addition;
        if (minor)
            Add(EarlyProjectSignals.MinorWork, "The record describes roofing, siding, signs or other exterior-only work");

        var activity = project.ActivityOn ?? EarlyProjectRecord.Activity(project.FiledOn, project.StatusOn, project.MeetingOn);
        var idleDays = activity is { } last ? today.DayNumber - last.DayNumber : (int?)null;
        if (!housing && idleDays > options.StaleAfterDays)
            Add(EarlyProjectSignals.Stale, $"Nothing new on the record for more than {options.StaleAfterDays} days");

        EarlyProjectStanding standing;
        if (idleDays > (housing ? options.HousingAgedAfterDays : options.AgedAfterDays)) standing = EarlyProjectStanding.Aged;
        else if (housing) standing = EarlyProjectHousing.HasStatus(project, EarlyProjectHousing.NotAwardedStatus)
            ? EarlyProjectStanding.LowRelevance : EarlyProjectStanding.Open;
        else if (singleFamily || minor) standing = EarlyProjectStanding.LowRelevance;
        // A record that says nothing about the work or the property gives a contractor nothing to act on.
        else if (!occupancy && !describesWork && !planningProject) standing = EarlyProjectStanding.LowRelevance;
        else if (project.CaseType is EarlyProjectCaseType.SubdivisionCondo or EarlyProjectCaseType.Variance && !occupancy)
            standing = EarlyProjectStanding.LowRelevance;
        else standing = EarlyProjectStanding.Open;

        return new EarlyProjectScore(Math.Clamp(signals.Sum(s => s.Weight), 0, 100), standing,
            Reason(project, today), signals);
    }

    private string? LargeDescription(EarlyProjectReading reading)
    {
        if (reading.Units is { } units && units >= options.LargeUnits)
            return $"The record describes {units.ToString("N0", CultureInfo.InvariantCulture)} units";
        if (reading.Stories is { } stories && stories >= options.LargeStories)
            return $"The record describes a {stories}-story building";
        if (reading.SquareFeet is { } feet && feet >= options.LargeSquareFeet)
            return $"The record describes {feet.ToString("N0", CultureInfo.InvariantCulture)} sq ft";
        return null;
    }

    /// <summary>One sentence on where the project stands, from the record's own dates and words.</summary>
    public static string Reason(EarlyProject project, DateOnly today)
    {
        var stage = EarlyProjectLabels.Stage(project.Kind, project.Status, project.MeetingOn, project.MeetingBody, today);
        if (project.Kind == EarlyProjectKind.PlanningCase)
            return $"{stage}: {EarlyProjectLabels.CaseType(project.CaseType).ToLowerInvariant()}.";

        if (project.Kind == EarlyProjectKind.HousingCredit)
            return project.StatusOn is { } listed ? $"{project.Status}, published {EarlyProjectLabels.Date(listed)}." : $"{stage}.";

        var filed = project.FiledOn is { } f ? $"Building application filed {EarlyProjectLabels.Date(f)}." : "Building application.";
        if (string.IsNullOrWhiteSpace(project.Status)) return filed;
        return project.StatusOn is { } on
            ? $"{filed} Status on {EarlyProjectLabels.Date(on)}: {project.Status.Trim()}."
            : $"{filed} Status: {project.Status.Trim()}.";
    }

    /// <summary>Applies a score to a tracked project: replaces its signal rows, so the stored
    /// score is always the sum of the stored signals.</summary>
    public void Apply(AppDbContext db, EarlyProject project, DateTime nowUtc)
    {
        var score = Score(project, DateOnly.FromDateTime(nowUtc));
        if (project.Signals.Count > 0)
        {
            db.RemoveRange(project.Signals);
            project.Signals.Clear();
        }
        foreach (var signal in score.Signals)
        {
            var row = new EarlyProjectSignal
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, SignalType = signal.SignalType,
                Description = signal.Description, Weight = signal.Weight,
            };
            project.Signals.Add(row);
            db.Add(row);
        }
        project.Score = score.Score;
        project.Standing = score.Standing;
        project.Reason = score.Reason;
        project.ScoredAt = nowUtc;
    }
}
