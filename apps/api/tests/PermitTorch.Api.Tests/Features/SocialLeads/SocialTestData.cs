using System.Text.Json;
using PermitTorch.Api.Data;
using PermitTorch.Api.Infrastructure.SocialLeads;

namespace PermitTorch.Api.Tests.Features.SocialLeads;

/// <summary>Invented posts written after the kinds of post the actor returned on 2026-12-19: no real
/// person, page or post is copied here.</summary>
public static class SocialTestData
{
    public const string RoofRequest = "Looking for a good roofer in Houston that does insurance claims! Our roof is leaking after the hail.";
    public const string RoofAd = "Hit by the hailstorm in Katy? Call us today for a free inspection. Our team has 20 years of experience.";
    public const string FireRequest = "Can anyone recommend a fire alarm company in Detroit? Our panel keeps beeping at the shop.";
    public const string Opening = "Construction update from our new Katy location! The bar top is in and the restaurant is opening soon.";

    public static string PostId() => string.Concat(Guid.NewGuid().ToByteArray().Take(8).Select(b => (b % 10).ToString())) + "17";

    public static RawSocialPost Post(string message, string author = "user", string? group = null, string? postId = null,
        DateTime? published = null, int comments = 3, string? name = "Someone Private")
    {
        var id = postId ?? PostId();
        return new RawSocialPost
        {
            PostId = id, Url = $"https://www.facebook.com/groups/1/posts/{id}/", Message = message,
            PublishedAt = (published ?? DateTime.UtcNow.AddDays(-1)).ToString("O"),
            Author = new RawSocialAuthor { Name = name, Type = author },
            Group = group is null ? null : JsonSerializer.SerializeToElement(group),
            CommentsCount = comments, ReactionsCount = 1,
        };
    }

    /// <summary>A row of the Nextdoor actor: a post number, a nextdoor.com link and the place label.</summary>
    public static RawSocialPost NextdoorPost(string message, string place = "Katy, TX", string? postId = null,
        DateTime? published = null, int comments = 1, string author = "user")
    {
        var id = postId ?? PostId();
        return new RawSocialPost
        {
            Source = "nextdoor", PostId = id, Url = $"https://nextdoor.com/news_feed/?post={id}", Message = message,
            PublishedAt = (published ?? DateTime.UtcNow.AddDays(-1)).ToString("O"),
            Author = new RawSocialAuthor { Type = author }, Place = place, CommentsCount = comments, ReactionsCount = 0,
        };
    }

    public static SocialLead Lead(SocialTrade trade, SocialLeadKind kind, string message, string area, string place,
        int score, DateTime published, SocialAuthorKind author = SocialAuthorKind.Person, string? page = null,
        SocialSource source = SocialSource.Facebook)
    {
        var id = PostId();
        return new SocialLead
        {
            Id = Guid.NewGuid(), Trade = trade, Kind = kind, Source = source,
            PostId = source == SocialSource.Nextdoor ? $"nd:{id}" : id,
            Url = source == SocialSource.Nextdoor ? $"https://nextdoor.com/news_feed/?post={id}" : $"https://www.facebook.com/groups/1/posts/{id}/",
            Message = message, PublishedAt = published, AuthorKind = author, PageName = page, AreaSlug = area, Place = place,
            CommentsCount = 2, Score = score, FirstSeenAt = published, LastSeenAt = published,
            Signals = { new SocialLeadSignal { Id = Guid.NewGuid(), SignalType = "BASE", Description = "Baseline", Weight = score } },
        };
    }
}
