using System.Text.RegularExpressions;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>Ties a project on the state's housing tax credit lists to the building application or
/// planning case at the same address, so one project is listed once. The match is the address the
/// list prints: the city, the street name and one of its house numbers. One address can hold two
/// projects (a stadium and the apartments beside it), so the other record must also describe housing
/// or print the listed project's name.</summary>
public static partial class EarlyProjectHousing
{
    public const string AwardedStatus = "On the award list";
    public const string AppliedStatus = "Applied";
    public const string NotAwardedStatus = "Not on the award list";

    public static bool HasStatus(EarlyProject project, string status) =>
        project.Status?.StartsWith(status, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Whether the listed project's text prints this house number on this street.</summary>
    public static bool Covers(string? listedText, string? street)
    {
        if (listedText is null || street is null || Street().Match(street.Trim()) is not { Success: true } m) return false;
        var name = Suffix().Replace(m.Groups["name"].Value.Trim(), "").Trim();
        if (name.Length == 0) return false;
        var direction = m.Groups["dir"].Value;
        // The run of house numbers written before the street name: "7225, 7226 and 7263 Archdale".
        var listed = new Regex($@"(?<![\w-])(?<numbers>\d{{1,6}}(?:(?:\s*,\s*(?:and\s+)?|\s+and\s+|\s*&\s*)\d{{1,6}})*)\s+(?:(?<dir>[NSEW]|North|South|East|West)\.?\s+)?{Regex.Escape(name)}\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return listed.Matches(listedText).Any(hit =>
            (direction.Length == 0 || hit.Groups["dir"].Length == 0
                || char.ToUpperInvariant(direction[0]) == char.ToUpperInvariant(hit.Groups["dir"].Value[0]))
            && Numbers().Matches(hit.Groups["numbers"].Value).Any(n => n.Value == m.Groups["number"].Value));
    }

    public static bool SameSite(EarlyProject housing, EarlyProject other) =>
        housing.City is not null && string.Equals(housing.City, other.City, StringComparison.OrdinalIgnoreCase)
        && string.Equals(housing.State, other.State, StringComparison.OrdinalIgnoreCase)
        && Covers(housing.Description, other.Street);

    /// <summary>Whether the application or case is for the listed project, not just at its address.</summary>
    public static bool SameProject(EarlyProject housing, EarlyProject other)
    {
        if (!SameSite(housing, other)) return false;
        var text = $"{other.Title} {other.Description}";
        // The list's title is "<name>, N units".
        var name = housing.Title.Split(',')[0].Trim();
        return HousingWords().IsMatch(text) || (name.Length > 0 && text.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Sets every listed housing project's standing from what else is open now. Called
    /// after scoring, which knows one project at a time.</summary>
    public static void MarkListedElsewhere(IReadOnlyCollection<EarlyProject> projects)
    {
        var open = projects.Where(p => p.Kind != EarlyProjectKind.HousingCredit && p.Standing == EarlyProjectStanding.Open).ToList();
        foreach (var housing in projects.Where(p => p.Kind == EarlyProjectKind.HousingCredit
            && p.Standing is EarlyProjectStanding.Open or EarlyProjectStanding.ListedElsewhere))
        {
            housing.Standing = open.Any(p => SameProject(housing, p))
                ? EarlyProjectStanding.ListedElsewhere : EarlyProjectStanding.Open;
        }
    }

    [GeneratedRegex(@"^(?<number>\d{1,6})\s+(?:(?<dir>[NSEW]|North|South|East|West)\.?\s+)?(?<name>[^,#]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Street();

    [GeneratedRegex(@"\s+(?:Road|Rd|Street|St|Avenue|Ave|Boulevard|Blvd|Drive|Dr|Highway|Hwy|Lane|Ln|Court|Ct|Parkway|Pkwy|Place|Pl|Way|Trail|Trl|Circle|Cir|Terrace|Ter)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Suffix();

    [GeneratedRegex(@"\b(?:apartments?|multi(?:ple)?[- ]?family|multi[- ]?(?:unit|dwelling)|townho(?:use|me)s?|condominiums?|lofts|affordable\s+housing|housing\s+(?:development|project|units?)|residential\s+(?:building|development|units?)|(?:senior|assisted|independent|supportive)\s+(?:senior\s+)?(?:living|housing)|\d{1,4}\s*-?\s*(?:(?:residential|dwelling|apartment|housing|living)\s+)?units?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HousingWords();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Numbers();
}
