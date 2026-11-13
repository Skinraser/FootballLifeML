using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// What a squad's shape in years makes it go shopping for (docs/youth-and-potential.md).
/// </summary>
public class SquadAgeTests
{
    static SquadPlayer Man(int id, int age, int level) => new(id, $"P{id}", 0, Positions.CF, level, age, 0, []);

    static List<SquadPlayer> Side(params (int Age, int Count)[] bands)
    {
        var squad = new List<SquadPlayer>();
        var id = 1;
        foreach (var (age, count) in bands)
            for (var i = 0; i < count; i++) squad.Add(Man(id++, age, 70));
        return squad;
    }

    [Fact]
    public void A_side_that_is_getting_old_wants_a_young_one()
    {
        var greying = Side((31, 12), (27, 6));
        Assert.True(SquadAges.Appetite(greying, 19) > 0.5, "an ageing side was not hungry for youth");
        Assert.True(SquadAges.Appetite(greying, 31) < 0, "an ageing side still wanted another thirty-one-year-old");
    }

    [Fact]
    public void A_side_of_the_right_shape_decides_on_football_alone()
    {
        // 20% coming through, 30% rising, 30% at his peak, 20% going on
        var balanced = Side((20, 4), (24, 5), (28, 5), (31, 4));
        foreach (var age in new[] { 19, 24, 28, 32 })
            Assert.InRange(SquadAges.Appetite(balanced, age), -0.25, 0.25);
    }

    [Fact]
    public void The_academy_on_the_list_does_not_count_as_the_squad()
    {
        // the real shape of this database: a first eighteen of ordinary ages with forty academy
        // boys listed behind it. Read whole, the club looks overwhelmingly young and would never
        // sign another boy; read as the side that plays, it is short of youth and wants one
        var side = Side((20, 2), (24, 6), (28, 6), (31, 4));
        var withAcademy = side.Concat(Enumerable.Range(100, 40).Select(i => Man(i, 18, 40))).ToList();
        Assert.True(SquadAges.Appetite(withAcademy, 19) > 0,
            "a club whose teamsheet is short of youth refused to want any, because its academy was on the list");
        Assert.Equal(18, SquadAges.FirstTeam(withAcademy).Count);
    }

    [Fact]
    public void A_club_looks_further_below_itself_for_a_young_man_than_an_old_one()
    {
        Assert.True(SquadAges.Allowance(18) > SquadAges.Allowance(22));
        Assert.True(SquadAges.Allowance(22) > SquadAges.Allowance(27));
        Assert.Equal(0, SquadAges.Allowance(30));
    }

    [Fact]
    public void Wanting_youth_is_worth_something_but_not_everything()
    {
        var greying = Side((31, 12), (27, 6));
        // enough to settle a close call, never enough to sign a much worse player
        Assert.InRange(SquadAges.Lean(greying, 19), 2.0, 5.0);
    }
}
