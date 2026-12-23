using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>The role and the release clause in a contract, and bigger clubs circling (docs/transfer-deals-plan.md, 1.4, 1.5 and 5; CareerGame.ContractExtras).</summary>
public class ContractExtrasTests
{
    const int Seed = 4;
    static readonly Personality Ambitious = new(18, 8, 10, 10, 10), Content = new(4, 16, 10, 10, 10);

    static (TempDir Tmp, WorldDb Db, long Mine, long Theirs, CareerGame Game) Career(string date = "2026-07-06")
    {
        var (tmp, db, clubs) = CareerTests.League();
        foreach (var k in new[] { clubs[2], clubs[7] }) CareerTests.Pad(db, k, CareerGame.MinSquad + 6);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: Seed);
        db.Connection.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date });
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000, transfer_budget = 900000000, balance = 900000000 WHERE club_id IN @k",
            new { k = new[] { clubs[2], clubs[7] } });
        return (tmp, db, clubs[2], clubs[7], game);
    }

    /// <summary>A man of yours who plays, is a good deal better than the side, and wants more than it.</summary>
    static long Star(WorldDb db, CareerGame game)
    {
        var man = game.SquadList().First(p => p.Age is > 21 and < 30 && Personality.Of(Seed, p.Id) is { Ambition: >= 14, Loyalty: <= 12 }).Id;
        db.Connection.Execute("UPDATE player SET level = min(95, level + 14) WHERE id = @man", new { man });
        db.Connection.Execute("UPDATE contract SET status = 'key', ends = '2027-06-30', release_clause = NULL WHERE player_id = @man", new { man });
        return man;
    }

    [Fact]
    public void A_bigger_role_costs_less_a_smaller_one_more_and_a_clause_matters_only_to_a_man_who_would_use_it()
    {
        Assert.True(ContractAsk.ForRole(Ambitious, SquadStatus.Regular, SquadStatus.Key) < 0);
        Assert.True(ContractAsk.ForRole(Ambitious, SquadStatus.Regular, SquadStatus.Backup) > 0);
        Assert.Equal(0, ContractAsk.ForRole(Ambitious, SquadStatus.Regular, SquadStatus.Regular));
        const long worth = 20_000_000;
        var near = ContractAsk.ForClause(Ambitious, worth, 22_000_000, 6);
        Assert.True(near < ContractAsk.ForClause(Ambitious, worth, 45_000_000, 6));
        Assert.InRange(near, -ContractAsk.MostForClause, 0);
        Assert.Equal(0, ContractAsk.ForClause(Ambitious, worth, 22_000_000, -2));
        Assert.Equal(0, ContractAsk.ForClause(Content, worth, 22_000_000, 6));
        Assert.Equal(0, ContractAsk.ForClause(Ambitious, worth, null, 6));
        Assert.True(ContractAsk.HisClause(Ambitious, worth) > worth);
    }

    [Fact]
    public void What_he_asks_with_a_role_is_what_he_signs_for_and_the_role_is_a_promise()
    {
        var (tmp, db, mine, _, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First(p => p.Age < 30 && Personality.Of(Seed, p.Id) is { Loyalty: >= 11, Ambition: <= 11 }).Id;
        db.Connection.Execute("UPDATE contract SET status = 'rotation' WHERE player_id = @man", new { man });
        var extras = new ContractExtras(SquadStatus.Regular);
        var ask = game.CountContract(man, extras);
        Assert.True(ask.Promise);
        Assert.True(ask.Ask < ask.Plain);

        var r = game.Talk(man, ask.Ask, 1, extras);
        Assert.Equal("accepted", r.Answer);
        Assert.Equal(SquadStatus.Regular, game.Player(man).Contract!.Status);
        var promise = Assert.Single(game.Promises(), x => x.PlayerId == man);
        Assert.Equal((CareerGame.PromiseKinds.Role, "2027-01-01"), (promise.Kind, promise.Due));
    }

    [Fact]
    public void An_ambitious_man_above_your_side_names_the_clause_he_would_sign_with()
    {
        var (tmp, db, mine, _, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = Star(db, game);
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_budget + 1000000000");
        var wage = game.Player(man).Terms!.Wage;
        var r = game.Talk(man, wage, 1, new ContractExtras(SquadStatus.Key));
        Assert.Equal("clause", r.Answer);
        Assert.NotNull(r.Clause);
        // nothing is settled by it: he is asked again with the clause, and signs
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_renewal WHERE player_id = @man", new { man }));
        Assert.Equal("clause", game.Talk(man, wage, 1, new ContractExtras(SquadStatus.Key, r.Clause * 2)).Answer);
        // and the money stays where the talks have it, though his terms move with the squad around him
        db.Connection.Execute("UPDATE player SET level = level - 6 WHERE club_id = @mine AND id <> @man", new { mine, man });
        Assert.Equal(r.Asking, game.Talk(man, wage, 1, new ContractExtras(SquadStatus.Key)).Asking);
        var extras = new ContractExtras(SquadStatus.Key, r.Clause);
        Assert.Equal("accepted", game.Talk(man, game.CountContract(man, extras).Ask, 1, extras).Answer);
        Assert.Equal(r.Clause, game.Player(man).Contract!.ReleaseClause);
    }

    [Fact]
    public void The_clause_he_asked_for_comes_back_with_his_answer()
    {
        var (tmp, db, _, _, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = Star(db, game);
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_budget + 1000000000");
        Assert.Equal("sent", game.SendTerms(man, game.Player(man).Terms!.Wage, 1, new ContractExtras(SquadStatus.Key)).Answer);
        game.AnswersComing(new DateOnly(2026, 7, 7));
        var s = game.SentFor(man)!;
        Assert.Equal(("answered", "clause", SquadStatus.Key), (s.Status, s.Answer, s.Contract!.Role));
        Assert.NotNull(s.ClauseAsked);
    }

    [Fact]
    public void A_clause_you_give_a_man_you_buy_is_in_his_contract()
    {
        var (tmp, db, _, theirs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList(theirs).OrderBy(p => p.Level).First().Id;
        db.Connection.Execute("UPDATE contract SET release_clause = 1000 WHERE player_id = @man", new { man });
        var extras = new ContractExtras(SquadStatus.Rotation, 50_000_000);
        var ask = game.CountContract(man, extras).Ask;
        var r = game.Offer(man, 1_000, ask * 2, 1, extras: extras);
        Assert.Equal("accepted", r.Answer);
        Assert.Equal((SquadStatus.Rotation, 50_000_000L), (game.Player(man).Contract!.Status, game.Player(man).Contract!.ReleaseClause!.Value));
    }

    [Theory]
    [InlineData("2026-07-07", true)]
    [InlineData("2026-07-07", false)]
    public void A_paid_clause_is_his_to_answer(string day, bool more)
    {
        var (tmp, db, mine, theirs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().OrderBy(p => p.Level).First().Id;
        var paid = game.Player(man).Wage;
        db.Connection.Execute("""
            INSERT INTO career_clause_paid (player_id, club_id, buyer_club_id, clause, wage, paid, due, status)
            VALUES (@man, @mine, @theirs, 5000000, @wage, '2026-07-06', '2026-07-07', 'open')
            """, new { man, mine, theirs, wage = more ? paid * 3 : 1 });
        game.ClauseAnswers(DateOnly.Parse(day));
        Assert.Equal(more ? theirs : mine, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @man", new { man }));
        Assert.Equal(more ? "gone" : "stayed", db.Connection.ExecuteScalar<string>("SELECT status FROM career_clause_paid"));
    }

    [Fact]
    public void Bigger_clubs_are_named_once_for_a_contract()
    {
        var (tmp, db, mine, theirs, game) = Career("2027-01-04");
        using var _t = tmp;
        using var _d = db;
        var man = Star(db, game);
        // better than anybody they have, where every side has a place whatever its shape
        db.Connection.Execute("UPDATE player SET registered_position = @cb, level = 97 WHERE id = @man", new { man, cb = Positions.CB });
        // a club nearly as strong as he is, with the money for him
        db.Connection.Execute("INSERT OR REPLACE INTO career_strength (club_id, season, strength) VALUES (@theirs, 2026, 95)", new { theirs });
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 2000000000 WHERE club_id = @theirs", new { theirs });
        var d = new DateOnly(2027, 1, 4);
        Assert.Contains(game.Interest(man, d, 3), x => x.Club == theirs);
        game.ClubsCircling(d);
        game.ClubsCircling(d.AddDays(7));
        Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message WHERE subject LIKE 'Bigger clubs are watching%' AND link_id = @man", new { man }));
    }
}
