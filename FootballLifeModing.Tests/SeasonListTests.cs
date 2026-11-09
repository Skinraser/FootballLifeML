using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Which seasons a screen may offer. A season is laid out before it begins — a country settling
/// gives its leagues their next one at once — and one nobody has played in is not a season to
/// look at, so it stays off the list until it starts.
/// </summary>
public class SeasonListTests
{
    [Fact]
    public void A_season_laid_out_but_never_played_is_not_offered()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        Assert.Equal([2026], game.Seasons());

        // next season's fixtures exist, as they do once a country has settled, but none is played
        var competition = db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @club", new { club = clubs[2] });
        db.Connection.Execute("""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id)
            SELECT 2027, competition_id, round, '2027-08-14', home_club_id, away_club_id
            FROM fixture WHERE season = 2026 AND competition_id = @competition LIMIT 5
            """, new { competition });

        Assert.Equal([2026], game.Seasons());

        // once one of its matches has been played it is a season like any other
        db.Connection.Execute("UPDATE fixture SET home_goals = 1, away_goals = 0 WHERE id = (SELECT min(id) FROM fixture WHERE season = 2027)");
        Assert.Equal([2027, 2026], game.Seasons());
    }
}
