using System.Text.Json;
using PermitTorch.Api.Data;
using PermitTorch.Api.Tests.Features.TestInfra;

namespace PermitTorch.Api.Tests.Features.Leads;

// Detroit publishes an issue date and no filing date. Its leads showed no date at all, and picking
// any age hid every one of them.
[Collection("api")]
public class LeadIssuedDateTests(ApiFactory factory)
{
    [Fact]
    public async Task A_lead_with_only_an_issue_date_carries_it_and_is_aged_by_it()
    {
        var market = TestSeed.Market("Issueville", "MI");
        var source = TestSeed.Source(market, DateTime.UtcNow);
        var recent = TestSeed.Permit(source, description: "Fire alarm system, issued this week");
        recent.FiledDate = null;
        recent.IssuedDate = DateTime.UtcNow.AddDays(-3);
        var old = TestSeed.Permit(source, description: "Fire alarm system, issued last quarter");
        old.FiledDate = null;
        old.IssuedDate = DateTime.UtcNow.AddDays(-80);
        var undated = TestSeed.Permit(source, description: "Fire alarm system, no dates");
        undated.FiledDate = null;
        undated.IssuedDate = null;
        var leads = new[] { recent, old, undated }.Select(p => TestSeed.Opportunity(p, 80, FireCategory.FireAlarm)).ToArray();
        var sub = $"user_{Guid.NewGuid():N}";
        var (org, user, pref) = TestSeed.User(sub, $"{sub}@example.com");
        await factory.SeedAsync(db =>
        {
            db.AddRange(market, source, recent, old, undated, org, user, pref,
                TestSeed.Subscription(org, PlanTier.Pro, "active", market));
            db.AddRange(leads);
        });
        var client = factory.CreateClientFor(sub, user.Email);

        var all = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/api/leads"));
        var week = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/api/leads?maxAgeDays=7"));

        Assert.Equal(3, all.GetProperty("total").GetInt32());
        var item = Assert.Single(week.GetProperty("items").EnumerateArray());
        Assert.Equal(leads[0].Id.ToString(), item.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("filedDate").ValueKind);
        Assert.Equal(recent.IssuedDate.Value.Date, item.GetProperty("issuedDate").GetDateTime().Date);
    }
}
