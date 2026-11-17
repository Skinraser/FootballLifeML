using System.Reflection;
using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// Real clubs of a league against each other, a few thousand times each, with the duel read as
/// the engine reads it and with its gap capped differently: what a stronger side gets out of a
/// single match. Skipped unless asked for:
///   FL26_MATCHUPS=204,236 FL26_CAPS=4,8,1000 dotnet test --filter MatchupRunTests
/// </summary>
public class MatchupRunTests
{
    [Fact]
    public void Real_sides_play_each_other()
    {
        if (Environment.GetEnvironmentVariable("FL26_MATCHUPS") is not { Length: > 0 } ask) return;
        var codes = ask.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        var caps = (Environment.GetEnvironmentVariable("FL26_CAPS") is { Length: > 0 } c ? c : "4,1000")
            .Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var matches = int.TryParse(Environment.GetEnvironmentVariable("FL26_N"), out var n) ? n : 1000;
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var world = Path.Combine(Directory.Exists(Path.Combine(data, "FL26Database")) ? Path.Combine(data, "FL26Database") : Path.Combine(data, "FL26CareerMode"), "world.fl26db");

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        foreach (var code in codes)
        {
            var file = Directory.EnumerateFiles(StructureTests.RepoFile("data", "structures"), "*.json").First(f => StructureStore.Load(f).Country == code);
            File.Copy(file, Path.Combine(structures, Path.GetFileName(file)));
        }
        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }
        using var db = WorldDb.Open(copy);
        var game = new CareerGame(db, structures);
        var first = db.Connection.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
            WHERE n.game_id = @code ORDER BY c.id LIMIT 1
            """, new { code = codes[0] });
        var start = game.Start("Matchups", first, seed: 7);
        var today = DateOnly.Parse(start.Date);
        var aiSide = typeof(CareerGame).GetMethod("AiSide", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var bestXi = typeof(CareerGame).GetMethod("BestXi", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var report = new StringBuilder();
        // and what a cap does to the football itself, over every match played with it
        var totals = caps.ToDictionary(x => x, _ => (Matches: 0, Goals: 0.0, Shots: 0.0, Xg: 0.0, OnTarget: 0.0));

        foreach (var code in codes)
        {
            var structure = StructureStore.Load(Directory.EnumerateFiles(structures, "*.json").First(f => StructureStore.Load(f).Country == code));
            var league = game.WorldLeagueOf(structure.Leagues.OrderBy(l => l.Level).First().Id) ?? throw new InvalidOperationException("no league");
            // every club of the league by what it fields, strongest first
            var clubs = db.Connection.Query<(long Id, string Name)>("SELECT id, name FROM club WHERE competition_id = @id", new { id = league.CompetitionId })
                .Select(x => (x.Id, x.Name, Squad: game.Squad(x.Id, today)))
                .Select(x => (x.Id, x.Name, x.Squad, Strength: ((Lineup)bestXi.Invoke(game, [x.Id, x.Squad])!).Strength))
                .OrderByDescending(x => x.Strength).ToList();
            var pairs = new[] { (0, 1), (0, 3), (0, clubs.Count / 2), (0, clubs.Count - 1), (2, clubs.Count / 2), (clubs.Count / 2, clubs.Count - 1) };
            report.Append($"\n{league.Name}: {string.Join(", ", clubs.Select(x => $"{x.Name} {x.Strength:0.0}"))}\n");
            report.Append($"  {"home",-26} {"away",-26} {"gap",5}  " + string.Join("  ", caps.Select(cap => $"cap {cap,-5}  W/D/L     goals")) + "\n");
            foreach (var (h, a) in pairs.Concat(pairs.Select(p => (p.Item2, p.Item1))))
            {
                var home = clubs[h];
                var away = clubs[a];
                var line = new StringBuilder($"  {home.Name,-26} {away.Name,-26} {home.Strength - away.Strength,5:+0.0;-0.0}  ");
                foreach (var cap in caps)
                {
                    var was = MatchEngine.DuelCap;
                    MatchEngine.DuelCap = cap;
                    try
                    {
                        var sh = (Side)aiSide.Invoke(game, [home.Id, home.Squad])!;
                        var sa = (Side)aiSide.Invoke(game, [away.Id, away.Squad])!;
                        int w = 0, d = 0, l = 0, gf = 0, ga = 0;
                        for (var i = 0; i < matches; i++)
                        {
                            var r = MatchSim.Play(sh, sa, new Random(i * 7919 + h * 31 + a));
                            gf += r.HomeGoals; ga += r.AwayGoals;
                            var t = totals[cap];
                            totals[cap] = (t.Matches + 1, t.Goals + r.HomeGoals + r.AwayGoals, t.Shots + r.Stats!.HomeShots + r.Stats.AwayShots,
                                           t.Xg + r.Stats.HomeXg + r.Stats.AwayXg, t.OnTarget + r.Stats.HomeOnTarget + r.Stats.AwayOnTarget);
                            if (r.HomeGoals > r.AwayGoals) w++; else if (r.HomeGoals == r.AwayGoals) d++; else l++;
                        }
                        line.Append($"           {100 * w / matches,2}/{100 * d / matches,2}/{100 * l / matches,2}  {(double)gf / matches,4:0.0}-{(double)ga / matches,3:0.0}  ");
                    }
                    finally { MatchEngine.DuelCap = was; }
                }
                report.Append(line).Append('\n');
            }
        }
        report.Append("\nper match, every pairing together\n");
        foreach (var (cap, t) in totals)
            report.Append($"  cap {cap,-6} goals {t.Goals / t.Matches:0.00}, shots {t.Shots / t.Matches:0.0}, on target {t.OnTarget / t.Matches:0.0}, "
                        + $"xG {t.Xg / t.Matches:0.00}, goals per xG {t.Goals / t.Xg:0.00}\n");
        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } rp ? rp : "/tmp/matchups.txt";
        File.WriteAllText(path, report.ToString());
    }
}
