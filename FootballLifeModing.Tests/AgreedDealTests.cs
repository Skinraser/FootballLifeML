using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>Deals agreed out of a window move when the next one opens (docs/world-market-plan.md, item 13).</summary>
public class AgreedDealTests
{
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career(string date)
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[3], CareerGame.MinSquad + 4);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        db.Connection.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date });
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000, transfer_budget = 900000000 WHERE club_id = @club",
            new { club = clubs[3] });
        return (tmp, db, clubs, game);
    }

    static long ClubOf(WorldDb db, long id) => db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id });
    static long Budget(WorldDb db, long club) => db.Connection.ExecuteScalar<long>("SELECT transfer_budget FROM career_club WHERE club_id = @club", new { club });

    [Fact]
    public void A_bid_out_of_a_window_is_answered()
    {
        var (tmp, db, clubs, game) = Career("2026-10-12");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            // no "the window is closed": his club answers, whatever it says
            var r = game.Offer(target.Id, target.Value * 3);
            Assert.DoesNotContain("window is closed", r.Message);
            // and if it went through, he is still where he was, waiting for January
            if (r.Answer == "agreed")
            {
                Assert.Equal(clubs[7], ClubOf(db, target.Id));
                Assert.Equal("2027-01-01", db.Connection.ExecuteScalar<string>("SELECT moves_on FROM transfer_agreed WHERE player_id = @id", new { id = target.Id }));
            }
        }
    }

    [Fact]
    public void An_agreed_deal_holds_the_fee_and_moves_when_the_window_opens()
    {
        var (tmp, db, clubs, game) = Career("2026-10-12");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            var before = Budget(db, clubs[3]);
            var moves = game.Agree(target.Id, clubs[7], clubs[3], CareerGame.AgreedKinds.Transfer, 400_000, target.Wage, 3, "rotation",
                null, null, null, false, new DateOnly(2026, 10, 12));
            Assert.Equal(new DateOnly(2027, 1, 1), moves);
            Assert.Equal(before - 400_000, Budget(db, clubs[3]));
            Assert.Equal(clubs[7], ClubOf(db, target.Id));

            // out of a window nothing moves
            game.CompleteAgreed(new DateOnly(2026, 12, 31));
            Assert.Equal(clubs[7], ClubOf(db, target.Id));

            game.CompleteAgreed(new DateOnly(2027, 1, 1));
            Assert.Equal(clubs[3], ClubOf(db, target.Id));
            // the fee is paid once: held in October, spent in January
            Assert.Equal(before - 400_000, Budget(db, clubs[3]));
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer_agreed"));
            Assert.Equal(400_000, db.Connection.ExecuteScalar<long>("SELECT fee FROM transfer WHERE player_id = @id", new { id = target.Id }));
        }
    }

    [Fact]
    public void A_deal_for_a_man_who_has_gone_elsewhere_is_off_and_the_money_comes_back()
    {
        var (tmp, db, clubs, game) = Career("2026-10-12");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            var before = Budget(db, clubs[3]);
            game.Agree(target.Id, clubs[7], clubs[3], CareerGame.AgreedKinds.Transfer, 400_000, target.Wage, 3, "rotation",
                null, null, null, false, new DateOnly(2026, 10, 12));
            db.Connection.Execute("UPDATE player SET club_id = @other WHERE id = @id", new { other = clubs[5], id = target.Id });
            game.CompleteAgreed(new DateOnly(2027, 1, 1));
            Assert.Equal(clubs[5], ClubOf(db, target.Id));
            Assert.Equal(before, Budget(db, clubs[3]));
        }
    }

    [Fact]
    public void A_loan_agreed_out_of_a_window_starts_with_it_and_runs_the_season()
    {
        var (tmp, db, clubs, game) = Career("2027-03-10");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            game.Agree(target.Id, clubs[7], clubs[3], CareerGame.AgreedKinds.Loan, 0, target.Wage, 0, null, null, 80, 250_000, false,
                new DateOnly(2027, 3, 10));
            game.CompleteAgreed(new DateOnly(2027, 6, 1));
            Assert.Equal(clubs[3], ClubOf(db, target.Id));
            var loan = db.Connection.QuerySingle<(string Until, long Share, long Option)>(
                "SELECT until, wage_share, option_fee FROM loan WHERE player_id = @id", new { id = target.Id });
            Assert.Equal(("2028-06-30", 80L, 250_000L), loan);
        }
    }

    [Fact]
    public void A_man_who_has_agreed_cannot_be_bid_for_again()
    {
        var (tmp, db, clubs, game) = Career("2026-10-12");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            game.Agree(target.Id, clubs[7], clubs[5], CareerGame.AgreedKinds.Transfer, 400_000, target.Wage, 3, "rotation",
                null, null, null, false, new DateOnly(2026, 10, 12));
            var e = Assert.Throws<InvalidOperationException>(() => game.Offer(target.Id, target.Value * 3));
            Assert.Contains("already agreed", e.Message);
        }
    }

    [Fact]
    public void A_free_agent_joins_out_of_a_window_the_day_he_agrees()
    {
        var (tmp, db, clubs, game) = Career("2026-10-12");
        using (tmp)
        using (db)
        {
            var man = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @id", new { id = man.Id });
            db.Connection.Execute("DELETE FROM contract WHERE player_id = @id", new { id = man.Id });
            var r = game.Offer(man.Id, 0, wage: man.Wage * 3, years: 1);
            Assert.NotEqual("agreed", r.Answer);
            if (r.Answer == "accepted") Assert.Equal(clubs[3], ClubOf(db, man.Id));
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer_agreed"));
        }
    }

    [Fact]
    public void A_man_who_moved_in_this_window_stays_until_the_next()
    {
        var (tmp, db, clubs, game) = Career("2026-07-20");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            db.Connection.Execute("""
                INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee, level) VALUES ('2026-07-10', @id, @from, @to, 1000, 60)
                """, new { id = target.Id, from = clubs[5], to = clubs[7] });
            // a release clause met is the one thing that moves him anyway; this test is about the rest
            db.Connection.Execute("UPDATE contract SET release_clause = NULL WHERE player_id = @id", new { id = target.Id });
            var r = game.Offer(target.Id, target.Value * 3);
            Assert.Equal("rejected", r.Answer);
            Assert.Contains("only joined", r.Message);
            Assert.False(game.Borrow(target.Id, 100).Done);

            // in the next window he can go
            db.Connection.Execute("UPDATE career SET game_date = '2027-01-10' WHERE id = 1");
            Assert.DoesNotContain("only joined", game.Offer(target.Id, target.Value * 3).Message);
        }
    }

    [Fact]
    public void A_move_is_on_the_mans_record_and_the_clubs()
    {
        var (tmp, db, clubs, game) = Career("2026-10-12");
        using (tmp)
        using (db)
        {
            var target = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            game.Agree(target.Id, clubs[7], clubs[3], CareerGame.AgreedKinds.Transfer, 400_000, target.Wage, 3, "rotation",
                null, null, null, false, new DateOnly(2026, 10, 12));
            game.CompleteAgreed(new DateOnly(2027, 1, 1));
            var move = Assert.Single(game.PlayerMoves(target.Id));
            Assert.Equal(("2027-01-01", clubs[7], clubs[3], 400_000L, "transfer"), (move.Date, move.FromId!.Value, move.ToId!.Value, move.Fee, move.Kind));
            var history = game.ClubMarket(clubs[3]);
            Assert.Equal(400_000, history.RecordBuy!.Fee);
            Assert.Equal(target.Name, history.RecordBuyName);
            // January belongs to the season that began the summer before
            Assert.Equal(2026, Assert.Single(history.Seasons).Season);
        }
    }
}
