using PermitTorch.Api.Features.RoofAlerts;

namespace PermitTorch.Api.Tests.Features.RoofAlerts;

public class RoofAlertEmailBuilderTests
{
    private static readonly AlertPost Post = new(82, "Asks for a roofer", "Katy, TX", "Nextdoor",
        ["Leak or urgent", "Asks about cost"], new DateTime(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc));
    private static readonly AlertHome Home = new(75, "1 <TEST> ST", "GALVESTON", "77550",
        "Re-roof certificate 2004-08-15 (TDI windstorm 608877)", 22);

    [Theory]
    [InlineData(1, 0, "1 new post asking for a roofer")]
    [InlineData(3, 0, "3 new posts asking for a roofer")]
    [InlineData(0, 1, "1 home newly listed with an older roof")]
    [InlineData(0, 2431, "2,431 homes newly listed with an older roof")]
    [InlineData(2, 5, "2 new posts asking for a roofer and 5 homes newly listed with an older roof")]
    public void Subject_says_what_was_found(int posts, int homes, string expected) =>
        Assert.Equal(expected, RoofAlertEmailBuilder.Subject(posts, homes));

    [Fact]
    public void A_post_is_shown_by_what_it_says_where_and_when_and_links_to_the_app()
    {
        var html = RoofAlertEmailBuilder.BuildHtml([Post], 1, [], 0, "https://web.test/", "https://api.test/u?k=roof&id=1");

        Assert.Contains("<h1>1 new post asking for a roofer</h1>", html);
        Assert.Contains("82: Asks for a roofer", html);
        Assert.Contains("Katy, TX · Nextdoor · posted Dec 21", html);
        Assert.Contains("Leak or urgent, Asks about cost", html);
        Assert.Contains("https://web.test/app/social-leads\"", html);
        Assert.DoesNotContain("nextdoor.com", html);
        Assert.DoesNotContain("newly listed", html);
        Assert.Contains("https://web.test/app/alerts#roofing", html);
        Assert.Contains("https://api.test/u?k=roof&amp;id=1", html);
    }

    [Fact]
    public void A_home_is_shown_by_its_record_and_is_encoded()
    {
        var html = RoofAlertEmailBuilder.BuildHtml([], 0, [Home], 1, "https://web.test", null);

        Assert.Contains("<h1>1 home newly listed with an older roof</h1>", html);
        Assert.Contains("75: 1 &lt;TEST&gt; ST, GALVESTON 77550", html);
        Assert.Contains("Re-roof certificate 2004-08-15 (TDI windstorm 608877)<br/>22 years since that date", html);
        Assert.Contains("https://web.test/app/roof-leads\"", html);
        Assert.DoesNotContain("asking for a roofer", html);
        Assert.DoesNotContain("Unsubscribe", html);
    }

    [Fact]
    public void More_than_are_shown_is_said_in_numbers()
    {
        var html = RoofAlertEmailBuilder.BuildHtml([Post], 4, [Home], 1211, "https://web.test", null);

        Assert.Contains("<h1>4 new posts asking for a roofer</h1>", html);
        Assert.Contains("And 3 more posts.", html);
        Assert.Contains("<h1>1,211 homes newly listed with an older roof</h1>", html);
        Assert.Contains("And 1,210 more homes.", html);
    }
}
