using System.Text.RegularExpressions;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Reads the parts of the scrapers' address_key ("HOUSENUMBER STREET UNIT|ZIP"). It never
/// builds a key: homes are keyed by the scrapers' normalizer only.</summary>
public static class RoofAddressKey
{
    private static readonly Regex HouseNumber = new(@"^\d+[A-Z]?(-\d+[A-Z]?)?( \d+/\d+)?( |$)", RegexOptions.CultureInvariant);
    private static readonly Regex Unit = new(@" (APT|UNIT|STE|BLDG|FL|LOT|#|REAR|FRONT|UPPER|LOWER)( .*)?$", RegexOptions.CultureInvariant);

    /// <summary>The street of a key, without house number or unit: "2505 AVE O|77550" is "AVE O".
    /// Null when the key has no house number (a street alone says nothing about one home).</summary>
    public static string? Street(string addressKey)
    {
        var line = addressKey.Split('|')[0].Trim();
        var number = HouseNumber.Match(line);
        if (!number.Success) return null;
        var street = Unit.Replace(line[number.Length..], "").Trim();
        return street.Length == 0 ? null : street;
    }
}
