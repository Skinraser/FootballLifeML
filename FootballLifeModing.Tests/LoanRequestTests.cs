using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Clubs asking YOU for a player on loan (docs/loans.md). Every loan used to start with you — you
/// could go and borrow somebody, or go and find a club to take one of yours, but nobody ever came
/// and asked, so a promising eighteen-year-old sat in the reserves until you remembered him.
/// </summary>
public class LoanRequestTests
{
    /// <summary>
    /// A squad a few over the floor (<see cref="CareerGame.MinSquad"/>) it neither sells nor lends
    /// below, for the club these tests need to have a man to spare (CareerTests.Pad).
    /// </summary>
    static int Spared => CareerGame.MinSquad + 4;

    /// <summary>A young player well below the first eleven: the kind a loan is actually for.</summary>
    static long Spare(CareerGame game, WorldDb db, long club)
    {
        var squad = game.SquadList(club);
        var strength = squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
        var man = squad.FirstOrDefault(p => p.Level <= strength - 4) ?? squad.MinBy(p => p.Level)!;
        // young enough to go out on loan, and under the first eleven by a street
        db.Connection.Execute("UPDATE player SET birth_date = '2007-03-01', level = @level WHERE id = @id",
            new { id = man.Id, level = (int)strength - 8 });
        return man.Id;
    }

    [Fact]
    public void Saying_a_player_can_go_out_is_what_brings_clubs_to_ask()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[^1];
        game.Start("Manager", mine, seed: 5);
        var man = Spare(game, db, mine);

        Assert.Empty(game.LoanAsking().Offered);
        var said = game.OfferOnLoan(man);
        Assert.Contains("available for loan", said, StringComparison.OrdinalIgnoreCase);
        Assert.Single(game.LoanAsking().Offered, p => p.Id == man);

        game.KeepHim(man);
        Assert.Empty(game.LoanAsking().Offered);
    }

    [Fact]
    public void A_club_comes_and_asks_and_says_what_it_will_pay()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[^1];
        CareerTests.Pad(db, mine, Spared); // a squad with a man to spare to lend
        game.Start("Manager", mine, seed: 5);
        var man = Spare(game, db, mine);
        game.OfferOnLoan(man);

        for (var i = 0; i < 400 && game.LoanAsking().Requests.Count == 0; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }

        var ask = Assert.Single(game.LoanAsking().Requests);
        Assert.Equal(man, ask.PlayerId);
        Assert.NotEqual(mine, ask.ClubId);
        Assert.InRange(ask.WageShare, 1, 100);
        Assert.True(ask.Offered, "the request did not know he had been offered");
        // and it arrives as something you have to answer rather than news you read later
        Assert.Contains(game.Inbox(), m => m.Kind == "offer" && m.Subject.Contains("on loan", StringComparison.Ordinal));
    }

    [Fact]
    public void Letting_him_go_sends_him_there_on_the_terms_they_asked_on()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[^1];
        CareerTests.Pad(db, mine, Spared); // a squad with a man to spare to lend
        game.Start("Manager", mine, seed: 5);
        var man = Spare(game, db, mine);
        game.OfferOnLoan(man);
        for (var i = 0; i < 400 && game.LoanAsking().Requests.Count == 0; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }
        var ask = Assert.Single(game.LoanAsking().Requests);

        var done = game.AcceptLoanRequest(ask.Id);

        Assert.True(done.Done, done.Text);
        var loan = db.Connection.Rows<(long Owner, long Club, long Share)>(
            "SELECT owner_club_id, club_id, wage_share FROM loan WHERE player_id = @man", new { man });
        var one = Assert.Single(loan);
        Assert.Equal(mine, one.Owner);
        Assert.Equal(ask.ClubId, one.Club);
        Assert.Equal(ask.WageShare, one.Share);
        // he plays for them now, and the request is closed
        Assert.Equal(ask.ClubId, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @man", new { man }));
        Assert.Empty(game.LoanAsking().Requests);
    }

    [Fact]
    public void Turning_them_down_leaves_him_where_he_is()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[^1];
        CareerTests.Pad(db, mine, Spared); // a squad with a man to spare to lend
        game.Start("Manager", mine, seed: 5);
        var man = Spare(game, db, mine);
        game.OfferOnLoan(man);
        for (var i = 0; i < 400 && game.LoanAsking().Requests.Count == 0; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }
        var ask = Assert.Single(game.LoanAsking().Requests);

        game.DeclineLoanRequest(ask.Id);

        Assert.Empty(game.LoanAsking().Requests);
        Assert.Empty(db.Connection.Rows<long>("SELECT player_id FROM loan WHERE player_id = @man", new { man }));
        Assert.Equal(mine, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @man", new { man }));
    }

    [Fact]
    public void Nobody_asks_for_a_player_who_is_in_your_side()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[^1];
        game.Start("Manager", mine, seed: 5);
        // your best player, young enough to be loanable on age alone
        var best = game.SquadList(mine).MaxBy(p => p.Level)!;
        db.Connection.Execute("UPDATE player SET birth_date = '2007-03-01' WHERE id = @id", new { id = best.Id });
        game.OfferOnLoan(best.Id);

        for (var i = 0; i < 200; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }

        // a club asking for your best player would be asking for a transfer, not a loan
        Assert.DoesNotContain(game.LoanAsking().Requests, r => r.PlayerId == best.Id);
    }
}
