using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Offers are sent and answered some days later (docs/transfer-deals-plan.md, 0b; CareerGame.Replies).</summary>
public class ReplyTests
{
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career(string date = "2026-07-06")
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[3], CareerGame.MinSquad + 4);
        CareerTests.Pad(db, clubs[7], CareerGame.MinSquad + 8);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        On(db, date);
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000, transfer_budget = 900000000 WHERE club_id = @club",
            new { club = clubs[3] });
        return (tmp, db, clubs, game);
    }

    static void On(WorldDb db, string date) => db.Connection.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date });

    static long ClubOf(WorldDb db, long id) => db.Connection.ExecuteScalar<long>("SELECT coalesce(club_id, 0) FROM player WHERE id = @id", new { id });

    static DateOnly Day(string? iso) => DateOnly.Parse(iso!);

    /// <summary>The weakest man of another club: one it would sell and who would come.</summary>
    static PlayerCard Target(CareerGame game, long club) => game.Player(game.SquadList(club).OrderBy(p => p.Level).First().Id);

    [Fact]
    public void An_offer_waits_and_a_second_cannot_be_sent_on_top_of_it()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Target(game, clubs[7]);
        var r = game.SendOffer(p.Id, p.Asking!.Value);
        Assert.Equal("sent", r.Answer);
        Assert.InRange(Day(r.Due).DayNumber - game.Current!.Date.DayNumber, 1, 6);
        Assert.Equal(clubs[7], ClubOf(db, p.Id));

        var sent = Assert.Single(game.SentOffers());
        Assert.Equal(("waiting", "club", r.Due), (sent.Status, sent.Stage, sent.Due));
        Assert.Throws<InvalidOperationException>(() => game.SendOffer(p.Id, p.Asking.Value + 1));

        // nothing is held from the budget while it waits, and taking it back frees him for another
        game.WithdrawOffer(sent.Id);
        Assert.Empty(game.SentOffers());
        Assert.Equal("sent", game.SendOffer(p.Id, p.Asking.Value).Answer);
    }

    [Fact]
    public void His_club_answers_on_its_day_and_he_answers_a_day_later()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Target(game, clubs[7]);
        var due = Day(game.SendOffer(p.Id, p.Asking!.Value * 2, p.Terms!.Wage * 2).Due);
        game.AnswersComing(due.AddDays(-1));
        Assert.Equal("club", game.SentFor(p.Id)!.Stage);

        game.AnswersComing(due);
        var his = game.SentFor(p.Id)!;
        Assert.Equal(("waiting", "man"), (his.Status, his.Stage));
        Assert.Equal(due.AddDays(1), Day(his.Due));
        // his club's yes is news, not a stop: the answer that matters is his
        Assert.Empty(game.Alerts().Where(m => m.LinkId == p.Id));

        var today = game.Current!.Date;
        game.AnswersComing(due.AddDays(1));
        Assert.Equal(today, game.Current!.Date);
        var alert = Assert.Single(game.Alerts().Where(m => m.LinkId == p.Id));
        Assert.Equal(his.Id, alert.Data!.Value.GetProperty("sentId").GetInt64());
        Assert.Equal(clubs[3], ClubOf(db, p.Id));
        Assert.Null(game.SentFor(p.Id));
    }

    [Fact]
    public void A_counter_comes_back_as_your_move_and_a_new_offer_goes_out_from_it()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Target(game, clubs[7]);
        var due = Day(game.SendOffer(p.Id, (long)(p.Asking!.Value * 0.85)).Due);
        game.AnswersComing(due);
        var back = game.SentFor(p.Id)!;
        Assert.Equal(("answered", "countered"), (back.Status, back.Answer));
        Assert.True(back.Asking > 0);
        Assert.Equal(back.Asking, back.Talk!.Wants);
        Assert.True(Day(back.Next) > game.Current!.Date);

        On(db, due.ToString("yyyy-MM-dd"));
        Assert.Equal("sent", game.SendOffer(p.Id, back.Asking!.Value).Answer);
        Assert.Equal("waiting", Assert.Single(game.SentOffers()).Status);
    }

    [Fact]
    public void A_club_that_has_said_yes_is_not_asked_again_when_only_his_wage_is_left()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Target(game, clubs[7]);
        var fee = p.Asking!.Value;
        // on far less now than you would pay him, so a low offer is not less than he earns, nor an insult
        db.Connection.Execute("UPDATE contract SET wage = wage / 3 WHERE player_id = @id", new { id = p.Id });
        p = game.Player(p.Id);
        var due = Day(game.SendOffer(p.Id, fee, (long)(p.Terms!.Wage * 0.75)).Due);
        game.AnswersComing(due);
        game.AnswersComing(due.AddDays(1));
        var back = game.SentFor(p.Id);
        Assert.NotNull(back);
        Assert.Equal("terms", back.Answer);

        On(db, due.AddDays(1).ToString("yyyy-MM-dd"));
        var again = game.SendOffer(p.Id, fee, back.WageAsked);
        Assert.Equal(due.AddDays(2), Day(again.Due));
        Assert.Equal("man", game.SentFor(p.Id)!.Stage);
    }

    [Fact]
    public void An_insulting_bid_ends_the_talks_the_first_time()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        // their best man, whom they do not want to sell
        var p = game.Player(game.SquadList(clubs[7]).OrderByDescending(x => x.Level).First().Id);
        db.Connection.Execute("UPDATE contract SET ends = '2030-06-30' WHERE player_id = @id", new { id = p.Id });
        var due = Day(game.SendOffer(p.Id, p.Asking!.Value / 10).Due);
        game.AnswersComing(due);
        // no longer among your offers, but the popup can still say why, and until when
        Assert.Empty(game.SentOffers());
        Assert.Equal(("broken", due.AddDays(21)), (game.SentFor(p.Id)!.Status, Day(game.SentFor(p.Id)!.Next)));
        var alert = Assert.Single(game.Alerts().Where(m => m.LinkId == p.Id));
        Assert.Contains("not an offer they will answer twice", alert.Body);

        On(db, due.AddDays(3).ToString("yyyy-MM-dd"));
        Assert.Equal("broken", game.SendOffer(p.Id, p.Asking.Value * 2).Answer);
    }

    [Fact]
    public void An_offer_you_can_no_longer_pay_for_falls_through()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Target(game, clubs[7]);
        var due = Day(game.SendOffer(p.Id, p.Asking!.Value).Due);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 0 WHERE club_id = @club", new { club = clubs[3] });
        game.AnswersComing(due);
        Assert.Empty(game.SentOffers());
        Assert.Equal(clubs[7], ClubOf(db, p.Id));
        Assert.Contains("fallen through", Assert.Single(game.Alerts().Where(m => m.LinkId == p.Id)).Body);
    }

    [Fact]
    public void On_the_last_day_of_a_window_everybody_answers_at_once_and_near_it_the_next_day()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var shuts = SeasonCalendar.WindowEnds(game.Current!.Date)!.Value;
        var p = Target(game, clubs[7]);
        On(db, shuts.AddDays(-2).ToString("yyyy-MM-dd"));
        Assert.Equal(shuts.AddDays(-1), Day(game.SendOffer(p.Id, p.Asking!.Value / 2).Due));
        game.WithdrawOffer(game.SentFor(p.Id)!.Id);
        On(db, shuts.ToString("yyyy-MM-dd"));
        Assert.NotEqual("sent", game.SendOffer(p.Id, p.Asking.Value * 2, p.Terms!.Wage * 2).Answer);
    }

    [Fact]
    public void Your_own_player_sleeps_on_a_new_contract()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First(p => p.Age < 30 && Personality.Of(7, p.Id) is { Ambition: <= 11 }).Id;
        var before = game.Player(man).Contract!.Ends;
        var r = game.SendTerms(man, game.Player(man).Terms!.Wage * 2, 1);
        Assert.Equal("sent", r.Answer);
        Assert.Equal(game.Current!.Date.AddDays(1), Day(r.Due));
        Assert.Equal(before, game.Player(man).Contract!.Ends);
        Assert.Empty(game.SentOffers());

        game.AnswersComing(Day(r.Due));
        Assert.Null(game.SentFor(man) is { Status: "waiting" } w ? w : null);
        Assert.Single(game.Alerts().Where(m => m.LinkId == man));
        Assert.NotEqual(before, game.Player(man).Contract!.Ends);
    }

    [Fact]
    public void A_loan_request_is_answered_on_its_day_too()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        // a young reserve far enough below his side to be lent at all
        var spare = game.SquadList(clubs[7]).Where(p => p.Age <= 21).OrderBy(p => p.Level).First();
        db.Connection.Execute("UPDATE player SET level = @level WHERE id = @id",
            new { id = spare.Id, level = game.SquadList(clubs[7]).OrderByDescending(p => p.Level).Take(11).Min(p => p.Level) - 10 });
        foreach (var lad in game.SquadList(clubs[7]).Where(p => p.Id == spare.Id))
        {
            var r = game.SendLoan(lad.Id, 100);
            if (r.Due == null) continue;
            Assert.Equal("loan", game.SentFor(lad.Id)!.Kind);
            game.AnswersComing(Day(r.Due));
            Assert.Null(game.SentFor(lad.Id));
            Assert.Single(game.Alerts().Where(m => m.LinkId == lad.Id));
            return;
        }
        Assert.Fail("no club would talk about lending anyone");
    }

    [Fact]
    public void The_calendar_stops_on_the_day_an_answer_comes()
    {
        var (tmp, db, clubs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Target(game, clubs[7]);
        var due = Day(game.SendOffer(p.Id, (long)(p.Asking!.Value * 0.85)).Due);
        for (var i = 0; i < 12 && game.SentFor(p.Id) is { Status: "waiting" }; i++) game.Continue();
        Assert.Equal(due, game.Current!.Date);
        Assert.Contains(game.Alerts(), m => m.LinkId == p.Id);
    }
}
