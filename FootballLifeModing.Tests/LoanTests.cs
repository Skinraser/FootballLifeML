using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>Loans (docs/loans.md).</summary>
public class LoanTests
{
    /// <summary>
    /// A squad a few over the floor (<see cref="CareerGame.MinSquad"/>) it neither sells nor lends
    /// below, for the club these tests need to have a man to spare (CareerTests.Pad).
    /// </summary>
    static int Spared => CareerGame.MinSquad + 4;

    /// <summary>A career in the test league, on the first day of a window.</summary>
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        // your club has men to spare to lend; the others stay under the number that is full for
        // borrowing, so there is somebody to take them
        CareerTests.Pad(db, clubs[3], Spared);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        return (tmp, db, clubs, game);
    }

    [Fact]
    public void A_player_sent_out_plays_for_the_other_club_and_comes_back_in_the_summer()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var mine = game.SquadList().OrderBy(p => p.Level).First(p => p.Age <= 23);
            var r = game.SendOut(mine.Id, wageShare: 60);
            Assert.True(r.Done, r.Text);

            // he is at the other club now, and both squads know it
            var at = db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id = mine.Id });
            Assert.NotEqual(clubs[3], at);
            Assert.DoesNotContain(game.SquadList(), p => p.Id == mine.Id);
            Assert.Contains(game.SquadList(at), p => p.Id == mine.Id && p.Loan != null);

            // and he is yours again once the season is over
            var loans = game.Loans();
            Assert.Single(loans.Out);
            Assert.Equal(mine.Id, loans.Out[0].PlayerId);
            game.ReturnLoans(new DateOnly(2027, 6, 30));
            Assert.Equal(clubs[3], db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id = mine.Id }));
            Assert.Empty(game.Loans().Out);
        }
    }

    [Fact]
    public void A_club_will_not_lend_a_player_it_relies_on()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            // the best player of the strongest club is in its side: nobody lends him out
            var best = game.SquadList(clubs[7]).OrderByDescending(p => p.Level).First();
            // room on your own wage budget, so what is being tried here is the lending club's
            // answer rather than your ability to pay his wages
            db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000 WHERE club_id = @club",
                new { club = clubs[3] });
            var r = game.Borrow(best.Id, wageShare: 90);
            Assert.False(r.Done);
            Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT club_id FROM loan WHERE player_id = @id", new { id = best.Id }));
        }
    }

    [Fact]
    public void A_club_with_its_youth_on_the_books_can_still_borrow()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            // the source data lists some clubs whole, youth and reserves too: Brentford come with
            // sixty-five names. Forty boys well below the side are not a full squad
            db.Connection.Execute("""
                UPDATE player SET club_id = @mine, level = 40
                WHERE id IN (SELECT id FROM player WHERE club_id IN (@a, @b) LIMIT 40)
                """, new { mine = clubs[3], a = clubs[0], b = clubs[1] });
            db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000 WHERE club_id = @club",
                new { club = clubs[3] });
            Assert.True(game.SquadList().Count >= 40);
            var fringe = game.SquadList(clubs[7]).OrderBy(p => p.Level).First();
            // whatever his club answers, the question is put: nobody says the squad is full
            var r = game.Borrow(fringe.Id, wageShare: 90);
            Assert.DoesNotContain("full", r.Text);
        }
    }

    [Fact]
    public void A_loan_splits_the_wage_between_the_two_clubs()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var before = game.Finance(clubs[3]).WageBill;
            var mine = game.SquadList().OrderBy(p => p.Level).First(p => p.Age <= 23);
            Assert.True(game.SendOut(mine.Id, wageShare: 60).Done);
            var after = game.Finance(clubs[3]).WageBill;
            // you still pay the 40% you kept, so the bill falls by most of his wage but not all of it
            Assert.True(after < before);
            Assert.True(before - after < mine.Wage, "the club that owns him keeps paying its share");
            Assert.True(before - after > mine.Wage / 2);
        }
    }

    [Fact]
    public void A_recalled_player_is_back_in_your_squad()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var mine = game.SquadList().OrderBy(p => p.Level).First(p => p.Age <= 23);
            Assert.True(game.SendOut(mine.Id, wageShare: 50).Done);
            Assert.True(game.Recall(mine.Id).Done);
            Assert.Contains(game.SquadList(), p => p.Id == mine.Id);
            Assert.Empty(game.Loans().Out);
        }
    }

    [Fact]
    public void Nobody_is_lent_out_of_a_squad_that_would_be_left_too_thin()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            // leave the squad at the floor, then try to lend one more
            var squad = game.SquadList().OrderBy(p => p.Level).ToList();
            foreach (var p in squad.Take(squad.Count - CareerGame.MinSquad - 2)) game.Release(p.Id);
            var left = game.SquadList().OrderBy(p => p.Level).First();
            var r = game.SendOut(left.Id, wageShare: 50);
            Assert.False(r.Done);
            Assert.Contains("field a side", r.Text);
        }
    }
}
