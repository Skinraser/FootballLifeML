using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// How big a job is. A manager no longer has a number of his own: boards read his record, where he
/// is known and what he is known for (CareerGame.Standing), and those are tested with the job market.
/// </summary>
public class ReputationTests
{
    [Fact]
    public void How_big_a_job_is_comes_from_the_strength_of_the_side_not_from_the_size_of_the_world()
    {
        // the old scale was a percentile over every club in the world, so what a job was worth
        // depended on how many other clubs happened to be in the file with it. It is read off the
        // eleven now, which is a fact about the club alone.
        Assert.Equal(0, CareerGame.Standing(55));
        Assert.Equal(100, CareerGame.Standing(85));
        Assert.Equal(50, CareerGame.Standing(70));
        Assert.True(CareerGame.Standing(81) > CareerGame.Standing(77),
            "a Premier League eleven and a Championship one came out the same");
    }
}
