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

    [Fact]
    public void A_full_side_shops_for_the_line_whose_weakest_starter_is_weakest()
    {
        // every line at 80 but the left-back, who is 76: that is the place a signing improves
        var side = Side();
        side.Remove((Positions.LB, 80));
        side.Add((Positions.LB, 76));
        Assert.Equal(LineCover.FullBack, LineCover.Weakest(side, FourThreeThree));
    }

    [Fact]
    public void A_signing_has_to_beat_the_weakest_man_his_line_would_start()
    {
        // two central midfielders start in a 4-3-3 and both are 80: a third at 80 sits on the bench,
        // one at 81 walks in; a 4-3-3 has no attacking midfielder's place at all, however good
        Assert.False(LineCover.WouldStart(Side(), FourThreeThree, Positions.CMF, 80));
        Assert.True(LineCover.WouldStart(Side(), FourThreeThree, Positions.CMF, 81));
        Assert.False(LineCover.WouldStart(Side(), FourThreeThree, Positions.AMF, 90));
        // a line with fewer men than the shape starts takes anybody
        var side = Side();
        side.RemoveAll(p => p.Position == Positions.CF);
        Assert.True(LineCover.WouldStart(side, FourThreeThree, Positions.CF, 60));
    }

    [Fact]
    public void The_men_who_start_are_the_best_of_each_line_not_the_best_eleven_by_level()
    {
        // six central midfielders at 85 and the rest at 80: a 4-3-3 starts two of the 85s, and the
        // other four are squad players however good they are
        var squad = Side().Select((p, i) => ((long)i, p.Position, p.Level)).ToList();
        for (var i = 0; i < 6; i++) squad.Add((100 + i, Positions.CMF, 85));
        var starting = LineCover.StartingMen(squad, FourThreeThree);
        Assert.Equal(11, starting.Count);
        Assert.Equal(2, starting.Count(id => id >= 100));
    }
}
