using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>A club's size as the market reads it: from its budget, never a label (docs/world-market-plan.md, item 12).</summary>
public class StatureTests
{
    static readonly long[] World = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

    [Fact]
    public void Stature_is_where_a_budget_stands_among_the_worlds()
    {
        Assert.Equal(0, Stature.Of(5, World));
        Assert.Equal(0.5, Stature.Of(55, World));
        Assert.Equal(1, Stature.Of(500, World));
    }

    [Fact]
    public void A_big_club_brings_on_more_young_men()
    {
        Assert.Equal(2, Stature.TalentsHeld(0));
        Assert.True(Stature.TalentsHeld(0.5) is > 2 and < 5);
        Assert.Equal(5, Stature.TalentsHeld(1));
    }

    [Fact]
    public void A_small_club_sells_its_best_to_a_much_bigger_one()
    {
        // to a club its own size it asks the premium for one of its best
        Assert.True(Stature.HoldsOut(keyPlayer: true, seller: 0.3, buyer: 0.4));
        // to a much bigger one it does not
        Assert.False(Stature.HoldsOut(keyPlayer: true, seller: 0.3, buyer: 0.9));
        // and a man who is not one of its best never carried it
        Assert.False(Stature.HoldsOut(keyPlayer: false, seller: 0.3, buyer: 0.4));
    }
}
