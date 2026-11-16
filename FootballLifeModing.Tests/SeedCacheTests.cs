using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The career's seed is read once and kept (CareerGame.People, Seed). It is written when the
/// career starts and never again, so what hangs off it must not move as the career does — and a
/// player's ceiling hangs off it.
/// </summary>
public class SeedCacheTests
{
    const int Season = 2026;

    [Fact]
    public void A_players_ceiling_is_the_same_number_after_the_career_has_moved_on()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 7);

        var men = db.Connection.Query<(long Id, long Level, string Birth, long Club)>(
            "SELECT id, level, birth_date, club_id FROM player WHERE club_id IS NOT NULL ORDER BY id LIMIT 40").ToList();
        int Age(string birth) => Season - int.Parse(birth[..4]);
        var before = men.ToDictionary(p => p.Id, p => game.PotentialOf(p.Id, (int)p.Level, Age(p.Birth), p.Club));

        // the career row changes under it every day: the date, the board, the money
        for (var i = 0; i < 40; i++)
        {
            var step = game.Continue();
            if (step.Stopped == "match" && game.NextToPlay(clubs[0]) is { } f) game.Simulate(f);
        }
        Assert.NotEqual(db.Connection.ExecuteScalar<string>("SELECT game_date FROM career WHERE id = 1"),
            db.Connection.ExecuteScalar<string>("SELECT started_at FROM career WHERE id = 1"));

        foreach (var p in men)
            Assert.Equal(before[p.Id], game.PotentialOf(p.Id, (int)p.Level, Age(p.Birth), p.Club));

        // and a career read fresh — nothing cached at all — says the same
        var again = new CareerGame(db, structures);
        foreach (var p in men)
            Assert.Equal(before[p.Id], again.PotentialOf(p.Id, (int)p.Level, Age(p.Birth), p.Club));
    }
}
