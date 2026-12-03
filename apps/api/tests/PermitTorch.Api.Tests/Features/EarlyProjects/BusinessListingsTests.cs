using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Infrastructure.BusinessListings;
using PermitTorch.Api.Tests.Features.TestInfra;
using static PermitTorch.Api.Tests.Features.EarlyProjects.EarlyProjectTestData;

namespace PermitTorch.Api.Tests.Features.EarlyProjects;

public class BusinessNamesTests
{
    [Theory]
    [InlineData("M&M ELECTRIC")]
    [InlineData("Test Towers LLC")]
    [InlineData("ACME HOLDINGS, L.L.C.")]
    [InlineData("Stucky Vitale Architects")]
    [InlineData("City of Detroit")]
    [InlineData("First Baptist Church")]
    public void A_company_or_institution_can_be_looked_up(string name) =>
        Assert.True(BusinessNames.LooksLikeBusiness(name));

    [Theory]
    [InlineData("GLUCK, ALAN")]
    [InlineData("Jane Smith")]
    [InlineData("HERNANDEZ, EDUARDO & MARIA")]
    [InlineData("Smith Family Trust")]
    [InlineData("JOHN DOE LIVING TRUST")]
    [InlineData("")]
    [InlineData(null)]
    public void A_name_that_could_be_a_person_is_never_looked_up(string? name) =>
        Assert.False(BusinessNames.LooksLikeBusiness(name));
}

public class BusinessLookupBudgetTests
{
    [Fact]
    public void The_default_limit_cannot_exceed_the_free_monthly_allowance() =>
        Assert.True(BusinessLookupBudget.DefaultDailyLimit * 31 <= 1000);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void The_daily_limit_holds_and_resets_the_next_day()
    {
        var clock = new Clock { Now = new DateTimeOffset(2026, 12, 2, 23, 0, 0, TimeSpan.Zero) };
        var budget = new BusinessLookupBudget(2, clock);

        Assert.True(budget.TrySpend());
        Assert.True(budget.TrySpend());
        Assert.False(budget.TrySpend());

        clock.Now += TimeSpan.FromHours(2);
        Assert.True(budget.TrySpend());
    }
}

public class GooglePlacesBusinessDirectoryTests
{
    private sealed class Handler(string json) : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    private static GooglePlacesBusinessDirectory Directory(Handler handler, string? key) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://places.googleapis.com/") },
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["GOOGLE_PLACES_API_KEY"] = key }).Build());

    [Fact]
    public async Task Asks_for_the_name_near_the_project_and_reads_the_listing()
    {
        var handler = new Handler("""
            {"places":[{"displayName":{"text":"M&M Electric"},"formattedAddress":"1 Main St, Detroit, MI",
              "nationalPhoneNumber":"(313) 555-0100","websiteUri":"https://mm.example","googleMapsUri":"https://maps.google.com/?cid=1"},
              {"displayName":{"text":"No Phone Co"},"websiteUri":"javascript:alert(1)"},
              {"formattedAddress":"nameless"}]}
            """);

        var listings = await Directory(handler, "key-1").SearchAsync("M&M ELECTRIC", "Detroit", "MI", 42.3, -83.1, default);

        Assert.Equal(2, listings.Count);
        Assert.Equal(new BusinessListing("M&M Electric", "1 Main St, Detroit, MI", "(313) 555-0100", "https://mm.example", "https://maps.google.com/?cid=1"), listings[0]);
        Assert.Equal(new BusinessListing("No Phone Co", null, null, null, null), listings[1]);
        Assert.Equal("https://places.googleapis.com/v1/places:searchText", handler.Request!.RequestUri!.ToString());
        Assert.Equal("key-1", handler.Request.Headers.GetValues("X-Goog-Api-Key").Single());
        Assert.Contains("places.nationalPhoneNumber", handler.Request.Headers.GetValues("X-Goog-FieldMask").Single());
        var body = JsonSerializer.Deserialize<JsonElement>(handler.Body!);
        Assert.Equal("M&M ELECTRIC Detroit MI", body.GetProperty("textQuery").GetString());
        Assert.Equal(42.3, body.GetProperty("locationBias").GetProperty("circle").GetProperty("center").GetProperty("latitude").GetDouble());
    }

    [Fact]
    public async Task Without_a_key_it_is_off_and_calls_nothing()
    {
        var handler = new Handler("{}");
        var directory = Directory(handler, null);

        Assert.False(directory.Enabled);
        Assert.Empty(await directory.SearchAsync("Acme LLC", "Detroit", "MI", null, null, default));
        Assert.Null(handler.Request);
    }
}

public class BusinessListingsEndpointTests : IAsyncLifetime
{
    private sealed class FakeDirectory : IBusinessDirectory
    {
        public bool Enabled { get; set; } = true;
        public bool Fail;
        public List<(string Name, string? City, string? State)> Calls = [];
        public Task<IReadOnlyList<BusinessListing>> SearchAsync(string name, string? city, string? state,
            double? latitude, double? longitude, CancellationToken ct)
        {
            Calls.Add((name, city, state));
            if (Fail) throw new HttpRequestException("boom");
            return Task.FromResult<IReadOnlyList<BusinessListing>>(
                [new BusinessListing("Test Towers", "9 Tower Rd, Livonia, MI", "(734) 555-0199", "https://towers.example", null)]);
        }
    }

    private readonly FakeDirectory _directory = new();
    private ApiFactory _factory = null!;
    private HttpClient _client = null!, _outsider = null!;
    private EarlyProject _project = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiFactory
        {
            TestServices = services =>
            {
                services.RemoveAll<IBusinessDirectory>();
                services.AddSingleton<IBusinessDirectory>(_directory);
                services.RemoveAll<BusinessLookupBudget>();
                services.AddSingleton(new BusinessLookupBudget(2, TimeProvider.System));
            },
        };
        await _factory.InitializeAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var market = TestSeed.Market("Detroit", "MI");
        var source = Source(market, $"livonia-planning-{tag}");
        _project = Stored(source, $"SPR-{tag}", EarlyProjectKind.PlanningCase, score: 70, city: "Livonia",
            parties: """[{"role":"applicant","name":"Jane Smith"},{"role":"owner","name":"Test Towers LLC"}]""");
        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com");
        var other = $"user_{Guid.NewGuid():N}";
        var (otherOrg, otherUser, otherPref) = TestSeed.User(other, $"{other}@example.com");
        await _factory.SeedAsync(db => db.AddRange(market, source, _project, org, user, pref,
            TestSeed.Subscription(org, PlanTier.Pro, "active", market), otherOrg, otherUser, otherPref));
        _client = _factory.CreateClientFor(sub, user.Email);
        _outsider = _factory.CreateClientFor(other, otherUser.Email);
    }

    public async Task DisposeAsync() => await ((IAsyncLifetime)_factory).DisposeAsync();

    private string Url(string name) => $"/api/early-projects/{_project.Id}/business-listings?name={Uri.EscapeDataString(name)}";

    [Fact]
    public async Task Returns_the_listing_for_a_company_on_the_project()
    {
        var body = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync(Url("Test Towers LLC")));

        Assert.Equal("Test Towers LLC", body.GetProperty("searchedFor").GetString());
        var listing = body.GetProperty("listings")[0];
        Assert.Equal("(734) 555-0199", listing.GetProperty("phone").GetString());
        Assert.Equal(("Test Towers LLC", "Livonia", "MI"), _directory.Calls.Single());
    }

    [Fact]
    public async Task A_person_or_a_name_not_on_the_project_is_refused_without_a_lookup()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(Url("Jane Smith"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(Url("Some Other LLC"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/api/early-projects/{_project.Id}/business-listings")).StatusCode);
        Assert.Empty(_directory.Calls);
    }

    [Fact]
    public async Task A_user_without_the_market_cannot_look_anything_up()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _outsider.GetAsync(Url("Test Towers LLC"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync(Url("Test Towers LLC"))).StatusCode);
        Assert.Empty(_directory.Calls);
    }

    [Fact]
    public async Task The_daily_limit_stops_further_lookups()
    {
        await _client.GetAsync(Url("Test Towers LLC"));
        await _client.GetAsync(Url("Test Towers LLC"));

        Assert.Equal(HttpStatusCode.TooManyRequests, (await _client.GetAsync(Url("Test Towers LLC"))).StatusCode);
        Assert.Equal(2, _directory.Calls.Count);
    }

    [Fact]
    public async Task A_directory_failure_or_no_directory_is_a_503()
    {
        _directory.Fail = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(Url("Test Towers LLC"))).StatusCode);

        _directory.Enabled = false;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(Url("Test Towers LLC"))).StatusCode);
    }

    [Fact]
    public async Task The_detail_marks_only_company_names_and_only_when_a_directory_is_configured()
    {
        var parties = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"/api/early-projects/{_project.Id}"))
            .GetProperty("parties").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!, p => p.GetProperty("canFindListing").GetBoolean());
        Assert.False(parties["Jane Smith"]);
        Assert.True(parties["Test Towers LLC"]);

        _directory.Enabled = false;
        var off = JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync($"/api/early-projects/{_project.Id}"));
        Assert.All(off.GetProperty("parties").EnumerateArray(), p => Assert.False(p.GetProperty("canFindListing").GetBoolean()));
    }
}
