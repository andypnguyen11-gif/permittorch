using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.RoofLeads;

/// <summary>Every roof-leads phrase a user reads. Each says what the record shows, never what it
/// implies: "Year built 1938, no later roofing record (HCAD)", never "original roof".</summary>
public static class RoofLabels
{
    public static string Source(RoofSource source) => source switch
    {
        RoofSource.TdiWindstorm => "TDI windstorm",
        RoofSource.HoustonSoldPermits => "Houston permit",
        RoofSource.Hcad => "HCAD",
        RoofSource.HcadPermits => "HCAD permit record",
        _ => "Public record",
    };

    public static string SourceLong(RoofSource source) => source switch
    {
        RoofSource.TdiWindstorm => "Texas Department of Insurance windstorm certificates",
        RoofSource.HoustonSoldPermits => "City of Houston sold permits",
        RoofSource.Hcad => "Harris County Appraisal District (year built)",
        RoofSource.HcadPermits => "Harris County Appraisal District permit records",
        _ => "Public record",
    };

    public static string Kind(RoofEventKind kind) => kind switch
    {
        RoofEventKind.EntireReroof => "Entire re-roof",
        RoofEventKind.PartialReroof => "Partial re-roof",
        RoofEventKind.NewBuild => "New build",
        RoofEventKind.YearBuilt => "Year built",
        RoofEventKind.Checked => "Checked, no record",
        _ => "Roofing record",
    };

    public static string Confidence(RoofConfidence? confidence) => confidence switch
    {
        RoofConfidence.High => "High: a dated re-roof certificate or roofing permit",
        RoofConfidence.Medium => "Medium: a new-build date, or year built where roofing work is recorded",
        RoofConfidence.Low => "Low: year built only, where roofing work leaves no public record",
        _ => "No known roof date",
    };

    public static string Outcome(RoofOutcomeKind outcome) => outcome switch
    {
        RoofOutcomeKind.Knocked => "Knocked or mailed",
        RoofOutcomeKind.Appointment => "Appointment set",
        RoofOutcomeKind.Sold => "Sold the job",
        RoofOutcomeKind.NotInterested => "Not interested",
        RoofOutcomeKind.RoofAlreadyNew => "Roof is already new",
        _ => "Noted",
    };

    /// <summary>One event in words, with its record id.</summary>
    public static string Event(RoofSource source, RoofEventKind kind, DateOnly date, string recordId)
    {
        var src = $"{Source(source)} {recordId}";
        var d = date.ToString("yyyy-MM-dd");
        return kind switch
        {
            RoofEventKind.EntireReroof => source == RoofSource.TdiWindstorm
                ? $"Re-roof certificate {d} ({src})"
                : $"Roofing permit {d} ({src})",
            RoofEventKind.PartialReroof => $"Partial re-roof {d} ({src})",
            RoofEventKind.NewBuild => $"New-build certificate {d} ({src})",
            RoofEventKind.YearBuilt => $"Year built {date.Year} ({Source(source)})",
            RoofEventKind.Checked => $"No roofing record found, checked {d} ({Source(source)})",
            _ => $"{d} ({src})",
        };
    }

    /// <summary>The roof date of a merged home, as the evidence for it.</summary>
    public static string Evidence(RoofProperty home)
    {
        if (home is { RoofEvent: { } kind, RoofDate: { } date, RoofSource: { } source })
        {
            var main = kind == RoofEventKind.YearBuilt
                ? $"Year built {date.Year}, no later roofing record ({Source(source)})"
                : Event(source, kind, date, home.RoofSourceRecordId ?? "");
            return home.PartialReroofDate is { } partial
                ? $"{main}; newer partial re-roof {partial:yyyy-MM-dd}"
                : main;
        }
        if (home.PartialReroofDate is { } only)
            return $"Partial re-roof {only:yyyy-MM-dd}; no record dates the whole roof";
        if (home.LastCheckedOn is { } checkedOn)
            return $"No roofing record found, last checked {checkedOn:yyyy-MM-dd}";
        return "No roofing record";
    }

    /// <summary>Whole years from the roof date to today; null with no known roof date.</summary>
    public static int? Age(DateOnly? roofDate, DateOnly today)
    {
        if (roofDate is not { } d) return null;
        var years = today.Year - d.Year;
        if (today < d.AddYears(years)) years--;
        return Math.Max(0, years);
    }
}
