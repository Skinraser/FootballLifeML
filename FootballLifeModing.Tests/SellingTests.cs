using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Putting a player up for sale (docs/selling.md). Until this there was no way to say you did not
/// want somebody: you could release him — give him away and pay off his contract — or wait for a
/// club to happen to bid, which it did about once a month for one player in the whole squad.
/// </summary>
public class SellingTests
{
    [Fact]
    public void A_player_you_list_is_listed_at_the_price_a_club_would_ask()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            Assert.Empty(game.Selling().Listed);

            var man = game.SquadList(clubs[3]).OrderByDescending(p => p.Level).Skip(6).First();
            // a long deal, so his price is what he is worth: the time left on a contract (FeeValue) is
            // FeeValueTests' business, not this one's
            db.Connection.Execute("UPDATE contract SET ends = '2030-06-30' WHERE player_id = @id", new { id = man.Id });
            game.ListForTransfer(man.Id);

            var listed = Assert.Single(game.Selling().Listed);
            Assert.Equal(man.Id, listed.PlayerId);
            // naming no price takes the one every other club in the world answers a bid with
            Assert.Equal(listed.Suggested, listed.Asking);
            Assert.True(listed.Asking >= listed.Value, "a club would not ask under what he is worth");
            Assert.False(listed.Interest);

            game.Unlist(man.Id);
            Assert.Empty(game.Selling().Listed);
        }
    }

    [Fact]
    public void You_can_name_your_own_price_and_be_told_when_it_is_fanciful()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var man = game.SquadList(clubs[3]).First();

            var sane = game.ListForTransfer(man.Id, man.Value);
            Assert.Equal(man.Value, game.Selling().Listed.Single().Asking);
            Assert.DoesNotContain("Nobody will come near", sane, StringComparison.Ordinal);

            // ask five times what he is worth and you are told so rather than left wondering
            var silly = game.ListForTransfer(man.Id, man.Value * 5);
            Assert.Contains("Nobody will come near", silly, StringComparison.Ordinal);
            Assert.Equal(man.Value * 5, game.Selling().Listed.Single().Asking);
        }
    }

    [Fact]
    public void A_player_on_loan_is_not_yours_to_sell()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var man = game.SquadList(clubs[3]).First();
            db.Connection.Execute("""
                INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share)
                VALUES (@man, @owner, @at, '2026-07-01', '2027-06-30', 50)
                """, new { man = man.Id, owner = clubs[3], at = clubs[1] });

            var threw = Assert.Throws<InvalidOperationException>(() => game.ListForTransfer(man.Id));
            Assert.Contains("recall him", threw.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Listing_a_player_is_what_brings_clubs_to_your_door()
    {
        // a world with structure files behind it, so every club's strength is on record — which
        // is how a buyer is found anywhere in the world without loading a single squad
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[^1];
        game.Start("Manager", mine, seed: 7);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");

        // somebody another club would actually take: a club looks at players from three levels
        // under its own eleven to five over it
        var wanted = db.Connection.Rows<long>("""
            SELECT p.id FROM player p
            WHERE p.club_id = @mine
              AND EXISTS (SELECT 1 FROM career_strength s WHERE s.club_id <> @mine
                          AND p.level >= s.strength - 3 AND p.level <= s.strength + 5)
            ORDER BY p.level DESC
            """, new { mine });
        Assert.NotEmpty(wanted);
        var man = game.SquadList(mine).First(p => p.Id == wanted[0]);
        // a long deal, so his price is what he is worth: the time left on a contract (FeeValue) is
        // FeeValueTests' business, not this one's
        db.Connection.Execute("UPDATE contract SET ends = '2030-06-30' WHERE player_id = @id", new { id = man.Id });
        // priced at what a club would pay, so the only question is whether anybody comes
        var price = Economy.Round(man.Value * 1.1);
        game.ListForTransfer(man.Id, price);

        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
            if (db.Connection.ExecuteScalar<long>(
                    "SELECT count(*) FROM transfer_offer WHERE player_id = @man", new { man = man.Id }) > 0)
                break;
        }

        var bid = db.Connection.Rows<(long Fee, long Buyer)>(
            "SELECT fee, buyer_club_id FROM transfer_offer WHERE player_id = @man", new { man = man.Id });
        Assert.NotEmpty(bid);
        // what they put on the table is YOUR price, because you asked one a club would pay
        Assert.Equal(price, bid[0].Fee);
        Assert.NotEqual(mine, bid[0].Buyer);
        // and the screen says somebody is in for him
        Assert.True(game.Selling().Listed.Single(p => p.PlayerId == man.Id).Interest);
    }

    [Fact]
    public void Selling_him_takes_him_off_the_list()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var man = game.SquadList(clubs[3]).OrderByDescending(p => p.Level).Skip(5).First();
            game.ListForTransfer(man.Id);
            db.Connection.Execute("""
                INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires)
                VALUES ('2026-07-06', @man, @buyer, @fee, 'pending', '2026-07-13')
                """, new { man = man.Id, buyer = clubs[1], fee = man.Value * 2 });
            var offer = game.Offers().Single(o => o.PlayerId == man.Id);

            game.AcceptOffer(offer.Id);

            Assert.Empty(game.Selling().Listed);
            Assert.Equal(clubs[1], db.Connection.ExecuteScalar<long>(
                "SELECT club_id FROM player WHERE id = @man", new { man = man.Id }));
        }
    }
}
