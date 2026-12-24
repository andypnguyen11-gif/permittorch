using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.TextAlerts;
using PermitTorch.Api.Infrastructure.Sms;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.TextAlerts;

[Collection("api")]
public class TextAlertEndpointTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Path = "/api/text-alerts/phone";
    private const string Alerts = "/api/roof-alerts";
    private HttpClient _client = null!;
    private AppUser _user = null!;
    private readonly string _phone = $"+1832555{Random.Shared.Next(0, 10000):D4}";

    public async Task InitializeAsync()
    {
        factory.Sms.Configured = true;
        factory.Sms.Fail = null;
        var sub = $"texter_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com", UserRole.SuperAdmin);
        await factory.SeedAsync(db => db.AddRange(org, user, pref));
        _user = user;
        _client = factory.CreateClientFor(sub, user.Email);
    }

    public Task DisposeAsync()
    {
        factory.Sms.Configured = true;
        factory.Sms.Fail = null;
        return Task.CompletedTask;
    }

    private async Task<JsonElement> ReadAsync(string path = Path) =>
        JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync(path));

    private Task<UserPhone?> StoredAsync() =>
        factory.QueryAsync(db => db.UserPhones.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == _user.Id));

    private Task<HttpResponseMessage> AddAsync(string? phone = null, bool consent = true) =>
        _client.PutAsJsonAsync(Path, new { phone = phone ?? _phone, consent });

    private async Task ConfirmAsync()
    {
        Assert.Equal(HttpStatusCode.OK, (await AddAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await _client.PostAsJsonAsync(Path + "/verify", new { code = factory.Sms.CodeFor(_phone) })).StatusCode);
    }

    private Task<HttpResponseMessage> ReplyAsync(string body, string? from = null, string? signature = null, string? optOutType = null)
    {
        var form = new Dictionary<string, string> { ["From"] = from ?? _phone, ["To"] = "+18335550100", ["Body"] = body };
        if (optOutType is not null) form["OptOutType"] = optOutType;
        var request = new HttpRequestMessage(HttpMethod.Post, TwilioWebhookEndpoints.Path) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Add("X-Twilio-Signature", signature ?? TwilioSignature.Compute(RecordingSms.AuthToken,
            "https://api.test.permittorch.local" + TwilioWebhookEndpoints.Path, form));
        return factory.CreateClient().SendAsync(request);
    }

    [Fact]
    public async Task Anonymous_callers_are_refused()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync(Path, new { phone = _phone, consent = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Path + "/verify", new { code = "123456" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync(Path)).StatusCode);
    }

    [Fact]
    public async Task An_account_with_no_number_reads_as_empty()
    {
        var body = await ReadAsync();
        Assert.True(body.GetProperty("available").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("phone").ValueKind);
        Assert.False(body.GetProperty("verified").GetBoolean());
        Assert.Equal("(833) 555-0100", body.GetProperty("from").GetString());
    }

    [Fact]
    public async Task A_number_is_confirmed_with_the_code_texted_to_it_and_only_ever_shown_masked()
    {
        var added = await AddAsync($"({_phone[2..5]}) {_phone[5..8]}-{_phone[8..]}");
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var body = await added.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal($"(•••) •••-{_phone[^4..]}", body.GetProperty("phone").GetString());
        Assert.False(body.GetProperty("verified").GetBoolean());
        Assert.DoesNotContain(_phone[2..], await added.Content.ReadAsStringAsync());

        var stored = (await StoredAsync())!;
        var code = factory.Sms.CodeFor(_phone);
        Assert.Equal(_phone, stored.Phone);
        Assert.Null(stored.VerifiedAt);
        Assert.NotEqual(code, stored.CodeHash);   // the code itself is never stored
        Assert.InRange(stored.ConsentAt, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow);

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(Path + "/verify",
            new { code = code == "000000" ? "000001" : "000000" })).StatusCode);
        Assert.Null((await StoredAsync())!.VerifiedAt);

        var verified = await _client.PostAsJsonAsync(Path + "/verify", new { code });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.True((await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("verified").GetBoolean());
        stored = (await StoredAsync())!;
        Assert.NotNull(stored.VerifiedAt);
        Assert.Null(stored.CodeHash);
        Assert.Contains(factory.Sms.Sent, m => m.To == _phone && m.Body == TextMessages.Welcome);
    }

    [Theory]
    [InlineData("{\"phone\":\"7135550142\"}")]
    [InlineData("{\"phone\":\"7135550142\",\"consent\":false}")]
    [InlineData("{\"phone\":\"555-0142\",\"consent\":true}")]
    [InlineData("{\"phone\":\"+44 20 7946 0958\",\"consent\":true}")]
    [InlineData("{\"consent\":true}")]
    public async Task A_number_needs_consent_and_a_us_number(string json)
    {
        var response = await _client.PutAsync(Path, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await StoredAsync());
    }

    [Fact]
    public async Task Codes_are_limited_per_hour_and_guesses_per_code()
    {
        for (var i = 0; i < TextAlertEndpoints.CodesPerHour; i++)
            Assert.Equal(HttpStatusCode.OK, (await AddAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AddAsync()).StatusCode);
        Assert.Equal(TextAlertEndpoints.CodesPerHour, factory.Sms.Sent.Count(m => m.To == _phone));

        var code = factory.Sms.CodeFor(_phone);
        var wrong = code == "000000" ? "000001" : "000000";
        for (var i = 0; i < TextAlertEndpoints.MaxAttempts; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(Path + "/verify", new { code = wrong })).StatusCode);
        // Even the right code is refused once the tries are used up.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _client.PostAsJsonAsync(Path + "/verify", new { code })).StatusCode);
        Assert.Null((await StoredAsync())!.VerifiedAt);
    }

    [Fact]
    public async Task An_expired_code_is_refused()
    {
        await AddAsync();
        var stored = (await StoredAsync())!;
        await factory.SeedAsync(db => { stored.CodeExpiresAt = DateTime.UtcNow.AddSeconds(-1); db.Update(stored); });

        var response = await _client.PostAsJsonAsync(Path + "/verify", new { code = factory.Sms.CodeFor(_phone) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await StoredAsync())!.VerifiedAt);
    }

    [Fact]
    public async Task A_number_the_carrier_cannot_text_is_refused_plainly()
    {
        factory.Sms.Fail = to => to == _phone ? new SmsSendException("refused", 21614, badNumber: true) : null;
        var response = await AddAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("could not text that number", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Texts_can_be_switched_on_only_for_a_confirmed_number()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", text = true })).StatusCode);
        await AddAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", text = true })).StatusCode);

        await ConfirmAsync();
        var before = DateTime.UtcNow;
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", text = true })).StatusCode);
        Assert.True((await ReadAsync(Alerts)).GetProperty("text").GetBoolean());
        var alert = await factory.QueryAsync(db => db.RoofAlertPreferences.AsNoTracking().SingleAsync(p => p.UserId == _user.Id));
        Assert.True(alert.Text);
        Assert.Equal(RoofAlertFrequency.None, alert.Frequency);
        // Texts start from now: no backlog of what is already on the lists.
        Assert.InRange(alert.TextLastSentAt!.Value, before.AddMinutes(-16), DateTime.UtcNow);

        // A text about nothing is refused, as the email is.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", posts = false, homes = false })).StatusCode);
        // A change that leaves text out keeps it.
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync(Alerts, new { frequency = "DAILY" })).StatusCode);
        Assert.True((await ReadAsync(Alerts)).GetProperty("text").GetBoolean());
    }

    [Fact]
    public async Task Removing_or_changing_the_number_turns_texts_off()
    {
        await ConfirmAsync();
        await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", text = true });

        var other = $"+1281555{Random.Shared.Next(0, 10000):D4}";
        Assert.Equal(HttpStatusCode.OK, (await AddAsync(other)).StatusCode);
        Assert.False((await ReadAsync(Alerts)).GetProperty("text").GetBoolean());
        Assert.Null((await StoredAsync())!.VerifiedAt);

        Assert.Equal(HttpStatusCode.OK, (await _client.DeleteAsync(Path)).StatusCode);
        Assert.Null(await StoredAsync());
        Assert.Equal(JsonValueKind.Null, (await ReadAsync()).GetProperty("phone").ValueKind);
    }

    [Fact]
    public async Task Nothing_is_offered_while_text_messages_are_not_configured()
    {
        factory.Sms.Configured = false;
        Assert.False((await ReadAsync()).GetProperty("available").GetBoolean());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await AddAsync()).StatusCode);
        Assert.Null(await StoredAsync());
    }

    [Theory]
    [InlineData("STOP", null)]
    [InlineData(" stop ", null)]
    [InlineData("Unsubscribe", null)]
    [InlineData("please no more", "STOP")]
    public async Task A_stop_reply_ends_texts_and_start_brings_them_back(string body, string? optOutType)
    {
        await ConfirmAsync();
        await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", text = true });

        var stop = await ReplyAsync(body, optOutType: optOutType);
        Assert.Equal(HttpStatusCode.OK, stop.StatusCode);
        Assert.Equal("text/xml", stop.Content.Headers.ContentType!.MediaType);
        Assert.NotNull((await StoredAsync())!.OptedOutAt);
        Assert.True((await ReadAsync()).GetProperty("optedOut").GetBoolean());
        // While stopped, texts cannot be switched on again from the app.
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync(Alerts, new { frequency = "NONE", text = true })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ReplyAsync("START")).StatusCode);
        Assert.Null((await StoredAsync())!.OptedOutAt);
    }

    [Fact]
    public async Task Any_other_reply_changes_nothing()
    {
        await ConfirmAsync();
        Assert.Equal(HttpStatusCode.OK, (await ReplyAsync("thanks, stop by tomorrow")).StatusCode);
        Assert.Null((await StoredAsync())!.OptedOutAt);
    }

    [Fact]
    public async Task A_reply_without_a_valid_signature_is_refused_and_changes_nothing()
    {
        await ConfirmAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await ReplyAsync("STOP", signature: "bm90IGEgc2lnbmF0dXJl")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ReplyAsync("STOP", signature: "")).StatusCode);
        Assert.Null((await StoredAsync())!.OptedOutAt);
    }
}
