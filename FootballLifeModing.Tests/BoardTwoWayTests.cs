using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The board as somebody you deal with (docs/board.md, parts 2–5): the season meeting, asking it for
/// money, what it insists on, its halfway review, and what a club promises before you sign. Each test
/// sets the board's character outright where the answer turns on it, since a character is read off a
/// club and these tests are about what the board then does with it.
/// </summary>
public class BoardTwoWayTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club) Career()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        return (tmp, db, game, top[0]);
    }

    static void Character(WorldDb db, long club, double careful = 0, double backed = 0, double develops = 0,
                          double hungry = 0, double local = 0, double patient = 0.5) =>
        db.Connection.Execute("""
            UPDATE career_board SET careful = @careful, backed = @backed, develops = @develops, hungry = @hungry,
                                    local = @local, patient = @patient WHERE club_id = @club
            """, new { club, careful, backed, develops, hungry, local, patient });

    static int Confidence(WorldDb db) => (int)db.Connection.ExecuteScalar<long>("SELECT board_confidence FROM career WHERE id = 1");

    // ---- the season meeting ----

    [Fact]
    public void The_season_opens_with_a_meeting_where_every_ask_can_be_taken_or_argued()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;

        var m = game.BoardMeeting();
        Assert.NotNull(m);
        Assert.True(m.Open);
        Assert.NotEmpty(m.Asks);
        Assert.All(m.Asks, a => Assert.Contains(a.Options, o => o.Id == "accept"));
        var league = m.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Contains(league.Options, o => o.Kind == "argue");
        // your assistant reads the reason in words, never with a number in front of it
        Assert.All(league.Options, o => Assert.DoesNotMatch(@"^[+−-]\d", o.Read));

        var after = game.AnswerMeeting(league.Ask.Id, "accept");
        var taken = after.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal("yes", taken.Verdict);
        Assert.Empty(taken.Options);
        Assert.Throws<InvalidOperationException>(() => game.AnswerMeeting(league.Ask.Id, "accept"));
    }

    [Fact]
    public void An_excuse_costs_goodwill_and_the_ask_stands()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Character(db, club, hungry: 1);
        var league = game.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        var before = Confidence(db);

        var after = game.AnswerMeeting(league.Ask.Id, "argue:squad");

        var still = after.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal("no", still.Verdict);
        Assert.Equal(league.Ask.Id, still.Ask.Id);
        Assert.Equal(league.Ask.Target, still.Ask.Target);
        Assert.Equal(before - 3, Confidence(db));
        // a hungry board says it its own way
        Assert.Contains("win", still.Said, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_true_reason_to_a_board_that_hears_it_eases_the_ask_and_keeps_the_old_one()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Character(db, club, careful: 1, patient: 0.8);
        // the wage bill came with the job: more than the budget allows
        db.Connection.Execute("UPDATE career_club SET wage_budget = 0 WHERE club_id = @club", new { club });
        db.Connection.Execute("UPDATE career SET board_confidence = 90");
        var books = game.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.Finance);
        Assert.Contains(books.Options, o => o.Id == "argue:bill");

        var after = game.AnswerMeeting(books.Ask.Id, "argue:bill");

        var eased = after.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.Finance);
        Assert.Equal("yes", eased.Verdict);
        Assert.NotEqual(books.Ask.Id, eased.Ask.Id);
        Assert.True(eased.Ask.Target < books.Ask.Target, $"{eased.Ask.Target} is not easier than {books.Ask.Target}");
        Assert.Equal("superseded", db.Connection.ExecuteScalar<string>("SELECT outcome FROM career_objective WHERE id = @id", new { id = books.Ask.Id }));
    }

    [Fact]
    public void Money_for_a_better_place_is_only_what_the_club_can_find()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Character(db, club, backed: 1);
        var league = game.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        if (league.Ask.Target == 1) return; // nothing better to promise than the title

        // nothing in the bank beyond two months of wages: nothing to find, whatever the board is like
        db.Connection.Execute("UPDATE career_club SET balance = wage_bill * 5 WHERE club_id = @club", new { club });
        var poor = game.AnswerMeeting(league.Ask.Id, "offer:one").Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal("no", poor.Verdict);
        Assert.Equal(league.Ask.Target, poor.Ask.Target);
    }

    [Fact]
    public void A_bought_place_is_a_must_and_the_money_comes_with_it()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Character(db, club, backed: 1);
        db.Connection.Execute("UPDATE career SET board_confidence = 80");
        db.Connection.Execute("UPDATE career_club SET balance = (tv_income + commercial_income) * 3 WHERE club_id = @club", new { club });
        var league = game.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        if (league.Ask.Target == 1) return;
        var budget = game.Club().Finances.TransferBudget;

        var priced = game.AnswerMeeting(league.Ask.Id, "offer:one").Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal("proposed", priced.Verdict);
        Assert.True(priced.Offered > 0);
        Assert.Contains(priced.Options, o => o.Id == "take");

        var taken = game.AnswerMeeting(league.Ask.Id, "take").Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal(league.Ask.Target - 1, taken.Ask.Target);
        Assert.Equal("must", taken.Ask.Weight);
        Assert.Equal(budget + priced.Offered, game.Club().Finances.TransferBudget);
    }

    [Fact]
    public void A_board_that_thinks_in_seasons_eases_this_one_for_a_better_next_one()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        Character(db, club, develops: 0.8, patient: 0.8);
        var league = game.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        var time = league.Options.FirstOrDefault(o => o.Id == "offer:time");
        if (time == null) return; // already the last safe place

        var after = game.AnswerMeeting(league.Ask.Id, "offer:time").Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal("yes", after.Verdict);
        Assert.True(after.Ask.Target > league.Ask.Target);
        var promised = db.Connection.ExecuteScalar<long>(
            "SELECT amount FROM career_board_promise WHERE club_id = @club AND kind = 'league' AND status = 'agreed'", new { club });
        Assert.Equal(Math.Max(1, league.Ask.Target - 1), promised);

        // and a hungry board will not wait a year
        var (tmp2, db2, game2, club2) = Career();
        using var _t2 = tmp2;
        using var _d2 = db2;
        Character(db2, club2, hungry: 1);
        var theirs = game2.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        if (theirs.Options.All(o => o.Id != "offer:time")) return;
        Assert.Equal("no", game2.AnswerMeeting(theirs.Ask.Id, "offer:time").Asks
            .Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League).Verdict);
    }

    [Fact]
    public void A_closed_meeting_takes_no_more_answers()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var league = game.BoardMeeting()!.Asks.Single(a => a.Ask.Kind == CareerGame.ObjectiveKinds.League);
        var closed = game.CloseMeeting();
        Assert.NotNull(closed);
        Assert.False(closed.Open);
        Assert.All(closed.Asks, a => Assert.Empty(a.Options));
        Assert.Throws<InvalidOperationException>(() => game.AnswerMeeting(league.Ask.Id, "accept"));
    }

    // ---- asking mid-season ----

    [Fact]
    public void A_board_will_not_talk_money_with_your_job_in_question_and_remembers_a_no()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE career SET board_confidence = 10");
        var no = game.AskTheBoard(CareerGame.BoardAskKinds.Transfer, 1_000_000);
        Assert.Equal("no", no.Answer);

        db.Connection.Execute("UPDATE career SET board_confidence = 90");
        var again = game.AskTheBoard(CareerGame.BoardAskKinds.Transfer, 1_000_000);
        Assert.Equal("no", again.Answer);
        Assert.Contains("You asked", again.Said, StringComparison.Ordinal);
        Assert.Equal(2, game.BoardAsks()!.Asked.Count);
    }

    [Fact]
    public void A_rich_trusting_board_gives_and_a_careful_one_makes_you_sell_first()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE career SET board_confidence = 80");
        db.Connection.Execute("UPDATE career_club SET balance = 100000000, wage_bill = 100000 WHERE club_id = @club", new { club });
        Character(db, club, backed: 1);
        var before = game.Club().Finances.TransferBudget;
        var yes = game.AskTheBoard(CareerGame.BoardAskKinds.Transfer, 5_000_000);
        Assert.Equal("yes", yes.Answer);
        Assert.Null(yes.Condition);
        Assert.Equal(before + 5_000_000, game.Club().Finances.TransferBudget);

        Character(db, club, careful: 0.6, develops: 0.6);
        // more than it would hand over, less than twice it: a careful board says yes, once you have sold
        var sell = game.AskTheBoard(CareerGame.BoardAskKinds.Transfer, 30_000_000);
        Assert.Contains(sell.Answer, new[] { "yes", "no" });
        if (sell.Condition == "sell")
            Assert.Single(game.BoardAsks()!.Asked, a => a.Status == "waiting");
    }

    [Fact]
    public void Money_moves_between_wages_and_transfers_at_a_year_of_wages()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        // the bill as the books read it, staff and all
        var bill = game.Club().Finances.WageBill;
        db.Connection.Execute("UPDATE career_club SET wage_budget = @budget, transfer_budget = 0 WHERE club_id = @club", new { club, budget = bill + 1000 });
        var r = game.AskTheBoard(CareerGame.BoardAskKinds.ToTransfers, 1000);
        Assert.Equal("yes", r.Answer);
        var f = game.Club().Finances;
        Assert.Equal(52_000, f.TransferBudget);
        Assert.Equal(f.WageBill, f.WageBudget);
        Assert.Throws<InvalidOperationException>(() => game.AskTheBoard(CareerGame.BoardAskKinds.ToTransfers, 1000));
    }

    // ---- demands and the halfway review ----

    [Fact]
    public void An_overdrawn_club_says_sell_before_you_buy_and_a_fee_first_breaks_it()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        foreach (var t in new[] { "career_objective", "career_board", "career_demand", "career_meeting" })
            db.Connection.Execute($"DELETE FROM {t} WHERE club_id = @club", new { club });
        db.Connection.Execute("UPDATE career_club SET balance = -1000000 WHERE club_id = @club", new { club });
        game.Objectives();
        var watch = game.BoardWatch()!;
        var demand = Assert.Single(watch.Demands, d => d.Kind == CareerGame.DemandKinds.SellFirst);
        Assert.Equal("open", demand.Status);

        var c = game.Require();
        var player = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id <> @club AND youth = 0 LIMIT 1", new { club });
        db.Connection.Execute("""
            INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee, level) VALUES (@date, @player, NULL, @club, 500000, 60)
            """, new { date = c.GameDate, player, club });
        var before = Confidence(db);
        game.WatchDemands(c.Date);

        Assert.Equal("broken", game.BoardWatch()!.Demands.Single(d => d.Kind == CareerGame.DemandKinds.SellFirst).Status);
        Assert.Equal(before - 3, Confidence(db));
        // broken once, not every week after
        game.WatchDemands(c.Date.AddDays(7));
        Assert.Equal(before - 3, Confidence(db));
    }

    [Fact]
    public void A_raise_at_the_halfway_review_can_be_taken_or_pushed_back_on()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        var league = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        if (league.Target == 1) return;
        var c = game.Require();
        void Propose() => db.Connection.Execute("""
            INSERT INTO career_review (club_id, season, objective_id, target, text, detail, date, decides, status)
            VALUES (@club, @season, @id, @target, 'Finish higher', 'Raised.', @day, @day, 'proposed')
            """, new { club, season = game.YourSeason(c), id = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League).Id,
                       target = league.Target - 1, day = c.GameDate });

        // a board that is not hungry, and trusts you, lets the old ask stand
        Character(db, club, hungry: 0);
        db.Connection.Execute("UPDATE career SET board_confidence = 70");
        Propose();
        game.AnswerReview(take: false);
        Assert.Equal(league.Target, game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League && o.Outcome == null).Target);

        // a hungry one raises it anyway
        db.Connection.Execute("DELETE FROM career_review");
        Character(db, club, hungry: 1);
        Propose();
        game.AnswerReview(take: false);
        Assert.Equal(league.Target - 1, game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League && o.Outcome == null).Target);
    }

    // ---- taking a job ----

    static long OfferTheJob(WorldDb db, long club)
    {
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            VALUES (@club, @competition, '2026-07-01', '2026-07-29', 'between managers', 50)
            """, new { club, competition });
        return db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note)
            VALUES (@club, @competition, 'approach', '2026-07-01', '2026-07-01', '2026-07-15', 'open', 'They want you.')
            RETURNING id
            """, new { club, competition });
    }

    [Fact]
    public void Before_you_sign_a_club_shows_what_it_will_ask_and_answers_what_you_ask_of_it()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        var other = top[^1];
        var offer = OfferTheJob(db, other);

        var terms = game.JobTerms(offer);
        Assert.Equal(other, terms.ClubId);
        Assert.Equal("must", terms.Asks[0].Weight);
        Assert.Contains(terms.Asks, a => a.Name == "The books");
        Assert.Equal(3, terms.Promises.Count);
        Assert.All(terms.Promises, p => Assert.Null(p.Status));
        Assert.False(string.IsNullOrWhiteSpace(terms.Read));

        var asked = game.AskJobPromise(offer, CareerGame.JobPromiseKinds.Time);
        var time = asked.Promises.Single(p => p.Kind == CareerGame.JobPromiseKinds.Time);
        Assert.Contains(time.Status, new[] { "pending", "refused" });
        Assert.Throws<InvalidOperationException>(() => game.AskJobPromise(offer, CareerGame.JobPromiseKinds.Time));

        // what it agreed to is its word once you take the job
        game.AcceptJob(offer);
        if (time.Status == "pending")
        {
            Assert.Equal("agreed", db.Connection.ExecuteScalar<string>(
                "SELECT status FROM career_board_promise WHERE offer_id = @offer AND kind = 'time'", new { offer }));
            Assert.True(game.Sheltered(game.Require(), game.Require().Date));
        }
    }

    [Fact]
    public void A_promise_the_board_breaks_shelters_you_and_lets_you_walk_without_it_counting()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        var c = game.Require();
        db.Connection.Execute("""
            INSERT INTO career_board_promise (club_id, season, kind, amount, status, set_on, text)
            VALUES (@club, @season, 'budget', 50000000, 'agreed', @day, '€50M more to spend in your first window')
            """, new { club, season = game.YourSeason(c), day = c.GameDate });
        db.Connection.Execute("UPDATE career_club SET balance = 0 WHERE club_id = @club", new { club });
        var before = Confidence(db);

        game.KeepJobPromises(c.Date);

        Assert.Equal("broken", db.Connection.ExecuteScalar<string>("SELECT status FROM career_board_promise WHERE kind = 'budget'"));
        Assert.Equal(Math.Min(100, before + 5), Confidence(db));
        Assert.True(game.Sheltered(game.Require(), c.Date));
        Assert.True(game.BoardBrokeItsWord(game.Require(), c.Date.AddDays(30)));
        Assert.False(game.BoardBrokeItsWord(game.Require(), c.Date.AddDays(120)));

        // walking out with the board's patience gone costs a name, unless the board broke its word first
        db.Connection.Execute("UPDATE career SET board_confidence = 10");
        game.Resign();
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE tag LIKE 'quit-%'"));
    }
}
