using System.Reflection;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;
using Xunit.Abstractions;

namespace FootballLifeModing.Tests;

/// <summary>
/// The match engine against real football, played by the squads that actually play it: the clubs
/// of three top leagues out of the world database, each against the clubs around it in strength,
/// home and away. Synthetic sides of identical players say nothing about this — real players'
/// abilities spread twenty points either side of their level, and the duels are won and lost in
/// that spread — so the goals and shots a league produces are measured here. Skipped where there is
/// no world database (the apps' own, or FL26_WORLD).
/// </summary>
public class RealSquadCalibrationTests(ITestOutputHelper output)
{
    [Fact]
    public void Real_squads_play_like_a_top_league()
    {
        var world = Environment.GetEnvironmentVariable("FL26_WORLD") is { Length: > 0 } w ? w : DefaultDatabase();
        if (!File.Exists(world)) return;

        int[] codes = [204, 236, 215]; // England, Spain, Italy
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
        var today = DateOnly.Parse(game.Start("Calibration", first, seed: 7).Date);
        var aiSide = typeof(CareerGame).GetMethod("AiSide", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var bestXi = typeof(CareerGame).GetMethod("BestXi", BindingFlags.NonPublic | BindingFlags.Instance)!;

        double matches = 0, goals = 0, shots = 0, xg = 0, homeWins = 0, draws = 0;
        foreach (var code in codes)
        {
            var structure = StructureStore.Load(Directory.EnumerateFiles(structures, "*.json").First(f => StructureStore.Load(f).Country == code));
            var league = game.WorldLeagueOf(structure.Leagues.OrderBy(l => l.Level).First().Id)!;
            var sides = db.Connection.Query<long>("SELECT id FROM club WHERE competition_id = @id", new { id = league.CompetitionId })
                .Select(id => (Id: id, Squad: game.Squad(id, today)))
                .Select(x => (x.Id, Side: (Side)aiSide.Invoke(game, [x.Id, x.Squad])!,
                              Strength: ((Lineup)bestXi.Invoke(game, [x.Id, x.Squad])!).Strength))
                .OrderByDescending(x => x.Strength).ToList();
            // each club against the three below it in strength, home and away: the matches a league
            // is mostly made of, from top-of-the-table games to relegation six-pointers
            for (var i = 0; i < sides.Count; i++)
                for (var j = i + 1; j <= Math.Min(i + 3, sides.Count - 1); j++)
                    foreach (var (home, away) in new[] { (sides[i], sides[j]), (sides[j], sides[i]) })
                        for (var k = 0; k < 4; k++)
                        {
                            var r = MatchSim.Play(home.Side, away.Side, new Random((int)(home.Id * 7919 + away.Id * 31 + k)));
                            matches++;
                            goals += r.HomeGoals + r.AwayGoals;
                            shots += r.Stats!.HomeShots + r.Stats.AwayShots;
                            xg += r.Stats.HomeXg + r.Stats.AwayXg;
                            homeWins += r.HomeGoals > r.AwayGoals ? 1 : 0;
                            draws += r.HomeGoals == r.AwayGoals ? 1 : 0;
                        }
        }
        output.WriteLine($"{matches} matches: goals {goals / matches:0.00}, shots {shots / matches:0.0}, xG {xg / matches:0.00}, "
                       + $"goals per xG {goals / xg:0.00}, home wins {homeWins / matches:P0}, draws {draws / matches:P0}");
        // a top league: 2.6–3.0 goals a match, 25–27 shots, goals close to xG, home wins about 44%
        Assert.InRange(goals / matches, 2.5, 3.2);
        Assert.InRange(shots / matches, 23, 29);
        Assert.InRange(goals / xg, 0.8, 1.1);
        Assert.InRange(homeWins / matches, 0.38, 0.52);
        Assert.InRange(draws / matches, 0.18, 0.32);
    }

    static string DefaultDatabase()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var now = Path.Combine(data, "FL26Database");
        var old = Path.Combine(data, "FL26CareerMode");
        return Path.Combine(Directory.Exists(now) ? now : old, "world.fl26db");
    }
}
