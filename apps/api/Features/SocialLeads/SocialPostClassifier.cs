using System.Text.RegularExpressions;
using PermitTorch.Api.Data;

namespace PermitTorch.Api.Features.SocialLeads;

public sealed record SocialClassification(SocialLeadKind Kind, string AreaSlug, string Place);

/// <summary>Decides, by fixed rules, whether a public post is a lead for a trade and which area it
/// names. Most posts a search returns are contractors advertising: those are refused. A post that
/// names no configured place is refused too, since nothing says where it is. Pure: no clock, no
/// database, no network.</summary>
public static class SocialPostClassifier
{
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static Regex Words(string alternatives) => new($@"(?<![a-z0-9])(?:{alternatives})(?![a-z0-9])", Opt);

    private static readonly Regex Ask = Words(
        @"looking for|look(?:ing)? to hire|recommend(?:ation|ations|ed|s)?|anyone know|anybody know|does anyone|" +
        @"can anyone|need an?|needs an?|in need of|in search of|iso|seeking|wanted|needed|who do you use|" +
        @"who does|any suggestions|suggestions for|referrals?|who (?:is|are) the best|who(?:'|’)s the best|any good|" +
        @"who knows|know of|can someone|has anyone|anyone (?:have|has|used|use)|need|needs|needing|references?|" +
        @"any [a-z ]{0,30}available|looking to (?:get|replace|repair|fix|hire)|" +
        @"(?:get|getting|want|wanting) (?:an? |some |a few |three |3 )?(?:quotes?|estimates?|bids?)");

    // The author is praising a contractor they used, not asking for one. "Recommend" counts only as
    // the author's own statement: "anyone they would highly recommend?" is still a request.
    private static readonly Regex Praise = Words(
        @"(?:i|we) (?:(?:highly|would|can|definitely|strongly|do|totally|will|wholeheartedly|cannot|can(?:'|’)?t|" +
        @"would not hesitate to|wouldn(?:'|’)?t hesitate to) )*recommend|want to (?:highly )?recommend|" +
        @"(?<=^|[.!]\s?)(?:(?:highly|definitely|would|strongly|will) )+recommend|recommend [^.!?]{0,60}enough|" +
        @"did (?:a|an|such a|such an) (?:great|amazing|awesome|excellent|fantastic|good|wonderful|outstanding|superb|terrific|incredible) job|" +
        @"(?<!you(?:'|’)ve had a |you had a |you have had a )great (?:experience|job|people|work|company|service)|excellent (?:company|job|work|service)|" +
        @"(?:they are|they(?:'|’)re) the best|shout ?out|(?<!you (?:were|are) )very (?:pleased|happy|satisfied) with|" +
        @"thank you to|thanks to|5 stars?|five stars?");

    // The author says the request is over: they chose someone or want no more replies.
    private static readonly Regex Closed = Words(
        @"already (?:select(?:ed)?|found|hired|chose|chosen|picked|got|have)|" +
        @"no more (?:bids|quotes|estimates|offers|calls|messages|recommendations)|no longer (?:need|needed|looking)");

    // A tree to trim that happens to reach a roof is work for a tree service, unless roofing is named too.
    private static readonly Regex TreeWork = Words(
        @"trim(?:ming|med)? (?:the |my |a |our |some )?trees?|tree (?:trimming|trimmer|trimmers|removal|service|services)");
    private static readonly Regex RoofTrade = Words(@"roofer|roofers|roofing|shingles?|re-?roof|leak|leaks|leaking|leaky");

    // The author is selling: a contractor, a lead seller, or a worker offering labour.
    private static readonly Regex Selling = Words(
        @"(?<!(?:who|that) (?:offers?|gives?|provides?|do|does) )free (?:estimate|estimates|inspection|inspections|quote|quotes)|call (?:us|today|now)|contact us|" +
        @"we offer|we provide|we specialize|we service|we serve|we(?:'|’)d love|" +
        @"our (?:team|crew|crews|company|services|work|customers|clients)|" +
        @"years of experience|years experience|locally owned|family owned|book (?:your|now)|schedule your|" +
        @"looking for work|available for work|i am an? [a-z ]{0,30}roofer|i(?:'|’)m an? [a-z ]{0,30}roofer|" +
        @"partner with|subcontract(?:or|ors|ing)?|now hiring|we(?:'|’)re hiring|is hiring|leads|se habla|" +
        @"my family owns|i own|owner of|my (?:company|business)|introduce myself|you can trust|homeowners|if you(?:'|’)re a homeowner|" +
        @"i am working (?:for|with)|i(?:'|’)m working (?:for|with)|i work (?:for|with)|send them my way|top rated|" +
        @"i(?:'|’)m [a-z]+ with|financing available|visit our|our website|www\.[a-z0-9-]+\.[a-z]+");

    private static readonly Regex RoofWork = Words(@"roof|roofs|roofer|roofers|roofing|shingles?|re-?roof");
    private static readonly Regex FireWork = Words(
        @"fire (?:sprinkler|sprinklers|alarm|alarms|suppression|protection|extinguisher|extinguishers|inspection|marshal)|" +
        @"sprinkler system|sprinkler contractor|hood suppression|kitchen suppression|ansul|fire safety (?:company|contractor)");

    // Something not yet open: a place still being planned, permitted, built or fitted out.
    private static readonly Regex Opening = Words(
        @"opening soon|coming soon|opens? (?:in|this|next)|opening (?:in|early|late|this|next|spring|summer|fall|winter)|" +
        @"set to open|will open|plans? to open|on track to open|preparing to (?:open|reopen)|moving forward with|" +
        @"second location|under construction|construction update|construction (?:has|is) (?:begun|started|underway)|" +
        @"break(?:ing|s)? ground|broke(?:n)? ground|ground ?breaking|build-?out|permit filings?|is getting a new|" +
        @"plans? (?:a|an) [^.]{0,60}(?:restaurant|hotel|store|location|facility|warehouse|complex)");
    private static readonly Regex Premises = Words(
        @"restaurant|restaurants|cafe|café|coffee|bar|brewery|taproom|bakery|grill|barbecue|bbq|kitchen|diner|eatery|deli|" +
        @"hotel|motel|apartments?|lofts|condos?|warehouse|clinic|hospital|daycare|school|store|shop|market|gym|" +
        @"salon|studio|office|offices|plaza|shopping center|facility|dealership|theater|theatre|campus|data center|" +
        @"industrial|square[- ]f(?:oo|ee)t|sq\.? ?ft");
    // A house for sale, a space to let, an event, a place already open, or commentary on the market
    // also uses these words; none is a building someone is about to fit out.
    private static readonly Regex NotPremises = Words(
        @"bdrm|bed(?:s|room|rooms)?|bath(?:s|room|rooms)?|open house|listing|mls|for sale|for lease|for rent|" +
        @"coming to market|real estate market|home sales|investment opportunity|luxury living|" +
        @"tickets?|concert|album|episode|trailer|giveaway|podcast|latest video|" +
        @"grand opening|ribbon cutting|now open|officially open(?:ed)?|opened its doors|is open|" +
        @"market report|looking back|lowest level");

    /// <param name="placeLabel">The location label the network prints beside the post ("Katy, TX"),
    /// when it prints one. It says where the author is, so it alone decides the area; without it the
    /// post's words, then its group's name, must name a served place.</param>
    public static SocialClassification? Classify(SocialTrade trade, string message, string? groupName,
        SocialAuthorKind author, IReadOnlyList<SocialArea> areas, string? placeLabel = null)
    {
        var text = Normalize(message);
        if (text.Length == 0) return null;
        var kind = trade == SocialTrade.Roofing ? RoofingKind(text, author) : FireKind(text, author);
        if (kind is null) return null;
        var where = placeLabel is not null
            ? FindArea(trade, Normalize(placeLabel), areas)
            : FindArea(trade, text, areas) ?? (groupName is null ? null : FindArea(trade, Normalize(groupName), areas));
        return where is null ? null : new SocialClassification(kind.Value, where.Value.Slug, where.Value.Place);
    }

    public static bool IsRequest(string text, Regex work, SocialAuthorKind author) =>
        author == SocialAuthorKind.Person && work.IsMatch(text) && Ask.IsMatch(text) && !Selling.IsMatch(text)
        && !Praise.IsMatch(text) && !Closed.IsMatch(text);

    private static SocialLeadKind? RoofingKind(string text, SocialAuthorKind author) =>
        IsRequest(text, RoofWork, author) && (!TreeWork.IsMatch(text) || RoofTrade.IsMatch(text))
            ? SocialLeadKind.Request
            : null;

    private static SocialLeadKind? FireKind(string text, SocialAuthorKind author)
    {
        if (IsRequest(text, FireWork, author)) return SocialLeadKind.Request;
        // A fire-protection company describing its own work is an advertisement, not a project.
        if (FireWork.IsMatch(text)) return null;
        return Opening.IsMatch(text) && Premises.IsMatch(text) && !NotPremises.IsMatch(text)
            ? SocialLeadKind.Opening
            : null;
    }

    /// <summary>The first configured place of the trade named in the text, longest name first so
    /// "Texas City" is never read as another place inside it.</summary>
    public static (string Slug, string Place)? FindArea(SocialTrade trade, string normalizedText,
        IReadOnlyList<SocialArea> areas)
    {
        (string Slug, string Place)? best = null;
        var bestLength = 0;
        foreach (var area in areas.Where(a => a.Trades.Contains(trade)))
            foreach (var place in area.Places)
                if (place.Length > bestLength && PlacePattern(place).IsMatch(normalizedText))
                {
                    best = (area.Slug, DisplayPlace(place));
                    bestLength = place.Length;
                }
        return best;
    }

    private static readonly Dictionary<string, string> States = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TX"] = "texas", ["MI"] = "michigan", ["CA"] = "california", ["FL"] = "florida", ["LA"] = "louisiana",
        ["OK"] = "oklahoma", ["TN"] = "tennessee", ["AZ"] = "arizona", ["NY"] = "new york", ["WA"] = "washington",
    };

    private static string DisplayPlace(string place)
    {
        var parts = place.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 && parts[^1].Length == 2 && parts[^1].All(char.IsUpper)
            ? string.Join(' ', parts[..^1])
            : place;
    }

    private static Regex PlacePattern(string place)
    {
        var parts = place.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string pattern;
        if (parts.Length > 1 && parts[^1].Length == 2 && parts[^1].All(char.IsUpper))
        {
            var state = parts[^1];
            var full = States.TryGetValue(state, out var name) ? $"|{Regex.Escape(name)}" : "";
            pattern = string.Join(@"\s+", parts[..^1].Select(Regex.Escape)) + $@"\s+(?:{Regex.Escape(state)}{full})";
        }
        else
        {
            pattern = string.Join(@"\s+", parts.Select(Regex.Escape));
        }
        return Words(pattern);
    }

    /// <summary>Lower case, with punctuation that splits a place from its state turned to spaces.</summary>
    public static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? ""
            : Regex.Replace(value.ToLowerInvariant().Replace(',', ' ').Replace('#', ' '), @"\s+", " ").Trim();

    // Scoring reads the same text, so its patterns live here with the others.
    public static readonly Regex UrgentWords = Words(
        @"asap|urgent|urgently|emergency|leak|leaks|leaking|leaked|leaky|today|tomorrow|right away|immediately|" +
        @"tarp|tarped|tarping|dripping|water (?:stain|stains|spot|spots|damage)|ceiling (?:stain|stains|leak)");
    public static readonly Regex ReplacementWords = Words(
        @"new roof|replace|replaced|replacement|tear-?off|whole roof|full roof|entire roof|re-?roof");
    public static readonly Regex InsuranceWords = Words(
        @"insurance|claim|claims|adjuster|hail|hailstorm|storm damage|wind damage|storm|storms|hurricane|tornado|" +
        @"missing shingles?|blown off|tree fell|fallen tree");
    public static readonly Regex QuoteWords = Words(@"quote|quotes|estimate|estimates|bid|bids|cost|pricing|how much");
    public static readonly Regex CommercialWords = Words(
        @"commercial|business|building|apartments?|warehouse|restaurant|office|church|flat roof|tpo|property manager");
    public static readonly Regex ConstructionWords = Words(
        @"under construction|construction update|construction (?:has|is) (?:begun|started|underway)|" +
        @"break(?:ing|s)? ground|broke(?:n)? ground|ground ?breaking|build-?out|permits?|permit filings?");
    public static readonly Regex FoodWords = Words(
        @"restaurant|restaurants|cafe|café|bar|brewery|taproom|bakery|grill|barbecue|bbq|kitchen|diner|eatery");
    public static readonly Regex LargeWords = Words(
        @"hotel|motel|apartments?|lofts|condos?|warehouse|hospital|school|shopping center|square[- ]f(?:oo|ee)t|sq\.? ?ft|" +
        @"\$\s?\d+(?:\.\d+)? ?million");
}
