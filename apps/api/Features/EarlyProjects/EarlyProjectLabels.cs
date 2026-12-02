using System.Globalization;
using System.Text.RegularExpressions;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>The words shown beside an early project. They say what the record shows, never what
/// it implies, and never carry a person's name.</summary>
public static class EarlyProjectLabels
{
    public static string Kind(EarlyProjectKind kind) => kind switch
    {
        EarlyProjectKind.BuildingApplication => "Building application",
        EarlyProjectKind.PlanningCase => "Planning case",
        _ => "Project",
    };

    public static string CaseType(EarlyProjectCaseType type) => type switch
    {
        EarlyProjectCaseType.SitePlan => "Site plan",
        EarlyProjectCaseType.SpecialLandUse => "Special land use",
        EarlyProjectCaseType.Rezoning => "Rezoning",
        EarlyProjectCaseType.PlannedDevelopment => "Planned development",
        EarlyProjectCaseType.SubdivisionCondo => "Subdivision or site condominium",
        EarlyProjectCaseType.Variance => "Variance",
        EarlyProjectCaseType.NewConstruction => "New construction",
        EarlyProjectCaseType.Addition => "Addition",
        EarlyProjectCaseType.Alteration => "Alteration",
        EarlyProjectCaseType.ChangeOfUse => "Change of use",
        _ => "Other",
    };

    /// <summary>Where the project is, in the record's own terms. A building application's stage
    /// comes from the city's status words; a planning case's from its meeting date.</summary>
    public static string Stage(EarlyProjectKind kind, string? status, DateOnly? meetingOn, string? meetingBody,
        DateOnly today)
    {
        if (kind == EarlyProjectKind.PlanningCase)
        {
            var body = string.IsNullOrWhiteSpace(meetingBody) ? "planning" : meetingBody.Trim();
            if (meetingOn is not { } meeting) return $"On a {body} agenda";
            return meeting >= today
                ? $"On the {body} agenda for {Date(meeting)}"
                : $"Was on the {body} agenda of {Date(meeting)}";
        }

        if (string.IsNullOrWhiteSpace(status)) return "Application filed";
        if (Regex.IsMatch(status, @"\bapproved\b", RegexOptions.IgnoreCase)
            && !Regex.IsMatch(status, @"\bnot\s+approved\b|\bdisapproved\b", RegexOptions.IgnoreCase))
            return "Plans approved";
        if (Regex.IsMatch(status, @"review|routed|distribution|correction|resubmit", RegexOptions.IgnoreCase))
            return "In plan review";
        if (Regex.IsMatch(status, @"accepted|submitt|received|intake", RegexOptions.IgnoreCase))
            return "Application filed";
        return status.Trim();
    }

    public static string Date(DateOnly date) => date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
}
