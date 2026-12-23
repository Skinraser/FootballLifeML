using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Several clubs after one of your players, and leaking a bid (docs/transfer-deals-plan.md, 7; CareerGame.Bidding).</summary>
public class BiddingTests
{
    static readonly DateOnly Day = new(2026, 7, 6);

    static (TempDir Tmp, WorldDb Db, long[] Clubs, CareerGame Game, long Man) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        foreach (var k in new[] { clubs[3], clubs[5], clubs[7] }) CareerTests.Pad(db, k, CareerGame.MinSquad + 6);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        db.Connection.Execute("UPDATE career SET game_date = '2026-07-06' WHERE id = 1");
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 900000000, transfer_budget = 900000000, balance = 900000000");
        // a fresh test career keeps no strengths, which is what the world is read by
        db.Connection.Execute("INSERT OR REPLACE INTO career_strength (club_id, season, strength) SELECT club_id, 2026, avg(level) FROM player WHERE club_id IS NOT NULL GROUP BY club_id");
        // somebody both would take, who would go to either
        var man = game.SquadList(clubs[3]).Where(p => p.Age is > 20 and < 29).OrderBy(p => p.Level)
            .First(p => new[] { clubs[5], clubs[7] }.All(k => game.WouldJoin(p.Id, k, Day).Goes)).Id;
        return (tmp, db, clubs.ToArray(), game, man);
    }

    static void Bid(WorldDb db, long id, long man, long buyer, long fee) => db.Connection.Execute("""
        INSERT INTO transfer_offer (id, date, player_id, buyer_club_id, fee, status, expires) VALUES (@id, '2026-07-06', @man, @buyer, @fee, 'pending', '2026-07-07')
        """, new { id, man, buyer, fee });

    static (string Status, long Fee, string Expires) Offer(WorldDb db, long id) =>
        db.Connection.QuerySingle<(string, long, string)>("SELECT status, fee, expires FROM transfer_offer WHERE id = @id", new { id });

    [Theory]
    [InlineData(12_000_000, 12_245_000, 12_700_000, 12_300_000)]  // round figures would only repeat the bid
    [InlineData(15_000_000, 19_600_000, 40_000_000, 20_000_000)]
    [InlineData(15_000_000, 19_600_000, 16_100_000, 16_100_000)]  // all it has
    public void A_raise_is_always_more_than_the_bid_it_answers(long fee, double aim, long room, long bid) =>
        Assert.Equal(bid, CareerGame.Over(fee, aim, room));

    [Fact]
    public void Clubs_told_about_each_other_go_over_the_best_bid_until_one_stops_and_never_past_their_limit()
    {
        var (tmp, db, clubs, game, man) = Career();
        using var _t = tmp;
        using var _d = db;
        var value = game.QuoteSale(man).Worth;
        Bid(db, 901, man, clubs[5], Economy.Round(value * 0.6));
        Assert.Throws<InvalidOperationException>(() => game.TellBidders(man));
        Bid(db, 902, man, clubs[7], Economy.Round(value * 0.5));

        game.TellBidders(man);
        Assert.Equal("2026-07-08", game.BidTalk(man).Due);
        // their bids do not lapse while they think, and nobody is told twice
        Assert.Equal("2026-07-08", Offer(db, 901).Expires);
        Assert.Throws<InvalidOperationException>(() => game.TellBidders(man));
        game.BidRounds(Day.AddDays(1));
        Assert.Equal(Economy.Round(value * 0.6), Offer(db, 901).Fee);
        game.BidRounds(Day.AddDays(2));
        Assert.True(Offer(db, 902).Fee > Economy.Round(value * 0.6));
        Assert.True(Offer(db, 901).Fee > Offer(db, 902).Fee);

        // round after round, it ends with one club, at a price it can pay
        var best = Offer(db, 901).Fee;
        for (var i = 0; i < 40 && game.Offers().Count > 1; i++)
        {
            game.TellBidders(man);
            game.BidRounds(Day.AddDays(2));
            var now = game.Offers().Max(o => o.Fee);
            Assert.True(now >= best);
            best = now;
        }
        var left = Assert.Single(game.Offers());
        Assert.InRange(left.Fee, best, (long)(value * 2.3));
        Assert.True(left.Fee > left.Was);
        Assert.Contains(game.BidTalk(man).Clubs, k => k.Out);
        game.AcceptOffer(left.Id);
        Assert.Equal(left.BuyerId, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @man", new { man }));
    }

    [Fact]
    public void A_club_with_nothing_left_stops_and_the_other_does_not_bid_against_itself()
    {
        var (tmp, db, clubs, game, man) = Career();
        using var _t = tmp;
        using var _d = db;
        var fee = Economy.Round(game.QuoteSale(man).Worth * 0.8);
        Bid(db, 901, man, clubs[5], fee);
        Bid(db, 902, man, clubs[7], fee / 2);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = @b WHERE club_id = @k", new { b = fee / 2, k = clubs[7] });
        game.TellBidders(man);
        game.BidRounds(Day.AddDays(2));
        Assert.Equal("stopped", Offer(db, 902).Status);
        Assert.Equal(("pending", fee), (Offer(db, 901).Status, Offer(db, 901).Fee));
    }

    [Theory]
    [InlineData(0.6, "pending")]
    [InlineData(3.0, "withdrawn")]
    public void A_leaked_bid_is_raised_by_a_club_with_more_to_spend_and_withdrawn_by_one_at_its_limit(double share, string then)
    {
        var (tmp, db, clubs, game, man) = Career();
        using var _t = tmp;
        using var _d = db;
        var fee = Economy.Round(game.QuoteSale(man).Worth * share);
        Bid(db, 901, man, clubs[5], fee);
        var read = game.BidTalk(man).Leak;
        Assert.Equal(4, read.Count);
        game.LeakOffer(901);
        // once, and there is nothing more to read about it
        Assert.Throws<InvalidOperationException>(() => game.LeakOffer(901));
        Assert.Empty(game.BidTalk(man).Leak);
        Assert.Equal("2026-07-09", Offer(db, 901).Expires);
        game.LeaksHeard(Day.AddDays(3));

        Assert.Equal(then, Offer(db, 901).Status);
        if (then == "pending") Assert.True(Offer(db, 901).Fee > fee);
        // the assistant said who would come, and that is who came
        var came = db.Connection.Query<(string Name, long Fee)>(
            "SELECT c.name, o.fee FROM transfer_offer o JOIN club c ON c.id = o.buyer_club_id WHERE o.player_id = @man AND o.id <> 901", new { man }).ToList();
        Assert.All(came, k => Assert.True(k.Fee >= fee && read[0].Text.Contains(k.Name)));
        Assert.Equal(came.Count == 0, read[0].Text.Contains("bluff"));
        Assert.Equal(1L, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message WHERE json_extract(data, '$.card') = 'bids'"));
    }

    [Fact]
    public void A_leak_brings_the_clubs_that_need_him()
    {
        var (tmp, db, clubs, game, man) = Career();
        using var _t = tmp;
        using var _d = db;
        // a club he would be a clear step up for
        db.Connection.Execute("UPDATE player SET level = (SELECT level FROM player WHERE id = @man) - 12 WHERE club_id = @k", new { man, k = clubs[7] });
        db.Connection.Execute("UPDATE career_strength SET strength = (SELECT level FROM player WHERE id = @man) WHERE club_id = @k", new { man, k = clubs[7] });
        Bid(db, 901, man, clubs[5], Economy.Round(game.QuoteSale(man).Worth * 0.6));
        game.LeakOffer(901);
        game.LeaksHeard(Day.AddDays(3));
        Assert.Contains(game.Offers(), o => o.Id != 901 && o.BuyerId == clubs[7]);
        Assert.NotEmpty(game.BidTalk(man).Tell);
    }

    [Fact]
    public void He_is_not_sold_to_a_club_he_will_not_join()
    {
        var (tmp, db, clubs, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList(clubs[3]).Where(p => p.Age is > 20 and < 30).OrderByDescending(p => Personality.Of(7, p.Id).Ambition).First().Id;
        db.Connection.Execute("UPDATE career_strength SET strength = (SELECT level FROM player WHERE id = @man) - 40 WHERE club_id = @k", new { man, k = clubs[5] });
        Bid(db, 901, man, clubs[5], 5_000_000);
        Assert.False(Assert.Single(game.BidTalk(man).Clubs).Goes);
        Assert.Throws<InvalidOperationException>(() => game.AcceptOffer(901));
        Assert.Equal("pending", Offer(db, 901).Status);
    }
}
