using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// The facilities calibration run (docs/facilities-plan.md, "Calibration"): several countries
/// played together for several seasons, and each season the things facilities move, measured the
/// same way with or without them, so a run on the build before facilities is the baseline.
/// Skipped unless asked for:
///   FL26_FAC=204,236,210,215,208 FL26_SEASONS=10 dotnet test --filter FacilitiesRunTests
/// FL26_WORLD names another database, FL26_REPORT where the report goes, FL26_SEED the seed.
/// </summary>
public class FacilitiesRunTests
{
    [Fact]
    public void Facilities_over_seasons()
    {
        if (Environment.GetEnvironmentVariable("FL26_FAC") is not { Length: > 0 } ask) return;
        var codes = ask.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        var seasons = int.TryParse(Environment.GetEnvironmentVariable("FL26_SEASONS"), out var n) ? Math.Max(0, n) : 10;
        var world = Environment.GetEnvironmentVariable("FL26_WORLD") is { Length: > 0 } w ? w : DefaultDatabase();
        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } rp ? rp : "/tmp/facilities-run.txt";
        Assert.True(File.Exists(world), $"no world database at {world}");

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        var files = codes.Select(StructureFileOf).ToList();
        foreach (var f in files) File.Copy(f, Path.Combine(structures, Path.GetFileName(f)));
        var bodies = Path.Combine(structures, "confederations");
        Directory.CreateDirectory(bodies);
        foreach (var (folder, body) in new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll())
            BodyStore.Save(Path.Combine(bodies, Path.GetFileName(folder)), body);
        var countries = files.Select(StructureStore.Load).ToList();

        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }
        using var db = WorldDb.Open(copy);
        var conn = db.Connection;
        var game = new CareerGame(db, structures);
        var club = conn.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
            WHERE n.game_id = @code ORDER BY c.id LIMIT 1
            """, new { code = codes[0] });
        var start = game.Start("Facilities", club, seed: int.TryParse(Environment.GetEnvironmentVariable("FL26_SEED"), out var seed) ? seed : 7);
        // FL26_KEEP: a copy of the career on its first day, to look at every club's start levels
        if (Environment.GetEnvironmentVariable("FL26_KEEP") is { Length: > 0 } keep)
        {
            File.Delete(keep);
            conn.Execute("VACUUM INTO @keep", new { keep });
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = new StringBuilder($"{string.Join(", ", countries.Select(c => c.Name))}: {seasons} seasons from {start.Date}, seed {seed}\n");
        report.Append("(growth: mean level change over the season of players 17-23 / all, still at a club in these countries;\n"
                    + " injuries: match injuries a club-season; fitness: squads' mean, sampled monthly Aug-May;\n"
                    + " home: share of fee or free signings into these countries' clubs from a club of the same country;\n"
                    + " skills: skills a player at the 50 strongest clubs)\n\n");
        report.Append($"{"season",-9}{"growth<=23",11}{"all",7}{"injuries",10}{"fitness",9}{"home",7}{"skills",8}   levels (training/medical/youth: median, top-50 min-max, world mean)\n");
        File.WriteAllText(path, report.ToString());

        // every club of the countries played: their nations, as the world database names them
        var nations = conn.Query<long>("SELECT id FROM nation WHERE game_id IN @codes", new { codes }).ToArray();
        long[] Clubs() => conn.Query<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.nation_id IN @nations
            """, new { nations }).ToArray();
        var skillColumns = conn.Query<string>("SELECT name FROM pragma_table_info('player') WHERE name LIKE 'skill\\_%' ESCAPE '\\'").ToList();
        var hasLevels = conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'club_facility'") > 0;

        Dictionary<long, (long Level, double Age)> Levels(string day) => conn.Query<(long Id, long Level, string Birth)>("""
                SELECT p.id, p.level, p.birth_date FROM player p WHERE p.club_id IN @clubs
                """, new { clubs = Clubs() })
            .ToDictionary(r => r.Id, r => (r.Level, (DateOnly.Parse(day).DayNumber - DateOnly.Parse(r.Birth).DayNumber) / 365.25));

        for (var season = 0; season < seasons; season++)
        {
            var year = DateOnly.Parse(start.Date).Year + season;
            var from = $"{year}-07-01";
            var until = $"{year + 1}-07-01";
            var before = Levels(game.Info().Date);
            var fitness = new List<double>();
            var next = DateOnly.Parse(from).AddMonths(1).AddDays(14);
            for (var i = 0; i < 600 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
            {
                if (game.Info().SeasonOver) { game.NextSeason(); continue; }
                var to = string.CompareOrdinal(next.ToString("yyyy-MM-dd"), until) < 0 ? next.ToString("yyyy-MM-dd") : until;
                if (string.CompareOrdinal(game.Info().Date, to) < 0) game.SimulateTo(to);
                if (string.CompareOrdinal(game.Info().Date, next.ToString("yyyy-MM-dd")) >= 0)
                {
                    if (next.Month is >= 8 or <= 5)
                        fitness.Add(conn.ExecuteScalar<double?>("""
                            SELECT avg(s.fitness) FROM player_state s JOIN player p ON p.id = s.player_id WHERE p.club_id IN @clubs
                            """, new { clubs = Clubs() }) ?? 0);
                    next = next.AddMonths(1);
                }
            }
            var after = Levels(game.Info().Date);
            var both = before.Where(b => after.ContainsKey(b.Key)).Select(b => (Gain: after[b.Key].Level - b.Value.Level, b.Value.Age)).ToList();
            var young = both.Where(x => x.Age is >= 17 and < 24).Select(x => (double)x.Gain).DefaultIfEmpty(0).Average();
            var all = both.Select(x => (double)x.Gain).DefaultIfEmpty(0).Average();

            var clubs = Clubs();
            var injuries = conn.ExecuteScalar<long>("""
                SELECT count(*) FROM player_match mp JOIN fixture f ON f.id = mp.fixture_id
                WHERE mp.injured = 1 AND f.date >= @from AND f.date < @until AND mp.club_id IN @clubs
                """, new { from, until, clubs }) / (double)Math.Max(1, clubs.Length);
            var (home, moves) = conn.QuerySingle<(long Home, long Moves)>("""
                SELECT coalesce(sum(CASE WHEN fc.nation_id = tc.nation_id THEN 1 ELSE 0 END), 0), count(*)
                FROM transfer t JOIN club tc ON tc.id = t.to_club_id JOIN club fc ON fc.id = t.from_club_id
                WHERE t.date >= @from AND t.date < @until AND t.to_club_id IN @clubs
                """, new { from, until, clubs });
            // the fifty strongest clubs by their best eleven
            var top = conn.Query<(long Club, long Level)>("SELECT club_id, level FROM player WHERE club_id IN @clubs", new { clubs })
                .GroupBy(r => r.Club).Select(g => (Club: g.Key, Eleven: g.OrderByDescending(r => r.Level).Take(11).Average(r => (double)r.Level)))
                .OrderByDescending(x => x.Eleven).Take(50).Select(x => x.Club).ToArray();
            var skills = skillColumns.Count == 0 ? 0 : conn.ExecuteScalar<double>(
                $"SELECT avg({string.Join(" + ", skillColumns.Select(c => $"coalesce({c}, 0)"))}) FROM player WHERE club_id IN @top", new { top });

            var levels = "";
            if (hasLevels)
            {
                var rows = conn.Query<(long Club, string Kind, long Level)>("SELECT club_id, kind, level FROM club_facility").ToList();
                foreach (var kind in new[] { "training", "medical", "youth" })
                {
                    var here = rows.Where(r => r.Kind == kind && clubs.Contains(r.Club)).Select(r => r.Level).OrderBy(x => x).ToList();
                    var best = rows.Where(r => r.Kind == kind && top.Contains(r.Club)).Select(r => r.Level).ToList();
                    var everywhere = rows.Where(r => r.Kind == kind).Select(r => (double)r.Level).DefaultIfEmpty(0).Average();
                    if (here.Count == 0) continue;
                    levels += $"  {kind[0]} {here[here.Count / 2]} {best.DefaultIfEmpty(0).Min()}-{best.DefaultIfEmpty(0).Max()} {everywhere:0.00}";
                }
            }
            var line = $"{year}/{(year + 1) % 100:00}  {young,10:+0.00;-0.00}{all,7:+0.00;-0.00}{injuries,10:0.0}{fitness.DefaultIfEmpty(0).Average(),9:0.0}"
                     + $"{(moves == 0 ? 0 : home * 100.0 / moves),6:0}%{skills,8:0.00}  {levels}   ({clock.Elapsed:hh\\:mm\\:ss})\n";
            report.Append(line);
            File.WriteAllText(path, report.ToString());
        }
    }

    static string StructureFileOf(int code)
    {
        var dir = StructureTests.RepoFile("data", "structures");
        var file = Directory.EnumerateFiles(dir, "*.json").FirstOrDefault(f => StructureStore.Load(f).Country == code);
        Assert.True(file != null, $"no structure file has country {code}");
        return file!;
    }

    static string DefaultDatabase()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var now = Path.Combine(data, "FL26Database");
        var old = Path.Combine(data, "FL26CareerMode");
        return Path.Combine(Directory.Exists(now) ? now : old, "world.fl26db");
    }
}
