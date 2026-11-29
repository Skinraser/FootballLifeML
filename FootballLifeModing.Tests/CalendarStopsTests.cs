using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// What stops the calendar, and what the screen is told about it. Every message says what it is
/// worth (<see cref="CareerGame.Importance"/>); the day loop reads that and nothing else, so an
/// event becomes something to stop for by being sent that way rather than by a rule written into
/// the loop. The warnings among them come back with the stop, and are asked for again by the
/// screen until it says it has shown them.
/// </summary>
public class CalendarStopsTests
{
    /// <summary>Presses Continue until it stops for the reason asked, or gives up.</summary>
    static ContinueResult RunUntil(CareerGame game, long club, Func<ContinueResult, bool> what, int presses = 120)
    {
        var r = game.Continue();
        for (var i = 0; i < presses && !what(r); i++)
        {
            if (r.Stopped == "match" && game.NextToPlay(club) is { } f) game.Simulate(f);
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            r = game.Continue();
        }
        return r;
    }

    [Fact]
    public void A_bid_left_unanswered_stops_the_calendar_again_on_its_last_day()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        var today = DateOnly.Parse(game.Info().Date!);
        var player = game.SquadList().OrderByDescending(p => p.Level).First().Id;
        var last = today.AddDays(5).ToString("yyyy-MM-dd");
        db.Connection.Execute("""
            INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires)
            VALUES (@date, @player, @buyer, 1000000, 'pending', @last)
            """, new { date = today.ToString("yyyy-MM-dd"), player, buyer = clubs[0], last });

        // pressed on and on, it does not go past the last day without asking again
        var r = RunUntil(game, clubs[2], x => string.CompareOrdinal(x.Date, last) >= 0 || (x.News ?? []).Any(m => m.Subject.StartsWith("Last day to answer")));
        Assert.Equal(last, r.Date);
        Assert.Contains(r.News ?? [], m => m.Subject.StartsWith("Last day to answer") && m.Importance == CareerGame.Importance.Alert);
        // and the bid can still be answered that day
        Assert.Equal("pending", db.Connection.ExecuteScalar<string>("SELECT status FROM transfer_offer WHERE player_id = @player", new { player }));
    }

    [Fact]
    public void The_end_of_your_season_comes_with_its_card()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        // your matches are played on their own screen, as they are in the game, so the season
        // ends on the last of them and is reported by the next Continue
        var r = game.Continue();
        for (var i = 0; i < 400 && r.Stopped != "season-end"; i++)
        {
            if (r.Stopped == "match" && game.NextToPlay(clubs[2]) is { } f) game.Simulate(f);
            r = game.Continue();
        }
        Assert.Equal("season-end", r.Stopped);
        // the screen puts what it stopped for in front of you: here, the season's own card
        Assert.Contains(r.News ?? [], m => m.Subject.EndsWith("season is over", StringComparison.Ordinal));
    }

    [Fact]
    public void A_contract_running_out_stops_the_calendar_and_comes_back_as_a_warning()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        Assert.Empty(game.Alerts());

        var player = game.SquadList().OrderByDescending(p => p.Level).First().Id;
        db.Connection.Execute("UPDATE contract SET ends = '2026-10-29' WHERE player_id = @player", new { player });
        var name = db.Connection.ExecuteScalar<string>("SELECT name FROM player WHERE id = @player", new { player })!;

        var stop = RunUntil(game, clubs[2], r => r.Text.Contains(name));

        // it stopped on the day it happened, and said what it was
        Assert.Equal("news", stop.Stopped);
        Assert.Equal("2026-10-01", stop.Date);
        // the warning came back with the stop, so the screen can put it in front of you
        Assert.NotNull(stop.Alerts);
        var warning = Assert.Single(stop.Alerts!, a => a.Subject.Contains(name));
        Assert.Equal(CareerGame.Importance.Alert, warning.Importance);
        Assert.Contains("leaves on a free", warning.Body);

        // and the screen can ask for it wherever it was, until it says it has shown it
        Assert.Contains(game.Alerts(), a => a.Id == warning.Id);
        game.MarkSeen([warning.Id]);
        Assert.DoesNotContain(game.Alerts(), a => a.Id == warning.Id);
    }

    [Fact]
    public void A_window_opening_stops_the_calendar_without_putting_anything_on_the_screen()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 11);

        var stop = RunUntil(game, clubs[2], r => r.Text.Contains("window is open") && r.Date.StartsWith("2027-01"));

        // a window opening is big enough to stop on — it is the day you can do business again —
        // but it is not a warning, so nothing is put in front of you for it
        Assert.Equal("news", stop.Stopped);
        Assert.Equal("2027-01-01", stop.Date);
        Assert.Empty(stop.Alerts ?? []);
    }

    [Fact]
    public void An_ordinary_message_is_left_in_the_inbox()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 5);

        // the career's own news — a month's finances, the world's transfers, a development
        // report — is read when you choose to, and never stands in the way of the calendar
        RunUntil(game, clubs[2], r => r.Date.StartsWith("2026-12"));
        var inbox = game.Inbox();
        Assert.NotEmpty(inbox);
        Assert.All(inbox.Where(m => m.Kind is "finance" or "development" or "award"),
                   m => Assert.Equal(CareerGame.Importance.Normal, m.Importance));
        // and nothing ordinary is ever waiting on the screen
        Assert.All(game.Alerts(), a => Assert.Equal(CareerGame.Importance.Alert, a.Importance));
    }
}
