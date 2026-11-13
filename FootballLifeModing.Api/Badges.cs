using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FootballLifeModing.Api;

/// <summary>
/// What was downloaded for one country, league or club: the file is saved under its own id, and
/// this says what it is and where it came from, so it can be checked, replaced, or matched up
/// with FL26's own ids when the crests are put into the game.
/// </summary>
/// <param name="MatchedName">The name it was found under, which is the alias when one was given.</param>
public sealed record BadgeEntry(string Kind, long Id, string Name, string? Nation, string? Source, string? Provider,
                                string? ProviderId, string Fetched, string? MatchedName = null);

/// <summary>What a fetch did.</summary>
public sealed record BadgeReport(int Found, int Missing, int Already, IReadOnlyList<string> NotFound);

/// <summary>One thing to find a picture for: which folder it goes in, its id, and its name.</summary>
public sealed record BadgeTarget(string Kind, long Id, string Name);

/// <summary>One logo in the football-logos.cc catalogue.</summary>
public sealed record CatalogueLogo(string Slug, string Name, string Image);

/// <summary>The catalogue as it is kept in the repository: every country, with its logos.</summary>
public sealed record Catalogue(string Source, string Fetched, Dictionary<string, List<CatalogueLogo>> Countries);

/// <summary>
/// The crests and flags kept in the repository, under data/badges, one file per id:
/// <c>nations/12.png</c>, <c>competitions/3.png</c>, <c>clubs/145.png</c>, with index.json
/// saying what each one is. They are the career's pictures now, and what gets put into FL26
/// later, so they live with the project rather than in a cache.
/// </summary>
public sealed class BadgeStore
{
    /// <summary>
    /// The four folders of data/badges. "cups" are the knockout cups and super cups of the
    /// structure files, which have no row in the database and are filed under a steady number
    /// made from their own id (<see cref="CupBadge"/>).
    /// </summary>
    public static readonly string[] Kinds = ["nations", "competitions", "clubs", CupBadge.Kind];

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    readonly object _lock = new();
    Dictionary<string, BadgeEntry>? _index;

    /// <summary>
    /// Where the pictures are kept: the checkout's data/badges, because they are part of the
    /// project. A folder may be given instead, which is how a test works on its own copy rather
    /// than writing crests for made-up clubs into the repository.
    /// </summary>
    public string Dir { get; }

    public BadgeStore(string? dir = null) => Dir = dir ?? AppPaths.BadgesDir;

    public string IndexFile => Path.Combine(Dir, "index.json");

    /// <summary>The whole football-logos.cc catalogue, so a later fetch needs no network.</summary>
    public string CatalogueFile => Path.Combine(Dir, "football-logos.json");

    /// <summary>The Transfermarkt ids, taken from Wikidata, for the clubs no logo site carries.</summary>
    public string TransfermarktFile => Path.Combine(Dir, "transfermarkt.json");

    /// <summary>
    /// Writes the index back, keeping whatever else has reached the file meanwhile. Two copies of
    /// the app can be open on the same data/badges — the career and the database, or one of each
    /// being rebuilt — and each holds the index in memory; writing ours straight over the file
    /// threw the other's pictures out of it. Only what this copy has taken away
    /// (<paramref name="removed"/>) is dropped.
    /// </summary>
    void WriteIndex(IEnumerable<string>? removed = null)
    {
        Directory.CreateDirectory(Dir);
        var all = Read() ?? [];
        foreach (var (key, entry) in _index!) all[key] = entry;
        foreach (var key in removed ?? []) all.Remove(key);
        _index = all;
        var ordered = all.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(e => e.Key, e => e.Value);
        File.WriteAllText(IndexFile, JsonSerializer.Serialize(ordered, Json));
    }

    Dictionary<string, BadgeEntry>? Read() =>
        File.Exists(IndexFile)
            ? JsonSerializer.Deserialize<Dictionary<string, BadgeEntry>>(File.ReadAllText(IndexFile), Json)
            : null;

    /// <summary>The country code list used for flags, kept with the badges for the same reason.</summary>
    public string CountryCodesFile => Path.Combine(Dir, "country-codes.json");

    /// <summary>
    /// Names you give by hand, for the clubs FL26 invents a name for: "Real Hispalis" is Real
    /// Betis. Edit it and fetch again; anything in here is tried before the club's own name.
    /// </summary>
    public string AliasesFile => Path.Combine(Dir, "aliases.json");

    /// <summary>What no source had a picture for, written after each run, so there's a list to work from.</summary>
    public string UnmatchedFile => Path.Combine(Dir, "unmatched.json");

    Dictionary<string, string>? _aliases;

    public IReadOnlyDictionary<string, string> Aliases =>
        _aliases ??= (JsonFile.Read<Dictionary<string, string>>(AliasesFile) ?? [])
            .Where(a => !a.Key.StartsWith('_'))
            .SelectMany(a => new[] { a, new KeyValuePair<string, string>(ClubNames.Key(a.Key), a.Value) })
            .DistinctBy(a => a.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(a => a.Key, a => a.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>Forgets the aliases, so an edited file is picked up without restarting.</summary>
    public void Reload() => _aliases = null;

    public void SaveUnmatched(IEnumerable<string> names)
    {
        var all = (JsonFile.Read<List<string>>(UnmatchedFile) ?? []).Concat(names)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        JsonFile.Write(UnmatchedFile, all);
    }

    public void ForgetUnmatched(IEnumerable<string> found)
    {
        var gone = found.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = (JsonFile.Read<List<string>>(UnmatchedFile) ?? []).Where(n => !gone.Contains(n)).ToList();
        JsonFile.Write(UnmatchedFile, all);
    }

    /// <summary>
    /// Drops pictures whose id no longer stands for what it did, which is what happens when the
    /// world is imported again. Without this a crest keeps its id and quietly shows the wrong
    /// club; the next run fetches the right ones.
    /// </summary>
    public int Prune(Func<string, long, string?> nameOf)
    {
        var gone = new List<string>();
        var dropped = new List<string>();
        lock (_lock)
        {
            foreach (var (key, entry) in Index.ToList())
            {
                var now = nameOf(entry.Kind, entry.Id);
                if (now != null && string.Equals(now, entry.Name, StringComparison.OrdinalIgnoreCase)) continue;
                var file = FileOf(entry.Kind, entry.Id);
                if (File.Exists(file)) File.Delete(file);
                Index.Remove(key);
                dropped.Add(key);
                gone.Add(entry.Name);
            }
            if (gone.Count > 0) WriteIndex(dropped);
        }
        return gone.Count;
    }

    /// <summary>How many pictures there are of each kind.</summary>
    public Dictionary<string, int> Counts() => Kinds.ToDictionary(k => k,
        k => Directory.Exists(Path.Combine(Dir, k)) ? Directory.EnumerateFiles(Path.Combine(Dir, k), "*.png").Count() : 0);

    public static string Key(string kind, long id) => $"{kind}/{id.ToString(CultureInfo.InvariantCulture)}";

    public string FileOf(string kind, long id) => Path.Combine(Dir, kind, $"{id.ToString(CultureInfo.InvariantCulture)}.png");

    public bool Has(string kind, long id) => File.Exists(FileOf(kind, id));

    /// <summary>
    /// Whether we already have the right picture for this club. The id alone isn't enough: the
    /// world is edited and re-imported, so an id can come to mean another club, and an alias can
    /// be added for one that was matched wrongly. Both show up as the stored name no longer
    /// agreeing, and the picture is then fetched again.
    /// </summary>
    public bool HasFor(string kind, long id, string name)
    {
        if (!Has(kind, id)) return false;
        if (!Index.TryGetValue(Key(kind, id), out var entry)) return true;
        if (!string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)) return false;
        return !Aliases.TryGetValue(name, out var alias)
               || string.Equals(entry.MatchedName, alias, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The whole index, read from disk once.</summary>
    public Dictionary<string, BadgeEntry> Index
    {
        get
        {
            lock (_lock)
            {
                if (_index != null) return _index;
                _index = Read() ?? [];
                return _index;
            }
        }
    }

    /// <summary>
    /// Takes a picture away again, file and index entry both. A wrong crest is worse than no
    /// crest: the initials never claim to be somebody else, and the next fetch is free to go and
    /// look again for whatever this was.
    /// </summary>
    public bool Forget(string kind, long id)
    {
        var file = FileOf(kind, id);
        var key = Key(kind, id);
        lock (_lock)
        {
            var had = File.Exists(file);
            if (had) File.Delete(file);
            if (Index.Remove(key)) WriteIndex([key]);
            return had;
        }
    }

    public void Save(BadgeEntry entry, byte[] image)
    {
        var file = FileOf(entry.Kind, entry.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, image);
        lock (_lock)
        {
            Index[Key(entry.Kind, entry.Id)] = entry;
            WriteIndex();
        }
    }
}

/// <summary>
/// Downloads the pictures: club crests and league logos from football-logos.cc, country flags
/// from flagcdn. The whole football-logos.cc catalogue comes as one image sitemap, which is
/// saved in the repository (data/badges/football-logos.json) and then matched to our own clubs
/// and leagues by name; after that only the pictures themselves are downloaded, one per club.
/// The marks belong to the clubs; this keeps a local copy for the career's screens and, later,
/// for putting them into FL26.
/// </summary>
public sealed class BadgeFetcher(BadgeStore store, IHttpClientFactory factory, ILogger<BadgeFetcher> log)
{
    const string Sitemap = "https://football-logos.cc/image-sitemap.xml.gz";
    const string Flags = "https://flagcdn.com/w160";
    const string Wikidata = "https://query.wikidata.org/sparql";

    /// <summary>Transfermarkt's crest for a team id. Its ids come from Wikidata, not from the site.</summary>
    const string TmCrest = "https://tmssl.akamaized.net/images/wappen/head/{0}.png";

    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    static readonly SemaphoreSlim OneAtATime = new(1, 1);

    Catalogue? _catalogue;
    Catalogue? _transfermarkt;

    HttpClient Http()
    {
        var c = factory.CreateClient();
        c.Timeout = TimeSpan.FromSeconds(60);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("FL26Career/1.0 (football crests for a personal career mode)");
        return c;
    }

    /// <summary>Flags for the countries given. The database is read by the caller, so nothing is held open while downloading.</summary>
    public async Task<BadgeReport> Nations(IReadOnlyList<BadgeTarget> nations, CancellationToken token)
    {
        using var http = Http();
        var codes = await CountryCodes(http, token);
        int found = 0, already = 0;
        var missing = new List<string>();
        foreach (var (_, id, name) in nations)
        {
            if (store.HasFor("nations", id, name)) { already++; continue; }
            token.ThrowIfCancellationRequested();
            if (codes.TryGetValue(Compare(name), out var code) && await Download(http, $"{Flags}/{code}.png", token) is { } image)
            {
                store.Save(new BadgeEntry("nations", id, name, null, $"{Flags}/{code}.png", "flagcdn", code, Today), image);
                found++;
            }
            else missing.Add(name);
        }
        return new BadgeReport(found, missing.Count, already, missing);
    }

    /// <summary>
    /// Logos and crests for a country's league and its clubs, from football-logos.cc first and
    /// then Wikipedia for whatever is left. Each club is looked for under several names
    /// (<see cref="ClubNames"/>), because FL26 writes them its own way.
    /// </summary>
    /// <param name="wikipedia">
    /// Whether to fall back on Wikipedia, which is asked one club at a time with a second's wait
    /// between questions. A run over the whole world that is only filling gaps turns it off: the
    /// names left have already been asked for, and the lists answer in a moment.
    /// </param>
    public async Task<BadgeReport> Logos(string nation, IReadOnlyList<BadgeTarget> targets, CancellationToken token,
                                         IProgress<string>? progress = null, bool wikipedia = true)
    {
        using var http = Http();
        var catalogue = await Catalogue(http, token);
        var country = CountryOf(catalogue, nation);
        var aliases = store.Aliases;
        int found = 0, already = 0;
        var left = new List<BadgeTarget>();
        var alone = new List<BadgeTarget>();

        foreach (var target in targets)
        {
            if (Done(target)) { already++; continue; }
            token.ThrowIfCancellationRequested();
            // a club whose every near name belongs to somebody else is better off with its initials
            if (ClubNames.LeaveAlone(target.Name, aliases)) { alone.Add(target); continue; }
            var hit = ClubNames.Candidates(target.Name, aliases)
                .Select(n => (Name: n, Logo: Find(catalogue, country, n, target.Kind is "competitions" or CupBadge.Kind)))
                .FirstOrDefault(x => x.Logo != null);
            if (hit.Logo is { } logo && await Download(http, logo.Image, token) is { } image)
            {
                store.Save(new BadgeEntry(target.Kind, target.Id, target.Name, nation, logo.Image, "football-logos.cc", logo.Slug,
                    Today, hit.Name), image);
                found++;
            }
            else left.Add(target);
        }
        bool Done(BadgeTarget t) => store.HasFor(t.Kind, t.Id, t.Name);

        if (left.Count > 0)
        {
            var fromTm = await FromTransfermarkt(http, nation, left, aliases, token);
            if (fromTm > 0) progress?.Report($"{nation}: {fromTm} from Transfermarkt");
            found += fromTm;
            left = left.Where(t => !Done(t)).ToList();
        }

        if (wikipedia)
        {
            if (left.Count > 0 && !WikipediaGaveUp) progress?.Report($"{nation}: {found} so far, looking up {left.Count} on Wikipedia");
            found += await FromWikipedia(http, nation, left, aliases, Elsewhere(catalogue, country), token);
        }

        var missing = left.Where(t => !store.Has(t.Kind, t.Id)).Concat(alone).Select(t => t.Name).ToList();
        store.ForgetUnmatched(targets.Select(t => t.Name).Except(missing));
        store.SaveUnmatched(missing);
        return new BadgeReport(found, missing.Count, already, missing);
    }

    // ---- Wikipedia ----

    /// <summary>How many article titles one request asks about.</summary>
    const int Batch = 40;

    /// <summary>
    /// Wikipedia asks to be called politely, and answers 429 when it isn't, so its requests go
    /// one at a time with a second between them, and back off further when told to.
    /// </summary>
    static readonly SemaphoreSlim OneRequest = new(1, 1);
    static readonly TimeSpan Gap = TimeSpan.FromSeconds(1.1);
    static DateTime _lastAsk = DateTime.MinValue;

    /// <summary>
    /// Turned off for the rest of a run once Wikipedia has turned us away several times in a
    /// row: it won't change its mind within the run, and waiting for it would hold up the
    /// leagues that football-logos.cc can still answer for. Run it again later to pick them up.
    /// </summary>
    int _turnedAway;
    public bool WikipediaGaveUp => _turnedAway >= 5;

    public void StartingAgain() => _turnedAway = 0;

    async Task<JsonElement?> AskWikipedia(HttpClient http, string url, CancellationToken token)
    {
        if (WikipediaGaveUp) return null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await OneRequest.WaitAsync(token);
            try
            {
                var since = DateTime.UtcNow - _lastAsk;
                if (since < Gap) await Task.Delay(Gap - since, token);
                _lastAsk = DateTime.UtcNow;
                var r = await http.GetAsync(url, token);
                if (r.StatusCode != System.Net.HttpStatusCode.TooManyRequests)
                {
                    _turnedAway = 0;
                    return r.IsSuccessStatusCode ? Parse(await r.Content.ReadAsStringAsync(token)) : null;
                }
                _turnedAway++;
                if (WikipediaGaveUp) return null;
                var wait = r.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * (attempt + 1));
                log.LogInformation("Wikipedia asked us to wait {Seconds}s", wait.TotalSeconds);
                await Task.Delay(wait, token);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "could not fetch {Url}", url);
                return null;
            }
            finally
            {
                OneRequest.Release();
            }
        }
        return null;
    }

    static JsonElement? Parse(string text)
    {
        if (!text.TrimStart().StartsWith('{')) return null;
        try { return JsonDocument.Parse(text).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Whatever football-logos.cc didn't have, looked up as the lead picture of the club's
    /// article — in the country's own language first, since a lower-league club often has no
    /// English article. Titles go forty at a time, and a picture is only taken when its file
    /// name says it is a crest.
    /// </summary>
    async Task<int> FromWikipedia(HttpClient http, string nation, List<BadgeTarget> targets,
                                  IReadOnlyDictionary<string, string> aliases, IReadOnlyCollection<string> elsewhere,
                                  CancellationToken token)
    {
        var found = 0;
        if (WikipediaGaveUp) return 0;
        foreach (var lang in Wikis.For(nation))
        {
            for (var round = 0; round < 3; round++)
            {
                var asking = targets
                    .Where(t => !store.HasFor(t.Kind, t.Id, t.Name))
                    .Select(t => (Target: t, Title: ClubNames.Candidates(t.Name, aliases).ElementAtOrDefault(round)))
                    .Where(x => x.Title != null).ToList();
                if (asking.Count == 0) break;
                foreach (var batch in asking.Chunk(Batch))
                {
                    token.ThrowIfCancellationRequested();
                    found += await LookUp(http, lang, nation, batch!, elsewhere, token);
                }
            }
        }
        return found;
    }

    async Task<int> LookUp(HttpClient http, string lang, string nation, IReadOnlyList<(BadgeTarget Target, string? Title)> batch,
                           IReadOnlyCollection<string> elsewhere, CancellationToken token)
    {
        var titles = string.Join('|', batch.Select(b => b.Title));
        var url = $"https://{lang}.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&redirects=1"
                  + "&prop=pageimages|pageterms&wbptterms=description&piprop=original|thumbnail&pithumbsize=320&titles="
                  + Uri.EscapeDataString(titles);
        var doc = await AskWikipedia(http, url, token);
        if (doc?.GetPropertyOrNull("query") is not { } query) return 0;

        // what was asked for, what it was tidied into, and what it redirected to, all end at one title
        var asked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in batch) asked[b.Title!] = b.Title!;
        foreach (var step in new[] { "normalized", "redirects" })
            foreach (var hop in Each(query.GetPropertyOrNull(step)))
                if (hop.GetStringOrNull("from") is { } from && hop.GetStringOrNull("to") is { } to)
                    foreach (var (ask, now) in asked.Where(a => string.Equals(a.Value, from, StringComparison.OrdinalIgnoreCase)).ToList())
                        asked[ask] = to;

        var pictures = Each(query.GetPropertyOrNull("pages"))
            .Where(p => p.GetStringOrNull("title") != null)
            .ToDictionary(p => p.GetStringOrNull("title")!,
                p => (
                    Picture: p.GetPropertyOrNull("thumbnail")?.GetStringOrNull("source") ?? p.GetPropertyOrNull("original")?.GetStringOrNull("source"),
                    About: Each(p.GetPropertyOrNull("terms").GetPropertyOrNull("description")).FirstOrDefault().ValueKind == JsonValueKind.String
                        ? Each(p.GetPropertyOrNull("terms").GetPropertyOrNull("description")).First().GetString()
                        : null),
                StringComparer.OrdinalIgnoreCase);

        var found = 0;
        foreach (var (target, title) in batch)
        {
            if (title == null || store.HasFor(target.Kind, target.Id, target.Name)) continue;
            if (!asked.TryGetValue(title, out var page) || !pictures.TryGetValue(page, out var hit) || hit.Picture is not { } picture) continue;
            if (!CrestFiles.LooksLikeACrest(picture, target.Name, hit.About)) continue;
            // the article Wikipedia answers with is often another country's club of that name:
            // Oman's Al-Nasr is not Saudi Arabia's Al-Nassr, and Rwanda's Marine is not Merseyside's
            if (CrestFiles.AboutAnotherCountry(hit.About, elsewhere)) continue;
            if (await Download(http, picture, token) is not { } image) continue;
            store.Save(new BadgeEntry(target.Kind, target.Id, target.Name, nation, picture, $"{lang}.wikipedia.org", page, Today, title), image);
            found++;
        }
        return found;
    }

    // ---- Transfermarkt ----

    /// <summary>
    /// The crests for the clubs no logo site carries. Transfermarkt has a picture for nearly
    /// every club that ever played, but no list of them; Wikidata holds the ids (its
    /// "Transfermarkt team ID"), so the list comes from there and only the picture comes from
    /// Transfermarkt, one per club.
    /// </summary>
    async Task<int> FromTransfermarkt(HttpClient http, string nation, IReadOnlyList<BadgeTarget> targets,
                                      IReadOnlyDictionary<string, string> aliases, CancellationToken token)
    {
        var clubs = targets.Where(t => t.Kind == "clubs").ToList();
        if (clubs.Count == 0) return 0;
        var index = await Transfermarkt(http, token);
        if (index.Countries.Count == 0) return 0;
        var country = CountryOf(index, nation);
        if (country == null) return 0;

        var found = 0;
        foreach (var target in clubs)
        {
            token.ThrowIfCancellationRequested();
            if (store.HasFor(target.Kind, target.Id, target.Name)) continue;
            var hit = ClubNames.Candidates(target.Name, aliases)
                .Select(n => (Name: n, Team: Find(index, country, n, league: false)))
                .FirstOrDefault(x => x.Team != null);
            if (hit.Team is not { } team || await Download(http, team.Image, token) is not { } image) continue;
            store.Save(new BadgeEntry(target.Kind, target.Id, target.Name, nation, team.Image, "transfermarkt.com",
                team.Slug, Today, hit.Name), image);
            found++;
        }
        return found;
    }

    /// <summary>
    /// The Transfermarkt ids by country, read from data/badges/transfermarkt.json or asked of
    /// Wikidata once and saved there. It is shaped like the logo catalogue so the same name
    /// matching works on both.
    /// </summary>
    async Task<Catalogue> Transfermarkt(HttpClient http, CancellationToken token)
    {
        if (_transfermarkt != null) return _transfermarkt;
        await OneAtATime.WaitAsync(token);
        try
        {
            if (_transfermarkt != null) return _transfermarkt;
            if (File.Exists(store.TransfermarktFile))
            {
                _transfermarkt = JsonSerializer.Deserialize<Catalogue>(await File.ReadAllTextAsync(store.TransfermarktFile, token), Options);
                if (_transfermarkt is { Countries.Count: > 0 }) return _transfermarkt;
            }
            _transfermarkt = await DownloadTransfermarkt(http, token) ?? new Catalogue(Wikidata, Today, []);
            if (_transfermarkt.Countries.Count > 0)
            {
                Directory.CreateDirectory(store.Dir);
                await File.WriteAllTextAsync(store.TransfermarktFile, JsonSerializer.Serialize(_transfermarkt, Options), token);
            }
            return _transfermarkt;
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>What Wikidata calls a country and what the logo catalogue calls it.</summary>
    static readonly Dictionary<string, string> WikidataCountries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["people's republic of china"] = "china", ["czechia"] = "czech-republic", ["united states of america"] = "usa",
        ["united states"] = "usa", ["republic of ireland"] = "ireland", ["ivory coast"] = "ivory-coast",
        ["cote d'ivoire"] = "ivory-coast", ["democratic republic of the congo"] = "dr-congo",
        ["united arab emirates"] = "uae", ["kingdom of the netherlands"] = "netherlands",
        ["north korea"] = "north-korea", ["south korea"] = "south-korea", ["hong kong"] = "hong-kong",
        ["türkiye"] = "turkey", ["cape verde"] = "cape-verde",
    };

    async Task<Catalogue?> DownloadTransfermarkt(HttpClient http, CancellationToken token)
    {
        const string query = """
            SELECT ?tm ?label ?country WHERE {
              ?x wdt:P7223 ?tm ; rdfs:label ?label . FILTER(lang(?label) = 'en')
              OPTIONAL { ?x wdt:P17 ?c . ?c rdfs:label ?country . FILTER(lang(?country) = 'en') }
            }
            """;
        JsonDocument json;
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, $"{Wikidata}?query={Uri.EscapeDataString(query)}");
            ask.Headers.Accept.ParseAdd("application/sparql-results+json");
            var r = await http.SendAsync(ask, token);
            if (!r.IsSuccessStatusCode) return null;
            json = JsonDocument.Parse(await r.Content.ReadAsByteArrayAsync(token));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "could not fetch the Transfermarkt ids from Wikidata");
            return null;
        }

        using (json)
        {
            var countries = new Dictionary<string, List<CatalogueLogo>>();
            foreach (var row in json.RootElement.GetPropertyOrNull("results").GetPropertyOrNull("bindings")?.EnumerateArray()
                                ?? default)
            {
                var id = row.GetPropertyOrNull("tm")?.GetStringOrNull("value");
                var name = row.GetPropertyOrNull("label")?.GetStringOrNull("value");
                var country = row.GetPropertyOrNull("country")?.GetStringOrNull("value");
                if (id == null || name == null || country == null) continue;
                var key = WikidataCountries.TryGetValue(country, out var theirs) ? theirs : Slug(country);
                if (!countries.TryGetValue(key, out var list)) countries[key] = list = [];
                list.Add(new CatalogueLogo(id, name, string.Format(CultureInfo.InvariantCulture, TmCrest, id)));
            }
            return new Catalogue(Wikidata, Today, countries);
        }
    }

    /// <summary>"Czech Republic" → "czech-republic", as the logo catalogue writes its countries.</summary>
    static string Slug(string name) => Compare(name).Replace(' ', '-');

    // ---- the catalogue ----

    /// <summary>
    /// The whole catalogue, read from data/badges/football-logos.json, or downloaded once as the
    /// site's image sitemap and saved there. One file covers every country.
    /// </summary>
    async Task<Catalogue> Catalogue(HttpClient http, CancellationToken token)
    {
        if (_catalogue != null) return _catalogue;
        await OneAtATime.WaitAsync(token);
        try
        {
            if (_catalogue != null) return _catalogue;
            if (File.Exists(store.CatalogueFile))
            {
                _catalogue = JsonSerializer.Deserialize<Catalogue>(await File.ReadAllTextAsync(store.CatalogueFile, token), Options);
                if (_catalogue is { Countries.Count: > 0 }) return _catalogue;
            }
            _catalogue = await DownloadCatalogue(http, token) ?? new Catalogue(Sitemap, Today, []);
            if (_catalogue.Countries.Count > 0)
            {
                Directory.CreateDirectory(store.Dir);
                await File.WriteAllTextAsync(store.CatalogueFile, JsonSerializer.Serialize(_catalogue, Options), token);
            }
            return _catalogue;
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>
    /// The image sitemap: one entry per logo page, under /{country}/{slug}/, with the pictures
    /// for it. The first picture is the current crest; the others are variants (white, no text,
    /// older marks), which are told apart by the "--" in the file name.
    /// </summary>
    async Task<Catalogue?> DownloadCatalogue(HttpClient http, CancellationToken token)
    {
        byte[] gz;
        try
        {
            var r = await http.GetAsync(Sitemap, token);
            if (!r.IsSuccessStatusCode) return null;
            gz = await r.Content.ReadAsByteArrayAsync(token);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "could not fetch the logo catalogue");
            return null;
        }

        using var stream = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress);
        var doc = await XDocument.LoadAsync(stream, LoadOptions.None, token);
        XNamespace sm = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XNamespace im = "http://www.google.com/schemas/sitemap-image/1.1";
        var countries = new Dictionary<string, List<CatalogueLogo>>();
        foreach (var url in doc.Descendants(sm + "url"))
        {
            var loc = url.Element(sm + "loc")?.Value;
            if (loc == null) continue;
            var parts = new Uri(loc).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;
            var (country, slug) = (parts[0], parts[1]);
            var image = url.Elements(im + "image")
                .Select(i => (Loc: i.Element(im + "loc")?.Value, Title: i.Element(im + "title")?.Value))
                .FirstOrDefault(i => i.Loc != null && !Path.GetFileName(i.Loc).Contains("--", StringComparison.Ordinal));
            if (image.Loc == null) continue;
            var name = (image.Title ?? slug).Replace(" Logo", "", StringComparison.OrdinalIgnoreCase).Trim();
            if (!countries.TryGetValue(country, out var list)) countries[country] = list = [];
            list.Add(new CatalogueLogo(slug, name, image.Loc));
        }
        log.LogInformation("logo catalogue: {Logos} logos in {Countries} countries", countries.Sum(c => c.Value.Count), countries.Count);
        return new Catalogue(Sitemap, Today, countries);
    }

    // ---- matching names ----

    /// <summary>
    /// Every country but this one, as the catalogue spells them, for reading an article's
    /// description: a club of ours is not the club of that name somewhere else.
    /// </summary>
    static IReadOnlyCollection<string> Elsewhere(Catalogue catalogue, string? country) =>
        catalogue.Countries.Keys.Where(k => k != country).Select(k => k.Replace('-', ' ')).ToList();

    /// <summary>The countries FL26 names differently from the catalogue.</summary>
    static readonly Dictionary<string, string> CountryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["korea republic"] = "south-korea", ["korea dpr"] = "north-korea", ["china pr"] = "china",
        ["united states"] = "usa", ["usa"] = "usa", ["turkiye"] = "turkey", ["czechia"] = "czech-republic",
        ["united arab emirates"] = "uae", ["ir iran"] = "iran", ["cote d ivoire"] = "ivory-coast",
        ["bosnia herzegovina"] = "bosnia-and-herzegovina", ["republic ireland"] = "ireland",
        ["hong kong china"] = "hong-kong", ["chinese taipei"] = "taiwan", ["congo dr"] = "dr-congo",
    };

    /// <summary>
    /// The catalogue's name for one of our countries, matched on the name itself and then on the
    /// handful FL26 spells its own way. It matters which country a crest comes from, so a name
    /// that doesn't resolve here leaves the club looking in the whole catalogue instead.
    /// </summary>
    internal static string? CountryOf(Catalogue catalogue, string nation)
    {
        var want = Compare(nation);
        var named = catalogue.Countries.Keys.FirstOrDefault(k => Compare(k.Replace('-', ' ')) == want);
        if (named != null) return named;
        return CountryNames.TryGetValue(want, out var theirs) && catalogue.Countries.ContainsKey(theirs) ? theirs : null;
    }

    /// <summary>
    /// A club or league in its own country, by the whole name and then by one name holding the
    /// other. Nothing is taken from another country, since half the world has a Liverpool and an
    /// Al-Arabi; only when the catalogue doesn't know the country at all is a name looked for
    /// everywhere, and then only if the whole catalogue has it once.
    /// </summary>
    /// <param name="league">
    /// A league rather than a club, which is matched more strictly still: a level inside one
    /// league ("Bundesliga 2") never takes the league's own logo, and the shortenings a club
    /// name gets ("R. Madrid") don't apply.
    /// </param>
    internal static CatalogueLogo? Find(Catalogue catalogue, string? country, string name, bool league)
    {
        var want = Compare(name);
        if (want.Length == 0) return null;
        if (country != null && catalogue.Countries.TryGetValue(country, out var mine))
        {
            var named = mine.Select(l => (Logo: l, Name: Compare(l.Name))).ToList();
            var exact = named.FirstOrDefault(l => l.Name == want).Logo
                        ?? mine.FirstOrDefault(l => Compare(l.Slug.Replace('-', ' ')) == want);
            if (exact != null) return exact;
            // the same name spelled across an alphabet: Dinamo Moscow is Dynamo Moscow
            var loose = ClubNames.Loose(name);
            var folded = named.FirstOrDefault(l => ClubNames.Loose(l.Name) == loose && (!league || !ALevelApart(l.Name, want))).Logo;
            if (folded != null) return folded;
            if (!league && ByInitial(named, want) is { } initial) return initial;

            List<(CatalogueLogo Logo, string Name)> Near(IEnumerable<(CatalogueLogo Logo, string Name)> from, string looked) => from
                .Where(l => l.Name.Length > 3 && (league ? Holds(l.Name, looked) || Holds(looked, l.Name)
                                                         : Carries(l.Name, looked) || Carries(looked, l.Name)))
                .Where(l => !league || !ALevelApart(l.Name, looked))
                // a trophy is not its federation: "Hahn Australia Cup" shares only the country's
                // own name with "Football Australia", and one word like that is not a match
                .Where(l => !league || Math.Min(Words(l.Name), Words(looked)) > 1)
                .Where(l => league || !ApartByRegion(l.Name, looked))
                .OrderBy(l => Math.Abs(l.Name.Length - looked.Length)).ToList();

            // one word has to point at one club: "Vallecano" is Rayo Vallecano and nobody else,
            // while "United", all that is left of Jeju United once its first word is dropped,
            // is half the country. Two words are taken as they come, nearest length first.
            var near = Near(named, want);
            // and once more across the alphabets: "Krylja Sovetov Samara" is Krylya Sovetov
            if (near.Count == 0)
                near = Near(named.Select(l => (l.Logo, Name: ClubNames.Loose(l.Name))), loose);
            if (near.Count > 0 && (want.Contains(' ', StringComparison.Ordinal) || near.Count == 1)) return near[0].Logo;
            // its own country has no such club: Liverpool of England is not Liverpool of
            // Montevideo, and Al-Arabi of Kuwait is not Al-Arabi of Saudi Arabia
            return null;
        }
        var anywhere = catalogue.Countries.Values.SelectMany(l => l).Where(l => Compare(l.Name) == want).ToList();
        // with the country unknown to the catalogue, a name is safe to take only when the whole
        // catalogue has it once: "Al Arabi" and "Premier League" belong to several countries
        return anywhere.Count == 1 ? anywhere[0] : null;
    }

    /// <summary>
    /// Whether one club's name carries the other's from the start of a word: "1. FC Köln" carries
    /// Köln and "Djurgårdens IF" carries Djurgården, while "GD Chaves" doesn't carry Aves and
    /// "Angelana" doesn't carry Gela. Letters in the middle of a word are a coincidence, not a club.
    /// </summary>
    static bool Carries(string text, string part) =>
        text == part || text.StartsWith(part, StringComparison.Ordinal)
                     || text.Contains(" " + part, StringComparison.Ordinal);

    /// <summary>
    /// Whether two names end in different short words, which in Brazil and half of South America
    /// is the state: Botafogo (PB) is not Botafogo (SP).
    /// </summary>
    static bool ApartByRegion(string a, string b)
    {
        var (first, second) = (a.Split(' '), b.Split(' '));
        if (first.Length < 2 || second.Length < 2) return false;
        var (one, two) = (first[^1], second[^1]);
        return one != two && one.Length <= 3 && two.Length <= 3 && !one.Any(char.IsDigit) && !two.Any(char.IsDigit);
    }

    /// <summary>
    /// Whether one name holds the other as whole words, which is how a league is matched:
    /// letter by letter, the "Ghanaian Premier Division" ends in Vision FC and "Qatari" begins
    /// with Qatar SC. A club is matched letter by letter still, since that is what carries
    /// "Djurgårdens IF" to Djurgården and "1. FC Köln" to Köln.
    /// </summary>
    static bool Holds(string text, string part) =>
        text == part || text.StartsWith(part + " ", StringComparison.Ordinal)
                     || text.EndsWith(" " + part, StringComparison.Ordinal)
                     || text.Contains(" " + part + " ", StringComparison.Ordinal);

    /// <summary>
    /// Whether a number tells two names apart as one league's levels: the Bundesliga's logo
    /// isn't Bundesliga 2's. Only a second level or lower counts, so "Moldovan Liga 1" is still
    /// the Moldovan Liga, and group letters ("Serie D Grp. B") are not numbers at all.
    /// </summary>
    /// <summary>How many words a name comes down to once the club and country words are dropped.</summary>
    static int Words(string key) => key.Count(c => c == ' ') + 1;

    static bool ALevelApart(string a, string b)
    {
        var (first, second) = (Numbers(a), Numbers(b));
        if (first.SetEquals(second)) return false;
        return first.Concat(second).Any(w => !int.TryParse(w, out var n) || n > 1);
    }

    static HashSet<string> Numbers(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Any(char.IsDigit)).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// FL26 shortens the first word of many clubs to an initial: "R. Madrid", "A. Bilbao". Such a
    /// name matches a catalogue club whose first word begins with that letter and whose rest
    /// carries the same words, which keeps Real and Atlético Madrid apart.
    /// </summary>
    static CatalogueLogo? ByInitial(List<(CatalogueLogo Logo, string Name)> named, string want)
    {
        var words = want.Split(' ');
        if (words.Length < 2 || words[0].Length != 1) return null;
        var initial = words[0][0];
        var rest = string.Join(' ', words.Skip(1));
        return named
            .Where(l => l.Name.Length > rest.Length && l.Name[0] == initial && l.Name.AsSpan(1).Contains(rest, StringComparison.Ordinal))
            .OrderBy(l => l.Name.Length).Select(l => l.Logo).FirstOrDefault();
    }

    static string Compare(string name) => ClubNames.Key(name);

    // ---- flags ----

    async Task<Dictionary<string, string>> CountryCodes(HttpClient http, CancellationToken token)
    {
        string? text = null;
        if (File.Exists(store.CountryCodesFile)) text = await File.ReadAllTextAsync(store.CountryCodesFile, token);
        if (text == null)
        {
            text = await Get(http, "https://flagcdn.com/en/codes.json", token);
            if (text != null)
            {
                Directory.CreateDirectory(store.Dir);
                await File.WriteAllTextAsync(store.CountryCodesFile, text, token);
            }
        }
        if (text == null) return [];
        var codes = JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? [];
        var byName = new Dictionary<string, string>();
        foreach (var (code, name) in codes) byName.TryAdd(Compare(name), code);
        // the names FL26 uses that the flag list spells differently
        foreach (var (ours, theirs) in new[]
                 {
                     ("korea republic", "kr"), ("korea dpr", "kp"), ("china pr", "cn"), ("ir iran", "ir"),
                     ("usa", "us"), ("united states", "us"), ("ivory coast", "ci"), ("cote divoire", "ci"),
                     ("czech republic", "cz"), ("czechia", "cz"), ("russia", "ru"), ("turkey", "tr"), ("turkiye", "tr"),
                     ("bosnia herzegovina", "ba"), ("fyr macedonia", "mk"), ("north macedonia", "mk"), ("cape verde", "cv"),
                     ("congo dr", "cd"), ("dr congo", "cd"), ("northern ireland", "gb-nir"), ("wales", "gb-wls"),
                     ("scotland", "gb-sct"), ("england", "gb-eng"), ("chinese taipei", "tw"), ("hong kong china", "hk"),
                     ("congo", "cg"), ("cote d ivoire", "ci"), ("republic ireland", "ie"), ("us virgin islands", "vi"),
                 })
            byName[ours] = theirs;
        return byName;
    }

    // ---- getting things ----

    /// <summary>One JSON document, or nothing when the request failed or wasn't JSON.</summary>
    async Task<JsonElement?> Json(HttpClient http, string url, CancellationToken token)
    {
        var text = await Get(http, url, token);
        if (text == null || !text.TrimStart().StartsWith('{')) return null;
        try { return JsonDocument.Parse(text).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    static IEnumerable<JsonElement> Each(JsonElement? array) =>
        array is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];

    async Task<string?> Get(HttpClient http, string url, CancellationToken token)
    {
        try
        {
            var r = await http.GetAsync(url, token);
            return r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync(token) : null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "could not fetch {Url}", url);
            return null;
        }
    }

    async Task<byte[]?> Download(HttpClient http, string url, CancellationToken token)
    {
        try
        {
            var r = await http.GetAsync(url, token);
            if (!r.IsSuccessStatusCode) return null;
            var bytes = await r.Content.ReadAsByteArrayAsync(token);
            return bytes.Length > 100 ? bytes : null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "could not download {Url}", url);
            return null;
        }
    }

    static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
