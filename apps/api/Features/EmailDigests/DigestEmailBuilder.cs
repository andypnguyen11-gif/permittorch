using System.Globalization;
using System.Net;
using System.Text;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Shared;

namespace PermitTorch.Api.Features.EmailDigests;

public sealed record DigestLead(
    int Score, FireCategory Category, string? Description, string? PermitType,
    string City, string State, DateTime? FiledDate, decimal? EstimatedValue, string MarketName,
    DateTime? IssuedDate = null);

/// <summary>An early project as the digest shows it: where it stands, what the record says, and
/// who the record names. Built by the API, so the email holds no rule of its own.</summary>
public sealed record DigestProject(
    int Score, string StageLabel, string Title, string? Street, string? City, string? State,
    IReadOnlyList<string> Parties, string MarketName, IReadOnlyList<string>? ParcelTaxpayers = null);

/// <summary>Simple HTML digest per PRD §19. Pure and unit-testable.</summary>
public static class DigestEmailBuilder
{
    public static string Subject(int count, string? marketName) => marketName is null
        ? $"{count} New Fire Opportunities"
        : $"{count} New {marketName} Fire Opportunities";

    /// <summary>The subject when the digest also, or only, carries early projects.</summary>
    public static string Subject(int leadCount, int projectCount, string? marketName)
    {
        if (projectCount == 0) return Subject(leadCount, marketName);
        var market = marketName is null ? "" : $"{marketName} ";
        var projects = $"{projectCount} Early {market}Project{(projectCount == 1 ? "" : "s")}";
        return leadCount == 0
            ? $"{projects} Before Any Fire Permit"
            : $"{projects} and {leadCount} New Fire Opportunit{(leadCount == 1 ? "y" : "ies")}";
    }

    public static string SampleSubject(int count, string marketName) =>
        $"Your {count} Free {marketName} Fire Opportunities";

    public static string BuildHtml(IReadOnlyList<DigestLead> leads, string webOrigin, string? unsubscribeUrl = null) =>
        Build($"{leads.Count} New Fire Opportunities", leads,
            $"{webOrigin.TrimEnd('/')}/app/leads", "View All Opportunities", unsubscribeUrl);

    /// <summary>The subscriber digest: early projects first (they are the ones nobody has been
    /// hired for on the record yet), then the fire-permit leads. Either part may be empty.</summary>
    public static string BuildHtml(IReadOnlyList<DigestLead> leads, IReadOnlyList<DigestProject> projects,
        string webOrigin, string? unsubscribeUrl = null)
    {
        if (projects.Count == 0) return BuildHtml(leads, webOrigin, unsubscribeUrl);
        var origin = webOrigin.TrimEnd('/');
        var html = new StringBuilder();
        html.Append("<h1>").Append(projects.Count).Append(" Early Project")
            .Append(projects.Count == 1 ? "" : "s").Append("</h1>")
            .Append("<p>Found in building applications and planning agendas, before any fire-protection permit.</p>");
        foreach (var project in projects)
        {
            html.Append("<h3>").Append(project.Score).Append(" — ")
                .Append(WebUtility.HtmlEncode(project.StageLabel)).Append("</h3><p>");
            var title = project.Title.Length > 160 ? project.Title[..160] : project.Title;
            html.Append(WebUtility.HtmlEncode(title));
            var place = string.Join(", ", new[] { project.Street, project.City, project.State }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
            if (place.Length > 0) html.Append("<br/>").Append(WebUtility.HtmlEncode(place));
            if (project.Parties.Count > 0)
                html.Append("<br/>Named on the record: ")
                    .Append(WebUtility.HtmlEncode(string.Join("; ", project.Parties.Take(3))));
            if (project.ParcelTaxpayers is { Count: > 0 } taxpayers)
                html.Append("<br/>Taxpayer on the city parcel file: ")
                    .Append(WebUtility.HtmlEncode(string.Join("; ", taxpayers.Take(2))));
            html.Append("</p>");
        }
        html.Append("<p><a href=\"").Append(origin).Append("/app/early-projects\"><strong>View All Early Projects</strong></a></p>");
        if (leads.Count > 0)
            html.Append(Build($"{leads.Count} New Fire Opportunities", leads, $"{origin}/app/leads",
                "View All Opportunities", unsubscribeUrl: null));
        AppendUnsubscribe(html, unsubscribeUrl);
        return html.ToString();
    }

    public static string BuildSampleHtml(string marketName, IReadOnlyList<DigestLead> leads, string webOrigin,
        string? unsubscribeUrl = null) =>
        Build($"Your Free {WebUtility.HtmlEncode(marketName)} Fire Opportunity Sample", leads,
            $"{webOrigin.TrimEnd('/')}/pricing", "Get Full Access", unsubscribeUrl);

    private static string Build(string heading, IReadOnlyList<DigestLead> leads, string ctaUrl, string ctaLabel,
        string? unsubscribeUrl)
    {
        var html = new StringBuilder();
        html.Append("<h1>").Append(heading).Append("</h1>");
        foreach (var lead in leads)
        {
            html.Append("<h3>🔥 ").Append(lead.Score).Append(" — ")
                .Append(WebUtility.HtmlEncode(Wire.Title(lead.Category))).Append("</h3><p>");
            if (lead.EstimatedValue is { } value)
                html.Append(WebUtility.HtmlEncode(value.ToString("$#,0", CultureInfo.InvariantCulture)))
                    .Append(" project<br/>");
            var headline = lead.Description ?? Wire.Label(lead.PermitType) ?? "New permit opportunity";
            if (headline.Length > 120) headline = headline[..120];
            html.Append(WebUtility.HtmlEncode(headline)).Append("<br/>")
                .Append(WebUtility.HtmlEncode(lead.City)).Append(", ")
                .Append(WebUtility.HtmlEncode(lead.State));
            // A source with no filing date still has an issue date: show the date the record has.
            if (lead.FiledDate is { } filed)
                html.Append("<br/>Filed ").Append(filed.ToString("MMM d", CultureInfo.InvariantCulture));
            else if (lead.IssuedDate is { } issued)
                html.Append("<br/>Issued ").Append(issued.ToString("MMM d", CultureInfo.InvariantCulture));
            html.Append("</p>");
        }
        html.Append("<p><a href=\"").Append(ctaUrl).Append("\"><strong>")
            .Append(ctaLabel).Append("</strong></a></p>");
        AppendUnsubscribe(html, unsubscribeUrl);
        return html.ToString();
    }

    private static void AppendUnsubscribe(StringBuilder html, string? unsubscribeUrl)
    {
        if (unsubscribeUrl is not null)
            html.Append("<p style=\"font-size:12px;color:#666\">Don't want these emails? <a href=\"")
                .Append(WebUtility.HtmlEncode(unsubscribeUrl)).Append("\">Unsubscribe</a></p>");
    }
}
