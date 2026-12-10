using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// A career's own structures (docs/world-sync.md). Every career plays from a folder of its own — a
// copy of the structure files beside its save — and never from the general folder the database
// app edits. Each competition takes the general folder's version of itself only when it is not
// being played, so an edit never reaches a season or an edition already under way:
//
//  - a country's leagues and its own rules (season dates, groups, continental places, the past)
//    on the day the country settles its season, just before its next one is laid out;
//  - a domestic cup when no edition of it is being played: on that day, and on the career's turn
//    of the year (1 July), before the year's cups take their entries;
//  - a confederation's competition — a club cup or a national-team tournament — when its edition
//    has been won and no other edition of it is being played, and on the turn of the year;
//  - whatever the career has never had — a country, a confederation, a competition — and the
//    world's calendar and rankings on the turn of the year;
//  - and any cup or confederation competition that has not started — nothing of it drawn or
//    played, whatever entries are waiting in it — the day the general folder changes
//    (RefreshUpcoming), so an edit reaches the next edition straight away.
//
// A career with no general folder to take from (tests, and any game handed a folder of its own)
// plays its folder as it is.
public sealed partial class CareerGame
{
    /// <summary>The general structures folder a career takes its updates from; null for none.</summary>
    string? _generalDir;

    /// <summary>Hands the career the general structures folder its own folder is refreshed from.</summary>
    public CareerGame FromGeneral(string? generalDir)
    {
        _generalDir = generalDir;
        return this;
    }

    bool Refreshing => _generalDir is { } g && _structuresDir is { } own && Directory.Exists(g)
                       && !string.Equals(Real(g), Real(own), StringComparison.OrdinalIgnoreCase);

    static readonly JsonSerializerOptions Writing = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Everything read from the structure files, forgotten so the next read sees the files as they are now.</summary>
    void ForgetStructures()
    {
        _worldLeagues = null;
        _calendarYearCompetitions = null;
        _turningClubs = null;
        _bodies = null;
        _countryFiles = null;
        _playoffs = null;
        _worldCups = null;
        _superCups = null;
        _topLeagues = null;
        _titles = null;
        _calendar = null;
        _closedDays = null;
    }

    // ---- countries ----

    /// <summary>The file of a country in a folder, by its number; null where it has none.</summary>
    static string? CountryFile(string dir, int country) =>
        Directory.Exists(dir)
            ? new StructureStore(dir).LoadAllShared().Where(f => f.Structure.Country == country).Select(f => f.Path).FirstOrDefault()
            : null;

    /// <summary>
    /// Takes a country's file from the general folder: with <paramref name="leagues"/>, all of it —
    /// its leagues and its own rules — but the cups being played; without, only its cups that are
    /// not being played. Returns whether the career's file changed.
    /// </summary>
    internal bool RefreshCountry(int country, bool leagues)
    {
        if (!Refreshing || CountryFile(_generalDir!, country) is not { } general) return false;
        var mine = CountryFile(_structuresDir!, country);
        if (mine == null && !leagues) return false;
        var from = (JsonObject)JsonNode.Parse(File.ReadAllText(general))!;
        var had = mine == null ? null : (JsonObject)JsonNode.Parse(File.ReadAllText(mine))!;
        var next = (JsonObject)(leagues || had == null ? from : had).DeepClone();

        // the cups: the general folder's, but a cup being played keeps the version it began with
        var theirs = (from["cups"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var ours = (had?["cups"] as JsonArray ?? []).OfType<JsonObject>().ToDictionary(c => (string?)c["id"] ?? "");
        var cups = new JsonArray();
        foreach (var cup in theirs)
        {
            var id = (string?)cup["id"] ?? "";
            var keep = ours.TryGetValue(id, out var playing) && (CupUnderway(id, playing) || StrandsEntries(id, cup));
            cups.Add((keep ? playing! : cup).DeepClone());
        }
        foreach (var (id, cup) in ours)
            if (theirs.All(t => (string?)t["id"] != id) && CupUnderway(id, cup)) cups.Add(cup.DeepClone());
        next["cups"] = cups;

        var path = mine ?? Path.Combine(_structuresDir!, Path.GetFileName(general));
        return Write(path, next.ToJsonString(Writing) + "\n");
    }

    /// <summary>
    /// Whether a domestic cup is being played: it has an edition with a tie drawn whose last round
    /// has not been decided. An edition two seasons old is over whatever its rows say.
    /// </summary>
    bool CupUnderway(string cup, JsonObject definition)
    {
        if (_conn.ExecuteScalar<long?>("SELECT max(season) FROM career_cup_entry WHERE cup = @cup", new { cup }) is not { } season)
            return false;
        // entries waiting for a first draw are not a cup under way — unless they wait in a round
        // the new version no longer has, which would leave them nowhere
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_tie WHERE season = @season AND cup = @cup", new { season, cup }) == 0)
            return false;
        var now = _conn.ExecuteScalar<long?>("SELECT max(season) FROM career_competition_season") ?? season;
        if (season < now - 1) return false;
        var last = (definition["rounds"] as JsonArray)?.OfType<JsonObject>().LastOrDefault()?["id"]?.GetValue<string>();
        return last == null || _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cup_tie WHERE season = @season AND cup = @cup AND round = @last AND winner_club_id IS NOT NULL
            """, new { season, cup, last }) == 0;
    }

    /// <summary>Whether clubs already entered in a cup's coming edition wait in a round its new version lacks.</summary>
    bool StrandsEntries(string cup, JsonObject definition)
    {
        if (_conn.ExecuteScalar<long?>("SELECT max(season) FROM career_cup_entry WHERE cup = @cup", new { cup }) is not { } season)
            return false;
        var rounds = (definition["rounds"] as JsonArray ?? []).OfType<JsonObject>().Select(r => (string?)r["id"]).ToHashSet();
        return _conn.Rows<string>("SELECT DISTINCT round FROM career_cup_entry WHERE season = @season AND cup = @cup", new { season, cup })
            .Any(r => !rounds.Contains(r));
    }

    // ---- confederations ----

    /// <summary>
    /// Whether a confederation's competition is being played: an edition of it has begun — a stage
    /// of it drawn or a match of it played, not merely teams waiting in it from their qualifying —
    /// and its last day has not passed.
    /// </summary>
    bool CompetitionUnderway(CompetitionDef competition, DateOnly day)
    {
        foreach (var edition in _conn.Rows<long>("""
                     SELECT edition FROM career_cont_drawn WHERE competition = @id
                     UNION SELECT edition FROM career_cont_match WHERE competition = @id
                     """, new { id = competition.Id }))
        {
            // an edition long gone is over, whatever its rows say
            if (edition < day.Year - 2) continue;
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_won WHERE edition = @edition AND competition = @id",
                    new { edition, id = competition.Id }) > 0) continue;
            if (EditionSpan(competition, (int)edition) is not { } span || span.Last >= day) return true;
        }
        return false;
    }

    /// <summary>
    /// Takes a confederation's competitions from the general folder — one, or all of them — each
    /// only when it is not being played; and the confederation's own file, with the competitions
    /// it lists, keeping any of the career's that are being played. A confederation the career
    /// has never had is copied whole.
    /// </summary>
    internal void RefreshBody(string folder, DateOnly day, string? only = null)
    {
        if (!Refreshing) return;
        var general = Path.Combine(_generalDir!, "confederations", folder);
        var mine = Path.Combine(_structuresDir!, "confederations", folder);
        if (!File.Exists(Path.Combine(general, BodyStore.BodyFile))) return;
        if (!Directory.Exists(mine))
        {
            CopyFolder(general, mine);
            return;
        }
        var ours = File.Exists(Path.Combine(mine, BodyStore.BodyFile)) ? BodyStore.Load(mine) : null;
        var playing = (ours?.Competitions ?? []).Where(c => CompetitionUnderway(c, day)).Select(c => c.Id).ToHashSet();

        var body = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(general, BodyStore.BodyFile)))!;
        var listed = (body["competitions"] as JsonArray ?? []).Select(x => x?.GetValue<string>() ?? "").ToList();
        foreach (var id in listed)
        {
            if (only != null && id != only) continue;
            if (playing.Contains(id)) continue;
            var file = Path.Combine(general, id + ".json");
            if (File.Exists(file) && !StrandsEntries(id, file, day)) Write(Path.Combine(mine, id + ".json"), File.ReadAllText(file));
        }
        // the confederation's own file: its rankings and the order of its competitions — with any
        // of the career's it no longer lists kept while they are being played
        var keep = (ours?.Competitions ?? []).Select(c => c.Id).Where(id => !listed.Contains(id) && playing.Contains(id)).ToList();
        // a competition it lists that the career has no file for yet would not load: it is listed once it has one
        var have = listed.Concat(keep).Where(id => File.Exists(Path.Combine(mine, id + ".json"))).ToList();
        body["competitions"] = new JsonArray(have.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray());
        // with one competition taken, the confederation's own file waits for the turn of the year
        if (only == null) Write(Path.Combine(mine, BodyStore.BodyFile), body.ToJsonString(Writing) + "\n");
    }

    /// <summary>
    /// Whether teams already in a coming edition of a competition — sent on by their qualifying —
    /// wait in a stage its new version no longer has: it keeps the version they were sent to.
    /// </summary>
    bool StrandsEntries(string competition, string file, DateOnly day)
    {
        var waiting = _conn.Rows<string>("""
            SELECT DISTINCT stage FROM career_cont_entry e
            WHERE competition = @competition AND edition >= @from
              AND NOT EXISTS (SELECT 1 FROM career_cont_won w WHERE w.edition = e.edition AND w.competition = e.competition)
            """, new { competition, from = day.Year - 2 }).ToList();
        if (waiting.Count == 0) return false;
        var stages = ((JsonNode.Parse(File.ReadAllText(file)) as JsonObject)?["stages"] as JsonArray ?? [])
            .OfType<JsonObject>().Select(st => (string?)st["id"]).ToHashSet();
        return waiting.Any(st => !stages.Contains(st));
    }

    /// <summary>The folder of the confederation a competition belongs to, in the career's own folder.</summary>
    string? BodyFolderOf(string competition)
    {
        var dir = Path.Combine(_structuresDir!, "confederations");
        return Directory.Exists(dir)
            ? new BodyStore(dir).LoadAllShared().Where(b => b.Structure.Competitions.Any(c => c.Id == competition))
                .Select(b => Path.GetFileName(b.Path)).FirstOrDefault()
            : null;
    }

    /// <summary>The competitions whose edition was won today, refreshed once the day is done (<see cref="RefreshWon"/>).</summary>
    readonly List<string> _wonToday = [];

    /// <summary>
    /// The editions won today: each competition takes the general folder's version of itself, if
    /// nothing of it is still being played. Done once the day's matches are over, never in the
    /// middle of them, which are reading the competition as it was.
    /// </summary>
    internal void RefreshWon(DateOnly day)
    {
        if (_wonToday.Count == 0) return;
        var won = _wonToday.Distinct().ToList();
        _wonToday.Clear();
        // an edition over may be the last of a format: the next is read from now (CareerGame.NextFormat)
        if (Bodies().Any(b => b.Competitions.Any(c => c.Next != null && won.Contains(c.Id)))) ForgetStructures();
        if (!Refreshing) return;
        foreach (var competition in won)
            if (BodyFolderOf(competition) is { } folder) RefreshBody(folder, day.AddDays(1), competition);
        ForgetStructures();
    }

    // ---- an edit made today ----

    /// <summary>The general folder's latest change the career has looked at; null until it first looks.</summary>
    DateTime? _generalSeen;

    /// <summary>
    /// At the end of a day, if the general folder changed since the career last looked: every cup
    /// and confederation competition that has not started takes the general folder's version of
    /// itself, so an edit reaches its next edition straight away rather than on the turn of the
    /// year. A country's leagues and a confederation's own file still wait for their moments.
    /// </summary>
    internal void RefreshUpcoming(DateOnly day)
    {
        if (!Refreshing) return;
        var latest = Directory.EnumerateFiles(_generalDir!, "*.json", SearchOption.AllDirectories)
            .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max();
        if (_generalSeen is { } seen && latest <= seen) return;
        _generalSeen = latest;
        var changed = false;
        foreach (var (_, country) in new StructureStore(_generalDir!).LoadAllShared())
            changed |= RefreshCountry(country.Country, leagues: false);
        var bodies = Path.Combine(_generalDir!, "confederations");
        var own = Path.Combine(_structuresDir!, "confederations");
        if (Directory.Exists(bodies))
            foreach (var folder in Directory.GetDirectories(bodies).Select(Path.GetFileName))
            {
                if (!File.Exists(Path.Combine(own, folder!, BodyStore.BodyFile))) continue;
                foreach (var id in BodyStore.Load(Path.Combine(own, folder!)).Competitions.Select(c => c.Id))
                    changed |= RefreshCompetition(folder!, id, day);
            }
        if (changed) ForgetStructures();
    }

    /// <summary>One competition the career has, taken from the general folder if it has not started. Returns whether it changed.</summary>
    bool RefreshCompetition(string folder, string id, DateOnly day)
    {
        var file = Path.Combine(_generalDir!, "confederations", folder, id + ".json");
        var mine = Path.Combine(_structuresDir!, "confederations", folder, id + ".json");
        if (!File.Exists(file) || !File.Exists(mine)) return false;
        if (BodyStore.Load(Path.Combine(_structuresDir!, "confederations", folder)).Competitions.FirstOrDefault(c => c.Id == id) is not { } ours
            || CompetitionUnderway(ours, day) || StrandsEntries(id, file, day)) return false;
        return Write(mine, File.ReadAllText(file));
    }

    // ---- the turn of the year ----

    /// <summary>
    /// The turn of the year: every cup and confederation competition not being played takes the
    /// general folder's version; whatever the career has never had is copied in, and so are the
    /// world's calendar and rankings.
    /// </summary>
    internal void RefreshIdle(DateOnly day)
    {
        if (!Refreshing) return;
        var general = _generalDir!;
        // the files that are the world's, not a country's: its calendar, the FIFA ranking
        foreach (var file in Directory.GetFiles(general))
        {
            var name = Path.GetFileName(file);
            var isCountry = name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && name != "calendar.json";
            if (!isCountry) Write(Path.Combine(_structuresDir!, name), File.ReadAllText(file));
        }
        // the countries: one the career has never had comes whole; the rest take their idle cups
        foreach (var (_, country) in new StructureStore(general).LoadAllShared())
            RefreshCountry(country.Country, leagues: CountryFile(_structuresDir!, country.Country) == null);
        // the confederations
        var bodies = Path.Combine(general, "confederations");
        if (Directory.Exists(bodies))
            foreach (var folder in Directory.GetDirectories(bodies))
                RefreshBody(Path.GetFileName(folder), day);
        ForgetStructures();
    }

    // ---- files ----

    /// <summary>Writes a file only when its text changes, through a temporary copy. Returns whether it changed.</summary>
    static bool Write(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, true);
        return true;
    }

    /// <summary>Copies a folder and everything in it.</summary>
    public static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
            if (!file.EndsWith(".tmp", StringComparison.Ordinal)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        foreach (var sub in Directory.GetDirectories(from))
            CopyFolder(sub, Path.Combine(to, Path.GetFileName(sub)));
    }
}
