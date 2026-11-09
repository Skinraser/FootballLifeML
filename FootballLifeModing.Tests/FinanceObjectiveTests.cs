using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The board's ask about money. data-model.md has promised finance expectations since the start
/// and there were none: the board asked about the league and the cups and never once about the
/// bank. It is judged on the SEASON'S OWN LEDGER — what came in against what went out — rather
/// than on the balance, so a club that began the year in the red is not asked to climb out of it
/// in one go (docs/objectives.md).
/// </summary>
public class FinanceObjectiveTests
{
    static ObjectiveView Books(CareerGame game) =>
        game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.Finance);

    [Fact]
    public void The_board_asks_about_the_bank_as_well_as_the_table()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);

        var books = Books(game);
        Assert.Null(books.Outcome);
        Assert.NotEqual("", books.Text);
        Assert.True(books.Detail.Length > 20, $"an ask with no explanation: '{books.Detail}'");
        // and it is one of the objectives the screen shows, beside the league and the cups
        Assert.Contains(game.Objectives(), o => o.Kind == CareerGame.ObjectiveKinds.League);
    }

    [Fact]
    public void A_club_that_cannot_pay_its_wages_is_told_to_put_money_back()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        var ordinary = Books(game);

        // the same club, with the bank emptied: the ask changes because the club's position has
        db.Connection.Execute("DELETE FROM career_objective WHERE kind = 'finance'");
        db.Connection.Execute("UPDATE career_club SET balance = -1 WHERE club_id = @club", new { club = top[0] });
        var broke = Books(game);

        Assert.True(broke.Target > ordinary.Target,
            $"a club with nothing in the bank was asked for {broke.Target} against an ordinary club's {ordinary.Target}");
        Assert.Contains("bank", broke.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_club_with_money_is_told_what_it_may_lose()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);

        db.Connection.Execute("DELETE FROM career_objective WHERE kind = 'finance'");
        db.Connection.Execute("""
            UPDATE career_club SET balance = (tv_income + commercial_income + gate_match * 19) * 4 WHERE club_id = @club
            """, new { club = top[0] });
        var rich = Books(game);

        // a board sitting on a season's income is not asking to break even; it is saying how much
        // of it may go
        Assert.True(rich.Target < 0, $"a rich club was asked to make {rich.Target}");
        Assert.Contains("Lose no more than", rich.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_season_spent_losing_money_is_judged_missed_rather_than_skipped()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        SharedPhaseTests.PlayOut(game, top[0]);

        var books = Books(game);
        // the point: a profit is a number that can be zero or below it, so the old "−1 means
        // nothing to judge on" would have thrown a losing season away unjudged
        Assert.True(books.Outcome is CareerGame.ObjectiveOutcomes.Met or CareerGame.ObjectiveOutcomes.Missed,
            $"the books were never judged: '{books.Outcome}'");
        Assert.NotNull(books.Result);
        Assert.NotNull(books.ResultText);
        Assert.Contains("the season", books.ResultText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(books.Result >= books.Target ? CareerGame.ObjectiveOutcomes.Met : CareerGame.ObjectiveOutcomes.Missed,
                     books.Outcome);
    }

    [Fact]
    public void The_books_are_not_a_trophy()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[^1], seed: 5);
        SharedPhaseTests.PlayOut(game, top[^1]);

        // balancing the books is the board's business, not the world's: it moves confidence with
        // the cups and does nothing to what kind of manager people think you are (docs/reputation.md)
        var move = (game.Manager().History ?? []).Single(h => h.Reason.Contains("season at", StringComparison.Ordinal));
        Assert.DoesNotContain("books", move.Detail, StringComparison.OrdinalIgnoreCase);
    }
}
