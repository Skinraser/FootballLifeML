using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// A career played forward to see what the youth model actually does (docs/youth-and-potential.md):
/// who comes through, who is wasted, and what any of it is worth. Skipped unless asked for:
///   FL26_YOUTH=204 FL26_YEARS=4 dotnet test --filter YouthRunTests
/// </summary>
public class YouthRunTests
{
    [Fact]
    public void A_career_brings_players_through()
    {
        if (Environment.GetEnvironmentVariable("FL26_YOUTH") is not { Length: > 0 } ask) return;
        var code = int.Parse(ask);
        var years = int.TryParse(Environment.GetEnvironmentVariable("FL26_YEARS"), out var y) ? Math.Max(1, y) : 4;
        var world = DefaultDatabase();
        Assert.True(File.Exists(world), $"no world database at {world}");

        using var tmp = new TempDir();
        var file = StructureFileOf(code);
        var structure = StructureStore.Load(file);
        var structures = tmp.Sub("structures");
        File.Copy(file, Path.Combine(structures, Path.GetFileName(file)));
        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }

        using var db = WorldDb.Open(copy);
        var game = new CareerGame(db, structures);
        var club = db.Connection.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
            WHERE n.game_id = @code ORDER BY c.id LIMIT 1
            """, new { code });
        var start = game.Start("Youth", club, seed: 7);
        var report = new StringBuilder($"{structure.Name}: {start.Club}, from {start.Date}, {years} seasons\n");

        // where everyone stood on day one, so growth can be read as a change
        var before = db.Connection.Query<(long Id, long Level)>("SELECT id, level FROM player WHERE level > 0")
            .ToDictionary(x => x.Id, x => x.Level);

        for (var season = 0; season < years; season++)
        {
            var until = Later(structure.Season.Ends, season, months: 1);
            for (var i = 0; i < 400 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
            {
                if (game.Info().SeasonOver) { game.NextSeason(); continue; }
                game.SimulateTo(until);
            }
            if (season < years - 1 && game.Info().SeasonOver) game.NextSeason();
        }
        report.Append($"played to {game.Info().Date}\n");

        var rows = db.Connection.Query<(long Id, string Name, long Level, long Potential, string Birth, string? Club, long? Strength)>("""
            SELECT p.id, p.name, p.level, g.potential, p.birth_date, c.name, s.strength
            FROM player_growth g JOIN player p ON p.id = g.player_id
            LEFT JOIN club c ON c.id = p.club_id
            LEFT JOIN career_strength s ON s.club_id = p.club_id
            WHERE g.retired = 0
            """).ToList();
        report.Append($"\n{rows.Count} players have been grown\n");

        var now = DateOnly.Parse(game.Info().Date);
        int Age(string b) => (now.DayNumber - DateOnly.Parse(b).DayNumber) / 365;

        void Band(string title, IEnumerable<(long Id, string Name, long Level, long Potential, string Birth, string? Club, long? Strength)> set)
        {
            var list = set.ToList();
            if (list.Count == 0) { report.Append($"\n{title}: nobody\n"); return; }
            report.Append($"\n{title} ({list.Count})\n");
            foreach (var p in list.Take(15))
                report.Append($"  {p.Name,-28} {Age(p.Birth),3}y  level {p.Level,3} -> can reach {p.Potential,3}"
                            + $"  (was {before.GetValueOrDefault(p.Id),3})  {p.Club}\n");
        }

        Band("the best ceilings in the country", rows.OrderByDescending(r => r.Potential).ThenBy(r => Age(r.Birth)));
        Band("who actually improved most", rows.Where(r => before.ContainsKey(r.Id))
            .OrderByDescending(r => r.Level - before[r.Id]).Where(r => r.Level > before[r.Id]));
        var strengths = rows.Where(r => r.Strength != null).Select(r => r.Strength!.Value).ToList();
        if (strengths.Count > 0)
            report.Append($"\nclub strengths run {strengths.Min()} to {strengths.Max()}, middle {strengths.OrderBy(x => x).ElementAt(strengths.Count / 2)}\n");
        var weak = strengths.Count > 0 ? strengths.OrderBy(x => x).ElementAt(strengths.Count / 3) : 0;
        Band($"prospects at the weaker two thirds of clubs (ceiling 75+, strength under {weak})",
            rows.Where(r => r.Potential >= 75 && Age(r.Birth) <= 23 && r.Strength is { } st && st < weak));

        // the thing the whole model is for: does a club notice a boy with a ceiling and buy him
        var moves = db.Connection.Query<(string Name, long Potential, long Level, string Birth, string From, string To, long Fee)>("""
            SELECT p.name, g.potential, p.level, p.birth_date, f.name, t.name, tr.fee
            FROM transfer tr JOIN player p ON p.id = tr.player_id JOIN player_growth g ON g.player_id = p.id
            LEFT JOIN club f ON f.id = tr.from_club_id JOIN club t ON t.id = tr.to_club_id
            ORDER BY g.potential DESC
            """).ToList();
        report.Append("\nevery transfer, by the age of the man bought\n");
        foreach (var g in moves.GroupBy(m => Age(m.Birth) switch { <= 20 => "20 or under", <= 23 => "21-23", <= 27 => "24-27", _ => "28+" })
                               .OrderBy(g => g.Key))
            report.Append($"  {g.Key,-12} {g.Count(),4}  average fee {(long)g.Average(x => x.Fee),12:N0}\n");
        var young = moves.Where(m => Age(m.Birth) <= 23 && m.Potential - m.Level >= 6).ToList();
        report.Append($"\n{young.Count} young men with a ceiling still above them were bought\n");
        foreach (var m in young.Take(20))
            report.Append($"  {m.Name,-28} {Age(m.Birth),3}y  {m.Level,3} -> {m.Potential,3}  "
                        + $"{m.From,-24} to {m.To,-24} {m.Fee,12:N0}\n");
        report.Append($"\n{moves.Count} transfers in all\n");
        foreach (var m in moves.Take(20))
            report.Append($"  {m.Name,-28} {Age(m.Birth),3}y  {m.Level,3} -> {m.Potential,3}  "
                        + $"{m.From,-24} to {m.To,-24} {m.Fee,12:N0}\n");
        Band("stalled: young, high ceiling, went nowhere",
            rows.Where(r => Age(r.Birth) <= 23 && r.Potential - r.Level >= 8 && before.ContainsKey(r.Id) && r.Level <= before[r.Id]));

        var ceilings = rows.Where(r => Age(r.Birth) <= 21).Select(r => r.Potential).ToList();
        if (ceilings.Count > 0)
        {
            report.Append($"\nceilings of the under-21s ({ceilings.Count})\n");
            foreach (var (lo, hi) in new[] { (0, 65), (65, 70), (70, 75), (75, 80), (80, 85), (85, 100) })
                report.Append($"  {lo}-{hi,-4} {ceilings.Count(c => c >= lo && c < hi),5}"
                            + $"  {100.0 * ceilings.Count(c => c >= lo && c < hi) / ceilings.Count,6:0.0}%\n");
        }

        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } r ? r : "/tmp/youth-run.txt";
        File.WriteAllText(path, report.ToString());
        Assert.True(rows.Count > 0, $"no player was grown at all; report at {path}");
    }

    static string Later(string date, int years, int months) =>
        DateOnly.Parse(date).AddYears(years).AddMonths(months).ToString("yyyy-MM-dd");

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
