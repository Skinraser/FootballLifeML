using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A play-off a league holds to keep its own place. It is survived rather than won: the winner
/// stays where it is and the club beaten in the final goes down. One of these used to be played
/// and then decide nothing at all — the loser stayed up.
/// </summary>
public class RelegationPlayoffTests
{
    [Fact]
    public void The_club_beaten_in_a_relegation_play_off_goes_down()
    {
        var season = SplitSeasonTests.Season;
        var playoff = new Playoff
        {
            For = "relegation", To = "test-2", Places = [5, 8], Format = "semis1-final1", Final = $"{season + 1}-06-02",
        };
        var (tmp, db, structures, clubs) = SplitSeasonTests.World(season, null, topPlayoffs: [playoff]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        SplitSeasonTests.PlayOut(game, clubs[0]);

        var top = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        var second = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Second Flight'");
        var final = db.Connection.QuerySingle<(long Home, long Away, long? Winner)>("""
            SELECT home_club_id, away_club_id, winner_club_id FROM career_cup_tie
            WHERE cup = 'test-1-po1' AND round_no = (SELECT max(round_no) FROM career_cup_tie WHERE cup = 'test-1-po1')
            """);
        Assert.NotNull(final.Winner);
        var beaten = final.Winner == final.Home ? final.Away : final.Home;

        var moves = game.Moves(season);
        Assert.Contains(moves, m => m.ClubId == beaten && !m.Up && m.FromId == top && m.ToId == second);
        Assert.DoesNotContain(moves, m => m.ClubId == final.Winner);
    }

    /// <summary>
    /// Albania's shape: the top flight splits, and the division below's play-off winner meets the
    /// club that finished 8th for its place. The club with its place to lose is the one the FINAL
    /// table puts there — it has its relegation round still to play when the regular phase ends,
    /// so the club lying 8th before the split is very often not the one that ends up there.
    /// </summary>
    [Fact]
    public void The_club_with_its_place_to_lose_is_the_one_the_final_table_names()
    {
        var season = SplitSeasonTests.Season;
        var playoff = new Playoff
        {
            For = "promotion", To = "test-1", Places = [2, 3], Format = "semis1-final1", Final = $"{season + 1}-06-02",
            Against = new PlayoffOpponent { League = "test-1", Place = 7 },
        };
        var (tmp, db, structures, clubs) = SplitSeasonTests.World(season,
            SplitSeasonTests.Split(PhaseCarry.Full, ("Championship round", 1, 4, 2), ("Relegation round", 5, 8, 2)),
            playoffs: [playoff]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // where the clubs stood when the regular phase ended, before a ball of the split was kicked
        var top = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        SplitSeasonTests.PlayOut(game, clubs[0]);

        var table = game.Table(top, season: season);
        var seventh = table.Single(r => r.Position == 7);
        // with a 4/4 split, 7th can only come out of the relegation round
        Assert.Equal("Relegation round", seventh.Group);

        var final = db.Connection.QuerySingle<(long Home, long Away)>("""
            SELECT home_club_id, away_club_id FROM career_cup_tie
            WHERE cup = 'test-2-po1' AND round_no = (SELECT max(round_no) FROM career_cup_tie WHERE cup = 'test-2-po1')
            """);
        var defender = table.Any(r => r.ClubId == final.Home) ? final.Home : final.Away;
        Assert.Equal(seventh.ClubId, defender);
    }
}
