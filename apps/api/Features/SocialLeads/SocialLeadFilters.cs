using System.Text.RegularExpressions;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.Leads;
using PermitTorch.Api.Features.Shared;

namespace PermitTorch.Api.Features.SocialLeads;

public enum SocialSort { Newest, Score }

/// <summary>Validated filters for the social leads list. All user input is whitelisted here.</summary>
public sealed record SocialLeadFilters(SocialTrade Trade, string? Area, SocialLeadKind? Kind, SocialSource? Source, int Days, string? Q,
    SocialSort Sort, int Page, int PageSize)
{
    public const int MaxPageSize = 100;
    public const int DefaultDays = 30;

    public static bool TryParse(string? trade, string? area, string? kind, string? source, int? days, string? q, string? sort,
        int? page, int? pageSize, out SocialLeadFilters filters, out string error)
    {
        filters = null!;
        error = "";
        if (string.IsNullOrWhiteSpace(trade) || !Wire.TryParse<SocialTrade>(trade.Trim(), out var t))
        { error = "trade must be ROOFING or FIRE"; return false; }
        var slug = string.IsNullOrWhiteSpace(area) ? null : area.Trim().ToLowerInvariant();
        if (slug is { Length: > 100 }) { error = "area slug too long"; return false; }
        SocialLeadKind? k = null;
        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!Wire.TryParse<SocialLeadKind>(kind.Trim(), out var parsed)) { error = "kind must be REQUEST or OPENING"; return false; }
            k = parsed;
        }
        SocialSource? src = null;
        if (!string.IsNullOrWhiteSpace(source))
        {
            if (!Wire.TryParse<SocialSource>(source.Trim(), out var parsed)) { error = "source must be FACEBOOK or NEXTDOOR"; return false; }
            src = parsed;
        }
        var d = days ?? DefaultDays;
        if (d is < 1 or > 365) { error = "days must be between 1 and 365"; return false; }
        var text = string.IsNullOrWhiteSpace(q) ? null : Regex.Replace(q.Trim(), @"\s+", " ");
        if (text is { Length: > 200 }) { error = "q must be at most 200 characters"; return false; }
        var s = SocialSort.Newest;
        if (!string.IsNullOrWhiteSpace(sort) && !Wire.TryParse(sort.Trim(), out s)) { error = "sort must be NEWEST or SCORE"; return false; }
        var p = page ?? 1;
        var size = pageSize ?? 25;
        if (p is < 1 or > LeadFilters.MaxPage) { error = $"page must be between 1 and {LeadFilters.MaxPage}"; return false; }
        if (size is < 1 or > MaxPageSize) { error = $"pageSize must be between 1 and {MaxPageSize}"; return false; }
        filters = new SocialLeadFilters(t, slug, k, src, d, text, s, p, size);
        return true;
    }

    /// <summary>The text matched literally: % and _ are not wildcards.</summary>
    public string? LikePattern => Q is null ? null : $"%{Q.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
}
