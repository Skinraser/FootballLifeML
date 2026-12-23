using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Terms agreed in the last six months of a contract, both ways (docs/transfer-deals-plan.md, 4; CareerGame.PreContracts).</summary>
public class PreContractTests
{
    const int Seed = 4;

    static (TempDir Tmp, WorldDb Db, long Mine, long Theirs, CareerGame Game) Career(string date)
    {
        var (tmp, db, clubs) = CareerTests.League();
        foreach (var k in new[] { clubs[2], clubs[7] }) CareerTests.Pad(db, k, CareerGame.MinSquad + 6);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: Seed);
        db.Connection.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date });
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 900000000, transfer_budget = 900000000, balance = 900000000 WHERE club_id IN @k",
            new { k = new[] { clubs[2], clubs[7] } });
        return (tmp, db, clubs[2], clubs[7], game);
    }

    static long? ClubOf(WorldDb db, long man) => db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @man", new { man });

    /// <summary>A man of theirs who would come: no great loyalty, not above your side.</summary>
    static long Willing(WorldDb db, CareerGame game, long theirs)
    {
        var man = game.SquadList(theirs).Where(p => p.Age is > 21 and < 30 && Personality.Of(Seed, p.Id).Loyalty <= 11).OrderBy(p => p.Level).First().Id;
        db.Connection.Execute("UPDATE contract SET ends = '2027-06-30', release_clause = NULL WHERE player_id = @man", new { man });
        return man;
    }

    [Fact]
    public void Terms_can_be_agreed_from_the_first_of_January_and_he_comes_free_when_his_contract_ends()
    {
        var (tmp, db, mine, theirs, game) = Career("2026-12-31");
        using var _t = tmp;
        using var _d = db;
        var man = Willing(db, game, theirs);
        var wage = game.Player(man).Terms!.Wage * 2;
        Assert.Null(game.Player(man).Summer);
        Assert.Throws<InvalidOperationException>(() => game.SendForSummer(man, wage, 1));

        // out of a window as well: nothing moves until the summer
        db.Connection.Execute("UPDATE career SET game_date = '2027-02-15' WHERE id = 1");
        Assert.Equal("2027-07-01", game.Player(man).Summer!.Joins);
        var budget = db.Connection.ExecuteScalar<long>("SELECT transfer_budget FROM career_club WHERE club_id = @mine", new { mine });
        var sent = game.SendForSummer(man, wage, 1, new ContractExtras(SquadStatus.Rotation, 50_000_000));
        Assert.Equal(("sent", "2027-02-16"), (sent.Answer, sent.Due));
        Assert.Equal("free", game.SentFor(man)!.Kind);
        game.AnswersComing(new DateOnly(2027, 2, 16));

        var deal = Assert.Single(game.AgreedDeals());
        Assert.Equal((man, "free", 0L, "2027-07-01", true), (deal.PlayerId, deal.Kind, deal.Fee, deal.MovesOn, deal.In));
        Assert.Equal(theirs, ClubOf(db, man));
        Assert.Equal(budget, db.Connection.ExecuteScalar<long>("SELECT transfer_budget FROM career_club WHERE club_id = @mine", new { mine }));
        // a yes is final: neither you nor anybody else talks to him now
        Assert.Throws<InvalidOperationException>(() => game.SendOffer(man, 1_000_000, wage, 1));
        // and a window opening does not move him, his contract ending does
        game.CompleteAgreed(new DateOnly(2027, 6, 1));
        Assert.Equal(theirs, ClubOf(db, man));
        db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @man", new { man });
        game.JoinAgreed([(man, theirs)], new DateOnly(2027, 6, 30));
        Assert.Equal(mine, ClubOf(db, man));
        Assert.Equal(("2028-06-30", 50_000_000L, wage), (game.Player(man).Contract!.Ends, game.Player(man).Contract!.ReleaseClause!.Value, game.Player(man).Contract!.Wage));
        Assert.Empty(game.AgreedDeals());
    }

    [Fact]
    public void He_joins_on_the_day_the_season_ends()
    {
        var (tmp, db, mine, theirs, game) = Career("2027-06-28");
        using var _t = tmp;
        using var _d = db;
        var man = Willing(db, game, theirs);
        var wage = game.Player(man).Terms!.Wage * 2;
        Assert.Equal("agreed", game.ForSummer(man, wage, 1, CareerGame.OfferStep.Now).Answer);
        game.Summer(new DateOnly(2027, 6, 30));
        Assert.Equal(mine, ClubOf(db, man));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer WHERE player_id = @man AND fee > 0", new { man }));
    }

    static long Star(WorldDb db, CareerGame game, long theirs)
    {
        var man = game.SquadList().First(p => p.Age is > 21 and < 29 && Personality.Of(Seed, p.Id) is { Ambition: >= 14, Loyalty: <= 11 }).Id;
        db.Connection.Execute("UPDATE player SET registered_position = @cb, level = 97 WHERE id = @man", new { man, cb = Positions.CB });
        db.Connection.Execute("UPDATE contract SET status = 'key', ends = '2027-06-30', release_clause = NULL WHERE player_id = @man", new { man });
        db.Connection.Execute("INSERT OR REPLACE INTO career_strength (club_id, season, strength) VALUES (@theirs, 2026, 95)", new { theirs });
        db.Connection.Execute("UPDATE career_club SET wage_budget = 2000000000, transfer_budget = 0 WHERE club_id = @theirs", new { theirs });
        return man;
    }

    [Fact]
    public void A_man_you_were_warned_about_agrees_with_a_bigger_club_and_is_still_yours_to_sell()
    {
        var (tmp, db, mine, theirs, game) = Career("2027-01-18");
        using var _t = tmp;
        using var _d = db;
        var man = Star(db, game, theirs);
        var d = new DateOnly(2027, 1, 18);
        // never without a warning, and never the week of it
        game.AgreeElsewhere(d);
        Assert.Empty(game.AgreedDeals());
        db.Connection.Execute("INSERT INTO career_circled (player_id, contract_ends, told) VALUES (@man, '2027-06-30', '2027-01-11')", new { man });
        game.AgreeElsewhere(d);
        Assert.Empty(game.AgreedDeals());
        db.Connection.Execute("UPDATE career_circled SET told = '2027-01-04'");
        db.Connection.Execute("INSERT INTO career_conversation (date, who, topic, club_id, about_player_id, question) VALUES ('2027-01-16', 'player', 'contract', @mine, @man, 'x')", new { mine, man });
        game.AgreeElsewhere(d);

        var deal = Assert.Single(game.AgreedDeals());
        Assert.Equal((man, theirs, false), (deal.PlayerId, deal.ToClubId, deal.In));
        Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT lapsed FROM career_conversation WHERE about_player_id = @man AND topic = 'contract'", new { man }));
        Assert.StartsWith("Joins ", game.SquadList().First(p => p.Id == man).Leaving);
        Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message WHERE link_id = @man AND json_extract(data, '$.card') = 'leaving'", new { man }));
        Assert.Throws<InvalidOperationException>(() => game.Talk(man, 1_000_000, 1));

        // a bid from the club he is going to can be taken, and he goes now for the money
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 900000000 WHERE club_id = @theirs", new { theirs });
        db.Connection.Execute("""
            INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires) VALUES ('2027-01-18', @man, @theirs, 5000000, 'pending', '2027-01-25')
            """, new { man, theirs });
        game.AcceptOffer(game.Offers().Single(o => o.PlayerId == man).Id);
        Assert.Equal(theirs, ClubOf(db, man));
        Assert.Empty(game.AgreedDeals());
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer_agreed"));
    }

    [Fact]
    public void A_man_who_told_you_he_will_not_sign_was_warning_enough()
    {
        var (tmp, db, mine, theirs, game) = Career("2027-02-15");
        using var _t = tmp;
        using var _d = db;
        var man = Star(db, game, theirs);
        db.Connection.Execute("""
            INSERT INTO career_renewal (player_id, club_id, contract_ends, talked_on, answer, reason, offer) VALUES (@man, @mine, '2027-06-30', '2027-01-10', 'refused', 'x', 0)
            """, new { man, mine });
        game.AgreeElsewhere(new DateOnly(2027, 2, 15));
        Assert.Equal(man, Assert.Single(game.AgreedDeals()).PlayerId);
    }
}
