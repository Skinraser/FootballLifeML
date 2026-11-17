using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// What the real clubs of a league make of their squads (Sim/SquadPlan.cs): how many starters,
/// cover, prospects and surplus each holds, and whose contract runs out next summer — the men the
/// renewals and the transfer list will be about. Skipped unless asked for:
///   FL26_PLAN=204,236 dotnet test --filter SquadPlanRunTests
/// FL26_CLUBS is how many of each league's strongest to show (6), FL26_REPORT where to write it.
/// </summary>
public class SquadPlanRunTests
{
    [Fact]
    public void The_real_clubs_plan_their_squads()
    {
        if (Environment.GetEnvironmentVariable("FL26_PLAN") is not { Length: > 0 } ask) return;
        var codes = ask.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        var shown = int.TryParse(Environment.GetEnvironmentVariable("FL26_CLUBS"), out var n) ? n : 6;
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var world = Path.Combine(Directory.Exists(Path.Combine(data, "FL26Database")) ? Path.Combine(data, "FL26Database") : Path.Combine(data, "FL26CareerMode"), "world.fl26db");

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        var countries = codes.Select(code =>
        {
            var file = Directory.EnumerateFiles(StructureTests.RepoFile("data", "structures"), "*.json").First(f => StructureStore.Load(f).Country == code);
            File.Copy(file, Path.Combine(structures, Path.GetFileName(file)));
            return StructureStore.Load(file);
        }).ToList();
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
        var today = DateOnly.Parse(game.Start("Plan", first, seed: 7).Date);
        var summer = new DateOnly(today.Year + 1, 6, 30).ToString("yyyy-MM-dd");
        var report = new StringBuilder($"squad plans on {today}; contracts ending by {summer}\n");

        foreach (var country in countries)
        {
            var league = game.WorldLeagueOf(country.Leagues.OrderBy(l => l.Level).First().Id)!;
            var clubs = db.Connection.Query<(long Id, string Name)>("SELECT id, name FROM club WHERE competition_id = @id", new { id = league.CompetitionId })
                .Select(c => (c.Id, c.Name, Squad: game.Squad(c.Id, today)))
                .OrderByDescending(c => c.Squad.OrderByDescending(p => p.Level).Take(11).Select(p => (double)p.Level).DefaultIfEmpty(0).Average())
                .ToList();
            var totals = new Dictionary<SquadRole, int>();
            report.Append($"\n{league.Name}\n");
            foreach (var (club, i) in clubs.Select((c, i) => (c, i)))
            {
                var plan = game.PlanOf(club.Id, today);
                foreach (var r in plan.Values) totals[r] = totals.GetValueOrDefault(r) + 1;
                if (i >= shown) continue;
                var count = Enum.GetValues<SquadRole>().ToDictionary(r => r, r => plan.Values.Count(x => x == r));
                report.Append($"\n  {club.Name}: {club.Squad.Count} seniors — {count[SquadRole.Starter]} starters, {count[SquadRole.Cover]} cover, "
                            + $"{count[SquadRole.Prospect]} prospects, {count[SquadRole.Surplus]} surplus\n");
                var surplus = club.Squad.Where(p => plan[p.Id] == SquadRole.Surplus).OrderByDescending(p => p.Level).ToList();
                var ceilings = db.Connection.Query<(long Id, long Potential)>(
                        "SELECT g.player_id, g.potential FROM player_growth g JOIN player p ON p.id = g.player_id WHERE p.club_id = @club", new { club = club.Id })
                    .ToDictionary(x => x.Id, x => x.Potential);
                var plain = club.Squad.Select(p => p with { Available = true, Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList();
                report.Append($"    eleven {Selection.BestEleven(Formations.ByName(game.ShapeOf(club.Id)), plain).Strength:0.0}\n");
                if (surplus.Count > 0)
                    report.Append($"    surplus: {string.Join(", ", surplus.Take(12).Select(p => $"{p.Name} {p.Level} ({p.Age}, ceiling {(ceilings.TryGetValue(p.Id, out var c) ? c.ToString() : "-")})"))}"
                                + $"{(surplus.Count > 12 ? $" and {surplus.Count - 12} more" : "")}\n");
                var ending = db.Connection.Query<(long Id, string Status, string Ends)>(
                    "SELECT player_id, status, ends FROM contract WHERE club_id = @club AND ends <= @summer", new { club = club.Id, summer }).ToList();
                foreach (var e in ending.Select(e => (e, p: club.Squad.FirstOrDefault(p => p.Id == e.Id))).Where(x => x.p != null).OrderByDescending(x => x.p!.Level))
                    report.Append($"    ends {e.e.Ends}: {e.p!.Name} {e.p.Level} ({e.p.Age}), was '{e.e.Status}', now {plan[e.p.Id]}\n");
            }
            report.Append($"\n  every club of the league: {string.Join(", ", totals.OrderBy(t => t.Key).Select(t => $"{t.Value} {t.Key}"))}\n");
        }
        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } rp ? rp : "/tmp/squad-plans.txt";
        File.WriteAllText(path, report.ToString());
    }
}
