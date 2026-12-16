using System.Net;
using System.Text.Json;
using PermitTorch.Api.Data;
using PermitTorch.Api.Tests.Features.TestInfra;
using static PermitTorch.Api.Tests.Features.EarlyProjects.EarlyProjectTestData;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

[Collection("api")]
public class EarlyProjectsEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Base = "/api/early-projects";
    private HttpClient _client = null!;
    private Market _entitled = null!, _other = null!;
    private EarlyProject _restaurant = null!, _sitePlan = null!, _roof = null!, _aged = null!, _foreign = null!, _wrongFeed = null!;
    private string _tag = null!;

    public async Task InitializeAsync()
    {
        _tag = Guid.NewGuid().ToString("N")[..8];
        _entitled = TestSeed.Market("Detroit", "MI");
        _other = TestSeed.Market("Toledo", "OH");
        var source = Source(_entitled, $"detroit-plan-review-{_tag}");
        source.LastSuccessfulRunAt = DateTime.UtcNow.AddHours(-2);
        var agenda = Source(_entitled, $"livonia-planning-{_tag}");
        var otherSource = Source(_other, $"toledo-planning-{_tag}");
        // A fire source can never serve early projects, whatever rows point at it.
        var fireSource = Source(_entitled, $"detroit-fire-{_tag}", SourceFeed.Fire);

        _restaurant = Stored(source, $"BLD-REST-{_tag}", score: 80, title: $"Change of use to restaurant {_tag}");
        _restaurant.FirstSeenAt = DateTime.UtcNow.AddHours(-3);
        _sitePlan = Stored(agenda, $"SPR-{_tag}", EarlyProjectKind.PlanningCase, score: 70,
            title: $"Site plan for apartments {_tag}", city: "Livonia",
            parties: """[{"role":"applicant","name":"Test Applicant"},{"role":"owner","name":"Test Towers LLC"}]""");
        _sitePlan.FirstSeenAt = DateTime.UtcNow.AddDays(-10);
        _roof = Stored(source, $"BLD-ROOF-{_tag}", standing: EarlyProjectStanding.LowRelevance, score: 99);
        _aged = Stored(source, $"BLD-AGED-{_tag}", standing: EarlyProjectStanding.Aged, score: 98);
        _foreign = Stored(otherSource, $"SPR-FOREIGN-{_tag}", EarlyProjectKind.PlanningCase, score: 97, city: "Toledo");
        _wrongFeed = Stored(fireSource, $"BLD-WRONG-{_tag}", score: 96);

        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com");
        var subscription = TestSeed.Subscription(org, PlanTier.Pro, "active", _entitled);
        await factory.SeedAsync(db => db.AddRange(_entitled, _other, source, agenda, otherSource, fireSource,
            _restaurant, _sitePlan, _roof, _aged, _foreign, _wrongFeed, org, user, pref, subscription));
        _client = factory.CreateClientFor(sub, user.Email);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<JsonElement> GetAsync(string query = "") =>
        JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"{Base}{query}"));

    private static List<string> Numbers(JsonElement body) =>
        body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("caseNumber").GetString()!).ToList();

    [Fact]
    public async Task Anonymous_callers_are_refused()
    {
        var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Base)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{Base}/{_restaurant.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_subscriber_sees_only_open_projects_in_entitled_markets_best_score_first()
    {
        var body = await GetAsync();

        Assert.Equal([_restaurant.CaseNumber, _sitePlan.CaseNumber], Numbers(body));
        Assert.Equal(2, body.GetProperty("total").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, body.GetProperty("lastCheckedAt").ValueKind);
    }

    [Fact]
    public async Task A_list_item_carries_labels_stage_parties_and_no_signals()
    {
        var item = (await GetAsync()).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("caseNumber").GetString() == _sitePlan.CaseNumber);

        Assert.Equal("PLANNING_CASE", item.GetProperty("kind").GetString());
        Assert.Equal("Planning case", item.GetProperty("kindLabel").GetString());
        Assert.Equal("Site plan", item.GetProperty("caseTypeLabel").GetString());
        Assert.Contains("Planning Commission agenda", item.GetProperty("stageLabel").GetString());
        Assert.Equal("Livonia", item.GetProperty("city").GetString());
        Assert.False(item.GetProperty("isNew").GetBoolean());
        Assert.Equal(["Test Applicant", "Test Towers LLC"],
            item.GetProperty("parties").EnumerateArray().Select(p => p.GetProperty("name").GetString()));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("signals").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("lookups").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("contacts").ValueKind);
        var restaurant = (await GetAsync()).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("caseNumber").GetString() == _restaurant.CaseNumber);
        Assert.True(restaurant.GetProperty("isNew").GetBoolean());
        Assert.Equal("In plan review", restaurant.GetProperty("stageLabel").GetString());
    }

    [Fact]
    public async Task Filters_narrow_by_kind_city_and_search_text()
    {
        Assert.Equal([_sitePlan.CaseNumber], Numbers(await GetAsync("?kind=PLANNING_CASE")));
        Assert.Equal([_sitePlan.CaseNumber], Numbers(await GetAsync("?city=livonia")));
        Assert.Equal([_restaurant.CaseNumber], Numbers(await GetAsync($"?q=restaurant%20{_tag}")));
        Assert.Equal([_restaurant.CaseNumber, _sitePlan.CaseNumber], Numbers(await GetAsync($"?market={_entitled.Slug}")));
        Assert.Empty(Numbers(await GetAsync($"?market={_other.Slug}")));
        // % is matched literally, never as a wildcard.
        Assert.Empty(Numbers(await GetAsync("?q=%25")));
    }

    [Fact]
    public async Task The_city_list_ignores_the_city_filter_and_counts_open_projects_only()
    {
        var cities = (await GetAsync("?city=livonia")).GetProperty("cities").EnumerateArray()
            .ToDictionary(c => c.GetProperty("city").GetString()!, c => c.GetProperty("count").GetInt32());

        Assert.Equal(new Dictionary<string, int> { ["Detroit"] = 1, ["Livonia"] = 1 }, cities);
    }

    [Theory]
    [InlineData("?kind=FIRE")]
    [InlineData("?page=0")]
    [InlineData("?pageSize=101")]
    [InlineData("?pageSize=0")]
    public async Task Invalid_input_is_a_400(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"{Base}{query}")).StatusCode);

    [Fact]
    public async Task Over_long_text_is_a_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"{Base}?q={new string('a', 201)}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"{Base}?city={new string('a', 101)}")).StatusCode);
    }

    [Fact]
    public async Task Detail_returns_signals_for_an_entitled_open_project()
    {
        var body = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"{Base}/{_restaurant.Id}"));

        Assert.Equal(_restaurant.CaseNumber, body.GetProperty("caseNumber").GetString());
        Assert.Equal(_entitled.Slug, body.GetProperty("marketSlug").GetString());
        Assert.Single(body.GetProperty("signals").EnumerateArray());
        Assert.Contains(body.GetProperty("lookups").EnumerateArray(),
            l => l.GetProperty("label").GetString() == "See what is at 100 Test St");
    }

    [Fact]
    public async Task Detail_lists_the_names_in_the_order_to_try_them()
    {
        var body = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"{Base}/{_sitePlan.Id}"));

        var contacts = body.GetProperty("contacts").EnumerateArray().ToList();
        Assert.Equal(["Test Applicant", "Test Towers LLC"], contacts.Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(PermitTorch.Api.Features.EarlyProjects.EarlyProjectContacts.OnRecordReason, contacts[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task An_application_at_a_listed_housing_address_shows_the_listed_contact_and_the_award_is_not_listed_twice()
    {
        var award = Stored(Source(_entitled, $"unused-{_tag}"), $"Q-{_tag}", EarlyProjectKind.HousingCredit, EarlyProjectStanding.ListedElsewhere,
            score: 95, title: "Test Senior Apartments, 53 units",
            description: "Test Senior Apartments. Project address: 90, 100 and 110 Test Street, Detroit, MI 48201.",
            parties: """[{"role":"contact","name":"Robin Q. Example","phone":"(555) 010-0002"}]""");
        var foreign = Stored(Source(_other, $"unused-o-{_tag}"), $"QF-{_tag}", EarlyProjectKind.HousingCredit, title: "Foreign Apartments",
            description: "Project address: 100 Test Street, Detroit, MI.", parties: """[{"role":"contact","name":"Not Entitled"}]""");
        award.SourceId = _restaurant.SourceId; foreign.SourceId = _foreign.SourceId;
        var application = Stored(Source(_entitled, $"unused-a-{_tag}"), $"BLD-APTS-{_tag}", description: "Construct a new apartment building.");
        application.SourceId = _restaurant.SourceId;
        await factory.SeedAsync(db => db.AddRange(award, foreign, application));

        var body = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"{Base}/{application.Id}"));

        var contact = Assert.Single(body.GetProperty("contacts").EnumerateArray());
        Assert.Equal("Robin Q. Example", contact.GetProperty("name").GetString());
        Assert.Equal("(555) 010-0002", contact.GetProperty("phone").GetString());
        // The restaurant at the same address is another project, so it does not carry the contact.
        var restaurant = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"{Base}/{_restaurant.Id}"));
        Assert.Empty(restaurant.GetProperty("contacts").EnumerateArray());
        Assert.DoesNotContain(award.CaseNumber, Numbers(await GetAsync()));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Base}/{award.Id}")).StatusCode);
    }

    [Fact]
    public async Task Detail_is_not_found_outside_entitlement_or_when_the_project_is_not_open()
    {
        foreach (var hidden in new[] { _foreign, _roof, _aged, _wrongFeed })
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Base}/{hidden.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Base}/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task A_user_with_no_subscription_sees_nothing()
    {
        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com");
        await factory.SeedAsync(db => db.AddRange(org, user, pref));
        var client = factory.CreateClientFor(sub, user.Email);

        var body = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync(Base));

        Assert.Equal(0, body.GetProperty("total").GetInt32());
        Assert.Empty(body.GetProperty("cities").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Base}/{_restaurant.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_user_who_has_not_accepted_the_terms_is_refused()
    {
        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com", acceptedTerms: false);
        var subscription = TestSeed.Subscription(org, PlanTier.Pro, "active", _entitled);
        await factory.SeedAsync(db => db.AddRange(org, user, pref, subscription));

        var response = await factory.CreateClientFor(sub, user.Email).GetAsync(Base);

        Assert.False(response.IsSuccessStatusCode);
    }
}
