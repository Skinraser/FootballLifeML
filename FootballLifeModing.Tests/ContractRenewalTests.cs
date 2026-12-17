using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Extending a contract adds to the one he has. The seasons you offer are not the length of a new
/// deal starting today — read that way, a player who would only sign for one more year could
/// never be kept at all, because the single season he would give you ended on the day his
/// contract already ended (CareerGame.Renew).
/// </summary>
public class ContractRenewalTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 4);
        return (tmp, db, game, clubs);
    }

    /// <summary>Puts a player on a contract that runs out at the end of the season being played.</summary>
    static void EndsThisSeason(WorldDb db, long player) =>
        db.Connection.Execute("UPDATE contract SET ends = '2027-06-30' WHERE player_id = @player", new { player });

    [Fact]
    public void A_season_is_added_to_the_contract_he_has()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;

        // a man content to stay (Sim/Renewal.cs): this is about the arithmetic of the deal, not his answer
        var player = game.SquadList().First(p => p.Age < 30 && Personality.Of(4, p.Id).Ambition <= 10).Id;
        EndsThisSeason(db, player);

        // one season on a deal running to the end of 2026/27 takes it to the end of 2027/28
        var terms = game.Player(player).Terms!;
        var once = game.Renew(player, terms.Wage, 1);
        Assert.Equal("2028-06-30", once.Contract!.Ends);

        // and again, from where it now runs rather than from today
        var again = game.Player(player).Terms!;
        var twice = game.Renew(player, again.Wage, 2);
        Assert.Equal("2030-06-30", twice.Contract!.Ends);
    }

    [Fact]
    public void A_player_who_will_only_sign_for_one_more_year_can_still_be_kept()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;

        // 34 on the day the career starts, so he will add one season and no more
        var player = game.SquadList()[0].Id;
        db.Connection.Execute("UPDATE player SET birth_date = '1992-05-01' WHERE id = @player", new { player });
        EndsThisSeason(db, player);

        var terms = game.Player(player).Terms!;
        Assert.Equal(1, terms.MaxYears);

        // the one season he will give you is a season more than he had, so keeping him is possible
        var kept = game.Renew(player, terms.Wage, 1);
        Assert.Equal("2028-06-30", kept.Contract!.Ends);

        // and more than he will give is still refused
        Assert.Throws<ArgumentException>(() => game.Renew(player, terms.Wage, 2));
    }

    [Fact]
    public void A_contract_that_has_already_run_out_is_counted_from_this_season()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;

        var player = game.SquadList().First(p => p.Age < 30).Id;
        // a deal that ended before the career reached today: there is nothing to add to, so a
        // season takes him to the end of the season being played
        db.Connection.Execute("UPDATE contract SET ends = '2025-06-30' WHERE player_id = @player", new { player });

        var terms = game.Player(player).Terms!;
        var signed = game.Renew(player, terms.Wage, 1);
        Assert.Equal("2027-06-30", signed.Contract!.Ends);
        Assert.Equal(2026, int.Parse(game.Info().Season![..4], CultureInfo.InvariantCulture));
    }
}
