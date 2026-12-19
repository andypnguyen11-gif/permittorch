using System.Globalization;
using System.Text;
using PermitTorch.Api.Features.Leads;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Downloads for door knocking and mailing. Every cell goes through CsvFormatter.Escape, so
/// a cell a spreadsheet would run as a formula is defused. Addresses only.</summary>
public static class RoofLeadCsv
{
    public static readonly string[] HomeColumns =
        ["Address", "City", "ZIP", "Roof age (years)", "Roof date", "Why", "Confidence", "Score", "Building type", "My note"];

    public static readonly string[] NewRoofColumns =
        ["Date", "Address", "City", "ZIP", "Work", "Contractor", "Valuation", "Record", "Link"];

    public static string Homes(IEnumerable<RoofHomeDto> homes)
    {
        var b = new StringBuilder();
        Line(b, HomeColumns);
        foreach (var h in homes)
            Line(b, [h.Address, h.City ?? "", h.Zip ?? "", h.RoofAgeYears?.ToString(CultureInfo.InvariantCulture) ?? "",
                h.RoofDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", h.Evidence,
                h.Confidence?.ToString() ?? "", h.Score.ToString(CultureInfo.InvariantCulture), h.BuildingType ?? "",
                h.MyOutcomeLabel ?? ""]);
        return b.ToString();
    }

    public static string NewRoofs(IEnumerable<NewRoofDto> roofs)
    {
        var b = new StringBuilder();
        Line(b, NewRoofColumns);
        foreach (var r in roofs)
            Line(b, [r.EventDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.Address, r.City ?? "", r.Zip ?? "",
                r.KindLabel, r.Contractor ?? "", r.Valuation?.ToString("0", CultureInfo.InvariantCulture) ?? "",
                r.Description, r.RecordUrl ?? ""]);
        return b.ToString();
    }

    private static void Line(StringBuilder b, IEnumerable<string> cells) =>
        b.Append(string.Join(',', cells.Select(CsvFormatter.Escape))).Append("\r\n");
}
