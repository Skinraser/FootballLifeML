using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// How big a manager you are, and what makes you bigger. The rule these guard: a season is worth
/// what a season like it is worth, not how far it beat somebody's expectation. The old sum —
/// clamp(target - place, -5, +10) — paid nothing at all for winning a league you were expected to
/// win, and took a point off you for finishing second, so the better your club the less you could
/// ever earn (docs/reputation.md).
/// </summary>
public class ReputationTests
{
    static long ReputationOf(WorldDb db) => db.Connection.ExecuteScalar<long>("SELECT reputation FROM career");

    [Fact]
    public void Winning_a_league_you_were_meant_to_win_is_worth_something()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the strongest squad of the division by a street, so the board asks for the title
        game.Start("Manager", top[^1], seed: 4);
        var before = ReputationOf(db);
        var asked = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal(1, asked.Target);

        SharedPhaseTests.PlayOut(game, top[^1]);

        // the whole point: under the old rule the target was 1, so clamp(1 - place) could only
        // ever be zero or a loss. A season at the top of a league is worth what that is worth.
        var after = ReputationOf(db);
        Assert.True(after > before, $"winning the league moved a reputation of {before} to {after}");
        var move = Assert.Single(game.Manager().History ?? []);
        Assert.True(move.Delta > 0, $"the move was {move.Delta}: {move.Detail}");
    }

    [Fact]
    public void A_season_at_the_bottom_costs_what_one_at_the_top_earns()
    {
        static int Season(long club, int seed)
        {
            var (tmp, db, structures, _) = SharedPhaseTests.World();
            using var _t = tmp;
            using var _d = db;
            var game = new CareerGame(db, structures);
            game.Start("Manager", club, seed: seed);
            SharedPhaseTests.PlayOut(game, club, keepTheJob: db);
            // the season's own move, not the sacking that may have followed it
            return (int)db.Connection.ExecuteScalar<long>(
                "SELECT delta FROM career_reputation WHERE tag = 'season'");
        }

        var (tmp, db, structures, top) = SharedPhaseTests.World();
        tmp.Dispose();
        db.Dispose();
        var best = Season(top[^1], 7);
        var worst = Season(top[0], 7);
        Assert.True(worst < 0, $"the weakest squad in the league came out of its season at {worst:+#;-#;0}");
        Assert.True(best > 0, $"the strongest squad in the league came out of its season at {best:+#;-#;0}");
    }

    [Fact]
    public void A_reputation_above_what_the_football_is_worth_drifts_down_even_on_a_good_season()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var best = top[^1];
        game.Start("Manager", best, seed: 15);
        // a famous manager who has dropped down to a league far below him. Winning it is worth
        // what winning it is worth, which is less than he is: a reputation settles at the size of
        // the football you are actually playing, which is what makes the ladder worth climbing.
        db.Connection.Execute("UPDATE career SET reputation = 95");

        SharedPhaseTests.PlayOut(game, best);

        var move = (game.Manager().History ?? []).Single(h => h.Reason.Contains("season at", StringComparison.Ordinal));
        Assert.True(move.Delta < 0, $"a season of this size paid {move.Delta:+#;-#;0} to a manager of 95");
        Assert.True(move.After < 95);
    }

    [Fact]
    public void The_number_and_the_ledger_never_disagree()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[^1], seed: 12);
        SharedPhaseTests.PlayOut(game, top[^1]);

        // one move a season, written once however many times the season's end is read
        var seasons = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE tag = 'season'");
        Assert.Equal(1, seasons);
        var history = game.Manager().History ?? [];
        Assert.Equal(ReputationOf(db), history[0].After);
        // and it says why, in words, rather than leaving a number that moved on its own
        Assert.Contains("you finished", history[0].Detail, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual("", history[0].Reason);

        // the season's own write-up carries the same move, so the two can never drift apart
        var summary = db.Connection.ExecuteScalar<string>("SELECT summary FROM career_season LIMIT 1");
        Assert.Contains("reputation", summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Walking_out_on_a_board_that_had_lost_patience_costs_you()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 2);

        db.Connection.Execute("UPDATE career SET board_confidence = 8");
        var before = ReputationOf(db);
        game.Resign();
        Assert.True(ReputationOf(db) < before, "leaving a job that was already going costs nothing");
        Assert.Contains(game.Manager().History ?? [], m => m.Reason.StartsWith("Walked out", StringComparison.Ordinal));
    }

    [Fact]
    public void Walking_out_of_a_job_that_was_going_well_costs_nothing()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 2);

        db.Connection.Execute("UPDATE career SET board_confidence = 80");
        var before = ReputationOf(db);
        game.Resign();
        Assert.Equal(before, ReputationOf(db));
    }

    [Fact]
    public void A_board_delighted_with_you_widens_how_far_above_you_a_club_will_look()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 6);

        var plain = game.Manager().Ceiling;
        db.Connection.Execute("UPDATE career SET board_confidence = 100");
        var inForm = game.Manager().Ceiling;
        Assert.True(inForm > plain, $"a reach of {plain} did not widen for a manager the board is delighted with");
        // and it is a reach above your own number, not a replacement for it
        Assert.True(plain > ReputationOf(db), "a manager could only reach clubs no bigger than he is");
    }

    [Fact]
    public void How_big_a_job_is_comes_from_the_strength_of_the_side_not_from_the_size_of_the_world()
    {
        // the old scale was a percentile over every club in the world, so what a job was worth
        // depended on how many other clubs happened to be in the file with it. It is read off the
        // eleven now, which is a fact about the club alone.
        Assert.Equal(0, CareerGame.Standing(55));
        Assert.Equal(100, CareerGame.Standing(85));
        Assert.Equal(50, CareerGame.Standing(70));
        Assert.True(CareerGame.Standing(81) > CareerGame.Standing(77),
            "a Premier League eleven and a Championship one came out the same");
    }
}
