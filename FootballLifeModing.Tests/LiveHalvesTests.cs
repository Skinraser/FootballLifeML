using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A match you watch, minute by minute. The screen plays it on a timer and pauses wherever the
/// engine says the match is standing in a break, so the engine saying "half-time" has to mean the
/// clock is at half-time — not merely past it.
/// </summary>
public class LiveHalvesTests
{
    /// <summary>A career wound on to a match of its own, kicked off and ready to be watched.</summary>
    static (TempDir Tmp, Engine.CareerGame Game, long Fixture) Kicked()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 7);
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next)
            {
                db.Connection.ExecuteScalar<long>("SELECT 1");
                return (tmp, game, next);
            }
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
        }
        throw new InvalidOperationException("no match of ours came up");
    }

    [Fact]
    public void The_second_half_runs_on_instead_of_stopping_at_every_minute()
    {
        var (tmp, game, fixture) = Kicked();
        using var _t = tmp;

        // the first half plays out and the match stands at the break, which is the one place it
        // is allowed to say so
        var m = game.Live(fixture);
        for (var i = 0; i < 60 && m.Minute < 45; i++) m = game.Advance(fixture);
        Assert.Equal(45, m.Minute);
        Assert.Equal("half-time", m.Stopped);

        // and then the second half: every minute of it is a minute to play on through, so none of
        // them is a break. A screen that pauses on Stopped would otherwise stop 45 times.
        var breaks = new List<int>();
        for (var i = 0; i < 60 && m.Minute < 90; i++)
        {
            m = game.Advance(fixture);
            if (m is { Stopped: not null, Finished: false }) breaks.Add(m.Minute);
        }
        Assert.Equal(90, m.Minute);
        Assert.Empty(breaks);
    }
}
