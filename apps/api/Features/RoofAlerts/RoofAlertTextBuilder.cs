namespace PermitTorch.Api.Features.RoofAlerts;

/// <summary>The roofing alert as a text message: how many, and where to read them. Like the
/// email it never carries a post's text or link, and it names no address. Plain ASCII.</summary>
public static class RoofAlertTextBuilder
{
    public static string Body(int posts, int homes, string webOrigin)
    {
        var page = posts > 0 ? "social-leads" : "roof-leads";
        return $"PermitTorch: {RoofAlertEmailBuilder.Subject(posts, homes)}. {webOrigin.TrimEnd('/')}/app/{page} Reply STOP to stop.";
    }
}
