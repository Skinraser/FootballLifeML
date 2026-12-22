using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>An option to buy a man at the end of his loan (docs/loans.md, "An option to buy").</summary>
public class LoanOptionTests
{
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[3], CareerGame.MinSquad + 4);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        // room to pay whoever comes, so what is tried is the option and not the budget
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000, transfer_budget = 900000000 WHERE club_id = @club",
            new { club = clubs[3] });
        return (tmp, db, clubs, game);
    }

    /// <summary>A man of another club on loan to yours, with an option, as if agreed: the deal itself is what is tested.</summary>
    static long OnLoanWithOption(WorldDb db, CareerGame game, List<long> clubs, long fee, string until = "2027-06-30")
    {
        var man = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
        db.Connection.Execute("UPDATE player SET club_id = @mine WHERE id = @id", new { mine = clubs[3], id = man.Id });
        db.Connection.Execute("""
            INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share, option_fee, obligation)
            VALUES (@id, @owner, @mine, '2026-07-01', @until, 100, @fee, 0)
            """, new { id = man.Id, owner = clubs[7], mine = clubs[3], until, fee });
        return man.Id;
    }

    [Fact]
    public void An_option_for_next_to_nothing_is_not_written_down()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            // every man the other clubs might lend: none of them comes with an option for one euro
            foreach (var p in clubs.Where(k => k != clubs[3]).SelectMany(k => game.SquadList(k)).Where(p => p.Age <= 23).Take(30))
            {
                game.Borrow(p.Id, wageShare: 100, optionFee: 1);
                Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT option_fee FROM loan WHERE player_id = @id AND option_fee = 1", new { id = p.Id }));
            }
        }
    }

    [Fact]
    public void An_option_taken_up_makes_him_yours_when_the_loan_ends()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var id = OnLoanWithOption(db, game, clubs, fee: 50_000);
            var r = game.TakeOption(id);
            if (!r.Done)
            {
                // he would not sign: the option lapses and he goes back
                Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT option_taken FROM loan WHERE player_id = @id", new { id }));
                game.ReturnLoans(new DateOnly(2027, 6, 30));
                Assert.Equal(clubs[7], db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id }));
                return;
            }
            Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT option_taken FROM loan WHERE player_id = @id", new { id }));
            game.ReturnLoans(new DateOnly(2027, 6, 30));
            Assert.Equal(clubs[3], db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id }));
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM loan WHERE player_id = @id", new { id }));
            Assert.Equal(50_000, db.Connection.ExecuteScalar<long>(
                "SELECT fee FROM transfer WHERE player_id = @id AND from_club_id = @owner AND to_club_id = @mine",
                new { id, owner = clubs[7], mine = clubs[3] }));
        }
    }

    [Fact]
    public void An_option_left_alone_sends_him_back()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var id = OnLoanWithOption(db, game, clubs, fee: 50_000);
            game.ReturnLoans(new DateOnly(2027, 6, 30));
            Assert.Equal(clubs[7], db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id }));
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer WHERE player_id = @id", new { id }));
        }
    }

    [Fact]
    public void An_option_dearer_than_the_budget_cannot_be_taken()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var id = OnLoanWithOption(db, game, clubs, fee: 2_000_000_000);
            var r = game.TakeOption(id);
            Assert.False(r.Done);
            Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT option_taken FROM loan WHERE player_id = @id", new { id }));
        }
    }

    [Fact]
    public void A_world_club_does_not_take_an_option_dearer_than_the_man_is_worth()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            // two clubs of the world: one lends to the other with an option far over his worth
            var man = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            db.Connection.Execute("UPDATE player SET club_id = @to WHERE id = @id", new { to = clubs[5], id = man.Id });
            db.Connection.Execute("UPDATE career_club SET transfer_budget = 900000000 WHERE club_id = @club", new { club = clubs[5] });
            db.Connection.Execute("""
                INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share, option_fee, obligation)
                VALUES (@id, @owner, @to, '2026-07-01', '2027-06-30', 100, @fee, 0)
                """, new { id = man.Id, owner = clubs[7], to = clubs[5], fee = man.Value * 50 + 1_000_000 });
            game.ReturnLoans(new DateOnly(2027, 6, 30));
            Assert.Equal(clubs[7], db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id = man.Id }));
        }
    }

    [Fact]
    public void You_are_asked_a_month_before_the_loan_ends()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var id = OnLoanWithOption(db, game, clubs, fee: 50_000, until: "2027-06-30");
            game.OptionsDue(new DateOnly(2027, 5, 30));
            game.OptionsDue(new DateOnly(2027, 5, 31));
            Assert.True(db.Connection.ExecuteScalar<long>(
                "SELECT count(*) FROM message WHERE subject LIKE 'Option on %' AND link_id = @id", new { id }) == 1);
        }
    }

    [Fact]
    public void An_ended_loan_is_kept()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var id = OnLoanWithOption(db, game, clubs, fee: 50_000);
            game.ReturnLoans(new DateOnly(2027, 6, 30));
            var past = db.Connection.QuerySingle<(long Owner, long Club, string Started, string Ended, string Outcome)>(
                "SELECT owner_club_id, club_id, started, ended, outcome FROM loan_past WHERE player_id = @id", new { id });
            Assert.Equal((clubs[7], clubs[3], "2026-07-01", "2027-06-30", "returned"), past);
        }
    }
}
