using System.Text.RegularExpressions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Leads;
using PermitTorch.Api.Features.Shared;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Validated filters for the roof lists. All user input is whitelisted here.</summary>
public sealed record RoofLeadFilters(string? Market, string? Zip, int MinAge, RoofConfidence? Confidence,
    int Days, RoofEventKind? Kind, string? Q, int Page, int PageSize)
{
    public const int MaxPageSize = 200;
    public const int DefaultMinAge = 15;
    public const int DefaultDays = 30;
    private static readonly Regex Zip5 = new(@"^\d{5}$", RegexOptions.CultureInvariant);

    public static bool TryParse(string? market, string? zip, int? minAge, string? confidence, int? days, string? kind,
        string? q, int? page, int? pageSize, out RoofLeadFilters filters, out string error)
    {
        filters = null!;
        error = "";
        var slug = string.IsNullOrWhiteSpace(market) ? null : market.Trim().ToLowerInvariant();
        if (slug is { Length: > 100 }) { error = "market slug too long"; return false; }
        var z = string.IsNullOrWhiteSpace(zip) ? null : zip.Trim();
        if (z is not null && !Zip5.IsMatch(z)) { error = "zip must be 5 digits"; return false; }
        var age = minAge ?? DefaultMinAge;
        if (age is < 0 or > 100) { error = "minAge must be between 0 and 100"; return false; }
        RoofConfidence? conf = null;
        if (!string.IsNullOrWhiteSpace(confidence))
        {
            if (!Wire.TryParse<RoofConfidence>(confidence.Trim(), out var c)) { error = "confidence must be HIGH, MEDIUM or LOW"; return false; }
            conf = c;
        }
        var d = days ?? DefaultDays;
        if (d is < 1 or > 1100) { error = "days must be between 1 and 1100"; return false; }
        RoofEventKind? k = null;
        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!Wire.TryParse<RoofEventKind>(kind.Trim(), out var parsed) || !RoofMerge.IsWork(parsed))
            { error = "kind must be ENTIRE_REROOF, PARTIAL_REROOF or NEW_BUILD"; return false; }
            k = parsed;
        }
        var text = string.IsNullOrWhiteSpace(q) ? null : Regex.Replace(q.Trim(), @"\s+", " ");
        if (text is { Length: > 200 }) { error = "q must be at most 200 characters"; return false; }
        var p = page ?? 1;
        var size = pageSize ?? 50;
        if (p is < 1 or > LeadFilters.MaxPage) { error = $"page must be between 1 and {LeadFilters.MaxPage}"; return false; }
        if (size is < 1 or > MaxPageSize) { error = $"pageSize must be between 1 and {MaxPageSize}"; return false; }
        filters = new RoofLeadFilters(slug, z, age, conf, d, k, text, p, size);
        return true;
    }

    /// <summary>The text matched literally: % and _ are not wildcards.</summary>
    public string? LikePattern => Q is null ? null : $"%{Q.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
}
