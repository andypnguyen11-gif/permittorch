using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Tests.Features.TestInfra;
using static PermitTorch.Api.Tests.Features.RoofLeads.RoofTestData;

namespace PermitTorch.Api.Tests.Features.RoofLeads;

[Collection("api")]
public class RoofLeadsEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Base = "/api/roof-leads";
    private HttpClient _staff = null!, _member = null!;
    private RoofProperty _old = null!, _older = null!, _young = null!, _partialOnly = null!, _foreign = null!;
    private string _zip = null!, _street = null!;
    private AppUser _staffUser = null!;

    private static RoofProperty Stored(string key, string market, int score, params RoofEventRecord[] events)
    {
        var home = Home(events);
        home.AddressKey = key;
        home.Address = key.Split('|')[0];
        home.Zip = key.Split('|')[1];
        home.Street = RoofAddressKey.Street(key);
        home.MarketSlug = market;
        RoofMerge.Apply(home);
        home.Score = score;
        return home;
    }

    public async Task InitializeAsync()
    {
        // A ZIP of its own, so the shared database's other homes never show in these lists.
        _zip = Random.Shared.Next(10000, 99999).ToString();
        _street = Street();
        var recent = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-5).ToString("yyyy-MM-dd");
        _old = Stored($"1 {_street}|{_zip}", "galveston-tx", 75, Event(RoofEventKind.EntireReroof, "2004-08-15", recordId: "608877"));
        _older = Stored($"3 {_street}|{_zip}", "galveston-tx", 60, Event(RoofEventKind.YearBuilt, "1938-01-01", RoofSource.Hcad));
        _young = Stored($"5 {_street}|{_zip}", "galveston-tx", 0,
            Event(RoofEventKind.EntireReroof, recent, RoofSource.HoustonSoldPermits, recordId: "26111519"));
        _young.Events[0].Contractor = "APOLLO ROOFING";
        _young.Events[0].RecordUrl = "https://example.com/26111519";
        _partialOnly = Stored($"7 {_street}|{_zip}", "galveston-tx", 20, Event(RoofEventKind.PartialReroof, recent));
        _foreign = Stored($"9 {_street}|{_zip}", "nowhere-xx", 99, Event(RoofEventKind.YearBuilt, "1900-01-01", RoofSource.Hcad));

        var staffSub = $"staff_{Guid.NewGuid():N}";
        var (staffOrg, staff, staffPref) = TestSeed.User(staffSub, $"{staffSub}@example.com", UserRole.SuperAdmin);
        _staffUser = staff;
        var memberSub = $"member_{Guid.NewGuid():N}";
        var (memberOrg, member, memberPref) = TestSeed.User(memberSub, $"{memberSub}@example.com");
        await factory.SeedAsync(db => db.AddRange(_old, _older, _young, _partialOnly, _foreign,
            staffOrg, staff, staffPref, memberOrg, member, memberPref));
        _staff = factory.CreateClientFor(staffSub, staff.Email);
        _member = factory.CreateClientFor(memberSub, member.Email);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<JsonElement> GetAsync(string path) =>
        JsonSerializer.Deserialize<JsonElement>(await _staff.GetStringAsync(path));

    private static List<string> Addresses(JsonElement body) =>
        body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("address").GetString()!).ToList();

    [Fact]
    public async Task Anonymous_callers_are_refused()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{Base}/homes")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"{Base}/new-roofs")).StatusCode);
    }

    [Fact]
    public async Task A_signed_in_account_roof_leads_are_not_open_to_is_refused()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await _member.GetAsync(Base)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _member.GetAsync($"{Base}/homes/{_old.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _member.GetAsync($"{Base}/homes/export.csv")).StatusCode);
    }

    [Fact]
    public async Task Aging_roofs_lists_homes_at_least_min_age_best_score_first_in_configured_markets_only()
    {
        var body = await GetAsync($"{Base}/homes?zip={_zip}");

        Assert.Equal([_old.Address, _older.Address], Addresses(body));
        var first = body.GetProperty("items")[0];
        Assert.Equal(22, first.GetProperty("roofAgeYears").GetInt32());
        Assert.Equal("HIGH", first.GetProperty("confidence").GetString());
        Assert.Equal("Re-roof certificate 2004-08-15 (TDI windstorm 608877)", first.GetProperty("evidence").GetString());
        Assert.Equal("Year built 1938, no later roofing record (HCAD)",
            body.GetProperty("items")[1].GetProperty("evidence").GetString());
    }

    [Fact]
    public async Task Filters_narrow_the_aging_list()
    {
        Assert.Equal([_older.Address], Addresses(await GetAsync($"{Base}/homes?zip={_zip}&minAge=50")));
        Assert.Equal([_old.Address], Addresses(await GetAsync($"{Base}/homes?zip={_zip}&confidence=HIGH")));
        Assert.Equal([_older.Address], Addresses(await GetAsync($"{Base}/homes?zip={_zip}&q=3%20{_street.ToLowerInvariant()}")));
        Assert.Empty(Addresses(await GetAsync($"{Base}/homes?zip={_zip}&market=houston-tx")));
    }

    [Theory]
    [InlineData("?zip=7755")]
    [InlineData("?minAge=101")]
    [InlineData("?confidence=SURE")]
    [InlineData("?pageSize=201")]
    [InlineData("/../new-roofs?kind=YEAR_BUILT")]
    [InlineData("/../new-roofs?days=0")]
    public async Task Invalid_filters_are_refused(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _staff.GetAsync($"{Base}/homes{query}")).StatusCode);

    [Fact]
    public async Task New_roofs_lists_recent_roofing_work_newest_first_with_the_contractor()
    {
        var body = await GetAsync($"{Base}/new-roofs?zip={_zip}");

        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        var permit = items.Single(i => i.GetProperty("kind").GetString() == "ENTIRE_REROOF");
        Assert.Equal("APOLLO ROOFING", permit.GetProperty("contractor").GetString());
        Assert.Equal("https://example.com/26111519", permit.GetProperty("recordUrl").GetString());
        Assert.Equal(_young.Id, permit.GetProperty("homeId").GetGuid());
        Assert.Single(Addresses(await GetAsync($"{Base}/new-roofs?zip={_zip}&kind=PARTIAL_REROOF")));
    }

    [Fact]
    public async Task A_home_shows_its_events_and_signals_and_a_home_outside_every_market_is_not_found()
    {
        var home = await GetAsync($"{Base}/homes/{_old.Id}");
        Assert.Single(home.GetProperty("events").EnumerateArray());
        Assert.Equal("Re-roof certificate 2004-08-15 (TDI windstorm 608877)",
            home.GetProperty("events")[0].GetProperty("description").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await _staff.GetAsync($"{Base}/homes/{_foreign.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_user_notes_an_outcome_sees_it_on_the_list_and_clears_it()
    {
        var put = await _staff.PutAsJsonAsync($"{Base}/homes/{_older.Id}/outcome", new { outcome = "APPOINTMENT" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var item = (await GetAsync($"{Base}/homes?zip={_zip}")).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == _older.Id);
        Assert.Equal("APPOINTMENT", item.GetProperty("myOutcome").GetString());

        Assert.Equal(HttpStatusCode.BadRequest,
            (await _staff.PutAsJsonAsync($"{Base}/homes/{_older.Id}/outcome", new { outcome = "MAYBE" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _staff.DeleteAsync($"{Base}/homes/{_older.Id}/outcome")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.RoofLeadOutcomes.AnyAsync(o => o.UserId == _staffUser.Id && o.PropertyId == _older.Id));
    }

    [Fact]
    public async Task The_csv_exports_hold_addresses_and_evidence()
    {
        var homes = await _staff.GetStringAsync($"{Base}/homes/export.csv?zip={_zip}");
        Assert.StartsWith("Address,City,ZIP,Roof age (years)", homes);
        Assert.Contains(_old.Address, homes);
        var roofs = await _staff.GetStringAsync($"{Base}/new-roofs/export.csv?zip={_zip}");
        Assert.Contains("APOLLO ROOFING", roofs);
    }

    [Fact]
    public async Task The_overview_lists_the_configured_markets()
    {
        var body = await GetAsync(Base);
        var slugs = body.GetProperty("markets").EnumerateArray().Select(m => m.GetProperty("slug").GetString()).ToList();
        Assert.Equal(["houston-tx", "galveston-tx"], slugs);
    }

    [Fact]
    public async Task Only_staff_can_opt_a_home_out_and_the_opt_out_is_kept_by_address_key()
    {
        var path = $"/api/admin/roof-leads/homes/{_partialOnly.Id}/opt-out";
        Assert.Equal(HttpStatusCode.Forbidden, (await _member.PostAsJsonAsync(path, new { note = "owner asked" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _staff.PostAsJsonAsync(path, new { note = "owner asked" })).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.RoofProperties.AnyAsync(h => h.Id == _partialOnly.Id));
        Assert.True(await db.RoofOptOuts.AnyAsync(o => o.AddressKey == _partialOnly.AddressKey));
    }
}
