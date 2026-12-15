using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// A club whose keeper is far below the rest of its side, where no keeper good enough to start for
/// it can be had, still signs a better one than it has (CareerGame.WorldMarket, KeeperGain). The
/// source data gives several leagues of foreign imports a keeper fifteen levels below them, and
/// such a side conceded goals no real one does (docs/match-engine.md).
/// </summary>
public class WorldKeeperTests
{
    static int Season => WorldSeasonTests.Season;

    [Fact]
    public void A_club_with_a_keeper_far_below_its_side_signs_a_better_one_even_if_not_a_starter()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 4);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");

        // a club of the world's, not of your league: the world market leaves yours to you
        var club = db.Connection.ExecuteScalar<long>("""
            SELECT id FROM club WHERE competition_id IS NOT NULL
              AND competition_id <> (SELECT competition_id FROM club WHERE id = @mine) ORDER BY id LIMIT 1
            """, new { mine = clubs[0] });
        var eleven = db.Connection.Rows<long>("SELECT level FROM player WHERE club_id = @club ORDER BY level DESC LIMIT 11", new { club })
            .Average(l => (double)l);
        var weak = (int)Math.Round(eleven) - 16;
        db.Connection.Execute("UPDATE player SET level = @weak WHERE club_id = @club AND registered_position = @gk",
            new { weak, club, gk = Positions.GK });
        // and no keeper anywhere good enough to start for it: only better than the one it has
        var cap = (int)Math.Round(eleven) - LineCover.StarterBelow - 3;
        db.Connection.Execute("UPDATE player SET level = min(level, @cap) WHERE registered_position = @gk AND coalesce(club_id, 0) <> @club",
            new { cap, club, gk = Positions.GK });

        // the summer window, day by day, your own matches played as they come
        for (var i = 0; i < 40; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") break;
            if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } next) game.Simulate(next);
        }

        // what it signed that summer, at the level he was signed at: a player's level is worked out
        // again from his abilities as the season goes on, so his level now says nothing
        var signed = db.Connection.Rows<long>("""
            SELECT coalesce(t.level, 0) FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.to_club_id = @club AND p.registered_position = @gk AND t.date < @autumn
            """, new { club, gk = Positions.GK, autumn = $"{Season}-09-01" });
        Assert.True(signed.Any(l => l >= weak + 3),
            $"a side of {eleven:0} with a keeper of {weak} signed none better, when keepers of up to {cap} were about");
    }
}
