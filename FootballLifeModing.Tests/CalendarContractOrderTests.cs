using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Your contract at a club that plays the calendar year (docs/manager-contracts.md). It runs to
/// 31 December, and your league is written up on its own last match day, in November: the board
/// has judged the season — offered, or said it lets the contract run — before the contract's last
/// day, and you leave free on 1 January, not before the season is over and not after.
/// </summary>
public class CalendarContractOrderTests
{
    [Fact]
    public void The_season_is_judged_before_a_calendar_year_contract_ends_and_you_leave_on_1_January()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, _) = CalendarYearStartTests.World(season);
        using var _t = tmp;
        using var _d = db;
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Summer League 7'");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club, seed: 7);

        var k = game.OpenContract()!;
        Assert.EndsWith("-12-31", k.Expires);
        // a contract that ends with this season, and a board that has not yet said anything about it
        var end = $"{season}-12-31";
        db.Connection.Execute("UPDATE career_manager_contract SET expires = @end WHERE id = @id", new { end, id = k.Id });

        var until = $"{season + 1}-01-03";
        for (var i = 0; i < 2000 && string.CompareOrdinal(game.Info().Date, until) < 0 && game.MyClubId() != null; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(club) is { } f) game.Simulate(f);
        }

        var written = db.Connection.Query<string>("""
            SELECT date FROM message WHERE subject LIKE '%season%' AND data LIKE '%"card":"season"%' ORDER BY date
            """).ToList();
        var stance = db.Connection.Query<(string Date, string Data)>("""
            SELECT date, data FROM message WHERE data LIKE '%"stage":"contract-%' ORDER BY date
            """).ToList();
        var job = db.Connection.Query<(string? Ended, string? Why)>("SELECT ended, why FROM career_job WHERE kind = 'club' ORDER BY id LIMIT 1").Single();
        var detail = $"season written {string.Join(",", written)}; board said {string.Join(",", stance.Select(s => s.Date))}; job ended {job.Ended} ({job.Why})";

        // the board has spoken about the contract, on or before its last day
        Assert.NotEmpty(stance);
        Assert.True(string.CompareOrdinal(stance[^1].Date, end) <= 0, detail);
        // the season was written up before the contract ran out
        Assert.NotEmpty(written);
        Assert.True(string.CompareOrdinal(written[0], end) <= 0, detail);
        // and either you signed nothing and left free on 1 January, or you are still there on a new one
        if (job.Ended != null)
        {
            Assert.Equal($"{season + 1}-01-01", job.Ended);
            Assert.Equal("contract expired", job.Why);
        }
    }
}

/// <summary>A world manager's contract runs to his own league's season end: 31 December or 30 June.</summary>
public class WorldContractEndTests
{
    [Theory]
    [InlineData(true, "2027-12-31", 2, "2029-12-31")]   // signed at a calendar club's season end: two full seasons after it
    [InlineData(true, "2027-03-10", 1, "2027-12-31")]   // early in its season: this one counts
    [InlineData(false, "2027-06-30", 2, "2029-06-30")]
    [InlineData(false, "2027-11-01", 3, "2030-06-30")]
    public void It_ends_on_his_own_league_season_end(bool calendar, string signed, int seasons, string ends) =>
        Assert.Equal(DateOnly.Parse(ends), CareerGame.WorldContractEnd(calendar, DateOnly.Parse(signed), seasons));
}
