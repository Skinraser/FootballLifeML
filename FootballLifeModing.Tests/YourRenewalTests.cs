using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Your players decide on a new contract the way every other club's players do (Sim/Renewal.cs,
/// CareerGame.YourRenewal): the money is argued afterwards, but no wage keeps a man who is not
/// playing, is better than your side and ambitious, or whose request to leave you turned down.
/// </summary>
public class YourRenewalTests
{
    const int Seed = 4;

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: Seed);
        return (tmp, db, game, clubs);
    }

    static void EndsThisSeason(WorldDb db, long player) =>
        db.Connection.Execute("UPDATE contract SET ends = '2027-06-30' WHERE player_id = @player", new { player });

    /// <summary>A man of yours who is far better than the side, has sat in the reserves for two years, and is ambitious.</summary>
    static long Wasted(WorldDb db, CareerGame game)
    {
        var man = game.SquadList().First(p => Personality.Of(Seed, p.Id) is { Ambition: >= 14, Loyalty: <= 10 }).Id;
        db.Connection.Execute("UPDATE player SET level = 92 WHERE id = @man", new { man });
        db.Connection.Execute("UPDATE contract SET status = 'backup', starts = '2024-07-01' WHERE player_id = @man", new { man });
        EndsThisSeason(db, man);
        return man;
    }

    [Fact]
    public void An_ambitious_man_who_is_not_playing_will_not_sign_whatever_the_wage()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = Wasted(db, game);

        // room for any wage: money is not what stops him
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_budget + 1000000000");
        var asked = game.Player(man).Terms!.Wage;
        var r = game.Talk(man, asked * 2, 1);
        Assert.Equal("declined", r.Answer);

        var (answer, reason) = db.Connection.QuerySingle<(string, string)>(
            "SELECT answer, reason FROM career_renewal WHERE player_id = @man", new { man });
        Assert.Equal("refused", answer);
        Assert.NotEqual(RenewalReason.Happy, reason);
        Assert.Equal("2027-06-30", game.Player(man).Contract!.Ends);
    }

    [Fact]
    public void A_no_stands_for_the_rest_of_his_deal()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First().Id;
        EndsThisSeason(db, man);
        var mine = db.Connection.ExecuteScalar<long>("SELECT club_id FROM contract WHERE player_id = @man", new { man });
        db.Connection.Execute("""
            INSERT INTO career_renewal (player_id, club_id, contract_ends, talked_on, answer, reason, offer)
            VALUES (@man, @mine, '2027-06-30', '2026-07-01', 'refused', @reason, 1000)
            """, new { man, mine, reason = RenewalReason.StepUp });

        var r = game.Talk(man, game.Player(man).Terms!.Wage * 3, 1);
        Assert.Equal("declined", r.Answer);
        Assert.Contains("already turned down", r.Message);
    }

    [Fact]
    public void A_man_you_would_not_let_go_will_not_sign_again()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First().Id;
        EndsThisSeason(db, man);
        db.Connection.Execute("INSERT INTO career_request (player_id, asked, status, answered) VALUES (@man, '2026-07-01', 'refused', '2026-07-02')",
            new { man });

        var r = game.Talk(man, game.Player(man).Terms!.Wage * 2, 1);
        Assert.Equal("declined", r.Answer);
        Assert.Equal(Wishes.Reason, db.Connection.ExecuteScalar<string>("SELECT reason FROM career_renewal WHERE player_id = @man", new { man }));
    }

    [Fact]
    public void A_loyal_man_who_plays_signs_at_his_figure()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var squad = game.SquadList();
        var man = squad.First(p => p.Age < 30 && Personality.Of(Seed, p.Id) is { Loyalty: >= 14, Ambition: <= 11 }).Id;
        // as good as the best of the side, and its first choice
        var top = squad.Max(p => p.Level);
        db.Connection.Execute("UPDATE player SET level = @top WHERE id = @man", new { man, top });
        db.Connection.Execute("UPDATE contract SET status = 'key' WHERE player_id = @man", new { man });
        EndsThisSeason(db, man);

        var r = game.Talk(man, game.Player(man).Terms!.Wage, 2);
        Assert.Equal("accepted", r.Answer);
        Assert.Equal("2029-06-30", game.Player(man).Contract!.Ends);
    }
}
