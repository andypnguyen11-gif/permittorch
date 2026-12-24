using System.Globalization;
using System.Net;
using System.Text;

namespace PermitTorch.Api.Features.RoofAlerts;

/// <summary>A post as the alert shows it: what kind of post it is, where and when, and its tags.
/// Never the post's text or its link: those are shown in the app to a signed-in user, so a post
/// taken down or past its 60 days is gone everywhere.</summary>
public sealed record AlertPost(int Score, string KindLabel, string Place, string SourceLabel,
    IReadOnlyList<string> Tags, DateTime PublishedAt);

/// <summary>A home as the alert shows it: its address and the record that dates its roof.</summary>
public sealed record AlertHome(int Score, string Address, string? City, string? Zip, string Evidence, int? RoofAgeYears);

/// <summary>The roofing alert email. Pure and unit-testable; every label comes from the API.</summary>
public static class RoofAlertEmailBuilder
{
    public const int Shown = 10;

    public static string Subject(int posts, int homes)
    {
        var postPart = $"{posts.ToString("N0", CultureInfo.InvariantCulture)} new post{(posts == 1 ? "" : "s")} asking for a roofer";
        var homePart = $"{homes.ToString("N0", CultureInfo.InvariantCulture)} home{(homes == 1 ? "" : "s")} newly listed with an older roof";
        if (homes == 0) return postPart;
        return posts == 0 ? homePart : $"{postPart} and {homePart}";
    }

    public static string BuildHtml(IReadOnlyList<AlertPost> posts, int postTotal, IReadOnlyList<AlertHome> homes,
        int homeTotal, string webOrigin, string? unsubscribeUrl)
    {
        var origin = webOrigin.TrimEnd('/');
        var html = new StringBuilder();
        if (postTotal > 0)
        {
            html.Append("<h1>").Append(Count(postTotal)).Append(" new post").Append(postTotal == 1 ? "" : "s")
                .Append(" asking for a roofer</h1>");
            foreach (var post in posts)
            {
                html.Append("<h3>").Append(post.Score).Append(": ").Append(WebUtility.HtmlEncode(post.KindLabel)).Append("</h3><p>")
                    .Append(WebUtility.HtmlEncode(post.Place)).Append(" · ").Append(WebUtility.HtmlEncode(post.SourceLabel))
                    .Append(" · posted ").Append(post.PublishedAt.ToString("MMM d", CultureInfo.InvariantCulture));
                if (post.Tags.Count > 0)
                    html.Append("<br/>").Append(WebUtility.HtmlEncode(string.Join(", ", post.Tags)));
                html.Append("</p>");
            }
            AppendMore(html, postTotal, posts.Count, "posts");
            html.Append("<p><a href=\"").Append(origin).Append("/app/social-leads\"><strong>Read the posts in PermitTorch</strong></a></p>")
                .Append("<p style=\"font-size:12px;color:#666\">Each post's text and its link are in PermitTorch, not in this email.</p>");
        }
        if (homeTotal > 0)
        {
            html.Append("<h1>").Append(Count(homeTotal)).Append(" home").Append(homeTotal == 1 ? "" : "s")
                .Append(" newly listed with an older roof</h1>");
            foreach (var home in homes)
            {
                var place = string.Join(" ", new[] { home.City, home.Zip }.Where(part => !string.IsNullOrWhiteSpace(part)));
                html.Append("<h3>").Append(home.Score).Append(": ").Append(WebUtility.HtmlEncode(home.Address));
                if (place.Length > 0) html.Append(", ").Append(WebUtility.HtmlEncode(place));
                html.Append("</h3><p>").Append(WebUtility.HtmlEncode(home.Evidence));
                if (home.RoofAgeYears is { } age)
                    html.Append("<br/>").Append(age).Append(" year").Append(age == 1 ? "" : "s").Append(" since that date");
                html.Append("</p>");
            }
            AppendMore(html, homeTotal, homes.Count, "homes");
            html.Append("<p><a href=\"").Append(origin).Append("/app/roof-leads\"><strong>See the homes in PermitTorch</strong></a></p>");
        }
        html.Append("<p style=\"font-size:12px;color:#666\">Change what you get at <a href=\"").Append(origin)
            .Append("/app/alerts#roofing\">Alerts</a>.");
        if (unsubscribeUrl is not null)
            html.Append(" Don't want these emails? <a href=\"").Append(WebUtility.HtmlEncode(unsubscribeUrl)).Append("\">Unsubscribe</a>");
        html.Append("</p>");
        return html.ToString();
    }

    private static string Count(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static void AppendMore(StringBuilder html, int total, int shown, string noun)
    {
        if (total > shown)
            html.Append("<p>And ").Append(Count(total - shown)).Append(" more ").Append(noun).Append(".</p>");
    }
}
