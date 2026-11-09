using System.Globalization;
using System.Text;
using System.Text.Json;

namespace FootballLifeModing.Api;

/// <summary>
/// Turning the names FL26 uses into the names a logo site knows. FL26 writes club prefixes out
/// in full ("Sportverein Wörgl" for SV Wörgl) and invents names for the clubs it has no licence
/// for ("Real Hispalis" is Real Betis), so each club is looked for under several names: the one
/// you give it by hand in data/badges/aliases.json first, then its own, then the shortened one.
/// </summary>
public static class ClubNames
{
    /// <summary>What FL26 writes in full, and the short form the rest of the world uses.</summary>
    static readonly (string Long, string Short)[] Prefixes =
    [
        ("fussballclub", "fc"), ("fußballclub", "fc"), ("fussballklub", "fk"), ("football club", "fc"),
        ("sportverein", "sv"), ("sportvereinigung", "spvgg"), ("sportklub", "sk"), ("sportclub", "sc"),
        ("sportgemeinschaft", "sg"), ("turnverein", "tv"), ("ballspielverein", "bv"), ("verein für bewegungsspiele", "vfb"),
        ("fotballklubb", "fk"), ("idrettslag", "il"), ("idrottsförening", "if"), ("bollklubb", "bk"),
        ("club atletico", "ca"), ("club atlético", "ca"), ("club deportivo", "cd"), ("club de futbol", "cf"),
        ("associacao", "ac"), ("associação", "ac"), ("athletic club", "ac"), ("sporting club", "sc"),
        ("football association", "fa"), ("union sportive", "us"), ("association sportive", "as"),
        ("racing club", "rc"), ("stade", "stade"), ("olympique", "o"),
    ];

    /// <summary>
    /// What a club calls itself for the kind of club it is, not for which club it is: the
    /// letters in front of half the world's club names. They are dropped from a name before two
    /// names are compared, so "CD Olimpia" and "Olimpia" are the same club and "FC CFR Cluj"
    /// finds CFR Cluj.
    /// </summary>
    static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "fc", "cf", "afc", "cfc", "fck", "sc", "ac", "as", "ss", "ssd", "asd", "usd", "acd", "sd",
        "ad", "ud", "ca", "cd", "cs", "csm", "acs", "cdm", "fk", "nk", "hnk", "ofk", "mfk",
        "sk", "ks", "gks", "lks", "kks", "mks", "rks", "zks", "sv", "sg", "tsv", "vfb", "vfl",
        "fsv", "spvgg", "bsc", "bv", "if", "ik", "il", "bk", "ff", "rc", "us", "club",
        "clube", "calcio", "futebol", "futbol", "fotbal", "fussball", "team",
        "de", "del", "the", "and", "of", "soccer", "football",
    };

    /// <summary>The year a club was founded, which a name may carry and a catalogue may not.</summary>
    static bool IsYear(string word) =>
        word.Length == 4 && int.TryParse(word, out var year) && year is >= 1850 and <= 2099;

    /// <summary>
    /// The alias that says to leave a club alone: no source has its crest, and the names that
    /// come close belong to somebody else. "-" in aliases.json, and the club draws its initials.
    /// </summary>
    public const string NoPicture = "-";

    /// <summary>Whether aliases.json says this club is to be left without a picture.</summary>
    public static bool LeaveAlone(string name, IReadOnlyDictionary<string, string> aliases) =>
        (aliases.TryGetValue(name, out var alias) || aliases.TryGetValue(Key(name), out alias)) && alias == NoPicture;

    /// <summary>The names to try for a club, best first; the same name is never tried twice.</summary>
    public static IEnumerable<string> Candidates(string name, IReadOnlyDictionary<string, string> aliases)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in All(name, aliases))
            if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(candidate))
                yield return candidate;
    }

    static IEnumerable<string> All(string name, IReadOnlyDictionary<string, string> aliases)
    {
        if (aliases.TryGetValue(name, out var alias)) yield return alias;
        if (aliases.TryGetValue(Key(name), out var byKey)) yield return byKey;
        yield return name;
        var shortened = Shorten(name);
        if (shortened != name) yield return shortened;
        foreach (var plainer in Plainer(name)) yield return plainer;
        if (shortened != name) foreach (var plainer in Plainer(shortened)) yield return plainer;
    }

    /// <summary>
    /// The same name with less of what isn't the club: its founding year, and the letters saying
    /// what kind of club it is. Wikipedia and the logo sites both tend to file a club under the
    /// plainest of these, so each is worth asking for.
    /// </summary>
    static IEnumerable<string> Plainer(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) yield break;

        var noYear = words.Where(w => !IsYear(w)).ToArray();
        if (noYear.Length != words.Length && noYear.Length > 0) yield return string.Join(' ', noYear);

        // "SV Wörgl" also answers to "Wörgl", and so does "FC CFR 1907 Cluj" to "CFR Cluj"
        var trimmed = noYear.AsSpan();
        while (trimmed.Length > 1 && IsType(trimmed[0])) trimmed = trimmed[1..];
        while (trimmed.Length > 1 && IsType(trimmed[^1])) trimmed = trimmed[..^1];
        var rest = string.Join(' ', trimmed.ToArray());
        if (rest != name && !string.IsNullOrWhiteSpace(rest)) yield return rest;

        // a first word that is nothing we know, but written like an abbreviation anyway: "GKS
        // Tychy" is Tychy, while "Loko Prague" is not simply Prague
        if (noYear.Length > 1 && !IsType(noYear[0]) && LooksShortened(noYear[0]))
            yield return string.Join(' ', noYear.Skip(1));
    }

    /// <summary>Whether a word is written as an abbreviation: all capitals, or two letters.</summary>
    static bool LooksShortened(string word) =>
        Key(word).Length <= 2 || (word.Length <= 5 && word.Where(char.IsLetter).All(char.IsUpper));

    static bool IsType(string word) =>
        Types.Contains(Key(word)) || Prefixes.Any(p => word.Equals(p.Long, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Sportverein Wörgl" → "SV Wörgl".</summary>
    public static string Shorten(string name)
    {
        foreach (var (full, abbreviation) in Prefixes.OrderByDescending(p => p.Long.Length))
        {
            if (name.StartsWith(full + " ", StringComparison.OrdinalIgnoreCase))
                return abbreviation.ToUpperInvariant() + name[full.Length..];
            if (name.EndsWith(" " + full, StringComparison.OrdinalIgnoreCase))
                return name[..^full.Length] + abbreviation.ToUpperInvariant();
        }
        return name;
    }

    /// <summary>
    /// A name as it compares: no accents, no punctuation, no founding year, and without the
    /// letters every club has. If that leaves nothing — a club named "FC" and no more — the
    /// words come back as they were.
    /// </summary>
    public static string Key(string name)
    {
        var words = Plain(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var kept = words.Where(w => !Types.Contains(w) && !IsYear(w)).ToArray();
        return string.Join(' ', kept.Length > 0 ? kept : words);
    }

    /// <summary>
    /// A name as it compares when the two spell it differently: Dynamo and Dinamo, Krylya and
    /// Krylja. The letters that transliteration moves about are run together, so this is a
    /// coarser comparison than <see cref="Key"/> and is only reached once that has failed.
    /// </summary>
    public static string Loose(string name) =>
        string.Join(' ', Key(name).Split(' ').Select(Fold));

    static string Fold(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (var ch in word)
        {
            // j, y and i are one letter once a name has crossed an alphabet
            var c = ch is 'j' or 'y' ? 'i' : ch;
            if (sb.Length == 0 || sb[^1] != c) sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The letters of a name alone: lower case, no accents, no punctuation.</summary>
    static string Plain(string name)
    {
        var text = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim();
    }
}

/// <summary>
/// Which Wikipedia to ask for a country's clubs. A lower-league Austrian side has a German
/// article and no English one, so the country's own language is tried before English.
/// </summary>
public static class Wikis
{
    static readonly Dictionary<string, string> ByNation = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Austria"] = "de", ["Germany"] = "de", ["Switzerland"] = "de", ["Liechtenstein"] = "de",
        ["France"] = "fr", ["Belgium"] = "nl", ["Netherlands"] = "nl", ["Luxembourg"] = "fr",
        ["Spain"] = "es", ["Argentina"] = "es", ["Mexico"] = "es", ["Chile"] = "es", ["Colombia"] = "es",
        ["Uruguay"] = "es", ["Peru"] = "es", ["Paraguay"] = "es", ["Bolivia"] = "es", ["Ecuador"] = "es",
        ["Venezuela"] = "es", ["Costa Rica"] = "es", ["Guatemala"] = "es", ["Honduras"] = "es", ["Panama"] = "es",
        ["Italy"] = "it", ["San Marino"] = "it", ["Portugal"] = "pt", ["Brazil"] = "pt",
        ["Poland"] = "pl", ["Czech Republic"] = "cs", ["Czechia"] = "cs", ["Slovakia"] = "sk", ["Hungary"] = "hu",
        ["Romania"] = "ro", ["Bulgaria"] = "bg", ["Greece"] = "el", ["Cyprus"] = "el", ["Turkey"] = "tr",
        ["Russia"] = "ru", ["Ukraine"] = "uk", ["Belarus"] = "ru", ["Kazakhstan"] = "ru",
        ["Croatia"] = "hr", ["Serbia"] = "sr", ["Slovenia"] = "sl", ["Bosnia Herzegovina"] = "bs",
        ["North Macedonia"] = "mk", ["FYR Macedonia"] = "mk", ["Albania"] = "sq", ["Montenegro"] = "sr",
        ["Sweden"] = "sv", ["Norway"] = "no", ["Denmark"] = "da", ["Finland"] = "fi", ["Iceland"] = "is",
        ["Japan"] = "ja", ["Korea Republic"] = "ko", ["China PR"] = "zh", ["Chinese Taipei"] = "zh",
        ["Israel"] = "he", ["Iran"] = "fa", ["IR Iran"] = "fa", ["Saudi Arabia"] = "ar", ["Egypt"] = "ar",
        ["Morocco"] = "ar", ["Algeria"] = "ar", ["Tunisia"] = "ar", ["Vietnam"] = "vi", ["Thailand"] = "th",
        ["Indonesia"] = "id", ["Estonia"] = "et", ["Latvia"] = "lv", ["Lithuania"] = "lt", ["Georgia"] = "ka",
        ["Armenia"] = "hy", ["Azerbaijan"] = "az",
    };

    /// <summary>The wikis to try for a country: its own language, then English.</summary>
    public static IEnumerable<string> For(string nation) =>
        ByNation.TryGetValue(nation, out var lang) ? [lang, "en"] : ["en"];
}

/// <summary>
/// Whether a picture from a Wikipedia article is the club's crest rather than its ground or a
/// team photograph. Only the file name is known, so this keeps to the words crests are named
/// with in the languages the articles are in.
/// </summary>
public static class CrestFiles
{
    static readonly string[] Words =
    [
        "logo", "crest", "badge", "wappen", "escudo", "escut", "stemma", "emblem", "shield", "herb",
        "znak", "logga", "merkki", "embleem", "blason", "ecusson", "écusson", "distintivo", "simbolo",
    ];

    /// <summary>The words an article's description has when it is about a football club.</summary>
    static readonly string[] Football =
    [
        "football", "soccer", "fútbol", "futbol", "fussball", "fußball", "calcio", "futebol", "voetbal", "piłkar",
        "fotbal", "fotball", "fotboll", "jalkapallo", "labdarúgó", "ποδοσφαιρ", "футбол", "nogomet", "фудбал",
        "サッカー", "足球", "축구", "كرة القدم", "فوتبال",
    ];

    /// <summary>
    /// Whether to take it. A file named like a crest is taken; one merely named after the club
    /// is taken only when the article says it is about a football club, which is what keeps the
    /// town of Vigo's flag out when the club is called "Vigo".
    /// </summary>
    public static bool LooksLikeACrest(string url, string clubName, string? description)
    {
        var file = Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(new Uri(url).AbsolutePath)).ToLowerInvariant();
        if (Words.Any(w => file.Contains(w, StringComparison.Ordinal))) return true;
        if (!AboutFootball(description)) return false;
        // a file simply named after the club is its crest often enough to take
        var key = ClubNames.Key(clubName);
        var fileKey = ClubNames.Key(file.Replace('_', ' '));
        return key.Length > 3 && (fileKey.Contains(key, StringComparison.Ordinal) || key.Contains(fileKey, StringComparison.Ordinal));
    }

    /// <summary>
    /// What a description calls a club of that country instead of naming it: "English football
    /// club". Only the countries whose clubs the rest of the world shares a name with are here;
    /// a country not in the list is still caught by its name.
    /// </summary>
    static readonly Dictionary<string, string[]> Demonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["england"] = ["english"], ["scotland"] = ["scottish"], ["wales"] = ["welsh"],
        ["northern ireland"] = ["northern irish"], ["ireland"] = ["irish"], ["spain"] = ["spanish"],
        ["italy"] = ["italian"], ["germany"] = ["german"], ["france"] = ["french"],
        ["portugal"] = ["portuguese"], ["brazil"] = ["brazilian"], ["argentina"] = ["argentine", "argentinian"],
        ["uruguay"] = ["uruguayan"], ["chile"] = ["chilean"], ["mexico"] = ["mexican"],
        ["netherlands"] = ["dutch"], ["belgium"] = ["belgian"], ["turkey"] = ["turkish"],
        ["russia"] = ["russian"], ["saudi-arabia"] = ["saudi"], ["egypt"] = ["egyptian"],
        ["morocco"] = ["moroccan"], ["japan"] = ["japanese"], ["china"] = ["chinese"],
        ["south-korea"] = ["south korean"], ["india"] = ["indian"], ["australia"] = ["australian"],
        ["usa"] = ["american"], ["greece"] = ["greek"],
    };

    /// <summary>
    /// Whether the article says the club is in one of the other countries given. Wikipedia
    /// answers a name with whichever club is best known by it, so "Al-Nasr" asked for Oman comes
    /// back as Saudi Arabia's Al-Nassr and "Marine" as Merseyside's, and the descriptions say so
    /// — by the country's name, or by what it calls its clubs.
    /// </summary>
    public static bool AboutAnotherCountry(string? description, IReadOnlyCollection<string> elsewhere)
    {
        if (description == null) return false;
        return elsewhere.Any(c => description.Contains(c, StringComparison.OrdinalIgnoreCase)
                                  || Demonyms.TryGetValue(c.Replace(' ', '-'), out var words)
                                  && words.Any(w => description.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    public static bool AboutFootball(string? description) =>
        description != null && Football.Any(w => description.Contains(w, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Reading the small JSON files kept beside the badges.</summary>
public static class JsonFile
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static T? Read<T>(string path) where T : class =>
        File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) : null;

    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, Options));
    }
}

/// <summary>Reading JSON that may be missing a field or have it empty.</summary>
public static class JsonHelp
{
    public static JsonElement? GetPropertyOrNull(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    public static JsonElement? GetPropertyOrNull(this JsonElement? e, string name) =>
        e?.GetPropertyOrNull(name);

    public static string? GetStringOrNull(this JsonElement e, string name) =>
        e.GetPropertyOrNull(name) is { ValueKind: JsonValueKind.String } v && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;

    public static string? GetStringOrNull(this JsonElement? e, string name) =>
        e?.GetStringOrNull(name);
}
