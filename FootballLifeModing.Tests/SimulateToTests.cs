using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Running the career on to a day you choose: your own matches are played for you, and it stops
/// short only for something that wants a decision.
/// </summary>
public class SimulateToTests
{
    [Fact]
    public void It_runs_to_the_day_asked_for_and_plays_your_matches()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        // far enough ahead that several match days of yours fall inside it
        const string target = "2026-10-01";
        for (var i = 0; i < 20 && string.CompareOrdinal(game.Info().Date, target) < 0; i++) game.SimulateTo(target);

        Assert.True(string.CompareOrdinal(game.Info().Date, target) >= 0, $"only reached {game.Info().Date}");
        var played = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            """, new { club = clubs[2] });
        Assert.True(played > 0, "none of your matches were played");
        // and nothing of yours was left behind unplayed in the days gone by
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture
            WHERE home_goals IS NULL AND date < @day AND (home_club_id = @club OR away_club_id = @club)
            """, new { club = clubs[2], day = game.Info().Date }));
    }

    [Fact]
    public void The_career_runs_on_through_the_end_of_a_season_without_a_button_of_its_own()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        Assert.Equal("2026/27", game.Info().Season);

        // a day in the season AFTER this one, asked for without ever starting that season by hand
        const string target = "2027-08-15";
        for (var i = 0; i < 400 && string.CompareOrdinal(game.Info().Date!, target) < 0; i++) game.SimulateTo(target);

        Assert.Equal("2027/28", game.Info().Season);
        Assert.True(string.CompareOrdinal(game.Info().Date!, target) >= 0, $"only reached {game.Info().Date}");
        // and the season gone is settled, with its fixtures played
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE season = 2026 AND home_goals IS NULL"));
    }

    /// <summary>
    /// The calendar has no wall at the end of a season. Your season ends on your league's last
    /// day and the career stops there once, with the write-up; the world then plays on to 30 June
    /// and turns its year on 1 July as one more day — the board's expectations for the new season
    /// are what stop it there, not a season-begins screen.
    /// </summary>
    [Fact]
    public void The_end_of_a_season_is_a_report_and_the_calendar_goes_straight_on()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        // run until the season reports itself finished
        ContinueResult? ended = null;
        for (var i = 0; i < 400 && ended == null; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(clubs[2]) is { } f) game.Simulate(f);
            if (r.Stopped == "season-end") ended = r;
        }
        Assert.NotNull(ended);
        // on the day the league ended, not on a date the world shares
        Assert.True(string.CompareOrdinal(ended!.Date, "2027-06-30") < 0, $"the season ended on {ended.Date}");
        Assert.Contains("champions", ended.Text);

        // the next Continues go on through the summer and into the new season with no wall
        var stops = new List<ContinueResult>();
        for (var i = 0; i < 50 && string.CompareOrdinal(game.Info().Date!, "2027-07-01") < 0; i++)
            stops.Add(game.Continue());
        Assert.DoesNotContain(stops, r => r.Stopped is "season" or "season-end");
        Assert.Equal("2027/28", game.Info().Season);
        Assert.Equal("2027-07-01", game.Info().Date);
        Assert.Equal("Summer window", game.Info().Window);
        Assert.Contains(game.Inbox(), m => m.Subject == "Board expectations for 2027/28");
    }

    [Fact]
    public void A_transfer_window_opening_is_a_day_the_career_stops_on()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        // the January window opens on New Year's Day; running past it is how a window goes by
        const string target = "2027-02-01";
        var stopped = new List<string>();
        for (var i = 0; i < 200 && string.CompareOrdinal(game.Info().Date!, target) < 0; i++)
        {
            var r = game.SimulateTo(target);
            if (r.Text.Contains("window is open")) stopped.Add(r.Date);
        }
        Assert.Contains("2027-01-01", stopped);
    }

    [Fact]
    public void It_stops_short_when_a_contract_is_running_out()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        var player = game.SquadList().OrderByDescending(p => p.Level).First().Id;
        db.Connection.Execute("UPDATE contract SET ends = '2026-10-29' WHERE player_id = @player", new { player });
        var name = db.Connection.ExecuteScalar<string>("SELECT name FROM player WHERE id = @player", new { player })!;

        // asked to run past it, it stops on the first warning instead. Other things stop it on
        // the way — a bid, a knock in training — so it is run on until the warning comes.
        var r = game.SimulateTo("2026-12-01");
        for (var i = 0; i < 40 && !r.Text.Contains(name); i++) r = game.SimulateTo("2026-12-01");
        Assert.Equal("news", r.Stopped);
        Assert.Contains(name, r.Text);
        Assert.Equal("2026-10-01", r.Date);
    }

    [Fact]
    public void A_day_that_is_not_ahead_is_refused()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        Assert.Throws<ArgumentException>(() => game.SimulateTo(game.Info().Date!));
        Assert.Throws<ArgumentException>(() => game.SimulateTo("not a date"));
    }
}
