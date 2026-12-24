using PermitTorch.Api.Features.RoofAlerts;
using PermitTorch.Api.Features.TextAlerts;

namespace PermitTorch.Api.Tests.Features.TextAlerts;

public class PhoneNumbersTests
{
    [Theory]
    [InlineData("7135550142", "+17135550142")]
    [InlineData("(713) 555-0142", "+17135550142")]
    [InlineData("713.555.0142", "+17135550142")]
    [InlineData("+1 713 555 0142", "+17135550142")]
    [InlineData("1-713-555-0142", "+17135550142")]
    public void A_us_number_is_read_however_it_is_typed(string typed, string expected) =>
        Assert.Equal(expected, PhoneNumbers.Normalize(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("555-0142")]
    [InlineData("0135550142")]              // area code cannot start 0
    [InlineData("7131550142")]              // exchange cannot start 1
    [InlineData("+44 20 7946 0958")]        // not a US number
    [InlineData("27135550142")]
    [InlineData("713555014a")]
    [InlineData("7135550142; drop table")]
    public void Anything_else_is_refused(string? typed) => Assert.Null(PhoneNumbers.Normalize(typed));

    [Fact]
    public void A_number_is_shown_masked_and_the_sending_number_in_full()
    {
        Assert.Equal("(•••) •••-0142", PhoneNumbers.Mask("+17135550142"));
        Assert.Equal("(833) 555-0100", PhoneNumbers.Display("+18335550100"));
        Assert.Null(PhoneNumbers.Display("MG0123456789"));
    }

    [Fact]
    public void A_code_is_six_digits_and_its_hash_belongs_to_one_user()
    {
        var code = PhoneNumbers.NewCode();
        Assert.Matches(@"^\d{6}$", code);
        var user = Guid.NewGuid();
        Assert.Equal(PhoneNumbers.HashCode(user, code), PhoneNumbers.HashCode(user, code));
        Assert.NotEqual(PhoneNumbers.HashCode(user, code), PhoneNumbers.HashCode(Guid.NewGuid(), code));
    }

    [Fact]
    public void Every_text_is_plain_ascii_and_fits_one_segment()
    {
        string[] texts =
        [
            TextMessages.Code("123456"), TextMessages.Welcome,
            RoofAlertTextBuilder.Body(12, 1234, "https://permittorch.com"),
        ];
        Assert.All(texts, text =>
        {
            Assert.True(text.All(char.IsAscii), text);
            Assert.InRange(text.Length, 1, 160);
        });
    }

    [Fact]
    public void The_alert_text_links_to_the_list_that_has_something_new()
    {
        Assert.Equal("PermitTorch: 2 new posts asking for a roofer. https://permittorch.com/app/social-leads Reply STOP to stop.",
            RoofAlertTextBuilder.Body(2, 0, "https://permittorch.com/"));
        Assert.Equal("PermitTorch: 1 home newly listed with an older roof. https://permittorch.com/app/roof-leads Reply STOP to stop.",
            RoofAlertTextBuilder.Body(0, 1, "https://permittorch.com"));
    }
}
