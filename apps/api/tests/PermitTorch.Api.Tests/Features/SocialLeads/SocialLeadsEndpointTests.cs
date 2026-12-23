using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PermitTorch.Api.Data;
using PermitTorch.Api.Tests.Features.TestInfra;
using static PermitTorch.Api.Tests.Features.SocialLeads.SocialTestData;

namespace PermitTorch.Api.Tests.Features.SocialLeads;

[Collection("api")]
public class SocialLeadsEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Base = "/api/social-leads";
    private HttpClient _staff = null!, _member = null!;
    private SocialLead _fresh = null!, _best = null!, _galveston = null!, _stale = null!, _foreign = null!, _opening = null!, _neighbor = null!;
    private string _token = null!;   // a word only this run's posts hold: the database is shared

    public async Task InitializeAsync()
    {
        _token = $"tok{Guid.NewGuid():N}"[..14];
        var now = DateTime.UtcNow;
        _fresh = Lead(SocialTrade.Roofing, SocialLeadKind.Request, $"Looking for a roofer in Houston {_token}", "greater-houston-tx", "Houston", 55, now.AddDays(-1));
        _best = Lead(SocialTrade.Roofing, SocialLeadKind.Request, $"Roof leaking in Katy, need a roofer asap {_token}", "greater-houston-tx", "Katy", 85, now.AddDays(-6));
        _galveston = Lead(SocialTrade.Roofing, SocialLeadKind.Request, $"Roofer recommendations in Galveston? {_token}", "galveston-county-tx", "Galveston", 60, now.AddDays(-3));
        _stale = Lead(SocialTrade.Roofing, SocialLeadKind.Request, $"Old request in Houston {_token}", "greater-houston-tx", "Houston", 90, now.AddDays(-45));
        _foreign = Lead(SocialTrade.Roofing, SocialLeadKind.Request, $"Roofer in an area nobody serves {_token}", "nowhere-xx", "Nowhere", 99, now.AddDays(-1));
        _opening = Lead(SocialTrade.Fire, SocialLeadKind.Opening, $"New restaurant opening soon in Detroit {_token}", "metro-detroit-mi", "Detroit", 60,
            now.AddDays(-2), SocialAuthorKind.Page, "Corktown Grill");

        _neighbor = Lead(SocialTrade.Roofing, SocialLeadKind.Request, $"I have a roof leak. Who knows a roofer? {_token}", "galveston-county-tx", "League City", 70,
            now.AddDays(-2), source: SocialSource.Nextdoor);

        var staffSub = $"staff_{Guid.NewGuid():N}";
        var (staffOrg, staff, staffPref) = TestSeed.User(staffSub, $"{staffSub}@example.com", UserRole.SuperAdmin);
        var memberSub = $"member_{Guid.NewGuid():N}";
        var (memberOrg, member, memberPref) = TestSeed.User(memberSub, $"{memberSub}@example.com");
        await factory.SeedAsync(db => db.AddRange(_fresh, _best, _galveston, _stale, _foreign, _opening, _neighbor,
            staffOrg, staff, staffPref, memberOrg, member, memberPref));
        _staff = factory.CreateClientFor(staffSub, staff.Email);
        _member = factory.CreateClientFor(memberSub, member.Email);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<JsonElement> GetAsync(string query, HttpClient? client = null) =>
        JsonSerializer.Deserialize<JsonElement>(await (client ?? _member).GetStringAsync($"{Base}{query}&q={_token}"));

    private static List<Guid> Ids(JsonElement body) =>
        body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

    [Fact]
    public async Task Anonymous_callers_are_refused() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"{Base}?trade=ROOFING")).StatusCode);

    [Fact]
    public async Task Any_signed_in_user_sees_a_trades_leads_newest_first_in_served_areas_and_inside_the_window()
    {
        var body = await GetAsync("?trade=ROOFING");

        Assert.Equal([_fresh.Id, _neighbor.Id, _galveston.Id, _best.Id], Ids(body));   // no stale post, no unserved area, no fire lead
        var first = body.GetProperty("items")[0];
        Assert.Equal("Asks for a roofer", first.GetProperty("kindLabel").GetString());
        Assert.Equal("A personal profile", first.GetProperty("authorLabel").GetString());
        Assert.Equal("Houston", first.GetProperty("place").GetString());
        Assert.Equal(_fresh.Url, first.GetProperty("url").GetString());
        Assert.Equal(first.GetProperty("score").GetInt32(),
            first.GetProperty("signals").EnumerateArray().Sum(s => s.GetProperty("weight").GetInt32()));
        Assert.False(first.TryGetProperty("pageName", out _));
        Assert.False(first.TryGetProperty("postId", out _));
    }

    [Fact]
    public async Task Filters_and_sorting_narrow_the_list()
    {
        Assert.Equal([_best.Id, _neighbor.Id, _galveston.Id, _fresh.Id], Ids(await GetAsync("?trade=ROOFING&sort=SCORE")));
        Assert.Equal([_neighbor.Id, _galveston.Id], Ids(await GetAsync("?trade=ROOFING&area=galveston-county-tx")));
        Assert.Equal([_fresh.Id, _neighbor.Id, _galveston.Id], Ids(await GetAsync("?trade=ROOFING&days=4")));
        Assert.Equal([_fresh.Id, _neighbor.Id, _galveston.Id, _best.Id, _stale.Id], Ids(await GetAsync("?trade=ROOFING&days=60")));
        Assert.Empty(Ids(await GetAsync("?trade=ROOFING&kind=OPENING")));
        Assert.Empty(Ids(await GetAsync("?trade=ROOFING&area=nowhere-xx")));
    }

    [Fact]
    public async Task A_nextdoor_lead_says_where_it_is_from_and_the_source_filter_narrows_the_list()
    {
        var body = await GetAsync("?trade=ROOFING&source=NEXTDOOR");

        Assert.Equal([_neighbor.Id], Ids(body));
        var item = body.GetProperty("items")[0];
        Assert.Equal(("NEXTDOOR", "Nextdoor", "A neighbor"), (item.GetProperty("source").GetString(),
            item.GetProperty("sourceLabel").GetString(), item.GetProperty("authorLabel").GetString()));
        Assert.StartsWith("https://nextdoor.com/", item.GetProperty("url").GetString());
        Assert.False(item.TryGetProperty("postId", out _));
        Assert.Equal([_fresh.Id, _galveston.Id, _best.Id], Ids(await GetAsync("?trade=ROOFING&source=FACEBOOK")));

        // Each menu counts every choice: sources inside the chosen area, areas inside the chosen source.
        var inGalveston = await GetAsync("?trade=ROOFING&area=galveston-county-tx&source=NEXTDOOR");
        var sources = inGalveston.GetProperty("sources").EnumerateArray()
            .ToDictionary(s => s.GetProperty("source").GetString()!, s => s.GetProperty("leads").GetInt32());
        Assert.Equal((1, 1), (sources["FACEBOOK"], sources["NEXTDOOR"]));
        var areas = inGalveston.GetProperty("areas").EnumerateArray()
            .ToDictionary(a => a.GetProperty("slug").GetString()!, a => a.GetProperty("leads").GetInt32());
        Assert.Equal((0, 1), (areas["greater-houston-tx"], areas["galveston-county-tx"]));
    }

    [Fact]
    public async Task The_fire_tab_shows_openings_with_the_pages_name_and_counts_each_area()
    {
        var body = await GetAsync("?trade=FIRE");

        Assert.Equal([_opening.Id], Ids(body));
        Assert.Equal("Page: Corktown Grill", body.GetProperty("items")[0].GetProperty("authorLabel").GetString());
        Assert.Equal("Announces an opening", body.GetProperty("items")[0].GetProperty("kindLabel").GetString());
        var areas = body.GetProperty("areas").EnumerateArray()
            .ToDictionary(a => a.GetProperty("slug").GetString()!, a => a.GetProperty("leads").GetInt32());
        Assert.Equal(1, areas["metro-detroit-mi"]);
        Assert.Equal(0, areas["greater-houston-tx"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?trade=PLUMBING")]
    [InlineData("?trade=ROOFING&kind=AD")]
    [InlineData("?trade=ROOFING&source=TWITTER")]
    [InlineData("?trade=ROOFING&days=0")]
    [InlineData("?trade=ROOFING&sort=RANDOM")]
    [InlineData("?trade=ROOFING&pageSize=101")]
    public async Task Invalid_filters_are_refused(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _member.GetAsync($"{Base}{query}")).StatusCode);

    [Fact]
    public async Task Only_staff_can_take_a_post_down_and_it_is_kept_off_by_post_id()
    {
        var path = $"/api/admin/social-leads/{_galveston.Id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await _member.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _staff.DeleteAsync(path)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.SocialLeads.AnyAsync(l => l.Id == _galveston.Id));
        Assert.True(await db.SocialLeadRemovals.AnyAsync(r => r.PostId == _galveston.PostId));
    }
}
