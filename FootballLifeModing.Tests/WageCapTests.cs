using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>The most a league pays one man: what its top clubs can afford, except for a star.</summary>
public class WageCapTests
{
    [Fact]
    public void Nobody_below_star_level_is_paid_more_than_the_league_can_afford()
    {
        // a Georgian scale: the world's going rate at 0.63, and €7,300 a week the most
        var georgia = new Pay(0.63, Cap: 7_300);
        var good = Economy.Value(76, 26);
        Assert.True(Contracts.Wage(good, "key", new Pay(0.63)) > 7_300, "the test player is not paid above the most anyway");
        Assert.Equal(7_300, Contracts.Wage(good, "key", georgia));
        // a lesser man is paid as before
        var squad = Economy.Value(62, 26);
        Assert.Equal(Contracts.Wage(squad, "rotation", new Pay(0.63)), Contracts.Wage(squad, "rotation", georgia));
        // a star is paid as one wherever he goes
        var star = Economy.Value(86, 27);
        Assert.Equal(Contracts.Wage(star, "key", new Pay(0.63)), Contracts.Wage(star, "key", georgia));
    }

    [Fact]
    public void A_man_paid_within_the_league_asks_no_more_than_its_most_and_one_paid_more_elsewhere_keeps_asking()
    {
        var georgia = new Pay(0.63, Cap: 7_300);
        var good = Economy.Value(76, 26);
        Assert.Equal(7_300, Contracts.Demand(good, "key", 7_300, staying: true, 26, scale: georgia));
        // from a richer league he wants at least what he has, which the club cannot meet
        Assert.True(Contracts.Demand(good, "key", 20_000, staying: false, 26, scale: georgia) > 20_000);
    }
}
