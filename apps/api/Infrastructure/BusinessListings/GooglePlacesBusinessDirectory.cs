using System.Net.Http.Json;
using System.Text.Json.Serialization;
using PermitTorch.Api.Features.EarlyProjects;

namespace PermitTorch.Api.Infrastructure.BusinessListings;

/// <summary>Google Places Text Search (New). Off until GOOGLE_PLACES_API_KEY is set. The
/// response is passed through to the subscriber and never stored.</summary>
public sealed class GooglePlacesBusinessDirectory(HttpClient http, IConfiguration configuration) : IBusinessDirectory
{
    public const string HttpClientName = "google-places";
    public const int MaxListings = 3;
    private const string FieldMask =
        "places.displayName,places.formattedAddress,places.nationalPhoneNumber,places.websiteUri,places.googleMapsUri";

    private readonly string? _key = configuration["GOOGLE_PLACES_API_KEY"];

    public bool Enabled => !string.IsNullOrWhiteSpace(_key);

    public async Task<IReadOnlyList<BusinessListing>> SearchAsync(string name, string? city, string? state,
        double? latitude, double? longitude, CancellationToken ct)
    {
        if (!Enabled) return [];

        var query = string.Join(' ', new[] { name, city, state }.Where(part => !string.IsNullOrWhiteSpace(part)));
        var body = new SearchRequest(query, MaxListings, "US",
            latitude is { } lat && longitude is { } lng
                ? new LocationBias(new Circle(new Center(lat, lng), 50_000))
                : null);

        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/places:searchText") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Goog-Api-Key", _key);
        request.Headers.Add("X-Goog-FieldMask", FieldMask);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<SearchResponse>(ct);
        return (result?.Places ?? [])
            .Where(place => !string.IsNullOrWhiteSpace(place.DisplayName?.Text))
            .Take(MaxListings)
            .Select(place => new BusinessListing(place.DisplayName!.Text!, place.FormattedAddress,
                place.NationalPhoneNumber, HttpUrl(place.WebsiteUri), HttpUrl(place.GoogleMapsUri)))
            .ToList();
    }

    private static string? HttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? value : null;

    private sealed record SearchRequest(
        [property: JsonPropertyName("textQuery")] string TextQuery,
        [property: JsonPropertyName("pageSize")] int PageSize,
        [property: JsonPropertyName("regionCode")] string RegionCode,
        [property: JsonPropertyName("locationBias"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LocationBias? LocationBias);
    private sealed record LocationBias([property: JsonPropertyName("circle")] Circle Circle);
    private sealed record Circle([property: JsonPropertyName("center")] Center Center, [property: JsonPropertyName("radius")] double Radius);
    private sealed record Center([property: JsonPropertyName("latitude")] double Latitude, [property: JsonPropertyName("longitude")] double Longitude);

    private sealed record SearchResponse([property: JsonPropertyName("places")] List<Place>? Places);
    private sealed record Place(
        [property: JsonPropertyName("displayName")] DisplayName? DisplayName,
        [property: JsonPropertyName("formattedAddress")] string? FormattedAddress,
        [property: JsonPropertyName("nationalPhoneNumber")] string? NationalPhoneNumber,
        [property: JsonPropertyName("websiteUri")] string? WebsiteUri,
        [property: JsonPropertyName("googleMapsUri")] string? GoogleMapsUri);
    private sealed record DisplayName([property: JsonPropertyName("text")] string? Text);
}
