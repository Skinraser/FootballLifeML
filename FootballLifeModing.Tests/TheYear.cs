using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The calendar has no end of its own: your season stops it when your league settles, and the
/// world's year turns on 1 July as one more day. A test that reads what the world did by the end
/// of its year — the play-offs, the finals, 30 June's retirements — plays on to 30 June after the
/// season-end stop, which is where the career used to stop before it began the next year.
/// </summary>
static class TheYear
{
    /// <summary>The world played on to 30 June of the career's year, your matches simulated on the way.</summary>
    public static void Finish(CareerGame game)
    {
        var today = DateOnly.Parse(game.Info().Date!);
        var end = new DateOnly(today.Month >= 7 ? today.Year + 1 : today.Year, 6, 30);
        for (var i = 0; i < 200 && DateOnly.Parse(game.Info().Date!) < end; i++)
            game.SimulateTo(end.ToString("yyyy-MM-dd"));
    }
}
