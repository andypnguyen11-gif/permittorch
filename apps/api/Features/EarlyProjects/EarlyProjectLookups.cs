using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>Where a subscriber can go to find a contact for an early project. These records carry
/// no phone or email, so each entry is a link the subscriber opens themselves: a web search for a
/// name the record gives, the state's business registry, the agenda document, the planning office.
/// Nothing is fetched, stored or looked up by PermitTorch.</summary>
public static class EarlyProjectLookups
{
    public const int MaxNames = 5;

    // The public business-entity search of each state the feed covers. Neither accepts a
    // prefilled name, so the link opens the search page.
    private static readonly Dictionary<string, (string Name, string Url)> Registries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MI"] = ("Michigan", "https://www.michigan.gov/corpentitysearch"),
        ["OH"] = ("Ohio", "https://businesssearch.ohiosos.gov/"),
    };

    public static IReadOnlyList<EarlyProjectLookupDto> For(EarlyProject project, DateOnly today)
    {
        var city = project.City ?? project.Source.City;
        var state = project.State ?? project.Source.State;
        var place = string.Join(" ", new[] { city, state }.Where(x => !string.IsNullOrWhiteSpace(x)));
        // Names the record states first, then the parcel taxpayer, then trade-permit contractors.
        // A contact the state's list prints with a phone needs no search.
        var parties = EarlyProjectRecord.ReadParties(project.Parties)
            .Where(p => p.Phone is null)
            .OrderBy(p => p.OnRecord ? 0 : p.Role == EarlyProjectParty.Taxpayer ? 1 : 2)
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Take(MaxNames).ToList();
        var lookups = new List<EarlyProjectLookupDto>();

        foreach (var party in parties)
            lookups.Add(new($"Search the web for {party.Name}", WebSearch($"\"{party.Name}\" {place}"),
                party.OnRecord
                    ? "A company's or organization's website or business listing usually gives a phone and email."
                    : party.Role == EarlyProjectParty.Contractor
                        ? "Named on a trade permit issued at this address in the last year. That permit may be for a different job there."
                        : "This is the name on the parcel file. It may be a holding company rather than the party behind the project."));

        if (parties.Count > 0 && state is not null && Registries.TryGetValue(state, out var registry))
            lookups.Add(new($"Look a company up in the {registry.Name} business registry", registry.Url,
                "Search the name there to see its registered agent and mailing address."));

        if (project.Kind == EarlyProjectKind.PlanningCase && Safe(project.DocumentUrl) is { } document)
            lookups.Add(new("Read the agenda document", document,
                "The full packet often includes the application form, with the applicant's and the architect's or engineer's phone and email."));

        if (!string.IsNullOrWhiteSpace(project.Street))
        {
            if (parties.All(p => p.Role != EarlyProjectParty.Taxpayer))
                lookups.Add(new($"Search for the owner of {project.Street}",
                    WebSearch($"\"{project.Street}\" {place} property owner assessor"),
                    "The city or county assessor's record names the owner, who may not be the applicant."));
            lookups.Add(new($"See what is at {project.Street}",
                $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString($"{project.Street}, {place}")}",
                "A business already at the address is often the tenant or owner behind the work."));
        }

        if (project.Kind == EarlyProjectKind.PlanningCase && Safe(project.PortalUrl) is { } portal)
        {
            var body = string.IsNullOrWhiteSpace(project.MeetingBody) ? "planning body" : project.MeetingBody;
            var meeting = project.MeetingOn is { } on && on >= today
                ? $" The applicant or their representative usually attends the {on:MMM d, yyyy} meeting."
                : "";
            lookups.Add(new($"Ask the {body}'s office", portal,
                $"Staff can often say who the applicant's contact is.{meeting}"));
        }
        return lookups;
    }

    private static string WebSearch(string query) => $"https://www.google.com/search?q={Uri.EscapeDataString(query)}";

    private static string? Safe(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? url : null;
}
