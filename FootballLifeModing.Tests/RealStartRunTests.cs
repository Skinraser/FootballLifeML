using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// A career begun on the real world, to see what it starts from (docs/real-past.md): a July career
/// at an English club, the world's January to June played on the way in, and a January one at a
/// Brazilian club. Skipped unless asked for:
///   FL26_REALSTART=/tmp/real-start.txt dotnet test --filter RealStartRunTests
/// FL26_WORLD names another database; FL26_COUNTRIES the structure files to play (by file name).
/// </summary>
public class RealStartRunTests
{
    static readonly string[] Countries =
        ["england", "spain", "germany", "italy", "france", "portugal", "brazil", "argentina", "colombia", "uruguay",
         "norway", "mexico", "united-states", "japan", "saudi-arabia", "egypt"];

    [Theory]
    [InlineData("england")]
    [InlineData("brazil")]
    public void A_career_starts_from_the_real_world(string at)
    {
        if (Environment.GetEnvironmentVariable("FL26_REALSTART") is not { Length: > 0 } reportPath) return;
        var world = Environment.GetEnvironmentVariable("FL26_WORLD") is { Length: > 0 } w ? w : DefaultDatabase();
        Assert.True(File.Exists(world), $"no world database at {world}");
        var names = Environment.GetEnvironmentVariable("FL26_COUNTRIES") is { Length: > 0 } list
            ? list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Countries;

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        foreach (var n in names) File.Copy(StructureTests.RepoFile("data", "structures", n + ".json"), Path.Combine(structures, n + ".json"));
        File.Copy(StructureTests.RepoFile("data", "structures", "calendar.json"), Path.Combine(structures, "calendar.json"));
        var bodies = Path.Combine(structures, "confederations");
        Directory.CreateDirectory(bodies);
        foreach (var (folder, body) in new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll())
            BodyStore.Save(Path.Combine(bodies, Path.GetFileName(folder)), body);
        var country = StructureStore.Load(Path.Combine(structures, at + ".json"));

        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }
        using var db = WorldDb.Open(copy);
        var c = db.Connection;
        // FL26_ADD: additions files (by country file name) to accept in full first, as the
        // Additions screen would
        foreach (var add in (Environment.GetEnvironmentVariable("FL26_ADD") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var file = FootballLifeModing.Import.Additions.AdditionsFile.Load(StructureTests.RepoFile("data", "additions", add + ".json"));
            var plan = FootballLifeModing.Import.Additions.AdditionsImporter.Plan(db, file);
            FootballLifeModing.Import.Additions.AdditionsImporter.Apply(db, file,
                plan.Clubs.Select(x => x.Key).Concat(plan.Players.Select(x => x.Key)).ToList());
        }
        // FL26_RESPREAD: spread the accepted group-only players of every additions file first, as
        // the Additions screen does when it loads
        var respread = new StringBuilder();
        if (Environment.GetEnvironmentVariable("FL26_RESPREAD") is { Length: > 0 })
            foreach (var path in Directory.GetFiles(StructureTests.RepoFile("data", "additions"), "*.json").Order())
                if (FootballLifeModing.Import.Additions.AdditionsImporter.Respread(db, FootballLifeModing.Import.Additions.AdditionsFile.Load(path)) is > 0 and var n)
                    respread.Append($"{Path.GetFileNameWithoutExtension(path)} {n}, ");
        var game = new CareerGame(db, structures);
        var top = country.Leagues.OrderBy(l => l.Level).First();
        var club = c.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id
            WHERE co.source_name IN @sources AND c.kind = 0 AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = c.id)
            ORDER BY c.id LIMIT 1
            """, new { sources = top.Source });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var info = game.Start("Real", club, seed: 7);
        var r = new StringBuilder();
        if (respread.Length > 0) r.AppendLine($"-- respread: {respread}");
        r.AppendLine($"== {at}: {info.Club}, career begins {info.Date} (managing: {info.Managing}), season {info.Season}, Start took {clock.Elapsed.TotalSeconds:0}s");

        // FL26_UNTIL: play on to this day first (simulating the career's own matches), to see the
        // competitions that are entered after the first day
        if (Environment.GetEnvironmentVariable("FL26_UNTIL") is { Length: > 0 } until && DateOnly.Parse(until) > DateOnly.Parse(info.Date))
        {
            for (var i = 0; i < 2000; i++)
            {
                var step = game.Continue();
                if (step.Stopped == "match" && game.NextToPlay(club) is { } f) game.Simulate(f);
                if (DateOnly.Parse(step.Date) >= DateOnly.Parse(until)) break;
            }
            r.AppendLine($"-- played on to {until}");
            // the first editions that name their real clubs: how many of the named are in
            foreach (var (folder, body) in new BodyStore(bodies).LoadAll())
            foreach (var comp in body.Competitions.Where(x => x.Kind == "club"))
            {
                var named = comp.Entry.Rows.Where(x => x.Clubs is { Count: > 0 }).ToList();
                if (named.Count == 0) continue;
                var edition = named[0].Edition!.Value;
                var inNames = c.Query<string>("SELECT cl.name FROM career_cont_entry e JOIN club cl ON cl.id = e.club_id WHERE e.competition = @id AND e.edition = @edition",
                    new { id = comp.Id, edition }).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var all = named.SelectMany(x => x.Clubs!).ToList();
                var notIn = all.Where(n => !inNames.Contains(n.Trim())).ToList();
                r.AppendLine($"{comp.Id,-14} {edition}: {all.Count} named, {all.Count - notIn.Count} in, {inNames.Count} entered in all; not in: {string.Join(", ", notIn.Take(30))}");
            }
        }

        // FL26_SQUADS: the positions of these countries' clubs (by nation code), to see a spread
        foreach (var code in (Environment.GetEnvironmentVariable("FL26_SQUADS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            foreach (var row in c.Query<(string Club, string Positions)>("""
                         SELECT cl.name, group_concat(p.registered_position) FROM club cl JOIN nation n ON n.id = cl.nation_id
                         JOIN player p ON p.club_id = cl.id WHERE n.code = @code AND cl.kind = 0 GROUP BY cl.id ORDER BY cl.name
                         """, new { code }))
                r.AppendLine($"{row.Club,-26} " + string.Join(" ", row.Positions.Split(',').Select(x => Schemas.Positions[int.Parse(x)])
                    .GroupBy(x => x).OrderBy(g => Array.IndexOf(Schemas.Positions, g.Key)).Select(g => $"{g.Key}:{g.Count()}")));

        // the leagues: what was played before the career's first day, and what is to come
        r.AppendLine("-- leagues (top flight): matches before the first day, played of them, first and last date");
        foreach (var n in names)
        {
            var file = StructureStore.Load(Path.Combine(structures, n + ".json"));
            if (file.Leagues.Count == 0 || game.WorldLeagueOf(file.Leagues.OrderBy(x => x.Level).First().Id) is not { } l) continue;
            var x = c.QuerySingle<(long All, long Before, long Played, string? From, string? To)>("""
                SELECT count(*), sum(date < @day), sum(home_goals IS NOT NULL), min(date), max(date) FROM fixture
                WHERE competition_id = @id
                """, new { id = l.CompetitionId, day = info.Date });
            var final = c.Query<string>("""
                SELECT cl.name FROM career_league_final f JOIN club cl ON cl.id = f.club_id
                WHERE f.competition_id = @id AND f.season = @s ORDER BY f.position LIMIT 3
                """, new { id = l.CompetitionId, s = 2025 }).ToList();
            r.AppendLine($"{n,-14} {x.All,4} matches, {x.Before,4} before, {x.Played,4} played, {x.From}..{x.To}; season before (real) top 3: {string.Join(", ", final)}");
        }

        // the confederations' and FIFA's competitions: every edition the world has touched
        r.AppendLine("-- continental and national competitions touched: edition, entries, matches, played, last date played, winner");
        foreach (var row in c.Query<(string Competition, long Edition, long Entries, long Matches, long Played, string? Last, string? Won)>("""
                     SELECT e.competition, e.edition, count(DISTINCT e.club_id),
                            (SELECT count(*) FROM career_cont_match m WHERE m.competition = e.competition AND m.edition = e.edition),
                            (SELECT count(*) FROM career_cont_match m WHERE m.competition = e.competition AND m.edition = e.edition AND m.home_goals IS NOT NULL),
                            (SELECT max(date) FROM career_cont_match m WHERE m.competition = e.competition AND m.edition = e.edition AND m.home_goals IS NOT NULL),
                            (SELECT cl.name FROM career_cont_won w JOIN club cl ON cl.id = w.club_id WHERE w.competition = e.competition AND w.edition = e.edition)
                     FROM career_cont_entry e GROUP BY e.competition, e.edition ORDER BY e.edition, e.competition
                     """))
            r.AppendLine($"{row.Competition,-18} {row.Edition} {row.Entries,4} in, {row.Matches,4} matches, {row.Played,4} played, last {row.Last ?? "-"}, won by {row.Won ?? "-"}");

        r.AppendLine("-- real winners recorded before the career (edition 2025)");
        foreach (var row in c.Query<(string Competition, long Edition, string Club)>("""
                     SELECT w.competition, w.edition, cl.name FROM career_cont_won w JOIN club cl ON cl.id = w.club_id
                     WHERE w.edition = 2025 ORDER BY w.competition
                     """))
            r.AppendLine($"{row.Competition,-18} {row.Edition} {row.Club}");

        // the domestic cups and play-offs: drawn and played before the first day
        r.AppendLine("-- domestic cups and play-offs: season, ties, played, first..last date");
        foreach (var row in c.Query<(long Season, string Cup, long Ties, long Played, string From, string To)>("""
                     SELECT season, cup, count(*), sum(winner_club_id IS NOT NULL), min(date), max(date) FROM career_cup_tie
                     GROUP BY season, cup ORDER BY season, cup
                     """))
            r.AppendLine($"{row.Season} {row.Cup,-22} {row.Ties,3} ties, {row.Played,3} decided, {row.From}..{row.To}");

        // the World Cup's field
        var wc = c.Query<string>("""
            SELECT n.code FROM career_cont_entry e JOIN club cl ON cl.id = e.club_id JOIN nation n ON n.id = cl.nation_id
            WHERE e.competition = 'wc' AND e.edition = 2026 AND e.stage = 'wc-gs' ORDER BY n.code
            """).ToList();
        r.AppendLine($"-- World Cup 2026 group stage: {wc.Count} teams: {string.Join(" ", wc)}");
        File.AppendAllText(reportPath, r.ToString() + "\n");
    }

    static string DefaultDatabase()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var now = Path.Combine(data, "FL26Database");
        var old = Path.Combine(data, "FL26CareerMode");
        return Path.Combine(Directory.Exists(now) ? now : old, "world.fl26db");
    }
}
