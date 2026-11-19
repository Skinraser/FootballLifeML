using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// Two careers with the same seed out of the same database, played side by side a step at a time,
/// and the first thing that differs between them. A career has to be the same career every time it
/// is played from the same start, or no change to the game can be measured. Skipped unless asked:
///   FL26_SAME=208 FL26_UNTIL=2026-09-01 dotnet test --filter DeterminismRunTests
/// </summary>
public class DeterminismRunTests
{
    [Fact]
    public void The_same_seed_plays_the_same_career()
    {
        if (Environment.GetEnvironmentVariable("FL26_SAME") is not { Length: > 0 } ask) return;
        var codes = ask.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        var until = Environment.GetEnvironmentVariable("FL26_UNTIL") is { Length: > 0 } u ? u : "2026-09-01";
        var world = DefaultDatabase();

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        foreach (var code in codes)
        {
            var file = Directory.EnumerateFiles(StructureTests.RepoFile("data", "structures"), "*.json")
                .First(f => StructureStore.Load(f).Country == code);
            File.Copy(file, Path.Combine(structures, Path.GetFileName(file)));
        }
        // and the confederations, whose club competitions are what a country's best clubs play midweek
        var bodies = Path.Combine(structures, "confederations");
        Directory.CreateDirectory(bodies);
        foreach (var (folder, body) in new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll())
            BodyStore.Save(Path.Combine(bodies, Path.GetFileName(folder)), body);
        WorldDb Copy(string name)
        {
            var copy = Path.Combine(tmp.Path, name);
            using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
            {
                src.Open();
                src.Execute("VACUUM INTO @copy", new { copy });
            }
            return WorldDb.Open(copy);
        }
        using var dbA = Copy("a.fl26db");
        using var dbB = Copy("b.fl26db");
        var a = new CareerGame(dbA, structures);
        var b = new CareerGame(dbB, structures);
        var club = dbA.Connection.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
            WHERE n.game_id = @code ORDER BY c.id LIMIT 1
            """, new { code = codes[0] });
        a.Start("Same", club, seed: 7);
        b.Start("Same", club, seed: 7);

        var report = new StringBuilder();
        string? differs = Differs(dbA, dbB, "after Start");
        var day = DateOnly.Parse(a.Info().Date);
        // the first a week at a time and the second four weeks at a time, compared every four weeks:
        // where a run happens to stop must not change what happens in it
        var bStep = int.TryParse(Environment.GetEnvironmentVariable("FL26_STEP_B"), out var sb) ? sb : 28;
        while (differs == null && string.CompareOrdinal(a.Info().Date, until) < 0)
        {
            day = day.AddDays(bStep);
            var to = day.ToString("yyyy-MM-dd");
            void Run(CareerGame g, string target)
            {
                for (var i = 0; i < 50 && string.CompareOrdinal(g.Info().Date, target) < 0; i++)
                {
                    if (g.Info().SeasonOver) { g.NextSeason(); continue; }
                    g.SimulateTo(target);
                }
            }
            for (var w = day.AddDays(-bStep).AddDays(7); w < day; w = w.AddDays(7)) Run(a, w.ToString("yyyy-MM-dd"));
            Run(a, to);
            Run(b, to);
            if (a.Info().Date != b.Info().Date) differs = $"dates: {a.Info().Date} v {b.Info().Date}";
            differs ??= Differs(dbA, dbB, $"by {to}");
        }
        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } r ? r : "/tmp/determinism.txt";
        File.WriteAllText(path, differs ?? $"the same to {a.Info().Date}");
        Assert.True(differs == null, differs);
    }

    /// <summary>The first table whose rows differ between the two careers, and the first row that does.</summary>
    static string? Differs(WorldDb a, WorldDb b, string when)
    {
        (string Name, string Sql)[] checks =
        [
            ("player levels", "SELECT id, coalesce(club_id, 0), level FROM player ORDER BY id"),
            ("growth", "SELECT player_id, potential, round(fraction, 6) FROM player_growth ORDER BY player_id"),
            ("fixtures", "SELECT id, home_club_id, away_club_id, date, coalesce(home_goals, -1), coalesce(away_goals, -1) FROM fixture ORDER BY id"),
            ("transfers", "SELECT id, date, player_id, coalesce(from_club_id, 0), coalesce(to_club_id, 0), fee FROM transfer ORDER BY id"),
            ("contracts", "SELECT player_id, club_id, wage, ends FROM contract ORDER BY player_id"),
            ("budgets", "SELECT club_id, transfer_budget, wage_budget, wage_bill FROM career_club ORDER BY club_id"),
            ("cup ties", "SELECT id, cup, round, home_club_id, coalesce(away_club_id, 0), coalesce(home_goals, -1) FROM career_cup_tie ORDER BY id"),
            ("states", "SELECT player_id, round(fitness, 3), round(form, 3), coalesce(injured_until, '') FROM player_state ORDER BY player_id"),
            ("loans", "SELECT * FROM loan ORDER BY 1"),
        ];
        foreach (var (name, sql) in checks)
        {
            var ra = Rows(a, sql);
            var rb = Rows(b, sql);
            if (ra.Count != rb.Count) return $"{when}: {name} count {ra.Count} v {rb.Count}";
            for (var i = 0; i < ra.Count; i++)
                if (ra[i] != rb[i]) return $"{when}: {name} row {i}: {ra[i]} v {rb[i]}";
        }
        return null;
    }

    static List<string> Rows(WorldDb db, string sql)
    {
        try
        {
            return db.Connection.Query(sql).Select(r => string.Join("|", ((IDictionary<string, object?>)r).Values.Select(v => v?.ToString() ?? "null"))).ToList();
        }
        catch (SqliteException) { return []; }
    }

    static string DefaultDatabase()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var now = Path.Combine(data, "FL26Database");
        var old = Path.Combine(data, "FL26CareerMode");
        return Path.Combine(Directory.Exists(now) ? now : old, "world.fl26db");
    }
}
