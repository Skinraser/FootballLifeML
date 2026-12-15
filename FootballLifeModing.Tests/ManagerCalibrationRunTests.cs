using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// The world's dugouts over time (docs/manager-standing.md, step 10): a copy of a save played on
/// for so many months, and how long spells lasted, why they ended, how many national jobs opened
/// on one day, and the age of the world's managers. Skipped unless asked for:
///   FL26_CAL_SAVE=path.fl26db FL26_CAL_MONTHS=24 FL26_CAL_OUT=report.txt dotnet test --filter ManagerCalibrationRunTests
/// </summary>
public class ManagerCalibrationRunTests
{
    [Fact]
    public void The_world_s_dugouts_change_at_a_football_pace()
    {
        if (Environment.GetEnvironmentVariable("FL26_CAL_SAVE") is not { Length: > 0 } save) return;
        var months = int.TryParse(Environment.GetEnvironmentVariable("FL26_CAL_MONTHS"), out var n) ? n : 24;
        var output = Environment.GetEnvironmentVariable("FL26_CAL_OUT") is { Length: > 0 } o ? o : "/tmp/manager-calibration.txt";

        using var tmp = new TempDir();
        var copy = Path.Combine(tmp.Path, "cal.fl26db");
        using (var src = new SqliteConnection($"Data Source={save};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }
        var structures = Path.Combine(Path.GetDirectoryName(save)!, Path.GetFileNameWithoutExtension(save) + ".structures");
        using var db = WorldDb.Open(copy);
        var game = new CareerGame(db, Directory.Exists(structures) ? structures : null);
        var from = DateOnly.Parse(game.Info().Date);
        var until = from.AddMonths(months).ToString("yyyy-MM-dd");
        var report = new StringBuilder($"From {from:yyyy-MM-dd} for {months} months\n");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var ages = new List<string>();
        for (var i = 0; i < 2000 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
        {
            if (game.Info().SeasonOver) { game.NextSeason(); continue; }
            var day = DateOnly.Parse(game.Info().Date);
            var to = day.AddDays(30).ToString("yyyy-MM-dd");
            game.SimulateTo(string.CompareOrdinal(to, until) < 0 ? to : until);
            if (DateOnly.Parse(game.Info().Date) == day) game.SimulateTo(day.AddDays(1).ToString("yyyy-MM-dd"));
            var now = DateOnly.Parse(game.Info().Date);
            if (now.Month != day.Month && now.Month is 1 or 7)
                ages.Add($"{now:yyyy-MM}: average age {db.Connection.ExecuteScalar<double>(
                    "SELECT avg(@y - born) FROM career_manager WHERE status = 'work'", new { y = now.Year }):0.0}");
        }
        var start = from.ToString("yyyy-MM-dd");
        var ended = db.Connection.Query<(long Kind, string Started, string Ended, string? How, string? Why)>("""
            SELECT k.kind, s.started, s.ended, s.how, s.why FROM career_manager_spell s JOIN club k ON k.id = s.club_id
            WHERE s.ended >= @start
            """, new { start }).ToList();
        foreach (var (label, kind) in new[] { ("Clubs", 0L), ("Countries", (long)FootballLifeModing.Domain.Schema.Schemas.ClubKindNation) })
        {
            var these = ended.Where(e => (kind == 0) == (e.Kind != FootballLifeModing.Domain.Schema.Schemas.ClubKindNation)).ToList();
            if (these.Count == 0) continue;
            var years = these.Select(e => (DateOnly.Parse(e.Ended).DayNumber - DateOnly.Parse(e.Started).DayNumber) / 365.25).ToList();
            report.Append($"\n{label}: {these.Count} spells ended, average {years.Average():0.0} years, median {years.OrderBy(x => x).ElementAt(years.Count / 2):0.0}\n");
            foreach (var g in these.GroupBy(e => Reason(e.How, e.Why)).OrderByDescending(g => g.Count()))
                report.Append($"  {g.Key,-22} {g.Count(),5}  {100.0 * g.Count() / these.Count,5:0.0}%\n");
        }
        var opened = db.Connection.Query<(string Date, long Count)>("""
            SELECT c.date, count(*) FROM career_manager_change c JOIN club k ON k.id = c.club_id
            WHERE k.kind = @nation AND c.date >= @start GROUP BY c.date ORDER BY count(*) DESC LIMIT 5
            """, new { nation = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation, start }).ToList();
        report.Append($"\nNational changes on one day, most: {string.Join(", ", opened.Select(x => $"{x.Date} {x.Count}"))}\n");
        report.Append($"Open now: {db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy WHERE kind = 'nation'")} countries, " +
                      $"{db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy WHERE kind = 'club'")} clubs\n");
        report.Append("\n" + string.Join("\n", ages) + $"\n\nplayed to {game.Info().Date} in {clock.Elapsed:hh\\:mm\\:ss}\n");
        File.WriteAllText(output, report.ToString());
    }

    static string Reason(string? how, string? why) => how switch
    {
        "left" when why?.StartsWith("Left to take over", StringComparison.Ordinal) == true => "moved up",
        "left" when why?.Contains("taking a break", StringComparison.Ordinal) == true => "stepped away",
        "left" when why?.Contains("bigger job", StringComparison.Ordinal) == true => "outgrown",
        "left" when why == "Replaced" => "replaced",
        "not renewed" when why?.Contains("fresh start", StringComparison.Ordinal) == true => "fresh start",
        null => "?",
        var h => h,
    };
}
