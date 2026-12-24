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

    private static SocialClassification? Labelled(string message, string place) =>
        SocialPostClassifier.Classify(SocialTrade.Roofing, message, null, SocialAuthorKind.Person, SocialAreas.Defaults, place);

    [Theory]
    [InlineData("I got a leaky roof. Who knows someone that works and repairs this type of stuff? Thanks", "Katy, TX", "greater-houston-tx", "Katy")]
    [InlineData("Need really good roofing company.", "Sugar Land, TX", "greater-houston-tx", "Sugar Land")]
    [InlineData("I'm needing to get a quote to replace my roof.", "Houston, TX", "greater-houston-tx", "Houston")]
    [InlineData("Any roofing inspectors available today or tomorrow.", "Spring, TX", "greater-houston-tx", "Spring")]
    [InlineData("References for a ROOFING company! I need three quotes", "Rosharon, TX", "greater-houston-tx", "Rosharon")]
    [InlineData("Looking for a roofer that can fix me a leak on roof dm with a price", "League City, TX", "galveston-county-tx", "League City")]
    [InlineData("Does anyone know of a person that can stop a leak on a shingles roof?", "Santa Fe, TX", "galveston-county-tx", "Santa Fe")]
    [InlineData("I noticed a leak coming from my roof.\nDoes anyone have a good local roofer they would recommend?", "Katy, TX", "greater-houston-tx", "Katy")]
    [InlineData("Is there a roofer anyone would highly recommend? Ours retired.", "Houston, TX", "greater-houston-tx", "Houston")]
    public void A_labelled_post_asking_for_a_roofer_is_a_request_in_the_labels_area(string message, string label, string area, string place) =>
        Assert.Equal(new SocialClassification(SocialLeadKind.Request, area, place), Labelled(message, label));

    [Fact]
    public void The_place_label_alone_decides_the_area_of_a_labelled_post()
    {
        Assert.Null(Labelled("Looking for a roofer in Houston, any recommendations?", "Denton, TX"));
        Assert.Null(Labelled("Looking for a roofer, any recommendations?", "Santa Fe, NM"));
        Assert.Equal("Katy", Labelled("Visiting Galveston this week. Looking for a roofer at home, any recommendations?", "Katy, TX")!.Place);
    }

    [Theory]
    [InlineData("I highly recommend Bay Area Roofers. Reasonably priced, good communication, excellent cleanup.")]
    [InlineData("Great people to work with, they did a great job on our roof")]
    [InlineData("Walked me through the process of dealing with insurance on the roof. Definitely recommend.")]
    [InlineData("Shout out to the roofer who fixed our leak, anyone who needs one should call him")]
    [InlineData("Looking for an electrician recommendation for a couple of projects.")]       // another trade
    [InlineData("Is there going to be hail tonight? I need to cover my truck")]              // no roof work
    public void Praise_for_a_contractor_and_other_topics_are_not_requests(string message) =>
        Assert.Null(Labelled(message, "Houston, TX"));

    // Posts a first full run delivered that are not someone asking (wording kept, names invented).
    [Theory]
    [InlineData("The owner and his staff are professional and honest; told me I didn't need a roof yet and they found and fixed a leak. I would not hesitate to recommend and will use them in the future when my house needs a roof replacement.")]
    [InlineData("We just had our entire roof replaced by Invented Roofing.\nThey did a superb job. We will highly recommend the company for roofing & gutter work.")]
    [InlineData("I cannot recommend Invented Roofing highly enough! I wholeheartedly recommend them to anyone looking for exceptional roofing work at a fair price.")]
    [InlineData("Their value system is what had me at hello.\nThey are the Best roofing company if you are looking for quality and integrity.")]
    [InlineData("Excellent company and have been in business for over 40 years.\nThey were the second LOWEST price of the 8 quotes I received for the roof. Would definitely recommend.")]
    public void A_review_of_a_roofer_is_not_a_request(string message) =>
        Assert.Null(Labelled(message, "Houston, TX"));

    [Theory]
    [InlineData("Update Dec 14\nWe already select someone to do the job. Thanks all.\nPlease send no more bids.\n\nI need bids on roof replacement. 1500 ft2 asphalt shingles.")]
    [InlineData("UPDATE: we already found a roofer, thank you all! Original: looking for a roofer for a leak.")]
    [InlineData("Looking for a roofer for a small repair. Edit: no longer needed, thanks.")]
    public void A_request_its_author_has_closed_is_not_a_lead(string message) =>
        Assert.Null(Labelled(message, "Katy, TX"));

    [Fact]
    public void Tree_trimming_near_a_roof_is_not_a_request_for_a_roofer()
    {
        Assert.Null(Labelled("Need help in trimming the tree that is across the fence of my house.\nThis goes to the roof of my two floor house. Kindly DM me with reasonable rates.", "Houston, TX"));
        Assert.NotNull(Labelled("A tree fell on the roof last night after we had it trimmed. Need a roofer to fix the shingles.", "Houston, TX"));
    }

    [Theory]
    [InlineData("Next project: NEW ROOF! First question: Has anyone used Invented Roofing? Second question: what other roofers have you used that you are happy with?")]
    [InlineData("Has anyone used Invented Roofing for repair? Would you recommend them?")]
    [InlineData("Roofing companies, who have you used, whom do you recommend? I need to get some quotes.")]
    [InlineData("I was quoted about $36,000 to replace the roofing on my home. Does this price sound high? Any roofer you would recommend?")]
    [InlineData("Any recommendations for a trustworthy and reliable roofing company that you were very satisfied with?")]
    [InlineData("I'm looking for recommendations for contractors for roof replacement. I'm specifically looking for licensed contractors who offer free estimates, so I can compare quotes. If you've had a great experience with a contractor, please send me a private message.")]
    public void A_question_about_roofers_stays_a_request(string message) =>
        Assert.NotNull(Labelled(message, "Katy, TX"));
}

public class SocialRowTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_personal_authors_name_is_dropped_and_a_pages_name_is_kept()
    {
        var person = SocialRow.From(Post(RoofRequest, published: Now.AddDays(-1)), SocialSource.Facebook, Now, out _)!;
        Assert.Equal(SocialAuthorKind.Person, person.AuthorKind);
        Assert.Null(person.PageName);
        var page = SocialRow.From(Post(Opening, "page", name: "Crafthouse Katy", published: Now.AddDays(-1)), SocialSource.Facebook, Now, out _)!;
        Assert.Equal("Crafthouse Katy", page.PageName);
    }

    [Fact]
    public void The_group_is_read_as_a_name_or_as_an_object()
    {
        var compact = SocialRow.From(Post(RoofRequest, group: "Houston Contractors", published: Now.AddDays(-1)), SocialSource.Facebook, Now, out _)!;
        Assert.Equal("Houston Contractors", compact.GroupName);
        var full = Post(RoofRequest, published: Now.AddDays(-1)) with
        {
            Group = JsonSerializer.SerializeToElement(new { id = "1", name = "Katy Neighbors" }),
        };
        Assert.Equal("Katy Neighbors", SocialRow.From(full, SocialSource.Facebook, Now, out _)!.GroupName);
    }

    [Fact]
    public void Invalid_rows_are_refused_with_the_reason()
    {
        var good = Post(RoofRequest, published: Now.AddDays(-1));
        Assert.Null(SocialRow.From(good with { PostId = "abc" }, SocialSource.Facebook, Now, out var p1));
        Assert.Contains("post_id", p1);
        Assert.Null(SocialRow.From(good with { Url = "https://example.com/post/1" }, SocialSource.Facebook, Now, out var p2));
        Assert.Contains("url", p2);
        Assert.Null(SocialRow.From(good with { Url = "javascript:alert(1)" }, SocialSource.Facebook, Now, out _));
        Assert.Null(SocialRow.From(good with { Message = "  " }, SocialSource.Facebook, Now, out _));
        Assert.Null(SocialRow.From(good with { PublishedAt = Now.AddDays(9).ToString("O") }, SocialSource.Facebook, Now, out _));
        Assert.Null(SocialRow.From(good with { Author = new RawSocialAuthor { Type = "unknown" } }, SocialSource.Facebook, Now, out var p3));
        Assert.Contains("author", p3);
    }

    [Fact]
    public void A_nextdoor_row_keeps_its_place_label_and_gets_an_id_no_facebook_post_can_have()
    {
        var row = SocialRow.From(NextdoorPost("I have a roof leak.", "Katy, TX", postId: "515199009", published: Now.AddDays(-1)),
            SocialSource.Nextdoor, Now, out _)!;
        Assert.Equal((SocialSource.Nextdoor, "nd:515199009", "Katy, TX"), (row.Source, row.PostId, row.PlaceLabel));
        Assert.Equal("https://nextdoor.com/news_feed/?post=515199009", row.Url);
        Assert.Equal(SocialAuthorKind.Person, row.AuthorKind);
        Assert.Null(row.PageName);
    }

    [Fact]
    public void A_row_must_be_from_its_tasks_network()
    {
        var nextdoor = NextdoorPost("I have a roof leak.", published: Now.AddDays(-1));
        Assert.Null(SocialRow.From(nextdoor, SocialSource.Facebook, Now, out var p1));
        Assert.Contains("source", p1);
        Assert.Null(SocialRow.From(Post(RoofRequest, published: Now.AddDays(-1)), SocialSource.Nextdoor, Now, out var p2));
        Assert.Contains("source", p2);
        Assert.Null(SocialRow.From(nextdoor with { Url = "https://www.facebook.com/groups/1/posts/1/" }, SocialSource.Nextdoor, Now, out var p3));
        Assert.Contains("nextdoor.com", p3);
        Assert.Null(SocialRow.From(nextdoor with { Url = "https://nextdoor.com.evil.example/p/1" }, SocialSource.Nextdoor, Now, out _));
        // A Facebook row never carries a place label, whatever the row says.
        var facebook = SocialRow.From(Post(RoofRequest, published: Now.AddDays(-1)) with { Place = "Katy, TX" }, SocialSource.Facebook, Now, out _)!;
        Assert.Null(facebook.PlaceLabel);
    }

    [Fact]
    public void A_long_message_is_cut_to_the_column()
    {
        var row = SocialRow.From(Post(new string('x', 5000), published: Now.AddDays(-1)), SocialSource.Facebook, Now, out _)!;
        Assert.Equal(AppDbContext.SocialLead_MessageMax, row.Message.Length);
    }
}

public class SocialLeadScoringEngineTests
{
    private static readonly SocialLeadScoringEngine Engine = new(new SocialLeadScoringOptions());

    private static SocialLead Lead(SocialTrade trade, SocialLeadKind kind, string message, int comments = 2, string? group = null,
        SocialSource source = SocialSource.Facebook) =>
        new() { Id = Guid.NewGuid(), Trade = trade, Kind = kind, Source = source, Message = message, CommentsCount = comments, GroupName = group };

    [Theory]
    [InlineData("Our closet ceiling is leaking and its due to roof. Need recommendations for a roofing company", SocialSignals.Urgent)]
    [InlineData("Need someone to tarp my roof, any recommendations?", SocialSignals.Urgent)]
    [InlineData("Water stains on the ceiling. Who knows a roofer?", SocialSignals.Urgent)]
    [InlineData("I have roof damage from the recent storms. Can anyone recommend a roofer?", SocialSignals.InsuranceClaim)]
    [InlineData("Wind damage, missing shingles. Looking for a roofer", SocialSignals.InsuranceClaim)]
    [InlineData("I'm needing to get a quote to replace my roof.", SocialSignals.AsksForQuote)]
    [InlineData("I'm needing to get a quote to replace my roof.", SocialSignals.FullReplacement)]
    [InlineData("How much does a new roof cost? Looking for a roofer", SocialSignals.AsksForQuote)]
    public void The_words_roofers_search_ads_are_bought_on_each_earn_their_signal(string message, string signal) =>
        Assert.Contains(Engine.Score(Lead(SocialTrade.Roofing, SocialLeadKind.Request, message)).Signals, s => s.SignalType == signal);

    [Fact]
    public void Tags_are_a_few_words_for_each_thing_the_post_says()
    {
        var lead = Lead(SocialTrade.Roofing, SocialLeadKind.Request, "Hail damage and a leak. I need a quote to replace my roof");
        lead.Signals.AddRange(Engine.Score(lead).Signals.Select(s => new SocialLeadSignal { SignalType = s.SignalType, Weight = s.Weight }));
        Assert.Equal(["Leak or urgent", "Storm or insurance", "Replacement", "Asks about cost"], SocialLabels.Tags(lead));
    }

    [Fact]
    public void A_nextdoor_lead_is_scored_as_a_neighbors_post_and_still_adds_up()
    {
        var score = Engine.Score(Lead(SocialTrade.Roofing, SocialLeadKind.Request, "I have a roof leak. Does anyone know a roofer?",
            source: SocialSource.Nextdoor));
        Assert.Equal("Baseline for a public post from a neighbor in this area", score.Signals[0].Description);
        Assert.Equal([SocialSignals.Base, SocialSignals.AsksForContractor, SocialSignals.Urgent], score.Signals.Select(s => s.SignalType));
        Assert.Equal(70, score.Score);
        Assert.Equal(score.Score, score.Signals.Sum(s => s.Weight));
    }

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
