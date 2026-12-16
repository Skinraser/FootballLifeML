using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Where the money goes (docs/economy.md): your rule for money taken beyond the season's plan and
/// for sale fees, held to what the board allows. With no rule set nothing may change.
/// </summary>
public class MoneyRuleTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        return (tmp, db, game, clubs[2]);
    }

    /// <summary>The board's character for the season under way, set outright: the rule turns on it.</summary>
    static void Board(CareerGame game, WorldDb db, long club, double careful = 0, double backed = 0, double develops = 0)
    {
        var season = game.YourSeason(game.Current!);
        db.Connection.Execute("""
            INSERT OR REPLACE INTO career_board (club_id, season, careful, backed, develops, hungry, local, patient)
            VALUES (@club, @season, @careful, @backed, @develops, 0, 0, 0.5)
            """, new { club, season, careful, backed, develops });
    }

    static (long Transfer, long Wage, long Balance) Budgets(WorldDb db, long club) =>
        db.Connection.Rows<(long, long, long)>(
            "SELECT transfer_budget, wage_budget, balance FROM career_club WHERE club_id = @club", new { club }).Single();

    static void Prize(WorldDb db, long club, long amount) =>
        db.Connection.Execute("UPDATE career_club SET balance = balance + @amount, in_prize = in_prize + @amount WHERE club_id = @club",
            new { club, amount });

    // ---- the split itself ----

    [Fact]
    public void A_windfall_is_held_to_what_the_board_allows_and_the_rest_is_kept()
    {
        // 70% asked for, 30% allowed: both shares come down together
        var (t, w, kept) = ClubFinance.SplitWindfall(10_400_000, 50, 20, 30, wages: true, wageRoom: long.MaxValue);
        Assert.Equal(2_228_571, t);
        Assert.Equal(891_429 / 52, w);
        Assert.Equal(10_400_000, t + w * 52 + kept);

        // a board that turns none of it into wages keeps that share in the bank
        var (t2, w2, kept2) = ClubFinance.SplitWindfall(5_200_000, 50, 50, 100, wages: false, wageRoom: long.MaxValue);
        Assert.Equal(2_600_000, t2);
        Assert.Equal(0, w2);
        Assert.Equal(2_600_000, kept2);

        // and wages never past what the club can carry and still break even
        var (_, w3, kept3) = ClubFinance.SplitWindfall(5_200_000, 0, 100, 100, wages: true, wageRoom: 10_000);
        Assert.Equal(10_000, w3);
        Assert.Equal(5_200_000 - 520_000, kept3);

        // nothing to share is nothing shared
        Assert.Equal((0, 0, 0), ClubFinance.SplitWindfall(0, 70, 0, 100, true, 1000));
    }

    // ---- what the board allows ----

    [Fact]
    public void A_careful_board_keeps_most_of_it_and_says_why_without_naming_itself()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Board(game, db, club, careful: 0.9);

        var rule = game.MoneyRule()!;
        Assert.Equal(30, rule.MostToBudgets);
        Assert.Contains("kept", rule.Board);
        Assert.DoesNotContain("careful", rule.Board, StringComparison.OrdinalIgnoreCase);
        var refused = Assert.Throws<InvalidOperationException>(() => game.SetMoneyRule(70, 0, 50));
        Assert.Equal(rule.Board, refused.Message);
        Assert.Equal(30, game.SetMoneyRule(30, 0, 30).ToTransfers);
    }

    [Fact]
    public void A_backed_board_leaves_it_all_to_you()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Board(game, db, club, backed: 0.9);

        var rule = game.SetMoneyRule(60, 40, 100);
        Assert.Equal(100, rule.MostToBudgets);
        Assert.Equal(100, rule.MostOfSales);
        Assert.True(rule.WagesAllowed);
        Assert.Throws<InvalidOperationException>(() => game.SetMoneyRule(35, 0, 50));
    }

    // ---- the month's sharing ----

    [Fact]
    public void Money_beyond_the_plan_is_shared_once_by_the_rule()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Board(game, db, club, backed: 0.9);
        game.SetMoneyRule(70, 0, 50);
        var day = game.Current!.Date;
        // the season starts level with its plan: nothing is beyond it yet
        Assert.Equal(0, game.MoneyRule()!.BeyondPlan);
        game.ShareWindfall(day);

        var before = Budgets(db, club);
        Prize(db, club, 10_000_000);
        Assert.Equal(10_000_000, game.MoneyRule()!.BeyondPlan);
        game.ShareWindfall(day);
        var after = Budgets(db, club);
        Assert.Equal(before.Transfer + 7_000_000, after.Transfer);
        Assert.Equal(before.Wage, after.Wage);

        // the same money is not shared twice
        game.ShareWindfall(day);
        Assert.Equal(after.Transfer, Budgets(db, club).Transfer);
    }

    [Fact]
    public void Nothing_reaches_a_budget_while_the_club_is_in_debt()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Board(game, db, club, backed: 0.9);
        game.SetMoneyRule(100, 0, 50);
        var day = game.Current!.Date;
        game.ShareWindfall(day);

        db.Connection.Execute("UPDATE career_club SET balance = -50000000 WHERE club_id = @club", new { club });
        var before = Budgets(db, club);
        Prize(db, club, 10_000_000);
        game.ShareWindfall(day);
        Assert.Equal(before.Transfer, Budgets(db, club).Transfer);
    }

    [Fact]
    public void With_no_rule_nothing_is_shared_and_a_sale_still_gives_half_to_transfers()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = game.Current!.Date;

        var before = Budgets(db, club);
        Prize(db, club, 10_000_000);
        game.ShareWindfall(day);
        Assert.Equal(before.Transfer, Budgets(db, club).Transfer);
        Assert.Equal((2_500_000L, 0L), game.SaleToBudgets(club, 5_000_000));
    }

    [Fact]
    public void A_sale_fee_follows_the_sale_share_and_the_rule_s_split()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Board(game, db, club, backed: 0.9);
        game.SetMoneyRule(0, 0, 80);
        Assert.Equal((8_000_000L, 0L), game.SaleToBudgets(club, 10_000_000));

        // a club living on its sales keeps half of every fee, whatever was asked
        Board(game, db, club, develops: 0.8, careful: 0.45);
        Assert.Equal((5_000_000L, 0L), game.SaleToBudgets(club, 10_000_000));
    }
}
