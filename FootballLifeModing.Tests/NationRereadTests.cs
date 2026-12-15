using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The national jobs a save opened under the old four-year rule, read again under the new endings
/// (docs/manager-standing.md, step 11): for each country open on a day, the man who left, what the
/// association held against him, his years, and whether the new rules would have let him go.
/// Reads a copy only; skipped unless asked for:
///   FL26_REREAD_SAVE=copy.fl26db FL26_REREAD_DAY=2031-11-15 FL26_REREAD_OUT=report.txt dotnet test --filter NationRereadTests
/// </summary>
public class NationRereadTests
{
    [Fact]
    public void The_old_rule_s_national_vacancies_are_read_again()
    {
        if (Environment.GetEnvironmentVariable("FL26_REREAD_SAVE") is not { Length: > 0 } save) return;
        var day = DateOnly.Parse(Environment.GetEnvironmentVariable("FL26_REREAD_DAY") ?? "2031-11-15");
        var output = Environment.GetEnvironmentVariable("FL26_REREAD_OUT") ?? "/tmp/nation-reread.txt";
        using var db = WorldDb.Open(save);
        var structures = Path.Combine(Path.GetDirectoryName(save)!, Path.GetFileNameWithoutExtension(save) + ".structures");
        var game = new CareerGame(db, Directory.Exists(structures) ? structures : null);
        var c = game.Require();
        var verdicts = game.NationVerdicts(day, c).ToDictionary(v => v.Team, v => v.Total);
        var report = new StringBuilder();
        var open = db.Connection.Query<(long Team, string Name, string Reason)>("""
            SELECT v.club_id, k.name, v.reason FROM career_vacancy v JOIN club k ON k.id = v.club_id
            WHERE v.kind = 'nation' AND v.opened = @day ORDER BY k.name
            """, new { day = day.ToString("yyyy-MM-dd") }).ToList();
        foreach (var (team, name, reason) in open)
        {
            var spell = db.Connection.QueryFirstOrDefault<(long Id, long Manager, string Started)>("""
                SELECT id, manager_id, started FROM career_manager_spell WHERE club_id = @team AND ended = @day ORDER BY id DESC LIMIT 1
                """, new { team, day = day.ToString("yyyy-MM-dd") });
            if (spell.Id == 0) { report.AppendLine($"{name}: no spell ended that day"); continue; }
            var man = game.ManagerById(spell.Manager)!;
            var held = verdicts.GetValueOrDefault(team);
            var from = DateOnly.Parse(spell.Started);
            var years = (day.DayNumber - from.DayNumber) / 365.25;
            var patience = game.NationPatience(c, team);
            var temper = game.FreshStartYears(c, team, "nation");
            var something = game.SomethingIn(team, "nation", spell.Started, day);
            var runOut = CareerGame.LetsItRunOut(held, patience);
            var fresh = !something && years >= temper;
            var steps = CareerGame.StepsAway(c, man with { ClubId = team, Status = "work" }, years, day);
            var verdict = runOut ? "goes: held against him" : fresh ? "goes: fresh start" : steps ? "goes: steps away" : "STAYS";
            report.AppendLine($"{name}|{spell.Manager}|{man.Name}|{man.Status}|{man.ClubId}|{verdict}|held {held:0.00} of patience {patience:0.00}, " +
                              $"{years:0.0} years (temper {temper}), something in it: {something}, age {man.AgeIn(day.Year)}");
        }
        File.WriteAllText(output, report.ToString());
    }
}
