using System.Text.Json;
using System.Text.Json.Serialization;

namespace PermitTorch.Api.Infrastructure.SocialLeads;

// One dataset item of the social posts actor, in its compact output. It is the scraper's shape:
// Features/SocialLeads validates and maps it, and nothing else reads it. Init-only and all nullable,
// so a field the actor adds later never breaks parsing. Group is the group's name in compact output
// and an object in full output, so it is read as raw JSON.
public sealed record RawSocialPost
{
    [JsonPropertyName("post_id")] public string? PostId { get; init; }
    [JsonPropertyName("url")] public string? Url { get; init; }
    [JsonPropertyName("message")] public string? Message { get; init; }
    [JsonPropertyName("published_at")] public string? PublishedAt { get; init; }
    [JsonPropertyName("author")] public RawSocialAuthor? Author { get; init; }
    [JsonPropertyName("group")] public JsonElement? Group { get; init; }
    [JsonPropertyName("comments_count")] public int? CommentsCount { get; init; }
    [JsonPropertyName("reactions_count")] public int? ReactionsCount { get; init; }
    // The Nextdoor actor only: the network it read, and the location label printed beside the post.
    [JsonPropertyName("source")] public string? Source { get; init; }
    [JsonPropertyName("place")] public string? Place { get; init; }
}

public sealed record RawSocialAuthor
{
    [JsonPropertyName("name")] public string? Name { get; init; }
    [JsonPropertyName("type")] public string? Type { get; init; }
}
