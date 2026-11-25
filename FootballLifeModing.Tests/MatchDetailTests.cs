using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The rest of a player's match (docs/match-detail.md). The engine counts shots, passes, key
/// passes, dribbles, tackles, duels and saves for every player in every match in the world — it is
/// what a rating is made of — and threw all of it away. It is kept now, for your own club only.
/// </summary>
public class MatchDetailTests
{
    /// <summary>A career with a few matches played, so there is something to have counted.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Mine) Played(int matches = 4)
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        for (var i = 0; i < 400; i++)
        {
            if (db.Connection.ExecuteScalar<long>("""
                    SELECT count(*) FROM fixture WHERE home_goals IS NOT NULL
                      AND (home_club_id = @club OR away_club_id = @club)
                    """, new { club = mine }) >= matches) break;
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }
        return (tmp, db, game, mine);
    }

    [Fact]
    public void The_engine_counts_it_for_everybody_whether_anybody_keeps_it_or_not()
    {
        // the tiering is a decision about STORAGE, not about the match: the engine has always
        // worked these out, because a rating is made of them
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var squads = clubs.ToDictionary(c => c, c => game.Squad(c, game.Current!.Date));

        var result = MatchSim.Play(
            new Side(Selection.BestEleven(Formations.ByName("4-4-2"), squads[clubs[1]]), []),
            new Side(Selection.BestEleven(Formations.ByName("4-4-2"), squads[clubs[2]]), []),
            new Random(7));

        Assert.NotEmpty(result.Players);
        Assert.All(result.Players, p => Assert.NotNull(p.Detail));
        Assert.Contains(result.Players, p => p.Detail!.Passes > 0);
    }

    [Fact]
    public void It_is_kept_for_your_club_and_for_nobody_else()
    {
        var (tmp, db, game, mine) = Played();
        using (tmp)
        using (db)
        {
            var kept = db.Connection.Rows<(long Fixture, long Player)>(
                "SELECT fixture_id, player_id FROM player_match_detail");
            Assert.NotEmpty(kept);

            // every row is one of your players, in one of your matches
            var yours = db.Connection.Rows<long>(
                "SELECT id FROM fixture WHERE home_club_id = @club OR away_club_id = @club", new { club = mine })
                .ToHashSet();
            Assert.All(kept, k => Assert.Contains(k.Fixture, yours));
            Assert.All(kept, k => Assert.Equal(mine, db.Connection.ExecuteScalar<long>(
                "SELECT club_id FROM player_match WHERE fixture_id = @f AND player_id = @p",
                new { f = k.Fixture, p = k.Player })));

            // and the world went on playing football without leaving any of it behind
            var elsewhere = db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM player_match_detail d JOIN fixture f ON f.id = d.fixture_id
                WHERE f.home_club_id <> @club AND f.away_club_id <> @club
                """, new { club = mine });
            Assert.Equal(0, elsewhere);
            var worldMatches = db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM fixture WHERE home_goals IS NOT NULL
                  AND home_club_id <> @club AND away_club_id <> @club
                """, new { club = mine });
            Assert.True(worldMatches > 0, "the world played nothing, so nothing was being kept from");
        }
    }

    [Fact]
    public void Your_players_opponents_are_not_kept_either()
    {
        var (tmp, db, game, mine) = Played();
        using (tmp)
        using (db)
        {
            // a match of yours has two sides in it, and only one of them is your business
            var theirs = db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM player_match_detail d
                JOIN player_match m ON m.fixture_id = d.fixture_id AND m.player_id = d.player_id
                WHERE m.club_id <> @club
                """, new { club = mine });
            Assert.Equal(0, theirs);
        }
    }

    [Fact]
    public void A_player_who_leaves_takes_his_numbers_with_him()
    {
        var (tmp, db, game, mine) = Played();
        using (tmp)
        using (db)
        {
            var had = db.Connection.ExecuteScalar<long?>("""
                SELECT d.player_id FROM player_match_detail d JOIN player p ON p.id = d.player_id
                WHERE p.club_id = @club LIMIT 1
                """, new { club = mine });
            Assert.True(had != null, "nobody had played any minutes");

            game.Release(had!.Value);
            Assert.Equal(0, db.Connection.ExecuteScalar<long>(
                "SELECT count(*) FROM player_match_detail WHERE player_id = @p", new { p = had.Value }));
        }
    }

    // ---- what the world keeps ----

    [Fact]
    public void Outside_your_own_division_only_what_happened_is_kept()
    {
        var (tmp, db, game, mine) = Played(matches: 6);
        using (tmp)
        using (db)
        {
            var league = db.Connection.ExecuteScalar<long>(
                "SELECT competition_id FROM club WHERE id = @mine", new { mine });

            // everywhere else, every surviving row says something
            var elsewhere = db.Connection.Rows<(long Goals, long Assists, long Yellow, long Red, long Injured)>("""
                SELECT m.goals, m.assists, m.yellow, m.red, m.injured FROM player_match m
                JOIN club c ON c.id = m.club_id
                WHERE c.competition_id IS NOT 0 AND coalesce(c.competition_id, -1) <> @league
                """, new { league });
            Assert.NotEmpty(elsewhere);
            Assert.All(elsewhere, l => Assert.True(
                l.Goals > 0 || l.Assists > 0 || l.Yellow > 0 || l.Red > 0 || l.Injured > 0,
                "a quiet afternoon in a league nobody reads was written down anyway"));

            // and assists are one of the things that counts as something, which is the whole
            // point of them being in the world's tier at all
            Assert.Contains(elsewhere, l => l.Assists > 0 && l.Goals == 0);
        }
    }

    [Fact]
    public void Your_own_division_keeps_every_appearance()
    {
        var (tmp, db, game, mine) = Played(matches: 6);
        using (tmp)
        using (db)
        {
            var league = db.Connection.ExecuteScalar<long>(
                "SELECT competition_id FROM club WHERE id = @mine", new { mine });
            // the numbers you actually read — your league's top scorers, its match reports — are
            // whole, which is why the line is drawn at the division and not at your club
            var quiet = db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM player_match m JOIN club c ON c.id = m.club_id
                WHERE c.competition_id = @league
                  AND m.goals = 0 AND m.assists = 0 AND m.yellow = 0 AND m.red = 0 AND m.injured = 0
                """, new { league });
            Assert.True(quiet > 0, "nobody in your own division had a quiet game, so nothing was tested");
            Assert.All(game.SquadList().Where(p => p.Apps > 0),
                p => Assert.True(p.Minutes > 0, "one of your own players has appearances but no minutes"));
        }
    }

    [Fact]
    public void A_club_in_your_league_is_recorded_in_full_and_one_abroad_is_not()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @mine", new { mine });

        Assert.True(game.FullyRecorded(mine));
        foreach (var same in db.Connection.Rows<long>(
                     "SELECT id FROM club WHERE competition_id = @league LIMIT 5", new { league }))
            Assert.True(game.FullyRecorded(same), "a club in your own division should be recorded in full");
        foreach (var far in db.Connection.Rows<long>(
                     "SELECT id FROM club WHERE competition_id IS NOT NULL AND competition_id <> @league LIMIT 5",
                     new { league }))
            Assert.False(game.FullyRecorded(far), "a club in another division should not be");
    }
}
