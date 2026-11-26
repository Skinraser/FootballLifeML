using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Fills every league club of a world database to <see cref="CareerGame.MinSquad"/> now, the way a
/// career start would (its academy's best boys first, then made-up players copied from real ones),
/// so the database itself holds full squads. Skipped unless asked for, and it writes to the file named:
///   FL26_FILLSQUADS=/path/to/world.fl26db dotnet test --filter FillSquadsRunTests
/// </summary>
public class FillSquadsRunTests
{
    [Fact]
    public void Every_league_club_of_the_database_is_filled_to_the_minimum_squad()
    {
        if (Environment.GetEnvironmentVariable("FL26_FILLSQUADS") is not { Length: > 0 } path) return;
        Assert.True(File.Exists(path), $"no database at {path}");
        using var db = WorldDb.Open(path);
        var game = new CareerGame(db, StructureTests.RepoFile("data", "structures"));
        var on = new DateOnly(2026, 7, 1);
        var promoted = game.PromoteToFillSquads(on);
        var made = game.FillThinSquads(on);
        var short_ = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM (SELECT c.id FROM club c LEFT JOIN player p ON p.club_id = c.id AND p.youth = 0
                                  WHERE c.competition_id IS NOT NULL GROUP BY c.id HAVING count(p.id) < @min)
            """, new { min = CareerGame.MinSquad });
        Console.WriteLine($"promoted {promoted}, made up {made}, clubs still short {short_}");
        Assert.Equal(0, short_);
    }
}
