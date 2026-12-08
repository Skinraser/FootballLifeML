using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The world's updates reaching a career already under way (docs/world-sync.md). A save is a copy
// of the world taken the day its career began; the world goes on being edited after that — leagues
// restored, clubs and real players added, names and kits corrected — and none of it used to reach
// a career that had begun. Now each country takes what it does not have yet on the day its own
// season is settled, just before its next season is laid out (SettleCountryIfDone), so nothing
// lands in a season being played:
//
//  - leagues of its own the career has never seen;
//  - clubs it has never seen, into their league — unless that league is already as big as its
//    structure file says, which the career's own promotion and relegation now decide;
//  - players it has never seen, at its clubs;
//  - a club's name, short name, town and kits, and the country's name and code, as the world has them.
//
// A country the career has never had at all — with its leagues, clubs and players — and the free
// agents the world has gained arrive on the career's turn of the year, 1 July, when the leagues
// without a season are laid out (BeginNextYear).
//
// Nothing the career has played is touched: a player it already has keeps his club, his age, his
// level and his contract, because those are the career's, not the world's. A row is recognised by
// where it came from (source_link) — a nation by its country number — never by its id: a career
// makes players and clubs of its own, so the world's next new id may already be taken in the save.
// A new row keeps the world's id where the save has not used it, so its badge (kept by id) is its own.
public sealed partial class CareerGame
{
    /// <summary>The world database a career was cut from, whose updates reach it at each season's end; null for none.</summary>
    string? _worldPath;

    /// <summary>Hands the career the world it was cut from (CareerGame.WorldSync).</summary>
    public CareerGame FromWorld(string? worldPath)
    {
        _worldPath = worldPath;
        return this;
    }

    /// <summary>What a season end took from the world.</summary>
    internal sealed record WorldSyncResult(int Nations, int Leagues, int Clubs, int Players, int ClubsRenamed, int LeftOut);

    /// <summary>
    /// Takes the world's updates for one country, by its number, on the day it settles — or, with
    /// none, the countries the career has never had and the world's new free agents (see the
    /// file's head). Returns null when there is no world to take them from.
    /// </summary>
    internal WorldSyncResult? SyncWithWorld(DateOnly d, int? country)
    {
        if (_worldPath is not { } path || !File.Exists(path)) return null;
        // a career played in the world itself (tests, and careers from before saves) has nothing to take
        if (string.Equals(Real(path), Real(_conn.DataSource), StringComparison.OrdinalIgnoreCase)) return null;

        _conn.Execute("ATTACH DATABASE @path AS w", new { path });
        try
        {
            var result = Sync(country);
            if (result.Nations + result.Leagues + result.Clubs + result.Players > 0)
                Send(d, "news", "The world has been updated", Describe(result));
            return result;
        }
        finally
        {
            _conn.Execute("DETACH DATABASE w");
        }
    }

    /// <summary>A path with its links followed: on a Mac /var is /private/var, and one file can have both names.</summary>
    static string Real(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget != null && info.ResolveLinkTarget(true) is { } target) current = target.FullName;
        }
        return current;
    }

    static string Describe(WorldSyncResult r)
    {
        var parts = new List<string>();
        if (r.Nations > 0) parts.Add($"{r.Nations} new {(r.Nations == 1 ? "country" : "countries")}");
        if (r.Leagues > 0) parts.Add($"{r.Leagues} new {(r.Leagues == 1 ? "league" : "leagues")}");
        if (r.Clubs > 0) parts.Add($"{r.Clubs} new {(r.Clubs == 1 ? "club" : "clubs")}");
        if (r.Players > 0) parts.Add($"{r.Players} new {(r.Players == 1 ? "player" : "players")}");
        var text = new StringBuilder($"New in the world this summer: {string.Join(", ", parts)}.");
        if (r.LeftOut > 0) text.Append($" {r.LeftOut} new {(r.LeftOut == 1 ? "club waits" : "clubs wait")} for room in a league that is full.");
        return text.ToString();
    }

    WorldSyncResult Sync(int? country)
    {
        // the world is only brought up to date by the database app, so it can be a version behind
        // or ahead of the save: only the columns both have are copied
        var columns = Schemas.All.ToDictionary(s => s.Table, s => SharedColumns(s.Table));

        using var tx = _conn.BeginTransaction();

        // ---- nations, by their country number ----
        var worldNations = _conn.Rows<(long World, long Code, long? Save)>("""
            SELECT wn.id, wn.game_id, mn.id FROM w.nation wn LEFT JOIN main.nation mn ON mn.game_id = wn.game_id
            """, transaction: tx);
        var nations = worldNations.ToDictionary(x => x.World, x => x.Save);
        // the world's nations in this call's reach: the one settling, or every one the career has never had
        var inReach = worldNations.Where(x => country is { } c ? x.Code == c : x.Save == null).Select(x => x.World).ToHashSet();
        var newNations = 0;
        foreach (var world in inReach.ToList())
        {
            if (nations[world] != null) continue;
            nations[world] = Copy("nation", world, columns["nation"], new(), tx);
            newNations++;
        }
        if (country is { } code)
            _conn.Execute("""
                UPDATE main.nation SET name = wn.name, code = wn.code
                FROM (SELECT name, code FROM w.nation WHERE game_id = @code) wn
                WHERE main.nation.game_id = @code AND (main.nation.name IS NOT wn.name OR main.nation.code IS NOT wn.code)
                """, new { code }, tx);

        // ---- leagues ----
        var diff = _worldDiff ??= Diff(tx);
        var competitions = diff.Competitions;
        var worldLeagueNation = diff.LeagueNations;
        var newLeagues = new HashSet<long>();
        foreach (var (world, save) in competitions.ToList())
        {
            if (save != null || !worldLeagueNation.TryGetValue(world, out var nation) || !inReach.Contains(nation)) continue;
            if (nations.GetValueOrDefault(nation) is not { } into) continue;
            var id = Copy("competition", world, columns["competition"], new() { ["nation_id"] = into }, tx);
            competitions[world] = id;
            newLeagues.Add(id);
        }
        tx.Commit();

        // how big each league may be is read from the structure files against the save's own
        // competitions, and a league added a moment ago is one of them now
        _worldLeagues = null;
        var sizes = WorldLeagues().GroupBy(l => l.CompetitionId).ToDictionary(g => g.Key, g => g.First().League.Clubs);

        using var tx2 = _conn.BeginTransaction();

        // ---- clubs ----
        var clubs = diff.Clubs;
        var worldClubs = diff.WorldClubs;
        var counts = _conn.Rows<(long Competition, long Clubs)>(
            "SELECT competition_id, count(*) FROM main.club WHERE competition_id IS NOT NULL GROUP BY competition_id", transaction: tx2)
            .ToDictionary(x => x.Competition, x => (int)x.Clubs);
        var added = new List<(long World, long Save)>();
        var leftOut = 0;
        foreach (var (world, save) in clubs.OrderBy(c => c.Key).ToList())
        {
            if (save != null || !worldClubs.TryGetValue(world, out var c) || !inReach.Contains(c.Nation)) continue;
            if (nations.GetValueOrDefault(c.Nation) is not { } nation) continue;
            var competition = c.Competition is { } wc ? competitions.GetValueOrDefault(wc) : null;
            // a league already as big as its structure says is the career's own business now: its
            // promotion and relegation have decided who is in it. A new club waits for room there.
            if (competition is { } league && !newLeagues.Contains(league)
                && sizes.TryGetValue(league, out var size) && counts.GetValueOrDefault(league) >= size)
            {
                leftOut++;
                continue;
            }
            var id = Copy("club", world, columns["club"], new() { ["nation_id"] = nation, ["competition_id"] = competition, ["parent_club_id"] = null }, tx2);
            clubs[world] = id;
            added.Add((world, id));
            if (competition is { } into) counts[into] = counts.GetValueOrDefault(into) + 1;
        }
        // a reserve side's first team, once both are in the save
        foreach (var (world, save) in added)
            if (worldClubs[world].Parent is { } parent && clubs.GetValueOrDefault(parent) is { } above)
                _conn.Execute("UPDATE main.club SET parent_club_id = @above WHERE id = @save", new { above, save }, tx2);

        // the details of the country's clubs the career already has, as the world has them now:
        // nothing the career itself ever changes
        var renamed = 0;
        if (country != null)
            foreach (var (world, save) in clubs.Where(c => c.Value != null && worldClubs.TryGetValue(c.Key, out var wc) && inReach.Contains(wc.Nation))
                         .Select(c => (World: c.Key, Save: c.Value!.Value)).ToList())
                renamed += _conn.Execute("""
                    UPDATE main.club SET name = wc.name, short_name = wc.short_name, city = wc.city, home_kit = wc.home_kit, away_kit = wc.away_kit, kit_folder = wc.kit_folder
                    FROM (SELECT name, short_name, city, home_kit, away_kit, kit_folder FROM w.club WHERE id = @world) wc
                    WHERE main.club.id = @save AND (main.club.name IS NOT wc.name OR main.club.short_name IS NOT wc.short_name
                        OR main.club.city IS NOT wc.city OR main.club.home_kit IS NOT wc.home_kit OR main.club.away_kit IS NOT wc.away_kit OR main.club.kit_folder IS NOT wc.kit_folder)
                    """, new { world, save }, tx2);

        // ---- players ----
        // the world's men the career has never had: at a club of the country in reach, or — on the
        // turn of the year — with no club at all; and the men of a new club, linked to a source or not
        var newClubs = added.Select(a => a.World).ToHashSet();
        var newPlayers = 0;
        foreach (var p in diff.NewPlayers.Values.ToList())
        {
            var world = p.Id;
            long? club = null;
            if (p.Club is { } wc)
            {
                if (!worldClubs.TryGetValue(wc, out var at) || !inReach.Contains(at.Nation)) continue;
                if (clubs.GetValueOrDefault(wc) is not { } into) continue;
                // a man with no source to know him by again comes only with a club that is new
                if (p.Linked == 0 && !newClubs.Contains(wc)) continue;
                club = into;
            }
            else if (country != null || p.Linked == 0) continue;
            var nation = p.Nation is { } wn ? nations.GetValueOrDefault(wn) : null;
            Copy("player", world, columns["player"], new() { ["club_id"] = club, ["nation_id"] = nation }, tx2);
            diff.NewPlayers.Remove(world);
            newPlayers++;
        }
        tx2.Commit();

        // a league the files keep as several competitions, which a new one may be part of
        if (newLeagues.Count > 0 || added.Count > 0) MergeSourceLeagues();
        ForgetStructures();
        _payScales = null; _marketScales = null;
        return new WorldSyncResult(newNations, newLeagues.Count, added.Count, newPlayers, renamed, leftOut);
    }

    /// <summary>
    /// What the world has that the save may not, read once for a game (a request) and kept up to
    /// date as rows are copied: comparing the world's four hundred thousand players with the save's
    /// takes seconds, and on a day in late June a hundred countries settle.
    /// </summary>
    sealed record WorldDiff(Dictionary<long, long?> Competitions, Dictionary<long, long> LeagueNations, Dictionary<long, long?> Clubs,
                            Dictionary<long, (long Id, long Nation, long? Competition, long? Parent)> WorldClubs,
                            Dictionary<long, (long Id, long? Club, long? Nation, long Linked)> NewPlayers);

    WorldDiff? _worldDiff;

    WorldDiff Diff(Microsoft.Data.Sqlite.SqliteTransaction tx) => new(
        Matches("competition", tx),
        _conn.Rows<(long Id, long Nation)>("SELECT id, nation_id FROM w.competition", transaction: tx).ToDictionary(x => x.Id, x => x.Nation),
        Matches("club", tx),
        _conn.Rows<(long Id, long Nation, long? Competition, long? Parent)>(
            "SELECT id, nation_id, competition_id, parent_club_id FROM w.club", transaction: tx).ToDictionary(c => c.Id),
        // the world's men the save has none of: no source of theirs is one of the save's
        _conn.Rows<(long Id, long? Club, long? Nation, long Linked)>("""
            SELECT p.id, p.club_id, p.nation_id, EXISTS (SELECT 1 FROM w.source_link l WHERE l.entity = 'player' AND l.entity_id = p.id)
            FROM w.player p
            WHERE NOT EXISTS (SELECT 1 FROM w.source_link wl
                              JOIN main.source_link ml ON ml.entity = 'player' AND ml.source = wl.source AND ml.source_id = wl.source_id
                              WHERE wl.entity = 'player' AND wl.entity_id = p.id)
            """, transaction: tx).ToDictionary(p => p.Id));

    /// <summary>The columns of a table the world and the save both have, the id aside.</summary>
    List<string> SharedColumns(string table)
    {
        var save = _conn.Rows<string>($"SELECT name FROM pragma_table_info('{table}')").ToHashSet();
        return _conn.Rows<string>($"SELECT name FROM pragma_table_info('{table}', 'w')").Where(c => c != "id" && save.Contains(c)).ToList();
    }

    /// <summary>
    /// Every row of a table in the world, with the row it is in the save — matched by any of the
    /// sources it came from — or null where the save has never had it. Rows the world knows no
    /// source for are left out unless asked for, as they cannot be recognised again.
    /// </summary>
    Dictionary<long, long?> Matches(string entity, SqliteTransaction tx, bool linkedOnly = true)
    {
        var matched = _conn.Rows<(long World, long Save)>("""
            SELECT wl.entity_id, min(ml.entity_id) FROM w.source_link wl
            JOIN main.source_link ml ON ml.entity = wl.entity AND ml.source = wl.source AND ml.source_id = wl.source_id
            WHERE wl.entity = @entity GROUP BY wl.entity_id
            """, new { entity }, tx).ToDictionary(x => x.World, x => x.Save);
        var all = linkedOnly
            ? _conn.Rows<long>("SELECT DISTINCT entity_id FROM w.source_link WHERE entity = @entity", new { entity }, tx)
            : _conn.Rows<long>($"SELECT id FROM w.{entity}", transaction: tx);
        return all.ToDictionary(id => id, id => matched.TryGetValue(id, out var s) ? s : (long?)null);
    }

    /// <summary>
    /// Copies one row of the world into the save, with its references to other rows given as the
    /// save has them, and its sources, so it is known next time. It keeps its id where that is free.
    /// </summary>
    long Copy(string table, long world, List<string> columns, Dictionary<string, object?> refs, SqliteTransaction tx)
    {
        var free = _conn.ExecuteScalar<long>($"SELECT count(*) FROM main.{table} WHERE id = @world", new { world }, tx) == 0;
        var plain = columns.Where(c => !refs.ContainsKey(c)).ToList();
        var set = refs.Keys.Where(columns.Contains).ToList();
        var names = new List<string>();
        var values = new List<string>();
        if (free) { names.Add("id"); values.Add("@world"); }
        names.AddRange(plain.Concat(set));
        values.AddRange(plain.Concat(set.Select(c => "@r_" + c)));
        var args = new DynamicParameters();
        args.Add("world", world);
        foreach (var c in set) args.Add("r_" + c, refs[c]);
        _conn.Execute($"""
            INSERT INTO main.{table} ({string.Join(", ", names)})
            SELECT {string.Join(", ", values)} FROM w.{table} WHERE id = @world
            """, args, tx);
        var id = _conn.ExecuteScalar<long>("SELECT last_insert_rowid()", transaction: tx);
        _conn.Execute("""
            INSERT OR IGNORE INTO main.source_link (entity, entity_id, source, source_id)
            SELECT entity, @id, source, source_id FROM w.source_link WHERE entity = @table AND entity_id = @world
            """, new { id, table, world }, tx);
        return id;
    }
}
