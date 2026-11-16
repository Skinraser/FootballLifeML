using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Every line of a shape has the starters it needs (Sim/LineCover.cs).</summary>
public class LineCoverTests
{
    static readonly Formation FourThreeThree = Formations.ByName("4-3-3");

    /// <summary>A 4-3-3 side at 80 with a man of each kind in its eleven, and a few changes.</summary>
    static List<(int Position, int Level)> Side(params (int Position, int Level)[] changes)
    {
        var side = new List<(int Position, int Level)>
        {
            (Positions.GK, 80), (Positions.GK, 70), (Positions.CB, 80), (Positions.CB, 80), (Positions.LB, 80), (Positions.RB, 80),
            (Positions.DMF, 80), (Positions.CMF, 80), (Positions.CMF, 80), (Positions.LWF, 80), (Positions.RWF, 80), (Positions.CF, 80),
            (Positions.CB, 66), (Positions.CMF, 66), (Positions.CF, 66),
        };
        side.AddRange(changes);
        return side;
    }

    [Fact]
    public void A_side_with_its_lines_full_is_short_of_nothing()
    {
        Assert.Empty(LineCover.Short(Side(), FourThreeThree));
    }

    [Fact]
    public void A_side_with_one_good_centre_back_is_short_of_them()
    {
        var side = Side();
        side.Remove((Positions.CB, 80));
        Assert.Equal([LineCover.CentreBack], LineCover.Short(side, FourThreeThree));
    }

    [Fact]
    public void Its_last_good_centre_back_cannot_be_spared_and_a_reserve_one_can()
    {
        var side = Side();
        Assert.False(LineCover.CanSpare(side, FourThreeThree, Positions.CB, 80));
        Assert.True(LineCover.CanSpare(side, FourThreeThree, Positions.CB, 66));
        // with a third good one, either of the others can go
        Assert.True(LineCover.CanSpare(Side((Positions.CB, 79)), FourThreeThree, Positions.CB, 80));
    }

    [Fact]
    public void A_left_back_covers_the_right_and_a_winger_the_wide_midfield()
    {
        Assert.Equal(LineCover.Of(Positions.LB), LineCover.Of(Positions.RB));
        Assert.Equal(LineCover.Of(Positions.LWF), LineCover.Of(Positions.RMF));
        // a back five wants a third centre-back that a back four does not
        Assert.Contains(LineCover.CentreBack, LineCover.Short(Side(), Formations.ByName("5-3-2")));
    }
}
