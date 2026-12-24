using System.Net;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Infrastructure.Sms;

namespace PermitTorch.Api.Tests.Infrastructure.Sms;

public class TwilioSmsClientTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        public string? Form;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Form = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private static (TwilioSmsClient Client, StubHandler Handler) Build(HttpStatusCode status, string body, string from = "+18335550100")
    {
        var handler = new StubHandler(status, body);
        var options = Options.Create(new SmsOptions { AccountSid = "AC123", AuthToken = "secret", From = from });
        return (new TwilioSmsClient(new HttpClient(handler), options), handler);
    }

    [Fact]
    public async Task A_text_is_posted_to_the_account_with_basic_auth()
    {
        var (client, handler) = Build(HttpStatusCode.Created, "{}");

        await client.SendAsync("+17135550142", "PermitTorch: 1 new post", CancellationToken.None);

        Assert.Equal("https://api.twilio.com/2010-04-01/Accounts/AC123/Messages.json", handler.Request!.RequestUri!.ToString());
        Assert.Equal("Basic", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("AC123:secret", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(handler.Request.Headers.Authorization.Parameter!)));
        Assert.Contains("To=%2B17135550142", handler.Form);
        Assert.Contains("From=%2B18335550100", handler.Form);
        Assert.Contains("Body=PermitTorch%3A+1+new+post", handler.Form);
    }

    [Fact]
    public async Task A_messaging_service_id_is_sent_as_one()
    {
        var (client, handler) = Build(HttpStatusCode.Created, "{}", from: "MG0123456789");
        await client.SendAsync("+17135550142", "hello", CancellationToken.None);
        Assert.Contains("MessagingServiceSid=MG0123456789", handler.Form);
        Assert.DoesNotContain("From=", handler.Form);
    }

    [Theory]
    [InlineData(21610, true, false)]
    [InlineData(21614, false, true)]
    [InlineData(20003, false, false)]
    public async Task A_refusal_says_why_without_the_number_or_the_message(int code, bool optedOut, bool badNumber)
    {
        var (client, _) = Build(HttpStatusCode.BadRequest, $"{{\"code\":{code},\"message\":\"The number +17135550142 is not valid\"}}");

        var exception = await Assert.ThrowsAsync<SmsSendException>(() => client.SendAsync("+17135550142", "secret words", CancellationToken.None));

        Assert.Equal(code, exception.ProviderCode);
        Assert.Equal(optedOut, exception.OptedOut);
        Assert.Equal(badNumber, exception.BadNumber);
        Assert.DoesNotContain("7135550142", exception.Message);
        Assert.DoesNotContain("secret words", exception.Message);
    }

    [Fact]
    public async Task Nothing_is_sent_without_credentials()
    {
        var handler = new StubHandler(HttpStatusCode.Created, "{}");
        var client = new TwilioSmsClient(new HttpClient(handler), Options.Create(new SmsOptions()));
        Assert.False(client.Configured);
        await Assert.ThrowsAsync<SmsSendException>(() => client.SendAsync("+17135550142", "hello", CancellationToken.None));
        Assert.Null(handler.Request);
    }
}

public class TwilioSignatureTests
{
    private static readonly KeyValuePair<string, string>[] Form =
    [
        new("CallSid", "CA1234567890ABCDE"), new("Caller", "+12349013030"), new("Digits", "1234"),
        new("From", "+12349013030"), new("To", "+18005551212"),
    ];
    private const string Url = "https://mycompany.com/myapp.php?foo=1&bar=2";

    [Fact]
    public void The_signature_matches_the_example_in_Twilios_documentation()
    {
        Assert.Equal("0/KCTR6DLpKmkAf8muzZqo1nDgQ=", TwilioSignature.Compute("12345", Url, Form));
    }

    [Fact]
    public void Field_order_does_not_matter_and_any_change_breaks_it()
    {
        var signature = TwilioSignature.Compute("12345", Url, Form);
        Assert.True(TwilioSignature.IsValid("12345", Url, Form.Reverse(), signature));
        Assert.False(TwilioSignature.IsValid("54321", Url, Form, signature));
        Assert.False(TwilioSignature.IsValid("12345", Url + "x", Form, signature));
        Assert.False(TwilioSignature.IsValid("12345", Url, Form.Append(new("Body", "STOP")), signature));
        Assert.False(TwilioSignature.IsValid("12345", Url, Form, null));
        Assert.False(TwilioSignature.IsValid("", Url, Form, signature));
    }
}

public class SmsHoursTests
{
    [Theory]
    [InlineData("2040-01-04T13:59:00Z", false)]   // 7:59 am in Chicago (winter, UTC-6)
    [InlineData("2040-01-04T14:00:00Z", true)]    // 8:00 am
    [InlineData("2040-01-05T01:59:00Z", true)]    // 7:59 pm
    [InlineData("2040-01-05T02:00:00Z", false)]   // 8:00 pm
    [InlineData("2040-07-04T13:00:00Z", true)]    // 8:00 am in summer (UTC-5)
    public void Alert_texts_go_out_only_in_the_daytime_in_the_configured_zone(string instant, bool open)
    {
        var now = DateTime.Parse(instant, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
        Assert.Equal(open, SmsHours.IsOpen(now, new SmsOptions()));
    }

    [Fact]
    public void An_unknown_zone_falls_back_to_central_standard_time()
    {
        var options = new SmsOptions { TimeZone = "Nowhere/Nothing" };
        Assert.True(SmsHours.IsOpen(new DateTime(2040, 1, 4, 14, 0, 0, DateTimeKind.Utc), options));
        Assert.False(SmsHours.IsOpen(new DateTime(2040, 1, 4, 13, 0, 0, DateTimeKind.Utc), options));
    }
}
