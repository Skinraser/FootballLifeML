using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// What a player costs for the time left on his deal (CareerGame.FeeValue, docs/contracts.md part 4):
/// next to nothing from four years down to a year and a half, then less over his last three windows.
/// </summary>
public class FeeValueTests
{
    static readonly DateOnly Day = new(2027, 1, 4);

    [Fact]
    public void A_long_deal_and_a_deal_of_eighteen_months_cost_the_same()
    {
        Assert.Equal(20_000_000, CareerGame.FeeValue(20_000_000, "2030-06-30", Day));
        Assert.Equal(20_000_000, CareerGame.FeeValue(20_000_000, "2028-07-31", Day));
    }

    [Fact]
    public void Over_his_last_windows_he_costs_less_and_less()
    {
        var year = CareerGame.FeeValue(20_000_000, "2028-01-31", Day);
        var half = CareerGame.FeeValue(20_000_000, "2027-08-31", Day);
        var summer = CareerGame.FeeValue(20_000_000, "2027-06-30", Day);
        Assert.True(year < 20_000_000 && half < year && summer < half, $"{year}, {half}, {summer}");
    }

    [Fact]
    public void A_man_with_no_contract_is_worth_what_he_is()
    {
        Assert.Equal(20_000_000, CareerGame.FeeValue(20_000_000, null, Day));
    }

    [Fact]
    public void Your_own_man_is_priced_lower_as_his_deal_runs_down()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 4);
        var p = game.SquadList().OrderByDescending(x => x.Level).First();

        db.Connection.Execute("UPDATE contract SET ends = '2030-06-30' WHERE player_id = @id", new { id = p.Id });
        var long_ = game.SuggestedAsking(clubs[2], p.Id, p.Level, p.Age, Day);
        db.Connection.Execute("UPDATE contract SET ends = '2027-06-30' WHERE player_id = @id", new { id = p.Id });
        var ending = game.SuggestedAsking(clubs[2], p.Id, p.Level, p.Age, Day);
        Assert.True(ending < long_, $"{ending} is not under {long_}");
    }
}
