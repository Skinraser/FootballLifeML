using Dapper;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>The other clubs' managers change shape when theirs is not working (docs/managers.md).</summary>
public class ShapeTests
{
    static void PlayOn(CareerGame game, long mine, string until)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } f) game.Simulate(f);
            if (r.Stopped is "season-end" or "season" || string.CompareOrdinal(r.Date, until) >= 0) return;
        }
    }

    [Fact]
    public void A_manager_whose_shape_is_losing_tries_the_one_his_players_fit()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        PlayOn(game, clubs[3], "2027-02-15");

        // the strongest side of the league, and its last six league matches all lost
        var strong = clubs[7];
        var was = game.ShapeOfClub(strong);
        var last = db.Connection.Query<long>("""
            SELECT id FROM fixture WHERE season = 2026 AND home_goals IS NOT NULL AND cup IS NULL
              AND (home_club_id = @strong OR away_club_id = @strong) ORDER BY date DESC LIMIT 6
            """, new { strong }).ToList();
        Assert.Equal(6, last.Count);
        db.Connection.Execute("""
            UPDATE fixture SET home_goals = CASE WHEN home_club_id = @strong THEN 0 ELSE 3 END,
                               away_goals = CASE WHEN home_club_id = @strong THEN 3 ELSE 0 END
            WHERE id IN @last
            """, new { strong, last });

        var day = DateOnly.Parse(game.Info().Date!);
        game.ReviewShapes(day, 2026);
        var now = game.ShapeOfClub(strong);
        Assert.NotEqual(was, now);
        // and of the shapes he was not playing, it is the one his players fit best
        Assert.Contains(Formations.All, f => f.Name == now);
        // the man in the dugout is shown playing it
        Assert.Equal(now, game.ManagerOf(strong)!.Formation);

        // and he gives it six matches before he is judged again
        game.ReviewShapes(day, 2026);
        Assert.Equal(now, game.ShapeOfClub(strong));
    }

    [Fact]
    public void A_manager_getting_his_results_keeps_his_shape()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        PlayOn(game, clubs[3], "2027-02-15");
        var weak = clubs[0];
        var was = game.ShapeOfClub(weak);
        // six wins in a row is more than any squad is asked for
        db.Connection.Execute("""
            UPDATE fixture SET home_goals = CASE WHEN home_club_id = @weak THEN 2 ELSE 0 END,
                               away_goals = CASE WHEN home_club_id = @weak THEN 0 ELSE 2 END
            WHERE id IN (SELECT id FROM fixture WHERE season = 2026 AND home_goals IS NOT NULL AND cup IS NULL
                           AND (home_club_id = @weak OR away_club_id = @weak) ORDER BY date DESC LIMIT 6)
            """, new { weak });
        game.ReviewShapes(DateOnly.Parse(game.Info().Date!), 2026);
        Assert.Equal(was, game.ShapeOfClub(weak));
    }

    [Fact]
    public void A_club_that_has_bought_looks_at_its_shape_again()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        var club = clubs[5];
        var day = DateOnly.Parse(game.Info().Date!);

        // a signing this week from another club of the league
        var signing = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @other ORDER BY level DESC LIMIT 1", new { other = clubs[0] });
        db.Connection.Execute("UPDATE player SET club_id = @club WHERE id = @signing", new { club, signing });

        // the squad as it is now, fresh, in every shape: the one it fits worst and the one it fits best
        Lineup Xi(Formation f) => Selection.BestEleven(f, game.Squad(club, day)
            .Where(p => p.Available).Select(p => p with { Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList());
        var fits = Formations.All.Select(f => (f.Name, Xi(f).Strength)).ToList();
        var worst = fits.MinBy(x => x.Strength);
        var best = fits.MaxBy(x => x.Strength);
        Assert.True(best.Strength - worst.Strength >= CareerGame.ShapeRefit, "the test squad fits every shape alike");
        db.Connection.Execute("INSERT INTO career_shape (club_id, formation, since) VALUES (@club, @shape, @since)",
            new { club, shape = worst.Name, since = day.AddDays(-30).ToString("yyyy-MM-dd") });
        var manager = new CareerGame(db);
        manager.Info();

        // nobody bought: he keeps what he has, however it fits
        manager.ReviewShapes(day, 2026);
        Assert.Equal(worst.Name, manager.ShapeOfClub(club));

        // the signing is on the books, and he looks again
        db.Connection.Execute("INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee) VALUES (@day, @signing, @from, @club, 0)",
            new { day = day.ToString("yyyy-MM-dd"), signing, from = clubs[0], club });
        manager.ReviewShapes(day, 2026);
        Assert.Equal(best.Name, manager.ShapeOfClub(club));
    }

    [Fact]
    public void A_club_is_expected_more_of_the_higher_its_squad_stands()
    {
        Assert.True(CareerGame.ExpectedPointsPerGame(1, 20) > CareerGame.ExpectedPointsPerGame(10, 20));
        Assert.True(CareerGame.ExpectedPointsPerGame(10, 20) > CareerGame.ExpectedPointsPerGame(20, 20));
        Assert.InRange(CareerGame.ExpectedPointsPerGame(1, 20), 2.0, 2.4);
        Assert.InRange(CareerGame.ExpectedPointsPerGame(20, 20), 0.7, 1.1);
    }
}
