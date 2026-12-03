using System.Globalization;
using System.Text.RegularExpressions;

namespace PermitTorch.Api.Features.EarlyProjects;

/// <summary>What a project record's own words say about the work. Pure text rules: no lookups,
/// no guesses beyond the words on the record.</summary>
public sealed record EarlyProjectReading(
    bool NewConstruction, bool ChangeOfUse, bool BuildOut, bool Addition,
    bool MultiUnitHousing, bool AssemblyOrInstitutional, bool CommercialOrIndustrial,
    bool SingleFamily, bool MinorWork, int? Units, int? Stories, int? SquareFeet)
{
    public bool NamesOccupancy => MultiUnitHousing || AssemblyOrInstitutional || CommercialOrIndustrial;
    public bool DescribesWork => NewConstruction || ChangeOfUse || BuildOut || Addition;
}

public static class EarlyProjectReader
{
    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // "new" must reach the building word within one phrase: a word that ends in a comma closes the
    // phrase, so "New Business, Church Without Walls" is not a new church. A comma inside a number
    // ("new 6,090 square foot building") does not.
    private static readonly Regex NewConstructionPattern = new(
        @"\bnew\s+(?:[\w,&/-]*[\w&/-]\s+){0,4}?(?:building|structure|facility|construction|development|store|restaurant|warehouse|hotel|school|church|clinic|office|apartments?|plant|station|bank|addition)\b"
        + @"|\b(?:construct|erect)(?:s|ed|ing|ion\s+of)?\b"
        + @"|\bground[- ]up\b",
        Opts);
    private static readonly Regex ChangeOfUsePattern = new(
        @"\bchange\s+(?:of|in)\s+(?:use|occupancy)\b|\bchange\s+of\s+occupancy/use\b|\bconver(?:t|ts|ted|ting|sion)\b|\badd(?:itional)?\s+(?:an\s+)?(?:additional\s+)?occupancy\b|\bre-?occupancy\b",
        Opts);
    private static readonly Regex BuildOutPattern = new(
        @"\bbuild[- ]?out\b|\btenant\s+(?:improvement|fit[- ]?(?:out|up)|space|build)|\binterior\s+(?:alteration|renovation|remodel|demolition|improvement)s?\b|\brenovat(?:e|es|ed|ing|ion|ions)\b|\bremodel(?:s|ed|ing)?\b|\bwhite\s?box\b|\brehab(?:ilitat\w+)?\b",
        Opts);
    private static readonly Regex AdditionPattern = new(
        @"\baddition\b|\bexpan(?:d|ds|ded|ding|sion)\b", Opts);

    private static readonly Regex MultiUnitPattern = new(
        @"\bapartments?\b|\bmulti(?:ple)?[- ]?family\b|\bmulti[- ]?(?:unit|dwelling)\b|\bsenior\s+(?:housing|living|apartments?)\b|\bassisted\s+living\b|\bindependent\s+living\b|\bhotel\b|\bmotel\b|\bdormitor(?:y|ies)\b|\bmixed[- ]use\b|\blofts\b|\bresidential\s+use\s+\(\d+\s+units?\)|\bstudent\s+housing\b|\baffordable\s+housing\b",
        Opts);
    private static readonly Regex AssemblyPattern = new(
        @"\brestaurants?\b|\bbar\b|\btavern\b|\bbrewery\b|\bbrew\s?pub\b|\bbanquet\b|\btheat(?:er|re)\b|\bchurch\b|\bworship\b|\bmosque\b|\btemple\b|\bsynagogue\b|\bschools?\b|\bacademy\b|\buniversity\b|\bcollege\b|\bday\s?care\b|\bchild\s?care\b|\bhospital\b|\bclinic\b|\bmedical\b|\bdental\b|\bnursing\b|\burgent\s+care\b|\bgym(?:nasium)?\b|\bfitness\b|\bevent\s+(?:space|center|venue)\b|\bcommunity\s+center\b|\bmuseum\b|\blibrary\b|\barena\b|\bstadium\b|\bcasino\b|\bfuneral\s+home\b|\bcoffee\b|\bcaf[eé]\b|\bbakery\b|\bcarry[- ]?out\b|\bnight\s?club\b|\blounge\b|\bhall\b|\bgroup\s+(?:home|living)\b|\btreatment\b",
        Opts);
    private static readonly Regex CommercialPattern = new(
        @"\bretail\b|\bstores?\b|\bshop(?:s|ping)?\b|\boffices?\b|\bwarehouse\b|\bdistribution\b|\bmanufactur\w+|\bindustrial\b|\bfactory\b|\bself[- ]storage\b|\bstorage\s+facility\b|\bgas\s+station\b|\bfuel(?:ing)?\b|\bcar\s+wash\b|\bauto(?:motive|mobile)?\b|\bdealership\b|\bbank\b|\bcredit\s+union\b|\bpharmacy\b|\bgrocery\b|\bsupermarket\b|\bmarket\b|\bdispensary\b|\bmari[jh]uana\b|\bcannabis\b|\bprovisioning\s+center\b|\blaborator(?:y|ies)\b|\bdata\s+center\b|\bcommercial\b|\bdrive[- ]thr(?:u|ough)\b|\bparking\s+(?:structure|deck|garage)\b|\bsalon\b|\bbusiness\b|\bshowroom\b|\bterminal\b|\bhangar\b|\bstudio\b",
        Opts);
    private static readonly Regex SingleFamilyPattern = new(
        @"\bsingle[- ]family\b|\bone[- ]family\b|\btwo[- ]family\b|\bduplex\b|\bSFR\b|\bresidence\b|\bdwelling\b|\bhomes?\b|\bhouse\b|\bgarage\b|\bdeck\b|\bporch\b|\bbasement\b|\bbedrooms?\b|\bshed\b|\bpool\b|\baccessory\s+(?:structure|building|dwelling)\b|\bADU\b|\bsite\s+condominium\b|\bsubdivision\b|\bhome\s+occupation\b",
        Opts);
    private static readonly Regex MinorWorkPattern = new(
        @"\bre-?roof\w*|\broof(?:ing|s)?\b|\bsiding\b|\bwindows?\b|\bsign(?:s|age)?\b|\bawning\b|\bsolar\b|\bfenc(?:e|es|ing)\b|\bmasonry\b|\btuck\s?point\w*|\bgutters?\b|\bfoundation\s+repair\b|\bwaterproof\w*|\bdemolition\b|\bdemolish\w*|\bwreck\w*|\bfooters?\b|\bantenna\b|\bcell\s+tower\b|\bbillboard\b|\blot\s+split\b|\bland\s+division\b|\bparcel\s+(?:split|combination)\b|\blot\s+combination\b|\bfire\s+repair\b|\bfire\s+damage\b",
        Opts);

    private static readonly Regex UnitsPattern = new(
        @"\b(\d{1,4})\s*[- ]?(?:residential\s+|dwelling\s+|apartment\s+|housing\s+|living\s+)?units?\b", Opts);
    private static readonly Regex StoriesPattern = new(@"\b(\d{1,2})\s*[- ]?stor(?:y|ies|ey)\b", Opts);
    private static readonly Regex SquareFeetPattern = new(
        @"\b(\d{1,3}(?:,\d{3})+|\d{4,7})\s*[- ]?(?:sq\.?\s*f(?:ee)?t\.?|square[- ]f(?:ee|oo)t|s\.?f\.?)(?![\w.])", Opts);

    public static EarlyProjectReading Read(string? title, string? description, string? propertyUse)
    {
        // The title is cut from the description, so the two are read as one text once.
        var text = string.IsNullOrWhiteSpace(description) ? title ?? "" : description;
        if (!string.IsNullOrWhiteSpace(title) && !text.Contains(title, StringComparison.OrdinalIgnoreCase))
            text = $"{title} {text}";
        var use = propertyUse ?? "";

        var units = Largest(UnitsPattern, text);
        var multi = MultiUnitPattern.IsMatch(text) || units >= 3 || Regex.IsMatch(use, @"apartment|multi", Opts);
        var assembly = AssemblyPattern.IsMatch(text);
        var commercial = CommercialPattern.IsMatch(text)
            || Regex.IsMatch(use, @"commercial|industrial|retail|office|warehouse|store", Opts);
        var singleFamily = SingleFamilyPattern.IsMatch(text)
            || (Regex.IsMatch(use, @"residential|single\s+family", Opts) && !Regex.IsMatch(use, @"apartment|multi", Opts));

        return new EarlyProjectReading(
            NewConstructionPattern.IsMatch(text), ChangeOfUsePattern.IsMatch(text), BuildOutPattern.IsMatch(text),
            AdditionPattern.IsMatch(text), multi, assembly, commercial, singleFamily, MinorWorkPattern.IsMatch(text),
            units, Largest(StoriesPattern, text), Largest(SquareFeetPattern, text));
    }

    private static int? Largest(Regex pattern, string text)
    {
        int? best = null;
        foreach (Match m in pattern.Matches(text))
            if (int.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                && (best is null || n > best))
                best = n;
        return best;
    }
}
