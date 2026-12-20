using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.SocialLeads;

// Wire shapes. Every label is worded here, so the web app holds no rule about posts. A personal
// author has no name on the wire: AuthorLabel says only what kind of author it is.
public sealed record SocialSignalDto(string SignalType, string Description, int Weight);

public sealed record SocialLeadDto(Guid Id, SocialTrade Trade, SocialLeadKind Kind, string KindLabel, string Url,
    string Message, DateTime PublishedAt, SocialAuthorKind AuthorKind, string AuthorLabel, string? GroupName,
    string AreaSlug, string Place, int CommentsCount, int Score, DateTime FirstSeenAt,
    IReadOnlyList<SocialSignalDto> Signals);

public sealed record SocialAreaDto(string Slug, string Name, int Leads);

public sealed record SocialLeadsResponse(IReadOnlyList<SocialLeadDto> Items, int Total, int Page, int PageSize,
    IReadOnlyList<SocialAreaDto> Areas, DateTime? LastCheckedAt);

public sealed record SocialRemovalRequest(string? Note);

public static class SocialLabels
{
    public static string Kind(SocialTrade trade, SocialLeadKind kind) => (trade, kind) switch
    {
        (SocialTrade.Roofing, SocialLeadKind.Request) => "Asks for a roofer",
        (SocialTrade.Fire, SocialLeadKind.Request) => "Asks for a fire-protection contractor",
        _ => "Announces an opening",
    };

    public static string Author(SocialLead lead) => lead.AuthorKind == SocialAuthorKind.Page
        ? lead.PageName is { } name ? $"Page: {name}" : "A page"
        : "A personal profile";
}
