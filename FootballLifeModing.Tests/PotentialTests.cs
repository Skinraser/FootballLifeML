using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// What a young player can become, how rare that is, and what it is worth (docs/youth-and-potential.md).
/// The numbers these pin come from the 164,446 real peak-age players in the database.
/// </summary>
public class PotentialTests
{
    static int[] Roll(int level, int age, int academy, int n = 20_000)
    {
        var rng = new Random(20261112 + academy);
        return Enumerable.Range(0, n).Select(_ => Growth.Potential(level, age, academy, rng)).ToArray();
    }

    [Fact]
    public void Most_of_a_good_academys_boys_are_still_ordinary_players()
    {
        var rolled = Roll(62, 17, academy: 95);
        // the best club in the world is not a wonderkid factory: the bulk of what it raises is
        // squad filler, which is what the real world does too
        Assert.True(rolled.Count(p => p < 72) > rolled.Length / 2,
            $"over half should top out under 72, got {rolled.Count(p => p < 72) * 100.0 / rolled.Length:0.0}%");
    }

    [Fact]
    public void The_top_is_rare_everywhere_and_rarer_at_a_poor_club()
    {
        // as the world really compares: a seventeen-year-old on an elite club's books is already a
        // better player than one on a poor club's, and the academy then widens the gap again
        var elite = Roll(68, 17, academy: 95);
        var poor = Roll(55, 17, academy: 10);
        var eliteTop = elite.Count(p => p >= 80) / (double)elite.Length;
        var poorTop = poor.Count(p => p >= 80) / (double)poor.Length;
        Assert.InRange(eliteTop, 0.01, 0.25);
        Assert.True(poorTop < eliteTop / 10, $"a poor academy reached 80 at {poorTop:P2} against an elite one's {eliteTop:P2}");

        // and holding ability equal, the academy alone is still worth several times over
        var sameElite = Roll(62, 17, academy: 95).Count(p => p >= 80) / 20_000.0;
        var samePoor = Roll(62, 17, academy: 10).Count(p => p >= 80) / 20_000.0;
        Assert.True(samePoor < sameElite / 2.5, $"academy alone moved 80+ only from {samePoor:P2} to {sameElite:P2}");
    }

    [Fact]
    public void A_bad_league_can_still_produce_somebody()
    {
        // there is a 79 in Malaysia and a 78 in Thailand; a world where there could not be is wrong
        var poor = Roll(66, 16, academy: 5, n: 60_000);
        Assert.True(poor.Any(p => p >= 78), "a weak academy never once produced a 78 in sixty thousand boys");
    }

    [Fact]
    public void A_man_can_still_come_on_late_but_not_after_thirty_two()
    {
        // at 29 a few men still have a little to come, never much
        var late = Roll(74, 29, academy: 60, n: 20_000);
        Assert.Contains(late, p => p > 74);
        Assert.All(late, p => Assert.InRange(p, 74, 79));
        Assert.True(late.Average() - 74 < 1.5, $"a 29-year-old has {late.Average() - 74:0.0} points to come on average");
        // and at 33 nobody does
        var rng = new Random(1);
        Assert.Equal(74, Growth.Potential(74, 33, 100, rng));
        Assert.All(Roll(74, 33, academy: 100, n: 2_000), p => Assert.Equal(74, p));
        // a 31-year-old with room who plays still climbs a little, less than a younger man; at 33 nobody does
        var climbing = Enumerable.Range(0, 400).Select(i => Growth.Step(76, 79, 31, 1.0, new Random(i))).Average();
        var younger = Enumerable.Range(0, 400).Select(i => Growth.Step(76, 79, 25, 1.0, new Random(i))).Average();
        Assert.InRange(climbing, 0.1, younger - 0.05);
        Assert.Equal(0, Growth.Step(76, 76, 31, 1.0, new Random(1)));
        Assert.Equal(0, Growth.Step(76, 79, 33, 1.0, new Random(1)));
    }

    [Fact]
    public void A_boy_who_does_not_play_loses_what_he_could_have_been()
    {
        // same player, same ceiling, one of them in the side and one of them not
        var played = Growth.Wasted(60, 80, 18, playing: 0.8);
        var benched = Growth.Wasted(60, 80, 18, playing: 0.0);
        Assert.Equal(0, played);
        Assert.True(benched > 2, $"a wholly unplayed half-season cost only {benched:0.0} points of ceiling");
        // and a man past the growing years has none of it left to lose
        Assert.Equal(0, Growth.Wasted(70, 80, 28, playing: 0.0));
    }

    [Fact]
    public void A_ceiling_is_paid_for_but_discounted()
    {
        // the boy who can reach 82 is worth more than the one who cannot, at the same ability
        var prospect = Economy.Value(66, 18, potential: 82);
        var filler = Economy.Value(66, 18, potential: 66);
        Assert.True(prospect > filler * 5, $"the prospect was worth {prospect:N0} against the squad player's {filler:N0}");
        // but he is not priced as though he is already there
        Assert.True(prospect < Economy.Value(82, 26), "a seventeen-year-old was priced as the player he might become");
    }

    [Fact]
    public void The_same_ceiling_is_worth_less_the_later_it_is_left()
    {
        Assert.True(Economy.Value(70, 18, 82) > Economy.Value(70, 22, 82));
        Assert.True(Economy.Value(70, 22, 82) > Economy.Value(70, 26, 82));
        // and past the growing years it is worth nothing at all
        Assert.Equal(Economy.Value(70, 29), Economy.Value(70, 29, 82));
    }
}
