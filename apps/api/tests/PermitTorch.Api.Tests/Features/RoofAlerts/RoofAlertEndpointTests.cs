using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Features.RoofAlerts;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.RoofAlerts;

[Collection("api")]
public class RoofAlertEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Path = "/api/roof-alerts";
    private HttpClient _staff = null!, _member = null!;
    private AppUser _staffUser = null!, _memberUser = null!;

    public async Task InitializeAsync()
    {
        var staffSub = $"staff_{Guid.NewGuid():N}";
        var (staffOrg, staff, staffPref) = TestSeed.User(staffSub, $"{staffSub}@example.com", UserRole.SuperAdmin);
        var memberSub = $"member_{Guid.NewGuid():N}";
        var (memberOrg, member, memberPref) = TestSeed.User(memberSub, $"{memberSub}@example.com");
        await factory.SeedAsync(db => db.AddRange(staffOrg, staff, staffPref, memberOrg, member, memberPref));
        (_staffUser, _memberUser) = (staff, member);
        _staff = factory.CreateClientFor(staffSub, staff.Email);
        _member = factory.CreateClientFor(memberSub, member.Email);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<JsonElement> ReadAsync(HttpClient client) =>
        JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync(Path));

    private Task<RoofAlertPreference?> StoredAsync(AppUser user) =>
        factory.QueryAsync(db => db.RoofAlertPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id));

    [Fact]
    public async Task Anonymous_callers_are_refused()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync(Path, new { frequency = "DAILY" })).StatusCode);
    }

    [Fact]
    public async Task An_account_with_nothing_saved_reads_as_off_with_homes_only_where_roof_leads_are_open()
    {
        var staff = await ReadAsync(_staff);
        Assert.Equal("NONE", staff.GetProperty("frequency").GetString());
        Assert.True(staff.GetProperty("posts").GetBoolean());
        Assert.True(staff.GetProperty("homes").GetBoolean());
        Assert.True(staff.GetProperty("homesAvailable").GetBoolean());

        var member = await ReadAsync(_member);
        Assert.True(member.GetProperty("posts").GetBoolean());
        Assert.False(member.GetProperty("homes").GetBoolean());
        Assert.False(member.GetProperty("homesAvailable").GetBoolean());
    }

    [Fact]
    public async Task Saving_turns_the_alert_on_from_now_and_reads_back()
    {
        var before = DateTime.UtcNow;
        var response = await _staff.PutAsJsonAsync(Path, new { frequency = "AS_FOUND", posts = true, homes = true, zips = new[] { "77550", " 77023 ", "77550" } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await ReadAsync(_staff);
        Assert.Equal("AS_FOUND", body.GetProperty("frequency").GetString());
        Assert.Equal(["77023", "77550"], body.GetProperty("zips").EnumerateArray().Select(z => z.GetString()!).ToArray());
        var stored = (await StoredAsync(_staffUser))!;
        Assert.InRange(stored.LastSentAt!.Value, before - RoofAlertService.Settle - TimeSpan.FromSeconds(5), DateTime.UtcNow - RoofAlertService.Settle);

        // A later change keeps the place the alerts have reached, and what was left out.
        var baseline = stored.LastSentAt;
        Assert.Equal(HttpStatusCode.OK, (await _staff.PutAsJsonAsync(Path, new { frequency = "WEEKLY", homes = false })).StatusCode);
        stored = (await StoredAsync(_staffUser))!;
        Assert.Equal(RoofAlertFrequency.Weekly, stored.Frequency);
        Assert.True(stored.Posts);
        Assert.False(stored.Homes);
        Assert.Equal(["77023", "77550"], stored.Zips);
        Assert.Equal(baseline, stored.LastSentAt);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"frequency\":\"HOURLY\"}")]
    [InlineData("{\"frequency\":\"DAILY\",\"zips\":[\"7755\"]}")]
    [InlineData("{\"frequency\":\"DAILY\",\"zips\":[\"77550; DROP\"]}")]
    [InlineData("{\"frequency\":\"DAILY\",\"zips\":[null]}")]
    [InlineData("{\"frequency\":\"DAILY\",\"posts\":false,\"homes\":false}")]
    public async Task Bad_input_is_refused(string json)
    {
        var response = await _staff.PutAsync(Path, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await StoredAsync(_staffUser));
    }

    [Fact]
    public async Task More_zip_codes_than_the_limit_are_refused()
    {
        var zips = Enumerable.Range(0, RoofAlertEndpoints.MaxZips + 1).Select(i => (77000 + i).ToString()).ToArray();
        Assert.Equal(HttpStatusCode.BadRequest, (await _staff.PutAsJsonAsync(Path, new { frequency = "DAILY", zips })).StatusCode);
    }

    [Fact]
    public async Task Homes_cannot_be_switched_on_where_roof_leads_are_closed_but_posts_can()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await _member.PutAsJsonAsync(Path, new { frequency = "DAILY", homes = true })).StatusCode);
        Assert.Null(await StoredAsync(_memberUser));

        Assert.Equal(HttpStatusCode.OK, (await _member.PutAsJsonAsync(Path, new { frequency = "DAILY" })).StatusCode);
        var stored = (await StoredAsync(_memberUser))!;
        Assert.True(stored.Posts);
        Assert.False(stored.Homes);
    }

    [Fact]
    public async Task The_unsubscribe_link_turns_the_roofing_alert_off_and_nothing_else()
    {
        await _staff.PutAsJsonAsync(Path, new { frequency = "DAILY" });
        var digest = await factory.QueryAsync(db => db.EmailPreferences.SingleAsync(p => p.UserId == _staffUser.Id));
        await factory.SeedAsync(db => { digest.Frequency = DigestFrequency.Weekly; db.Update(digest); });
        var url = factory.Services.GetRequiredService<UnsubscribeTokens>().BuildUrl(UnsubscribeTokens.RoofKind, _staffUser.Id);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"198.18.{Random.Shared.Next(0, 255)}.{Random.Shared.Next(1, 254)}");

        var response = await client.PostAsync(new Uri(url).PathAndQuery,
            new StringContent("List-Unsubscribe=One-Click", System.Text.Encoding.UTF8, "application/x-www-form-urlencoded"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(RoofAlertFrequency.None, (await StoredAsync(_staffUser))!.Frequency);
        Assert.Equal(DigestFrequency.Weekly,
            (await factory.QueryAsync(db => db.EmailPreferences.AsNoTracking().SingleAsync(p => p.UserId == _staffUser.Id))).Frequency);
    }
}
