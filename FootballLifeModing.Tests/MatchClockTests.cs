using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

public class MatchClockTests
{
    /// <summary>
    /// A side with nobody on the pitch used to stop the clock dead: its every possession ended at
    /// once without taking any time, so the match never reached its last minute and the career
    /// hung on it for ever at full tilt.
    /// </summary>
    [Fact]
    public void A_match_ends_even_when_a_side_has_nobody_on_the_pitch()
    {
        var home = MatchCalibrationTests.Side(70, TeamPlan.Default, 1);
        var away = new Side(new Lineup(Formations.ByName("4-3-3"), []), []);
        var done = Task.Run(() => MatchSim.Play(home, away, new Random(7), rules: TieRules.ExtraTimeThenPenalties));
        Assert.True(done.Wait(TimeSpan.FromSeconds(20)), "the match never finished");
    }
}
