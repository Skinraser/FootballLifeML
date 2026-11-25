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
