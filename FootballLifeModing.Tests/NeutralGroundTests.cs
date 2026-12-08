using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Where a match is played: a final its file gives a venue, and a country's tournament, are at a
/// neutral ground where nobody has a crowd behind them; everything else is home and away.
/// </summary>
public class NeutralGroundTests
{
    [Fact]
    public void Finals_with_a_venue_and_tournament_matches_are_neutral_and_the_rest_are_not()
    {
        var (tmp, db, _) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, StructureTests.RepoFile("data", "structures"));

        // the Champions League final in Madrid, and not its qualifying
        Assert.True(game.NeutralGround("ucl", "ucl-final", new DateOnly(2027, 5, 29)));
        Assert.False(game.NeutralGround("ucl", "ucl-q1", new DateOnly(2026, 7, 8)));
        // the Cup of Nations in the days the calendar gives it, its group stage as much as its final
        Assert.True(game.NeutralGround("afcon", "afcon-gs", new DateOnly(2027, 6, 25)));
        Assert.True(game.NeutralGround("afcon", "afcon-f", new DateOnly(2027, 7, 17)));
        // its qualifiers are home and away, outside the tournament
        Assert.False(game.NeutralGround("afcon-q", "afcon-q-gs", new DateOnly(2026, 11, 14)));
        // and the World Cup is FIFA's, with no confederation of its own in the calendar
        Assert.True(game.NeutralGround("wc", "wc-final", new DateOnly(2030, 7, 21)));
    }
}
