using System.Text.Json;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.SocialLeads;
using PermitTorch.Api.Infrastructure.SocialLeads;
using static PermitTorch.Api.Tests.Features.SocialLeads.SocialTestData;

namespace PermitTorch.Api.Tests.Features.SocialLeads;

public class SocialPostClassifierTests
{
    private static SocialClassification? Classify(SocialTrade trade, string message, string? group = null,
        SocialAuthorKind author = SocialAuthorKind.Person) =>
        SocialPostClassifier.Classify(trade, message, group, author, SocialAreas.Defaults);

    [Theory]
    [InlineData(RoofRequest, "greater-houston-tx", "Houston")]
    [InlineData("ISO: roofer. Pearland, need a quote for a few shingles", "greater-houston-tx", "Pearland")]
    [InlineData("Does anyone know a roofer who will do a small repair? League City", "galveston-county-tx", "League City")]
    [InlineData("Need a new roof in Texas City, any recommendations?", "galveston-county-tx", "Texas City")]
    [InlineData("Looking for a licensed and insured roofer near Spring, TX", "greater-houston-tx", "Spring")]
    [InlineData("Who is the best roofer in Galveston County?", "galveston-county-tx", "Galveston")]
    public void A_person_asking_for_a_roofer_in_a_served_place_is_a_request(string message, string area, string place)
    {
        var result = Classify(SocialTrade.Roofing, message);
        Assert.Equal(new SocialClassification(SocialLeadKind.Request, area, place), result);
    }

    [Theory]
    [InlineData(RoofAd)]                                                                    // a contractor advertising
    [InlineData("Looking for a reliable roofer in Houston? We'd love to earn your trust!")]  // an ad worded as a question
    [InlineData("Roofers in Houston: I'm looking for one roofing company to partner with. I find the leads.")]
    [InlineData("I am a highly experienced roofer in the Houston area looking for work")]    // labour on offer
    [InlineData("Anyone know a good plumber in Houston?")]                                   // another trade
    [InlineData("Our roofing crew finished another roof in Katy today")]                     // no request
    [InlineData("I live in Katy and my family owns a roofing company. Here is a roofer you can trust if you need a roof")]
    [InlineData("I am working for one of the top rated roofers in Houston now, so if you know anyone in need of help with their roof send them my way")]
    [InlineData("Hail hit Houston. Homeowners, need a roofer? Do not sign with the first one knocking")]
    public void Advertising_lead_selling_and_other_trades_are_not_roofing_leads(string message) =>
        Assert.Null(Classify(SocialTrade.Roofing, message));

    [Fact]
    public void A_page_is_never_read_as_a_person_asking() =>
        Assert.Null(Classify(SocialTrade.Roofing, RoofRequest, author: SocialAuthorKind.Page));

    [Fact]
    public void A_post_that_names_no_served_place_is_refused_unless_its_group_names_one()
    {
        const string message = "Looking for a roofer, any recommendations?";
        Assert.Null(Classify(SocialTrade.Roofing, message));
        Assert.Null(Classify(SocialTrade.Roofing, message, group: "Springfield Neighbors"));
        Assert.Equal("Houston", Classify(SocialTrade.Roofing, message, group: "Houston Contractors")!.Place);
    }

    [Fact]
    public void A_word_that_is_also_a_place_needs_its_state()
    {
        Assert.Null(Classify(SocialTrade.Roofing, "Need a roofer this spring, any recommendations?"));
        Assert.Null(Classify(SocialTrade.Roofing, "Humble request: can anyone recommend a roofer?"));
    }

    [Fact]
    public void An_area_serves_only_its_trades()
    {
        Assert.Null(Classify(SocialTrade.Roofing, "Looking for a roofer in Detroit, any recommendations?"));
        Assert.Equal("metro-detroit-mi", Classify(SocialTrade.Fire, FireRequest)!.AreaSlug);
    }

    [Theory]
    [InlineData(Opening, SocialAuthorKind.Page)]
    [InlineData("Detroit is getting a new barbecue restaurant: plans show a $3.1 million building on Woodward", SocialAuthorKind.Person)]
    [InlineData("We broke ground on our Dearborn warehouse this week", SocialAuthorKind.Page)]
    [InlineData("HOUSTON: a chicken chain plans a $500,000 restaurant. State permit filings show it is moving forward", SocialAuthorKind.Page)]
    public void A_business_announcing_an_opening_or_construction_is_a_fire_opening(string message, SocialAuthorKind author) =>
        Assert.Equal(SocialLeadKind.Opening, Classify(SocialTrade.Fire, message, author: author)!.Kind);

    [Theory]
    [InlineData("Coming soon! 3 bed 2 bath home in Katy, open house Saturday")]              // a house listing
    [InlineData("Grand opening tickets for the Houston concert are on sale")]                // an event
    [InlineData("Fire sprinkler system installed at a new Houston restaurant opening soon. Call us today!")] // a fire contractor's ad
    [InlineData("Great dinner at a Houston restaurant last night")]                          // nothing is opening
    [InlineData("Thank you to all who came to the grand opening of our Detroit cafe")]       // already open
    [InlineData("Restaurant space for lease in Houston, build-out ready, 6,288 square feet")] // a space to let
    [InlineData("Coming soon to the Metro Detroit real estate market: a brick tudor near the school")]
    [InlineData("We have a new location for the Detroit toy show at the plaza")]             // an event moving
    public void Listings_events_and_fire_contractor_ads_are_not_openings(string message) =>
        Assert.Null(Classify(SocialTrade.Fire, message, author: SocialAuthorKind.Page));

    [Fact]
    public void A_request_for_a_fire_contractor_is_a_fire_request() =>
        Assert.Equal(SocialLeadKind.Request, Classify(SocialTrade.Fire, FireRequest)!.Kind);
}

public class SocialRowTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_personal_authors_name_is_dropped_and_a_pages_name_is_kept()
    {
        var person = SocialRow.From(Post(RoofRequest, published: Now.AddDays(-1)), Now, out _)!;
        Assert.Equal(SocialAuthorKind.Person, person.AuthorKind);
        Assert.Null(person.PageName);
        var page = SocialRow.From(Post(Opening, "page", name: "Crafthouse Katy", published: Now.AddDays(-1)), Now, out _)!;
        Assert.Equal("Crafthouse Katy", page.PageName);
    }

    [Fact]
    public void The_group_is_read_as_a_name_or_as_an_object()
    {
        var compact = SocialRow.From(Post(RoofRequest, group: "Houston Contractors", published: Now.AddDays(-1)), Now, out _)!;
        Assert.Equal("Houston Contractors", compact.GroupName);
        var full = Post(RoofRequest, published: Now.AddDays(-1)) with
        {
            Group = JsonSerializer.SerializeToElement(new { id = "1", name = "Katy Neighbors" }),
        };
        Assert.Equal("Katy Neighbors", SocialRow.From(full, Now, out _)!.GroupName);
    }

    [Fact]
    public void Invalid_rows_are_refused_with_the_reason()
    {
        var good = Post(RoofRequest, published: Now.AddDays(-1));
        Assert.Null(SocialRow.From(good with { PostId = "abc" }, Now, out var p1));
        Assert.Contains("post_id", p1);
        Assert.Null(SocialRow.From(good with { Url = "https://example.com/post/1" }, Now, out var p2));
        Assert.Contains("url", p2);
        Assert.Null(SocialRow.From(good with { Url = "javascript:alert(1)" }, Now, out _));
        Assert.Null(SocialRow.From(good with { Message = "  " }, Now, out _));
        Assert.Null(SocialRow.From(good with { PublishedAt = Now.AddDays(9).ToString("O") }, Now, out _));
        Assert.Null(SocialRow.From(good with { Author = new RawSocialAuthor { Type = "unknown" } }, Now, out var p3));
        Assert.Contains("author", p3);
    }

    [Fact]
    public void A_long_message_is_cut_to_the_column()
    {
        var row = SocialRow.From(Post(new string('x', 5000), published: Now.AddDays(-1)), Now, out _)!;
        Assert.Equal(AppDbContext.SocialLead_MessageMax, row.Message.Length);
    }
}

public class SocialLeadScoringEngineTests
{
    private static readonly SocialLeadScoringEngine Engine = new(new SocialLeadScoringOptions());

    private static SocialLead Lead(SocialTrade trade, SocialLeadKind kind, string message, int comments = 2, string? group = null) =>
        new() { Id = Guid.NewGuid(), Trade = trade, Kind = kind, Message = message, CommentsCount = comments, GroupName = group };

    [Fact]
    public void Every_point_of_a_request_is_a_signal_that_says_what_the_post_says()
    {
        var score = Engine.Score(Lead(SocialTrade.Roofing, SocialLeadKind.Request, RoofRequest, group: "Houston Contractors"));

        Assert.Equal(score.Score, score.Signals.Sum(s => s.Weight));
        Assert.Equal(
            [SocialSignals.Base, SocialSignals.AsksForContractor, SocialSignals.Urgent, SocialSignals.InsuranceClaim, SocialSignals.LocalGroup],
            score.Signals.Select(s => s.SignalType));
        Assert.Equal(80, score.Score);
        Assert.Contains(score.Signals, s => s.Description == "The post asks for a roofer");
    }

    [Fact]
    public void A_request_many_have_answered_scores_lower()
    {
        var quiet = Engine.Score(Lead(SocialTrade.Roofing, SocialLeadKind.Request, "Looking for a roofer in Katy"));
        var busy = Engine.Score(Lead(SocialTrade.Roofing, SocialLeadKind.Request, "Looking for a roofer in Katy", comments: 120));
        Assert.Equal(quiet.Score - 15, busy.Score);
        Assert.Contains(busy.Signals, s => s.SignalType == SocialSignals.ManyReplies && s.Description.StartsWith("120 comments"));
    }

    [Fact]
    public void An_opening_scores_on_construction_food_service_and_size()
    {
        var score = Engine.Score(Lead(SocialTrade.Fire, SocialLeadKind.Opening, Opening));
        Assert.Equal(
            [SocialSignals.Base, SocialSignals.OpeningAnnounced, SocialSignals.ConstructionUnderway, SocialSignals.FoodService],
            score.Signals.Select(s => s.SignalType));
        Assert.Equal(80, score.Score);
    }

    [Fact]
    public void Weights_come_from_configuration()
    {
        var options = new SocialLeadScoringOptions();
        options.Weights[SocialSignals.Urgent] = 0;
        var score = new SocialLeadScoringEngine(options).Score(Lead(SocialTrade.Roofing, SocialLeadKind.Request, RoofRequest));
        Assert.DoesNotContain(score.Signals, s => s.SignalType == SocialSignals.Urgent);
    }
}
