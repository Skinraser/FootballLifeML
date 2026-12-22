using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Clubs coming in for your players. They used to be drawn from your own league and nowhere else,
/// so a good player at a club in a small country was invisible to everybody outside it and the
/// one thing a career of that kind ends in — somebody bigger coming for your best player — could
/// not happen at all (CareerGame.Market, BidForYours).
/// </summary>
public class BidsForYoursTests
{
    static int Season => WorldSeasonTests.Season;

    /// <summary>Runs the Mondays of the summer window, which is when a club may come in for one.</summary>
    static void Mondays(CareerGame game, long club, int weeks)
    {
        for (var i = 0; i < weeks * 9; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match" && game.NextToPlay(club) is { } next) game.Simulate(next);
        }
    }

    [Fact]
    public void A_club_from_another_country_can_come_in_for_one_of_yours()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);

        var myLeague = db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @club", new { club = mine });
        // nobody in your own division has a penny, so any bid at all has to come from outside it
        // — which under the old rule, where only your own league was ever looked at, meant none
        db.Connection.Execute("""
            UPDATE career_club SET transfer_budget = 0
            WHERE club_id IN (SELECT id FROM club WHERE competition_id = @myLeague)
            """, new { myLeague });
        var abroad = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM career_strength s JOIN club c ON c.id = s.club_id
            WHERE c.competition_id IS NOT NULL AND c.competition_id <> @myLeague
            """, new { myLeague });
        Assert.True(abroad > 0, "the test world has nobody outside your league at all");
        // a club bids only with a reason — he would be a clear step up in its eleven — so one of
        // yours stands out: in this world every man of yours is a 57, no better than any buyer's starters
        db.Connection.Execute("""
            UPDATE player SET level = 65
            WHERE id = (SELECT id FROM player WHERE club_id = @mine AND youth = 0 AND registered_position <> 0 LIMIT 1)
            """, new { mine });

        Mondays(game, mine, weeks: 60);

        var bidders = db.Connection.Rows<(long Buyer, long Competition)>("""
            SELECT o.buyer_club_id, c.competition_id FROM transfer_offer o JOIN club c ON c.id = o.buyer_club_id
            """);
        Assert.NotEmpty(bidders);
        Assert.All(bidders, b =>
        {
            Assert.NotEqual(mine, b.Buyer);
            Assert.NotEqual(myLeague, b.Competition);
        });
    }

    [Fact]
    public void A_bid_says_where_the_club_that_made_it_plays()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        // a club bids only with a reason (docs/world-market-plan.md, item 2): one man of yours
        // stands out, where every other is a 57 and a step up for nobody
        db.Connection.Execute("""
            UPDATE player SET level = 65
            WHERE id = (SELECT id FROM player WHERE club_id = @mine AND youth = 0 AND registered_position <> 0 LIMIT 1)
            """, new { mine });
        Mondays(game, mine, weeks: 60);

        var offers = game.Inbox().Where(m => m.Kind == "offer").ToList();
        Assert.NotEmpty(offers);
        // a bid from outside your own division names the league it came from, so an offer from
        // nowhere you recognise is not just a club name you have never seen
        var myLeague = db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @club", new { club = mine });
        var foreign = db.Connection.Rows<long>("""
            SELECT o.buyer_club_id FROM transfer_offer o JOIN club c ON c.id = o.buyer_club_id
            WHERE c.competition_id <> @myLeague
            """, new { myLeague });
        if (foreign.Count == 0) return;
        var name = db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @id", new { id = foreign[0] });
        Assert.Contains(offers, m => m.Body.Contains(name!, StringComparison.Ordinal)
                                     && m.Body.Contains(" of the ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_club_of_the_world_can_refuse_to_sell_its_best_player()
    {
        // the world's clubs could not say no to anybody: a side's best player went to whoever
        // could cover his value. A club in your own league has always been able to ask half as
        // much again for one of its three best, and now so can everybody else.
        var value = 10_000_000L;
        var ordinary = TransferRules.Answer(Economy.Round(value * 1.05), value, keyPlayer: false);
        var key = TransferRules.Answer(Economy.Round(value * 1.05), value, keyPlayer: true);
        Assert.Equal(Economy.Round(value * 1.1), ordinary.Asking);
        Assert.Equal(Economy.Round(value * 1.5), key.Asking);
        // the same bid that would have taken an ordinary player is not enough for a key one
        Assert.NotEqual(OfferAnswer.Rejected, ordinary.Answer);
        Assert.Equal(OfferAnswer.Rejected, key.Answer);
        // and a bid far under what the club wants is simply refused
        Assert.Equal(OfferAnswer.Rejected, TransferRules.Answer(value / 2, value, keyPlayer: false).Answer);
    }

    [Fact]
    public void The_world_pays_what_a_selling_club_asks_rather_than_what_it_fancied()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 11);
        // everybody has money, so what stops a deal is the selling club rather than the budget
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");
        // what every player was at the start, since what he was on the day he moved lies between
        // that and what he is at the end
        var started = db.Connection.Rows<(long Id, long Level)>("SELECT id, level FROM player").ToDictionary(p => p.Id, p => p.Level);
        // long deals all round, so a price is what a man is worth: the time left on a contract
        // (FeeValueTests) is not what this is about
        db.Connection.Execute("UPDATE contract SET ends = '2031-06-30'");

        // and the lists watched as the weeks go by: a man a club has put up for sale goes for the
        // price it asks that week, which comes down while nobody buys (WorldListingTests)
        // by the club that listed him: a man one club put up for sale may be sold on later by the
        // club that bought him, which never listed him and asks what it likes
        var listedAt = new Dictionary<(long Player, long Club), long>();
        for (var i = 0; i < 40 * 9; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } next) game.Simulate(next);
            foreach (var (player, club, asking) in db.Connection.Rows<(long Player, long Club, long Asking)>("SELECT player_id, club_id, asking FROM career_world_listed WHERE waiting = 0"))
                listedAt[(player, club)] = Math.Min(asking, listedAt.GetValueOrDefault((player, club), long.MaxValue));
        }

        // every fee the world paid is at least what the selling club would have asked: nobody
        // took a player off anybody for less than the asking price
        var paid = db.Connection.Rows<(string Date, long Fee, long Level, string BirthDate, long Id, long Seller)>("""
            SELECT t.date, t.fee, p.level, p.birth_date, p.id, t.from_club_id FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.from_club_id IS NOT NULL AND t.fee > 0
            """);
        Assert.NotEmpty(paid);
        Assert.All(paid, x =>
        {
            // what he was worth on the day, and a player grows over a season, so the asking price
            // is checked with a little room either side rather than to the euro
            var on = DateOnly.ParseExact(x.Date, "yyyy-MM-dd");
            var level = Math.Min(x.Level, started.GetValueOrDefault(x.Id, x.Level));
            var worth = Economy.Value((int)level, PlayerItem.AgeAt(x.BirthDate, on));
            // a listed man's price is set again on the morning he is sold, before anybody comes, so it
            // may be a week's step below the last one seen here: under a tenth of what he opened at
            // (Listing.Asking), which near the floor is up to a sixth of what was being asked
            if (listedAt.TryGetValue((x.Id, x.Seller), out var asked))
                Assert.True(x.Fee >= asked * 0.8, $"a listed player went for {x.Fee} on {x.Date}, under the {asked} his club asked");
            else
                // what a club asks is 1.1 of what he is worth for the time left on his deal (FeeValue),
                // and a man in his last months is worth 0.6 of himself: some of the world's contracts
                // are only written once its season begins, after the long deals above
                Assert.True(x.Fee >= Economy.Round(worth * Listing.ContractFactor(0) * 1.1) * 0.8,
                    $"a player worth {worth} went for {x.Fee} on {x.Date}, under what any club would ask");
        });
    }

    [Fact]
    public void A_free_agent_can_be_signed_from_another_country()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 4);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");

        // A player goes out of contract in one country, and NOBODY IN THAT COUNTRY can pay a
        // wage — so if he is signed at all it is from abroad, which is precisely what could not
        // happen before: a club only ever saw the free agents who shared its own country.
        var his = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @club",
            new { club = clubs[1] });
        // somebody a club in another country would actually want: within the band a club looks in
        var wanted = db.Connection.Rows<(long Player, long Level)>("""
            SELECT p.id, p.level FROM player p JOIN club c ON c.id = p.club_id
            WHERE c.nation_id = @his
              -- young enough that a club would take him for nothing: nobody signs a free agent
              -- over thirty-three
              AND p.birth_date > '1999-01-01'
              AND EXISTS (SELECT 1 FROM career_strength s JOIN club o ON o.id = s.club_id
                          WHERE o.nation_id <> @his AND p.level >= s.strength - 3 AND p.level <= s.strength + 5)
            ORDER BY p.level DESC LIMIT 1
            """, new { his });
        Assert.NotEmpty(wanted);
        var man = wanted[0].Player;
        db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @man", new { man });
        db.Connection.Execute("DELETE FROM contract WHERE player_id = @man", new { man });
        db.Connection.Execute("""
            UPDATE career_club SET wage_budget = 0, transfer_budget = 0
            WHERE club_id IN (SELECT id FROM club WHERE nation_id = @his)
            """, new { his });

        // the world's clubs go to market, over and over, as they would across a window
        // every day of a window, each country on its own days (CareerGame.WindowPlan)
        for (var i = 0; i < 56; i++) game.WorldMarket(new DateOnly(Season, 7, 6).AddDays(i));

        // a free agent is nobody's, and a good one is known about wherever he is
        var now = db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @man", new { man });
        Assert.True(now != null, $"a free agent of level {wanted[0].Level} nobody at home could pay went unsigned");
        Assert.NotEqual(his, db.Connection.ExecuteScalar<long>(
            "SELECT nation_id FROM club WHERE id = @now", new { now }));
    }

    [Fact]
    public void The_same_free_agent_is_never_signed_twice_on_one_day()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 4);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");

        Mondays(game, clubs[0], weeks: 40);

        // now that two countries trading on the same day can both want him, the day's signings
        // are shared between them
        var twice = db.Connection.Rows<(long Player, string Date, long Times)>("""
            SELECT player_id, date, count(*) FROM transfer GROUP BY player_id, date HAVING count(*) > 1
            """);
        Assert.Empty(twice);
    }

    [Fact]
    public void Nobody_bids_for_a_player_they_could_not_pay_for()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        // nobody in the world has a penny
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 0 WHERE club_id <> @mine", new { mine });

        Mondays(game, mine, weeks: 30);

        Assert.Empty(db.Connection.Rows<long>("SELECT id FROM transfer_offer"));
    }
}
