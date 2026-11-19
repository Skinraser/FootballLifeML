using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// A move a player wanted and his club turned down (CareerGame.Suitors, docs/contracts.md part 6):
/// he will not sign again there, and when his deal ends he joins the club that wanted him, on its terms.
/// </summary>
public class SuitorTests
{
    static readonly Personality Ordinary = new(10, 10, 10, 10, 10);
    static readonly Personality Ambitious = new(19, 10, 10, 10, 10);
    static readonly Personality Loyal = new(10, 20, 10, 10, 10);

    [Fact]
    public void A_bigger_club_or_much_more_money_is_a_move_a_man_minds_losing()
    {
        // a side five levels better: an ambitious man wants it, an ordinary one only with money on top
        Assert.True(Wishes.WantsMove(Ambitious, 80, own: 78, buyer: 83, age: 26, offered: 50_000, paid: 50_000));
        Assert.False(Wishes.WantsMove(Ordinary, 80, own: 78, buyer: 79, age: 26, offered: 50_000, paid: 50_000));
        Assert.True(Wishes.WantsMove(Ordinary, 80, own: 78, buyer: 83, age: 26, offered: 65_000, paid: 50_000));
        // a man who loves his club does not hold it against it
        Assert.False(Wishes.WantsMove(Loyal, 80, own: 78, buyer: 83, age: 26, offered: 65_000, paid: 50_000));
        // and less money than he earns is no move he wanted
        Assert.False(Wishes.WantsMove(Ambitious, 80, own: 78, buyer: 84, age: 26, offered: 30_000, paid: 50_000));
    }

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 4);
        return (tmp, db, game, clubs);
    }

    static void Wanted(WorldDb db, long player, long club, long suitor, long wage) =>
        db.Connection.Execute("INSERT INTO career_suitor (player_id, club_id, suitor_id, wage, since) VALUES (@player, @club, @suitor, @wage, '2026-08-01')",
            new { player, club, suitor, wage });

    [Fact]
    public void A_man_whose_move_was_turned_down_will_not_sign_again()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var club = clubs[5];
        db.Connection.Execute("UPDATE contract SET ends = '2027-06-30' WHERE club_id = @club", new { club });
        var day = new DateOnly(2027, 1, 4);
        var man = game.PlanOf(club, day).First(p => p.Value == SquadRole.Starter).Key;
        Wanted(db, man, club, clubs[1], 40_000);

        game.RenewalTalks(day);
        var (answer, reason) = db.Connection.QuerySingle<(string, string)>(
            "SELECT answer, reason FROM career_renewal WHERE player_id = @man", new { man });
        Assert.Equal("refused", answer);
        Assert.Equal(Wishes.Turned, reason);
    }

    [Fact]
    public void When_his_deal_ends_he_joins_the_club_that_wanted_him_on_its_terms()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var (club, suitor) = (clubs[5], clubs[1]);
        var man = db.Connection.QueryFirst<long>("SELECT player_id FROM contract WHERE club_id = @club ORDER BY wage DESC", new { club });
        Wanted(db, man, club, suitor, 12_000);
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 1000000 WHERE club_id = @suitor", new { suitor });

        // his deal has run out and he has left as a free agent
        db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @man", new { man });
        db.Connection.Execute("DELETE FROM contract WHERE player_id = @man", new { man });
        game.JoinSuitors([(man, club)], new DateOnly(2027, 7, 1));

        Assert.Equal(suitor, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @man", new { man }));
        Assert.Equal(12_000, db.Connection.ExecuteScalar<long>("SELECT wage FROM contract WHERE player_id = @man", new { man }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT fee FROM transfer WHERE player_id = @man ORDER BY id DESC LIMIT 1", new { man }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_suitor"));
    }

    [Fact]
    public void A_club_that_cannot_pay_him_any_more_does_not_get_him()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var (club, suitor) = (clubs[5], clubs[1]);
        var man = db.Connection.QueryFirst<long>("SELECT player_id FROM contract WHERE club_id = @club", new { club });
        Wanted(db, man, club, suitor, 50_000);
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill WHERE club_id = @suitor", new { suitor });
        db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @man", new { man });
        db.Connection.Execute("DELETE FROM contract WHERE player_id = @man", new { man });
        game.JoinSuitors([(man, club)], new DateOnly(2027, 7, 1));
        Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @man", new { man }));
    }

    [Fact]
    public void Your_player_whose_move_you_turned_down_will_not_talk_about_a_new_deal()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = db.Connection.QueryFirst<long>("SELECT player_id FROM contract WHERE club_id = @club", new { club = clubs[2] });
        Wanted(db, man, clubs[2], clubs[1], 40_000);
        var card = game.Player(man);
        var r = game.Talk(man, card.Terms!.Wage * 2, 1);
        Assert.NotEqual("accepted", r.Answer);
        Assert.Contains("turned down", r.Message);
    }
}
