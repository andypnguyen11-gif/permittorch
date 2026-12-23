using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.SocialLeads;

// Wire shapes. Every label is worded here, so the web app holds no rule about posts. A personal
// author has no name on the wire: AuthorLabel says only what kind of author it is.
public sealed record SocialSignalDto(string SignalType, string Description, int Weight);

public sealed record SocialLeadDto(Guid Id, SocialTrade Trade, SocialLeadKind Kind, string KindLabel,
    SocialSource Source, string SourceLabel, IReadOnlyList<string> Tags, string Url,
    string Message, DateTime PublishedAt, SocialAuthorKind AuthorKind, string AuthorLabel, string? GroupName,
    string AreaSlug, string Place, int CommentsCount, int Score, DateTime FirstSeenAt,
    IReadOnlyList<SocialSignalDto> Signals);

public sealed record SocialAreaDto(string Slug, string Name, int Leads);

public sealed record SocialSourceDto(SocialSource Source, string Label, int Leads);

public sealed record SocialLeadsResponse(IReadOnlyList<SocialLeadDto> Items, int Total, int Page, int PageSize,
    IReadOnlyList<SocialAreaDto> Areas, IReadOnlyList<SocialSourceDto> Sources, DateTime? LastCheckedAt);

public sealed record SocialRemovalRequest(string? Note);

public static class SocialLabels
{
    public static string Kind(SocialTrade trade, SocialLeadKind kind) => (trade, kind) switch
    {
        (SocialTrade.Roofing, SocialLeadKind.Request) => "Asks for a roofer",
        (SocialTrade.Fire, SocialLeadKind.Request) => "Asks for a fire-protection contractor",
        _ => "Announces an opening",
    };

    // A few words for each thing the post says, for scanning a list. The reasons keep the full sentences.
    private static readonly (string Signal, string Tag)[] TagOrder =
    [
        (SocialSignals.Urgent, "Leak or urgent"), (SocialSignals.InsuranceClaim, "Storm or insurance"),
        (SocialSignals.FullReplacement, "Replacement"), (SocialSignals.AsksForQuote, "Asks about cost"),
        (SocialSignals.CommercialProperty, "Commercial"), (SocialSignals.ConstructionUnderway, "Construction"),
        (SocialSignals.FoodService, "Food service"), (SocialSignals.LargeOccupancy, "Large building"),
        (SocialSignals.ManyReplies, "Many replies"),
    ];

    public static IReadOnlyList<string> Tags(SocialLead lead)
    {
        var types = lead.Signals.Select(s => s.SignalType).ToHashSet(StringComparer.Ordinal);
        return TagOrder.Where(t => types.Contains(t.Signal)).Select(t => t.Tag).ToList();
    }

    public static string Source(SocialSource source) => source == SocialSource.Nextdoor ? "Nextdoor" : "Facebook";

    public static string Author(SocialLead lead) => lead.AuthorKind == SocialAuthorKind.Page
        ? lead.PageName is { } name ? $"Page: {name}" : "A page"
        : lead.Source == SocialSource.Nextdoor ? "A neighbor" : "A personal profile";
}
