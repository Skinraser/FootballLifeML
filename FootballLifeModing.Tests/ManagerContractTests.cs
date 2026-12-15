using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Your contract (docs/manager-contracts.md): one to four seasons from the board and the situation,
/// a length of your own answered from a range the board never shows, a stance on renewing that moves
/// only on a real change, and a contract nobody renewed ending on its day without costing your name.
/// </summary>
public class ManagerContractTests
{
    static (IDisposable Tmp, FootballLifeModing.Data.WorldDb Db, CareerGame Game) Career()
    {
        var year = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, mine) = CalendarYearStartTests.World(year);
        var game = new CareerGame(db, structures);
        game.Start("Manager", mine, seed: 7);
        return (tmp, db, game);
    }

    [Fact]
    public void A_career_starts_on_a_contract_of_one_to_four_seasons_that_ends_on_a_season_end()
    {
        var (tmp, db, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var k = game.OpenContract();
        Assert.NotNull(k);
        Assert.InRange(k.Seasons, 1, 4);
        Assert.True(k.Expires.EndsWith("-06-30") || k.Expires.EndsWith("-12-31"), k.Expires);
        Assert.True(string.CompareOrdinal(k.Expires, game.Require().GameDate) > 0);
        var view = game.Contract();
        Assert.NotNull(view);
        Assert.Equal(CareerGame.ContractStances.None, view.Stance);
    }

    [Theory]
    [InlineData(2, 3, 3, true)]   // one more than the board's: as a rule it goes that far
    [InlineData(2, 5, 3, false)]  // further: the nearest it would sign
    [InlineData(3, 1, 1, true)]   // two fewer: as a rule it lets you
    [InlineData(4, 1, 2, false)]
    public void The_board_answers_a_length_of_yours_once_with_what_it_will_sign(int board, int asked, int seasons, bool agreed)
    {
        var range = (Up: 1, Down: 2, NoLonger: "No further.", NoShorter: "Longer.");
        var (n, ok, said) = CareerGame.AnswerLength(board, asked, range);
        Assert.Equal(seasons, n);
        Assert.Equal(agreed, ok);
        Assert.False(string.IsNullOrEmpty(said));
    }

    [Fact]
    public void A_happy_board_offers_in_the_last_year_says_so_once_and_signing_extends_the_contract()
    {
        var (tmp, db, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var c = game.Require();
        var today = DateOnly.Parse(c.GameDate);
        var k = game.OpenContract()!;
        // six months left, and a board that likes you
        db.Connection.Execute("UPDATE career_manager_contract SET expires = @e WHERE id = @id", new { id = k.Id, e = today.AddMonths(6).ToString("yyyy-MM-dd") });
        db.Connection.Execute("UPDATE career SET board_confidence = 75");
        long Messages() => db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message WHERE data LIKE '%contract-%'");

        game.ReviewContract(game.Require(), game.OpenContract()!, today, verdict: null);
        Assert.Equal(CareerGame.ContractStances.Offer, game.OpenContract()!.Stance);
        Assert.Equal(1, Messages());
        // the next month, nothing has changed: nothing said
        game.ReviewContract(game.Require(), game.OpenContract()!, today.AddMonths(1), verdict: null);
        Assert.Equal(1, Messages());
        // a dip that does not cross the line by its margin leaves the offer where it is
        db.Connection.Execute("UPDATE career SET board_confidence = 50");
        game.ReviewContract(game.Require(), game.OpenContract()!, today.AddMonths(1), verdict: null);
        Assert.Equal(CareerGame.ContractStances.Offer, game.OpenContract()!.Stance);

        var offered = (int)game.OpenContract()!.OfferSeasons!.Value;
        var before = game.OpenContract()!;
        game.TakeContract(offered);
        var after = game.OpenContract()!;
        Assert.NotEqual(before.Id, after.Id);
        Assert.Equal(DateOnly.Parse(before.Expires).AddYears(offered), DateOnly.Parse(after.Expires));
        Assert.Equal("renewed", db.Connection.ExecuteScalar<string>("SELECT why FROM career_manager_contract WHERE id = @id", new { id = before.Id }));
    }

    [Fact]
    public void An_unhappy_board_lets_it_run_and_a_contract_that_runs_out_costs_you_nothing()
    {
        var (tmp, db, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var c = game.Require();
        var today = DateOnly.Parse(c.GameDate);
        var k = game.OpenContract()!;
        db.Connection.Execute("UPDATE career_manager_contract SET expires = @e WHERE id = @id", new { id = k.Id, e = today.AddMonths(4).ToString("yyyy-MM-dd") });
        db.Connection.Execute("UPDATE career SET board_confidence = 30");
        game.ReviewContract(game.Require(), game.OpenContract()!, today, verdict: null);
        Assert.Equal(CareerGame.ContractStances.Run, game.OpenContract()!.Stance);

        // the day after its last
        db.Connection.Execute("UPDATE career_manager_contract SET expires = @e WHERE id = @id", new { id = k.Id, e = today.AddDays(-1).ToString("yyyy-MM-dd") });
        var reputation = game.Require().Reputation;
        var ended = game.ContractDay(today);
        Assert.NotNull(ended);
        Assert.Null(game.OpenContract());
        Assert.Equal(reputation, game.Require().Reputation);
        Assert.Equal("expired", db.Connection.ExecuteScalar<string>("SELECT why FROM career_manager_contract WHERE id = @id", new { id = k.Id }));
        Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy WHERE club_id = @club", new { club = k.ClubId }));
    }

    [Fact]
    public void Asking_too_early_is_turned_down_and_remembered_for_the_season()
    {
        var (tmp, db, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var today = DateOnly.Parse(game.Require().GameDate);
        var k = game.OpenContract()!;
        db.Connection.Execute("UPDATE career_manager_contract SET expires = @e WHERE id = @id", new { id = k.Id, e = today.AddYears(3).ToString("yyyy-MM-dd") });
        var r = game.AskForContract();
        Assert.Equal("no", r.Answer);
        Assert.NotNull(game.OpenContract()!.AskAgain);
        Assert.False(game.Contract()!.CanAsk);
        Assert.Throws<InvalidOperationException>(() => game.AskForContract());
    }

    [Fact]
    public void Turning_an_offer_down_stands_however_happy_the_board_gets()
    {
        var (tmp, db, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var today = DateOnly.Parse(game.Require().GameDate);
        var k = game.OpenContract()!;
        db.Connection.Execute("UPDATE career_manager_contract SET expires = @e WHERE id = @id", new { id = k.Id, e = today.AddMonths(8).ToString("yyyy-MM-dd") });
        db.Connection.Execute("UPDATE career SET board_confidence = 75");
        game.ReviewContract(game.Require(), game.OpenContract()!, today, verdict: null);
        game.DeclineContract();
        db.Connection.Execute("UPDATE career SET board_confidence = 95");
        game.ReviewContract(game.Require(), game.OpenContract()!, today.AddMonths(1), verdict: "met");
        Assert.Equal(CareerGame.ContractStances.Run, game.OpenContract()!.Stance);
    }
}
