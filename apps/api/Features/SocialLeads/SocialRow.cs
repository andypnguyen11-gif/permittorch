using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.SocialLeads;

namespace PermitTorch.Api.Features.SocialLeads;

/// <summary>A social post validated at the API boundary. A personal author's name is dropped here
/// and never reaches a table; only a page's name is carried. The task says which network the row is
/// from; a row that claims another is refused.</summary>
public sealed record SocialRow(SocialSource Source, string PostId, string Url, string Message, DateTime PublishedAt,
    SocialAuthorKind AuthorKind, string? PageName, string? GroupName, string? PlaceLabel, int CommentsCount, int ReactionsCount)
{
    /// <summary>Before a Nextdoor post number, so it can never be taken for a Facebook post id.</summary>
    public const string NextdoorIdPrefix = "nd:";

    private static readonly Regex Digits = new(@"^\d{5,40}$", RegexOptions.CultureInvariant);

    private static bool IsHost(Uri uri, string host) =>
        uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase);

    public static SocialRow? From(RawSocialPost raw, SocialSource source, DateTime nowUtc, out string? problem)
    {
        problem = null;
        var claimed = raw.Source?.Trim().ToLowerInvariant();
        var expected = source == SocialSource.Nextdoor ? "nextdoor" : "facebook";
        // The Facebook actor sends no source; the Nextdoor actor always does.
        if (claimed is null ? source != SocialSource.Facebook : claimed != expected)
        { problem = $"source is not {expected}"; return null; }
        var id = raw.PostId?.Trim();
        if (id is null || !Digits.IsMatch(id)) { problem = "post_id missing or not a number"; return null; }
        var host = source == SocialSource.Nextdoor ? "nextdoor.com" : "facebook.com";
        if (!Uri.TryCreate(raw.Url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !IsHost(uri, host) || uri.AbsoluteUri.Length > 500)
        { problem = $"url is not an https {host} link of at most 500 characters"; return null; }
        var message = Clean(raw.Message);
        if (message is null) { problem = "message empty"; return null; }
        if (!DateTime.TryParse(raw.PublishedAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var published)
            || published.Year < 2015 || published > nowUtc.AddDays(2))
        { problem = "published_at is not a plausible date and time"; return null; }
        var authorKind = raw.Author?.Type?.Trim().ToLowerInvariant() switch
        {
            "user" => SocialAuthorKind.Person,
            "page" => SocialAuthorKind.Page,
            _ => (SocialAuthorKind?)null,
        };
        // An author the actor could not type is neither named nor treated as a person asking.
        if (authorKind is null) { problem = "author type unknown"; return null; }
        var page = authorKind == SocialAuthorKind.Page ? Clip(Clean(raw.Author?.Name), 200) : null;
        return new SocialRow(source, source == SocialSource.Nextdoor ? NextdoorIdPrefix + id : id, uri.AbsoluteUri,
            Clip(message, AppDbContext.SocialLead_MessageMax)!, DateTime.SpecifyKind(published, DateTimeKind.Utc),
            authorKind.Value, page, Clip(NameOfGroup(raw.Group), 200),
            source == SocialSource.Nextdoor ? Clip(Clean(raw.Place), 100) : null,
            Math.Max(0, raw.CommentsCount ?? 0), Math.Max(0, raw.ReactionsCount ?? 0));
    }

    private static string? NameOfGroup(JsonElement? group) => group switch
    {
        { ValueKind: JsonValueKind.String } g => Clean(g.GetString()),
        { ValueKind: JsonValueKind.Object } g when g.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
            => Clean(n.GetString()),
        _ => null,
    };

    // Control characters are dropped: the text is shown to users and exported.
    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = new string(value.Where(c => !char.IsControl(c) || c == '\n').ToArray()).Trim();
        return text.Length == 0 ? null : text;
    }

    private static string? Clip(string? value, int max)
    {
        if (value is null || value.Length <= max) return value;
        // Never cut a surrogate pair in half.
        var end = char.IsHighSurrogate(value[max - 1]) ? max - 1 : max;
        return value[..end];
    }
}
