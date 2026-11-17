using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Who a club still needs, and who it does not (Sim/SquadPlan.cs, docs/contracts.md part 1).</summary>
public class SquadPlanTests
{
    static readonly Formation FourThreeThree = Formations.ByName("4-3-3");
    static readonly Formation FourFourTwo = Formations.ByName("4-4-2");

    static long _next = 1;

    /// <summary>A player who plays his own position only, unless told what else he plays as well.</summary>
    static SquadPlayer Man(int position, int level, int age = 27, params int[] alsoPlays)
    {
        var ratings = new int[Schemas.Positions.Length];
        ratings[position] = 2;
        foreach (var other in alsoPlays) ratings[other] = 2;
        return new SquadPlayer(_next++, "", 1, position, level, age, level, ratings);
    }

    /// <summary>Two men for every place of a 4-3-3: the first eleven at 80, the second at 75 (or as told).</summary>
    static List<SquadPlayer> TwoDeep(int second = 75)
    {
        var squad = new List<SquadPlayer>();
        foreach (var level in new[] { 80, second })
            foreach (var slot in FourThreeThree.Slots)
                squad.Add(Man(slot.Position, level));
        return squad;
    }

    /// <summary>Nobody has upside: what he is now is what he will be.</summary>
    static int Settled(SquadPlayer p) => p.Level;

    [Fact]
    public void A_squad_two_deep_in_every_place_needs_every_man_in_it()
    {
        var squad = TwoDeep();
        var plan = SquadPlan.Of(FourThreeThree, squad, Settled);
        Assert.Equal(11, plan.Values.Count(r => r == SquadRole.Starter));
        Assert.Equal(11, plan.Values.Count(r => r == SquadRole.Cover));
        Assert.All(squad.Where(p => p.Level == 80), p => Assert.Equal(SquadRole.Starter, plan[p.Id]));
        Assert.DoesNotContain(SquadRole.Surplus, plan.Values);
    }

    [Fact]
    public void A_sixth_good_central_midfielder_is_surplus_however_good()
    {
        // a 4-3-3 plays two central midfielders: of six at 82 two start, two are the cover, and the
        // last two are surplus even though they are better than the rest of the side. (Out of
        // position a man plays four levels below himself, so at 82 none of them is picked anywhere
        // else; at 85 they would be, and they would be needed there — as the AI would play them.)
        var squad = TwoDeep(second: 79).Where(p => p.Position != Positions.CMF).ToList();
        var mids = Enumerable.Range(0, 6).Select(_ => Man(Positions.CMF, 82)).ToList();
        squad.AddRange(mids);
        var plan = SquadPlan.Of(FourThreeThree, squad, Settled);
        Assert.Equal(2, mids.Count(m => plan[m.Id] == SquadRole.Starter));
        Assert.Equal(2, mids.Count(m => plan[m.Id] == SquadRole.Cover));
        Assert.Equal(2, mids.Count(m => plan[m.Id] == SquadRole.Surplus));
    }

    [Fact]
    public void A_boy_who_can_become_a_starter_is_kept_and_a_reserve_who_cannot_is_not()
    {
        var squad = TwoDeep();
        var boy = Man(Positions.CB, 70, age: 20);
        var old = Man(Positions.CB, 70, age: 30);
        squad.AddRange([boy, old]);
        // the boy will be 80, as good as the side's eleven; the man of thirty is what he is
        var plan = SquadPlan.Of(FourThreeThree, squad, p => p.Id == boy.Id ? 80 : p.Level);
        Assert.Equal(SquadRole.Prospect, plan[boy.Id]);
        Assert.Equal(SquadRole.Surplus, plan[old.Id]);
    }

    [Fact]
    public void A_boy_with_nowhere_to_go_is_not_a_prospect()
    {
        // young, but his ceiling leaves him well short of what a starter here has to be: the bar is
        // 74 (an eleven of 80, less six), and at nineteen a club looks six below that, to 68
        var squad = TwoDeep();
        var boy = Man(Positions.CB, 60, age: 19);
        squad.Add(boy);
        var plan = SquadPlan.Of(FourThreeThree, squad, p => p.Id == boy.Id ? 66 : p.Level);
        Assert.Equal(SquadRole.Surplus, plan[boy.Id]);
    }

    [Fact]
    public void A_man_who_plays_a_place_the_shape_needs_fills_it()
    {
        // a 4-4-2 needs wide midfielders and this squad has none, but one of its central
        // midfielders plays on the left as well as in the middle: he is the side's left midfielder
        var squad = new List<SquadPlayer>
        {
            Man(Positions.GK, 80), Man(Positions.LB, 80), Man(Positions.CB, 80), Man(Positions.CB, 80), Man(Positions.RB, 80),
            Man(Positions.CMF, 80), Man(Positions.CMF, 80), Man(Positions.RMF, 80), Man(Positions.CF, 80), Man(Positions.CF, 80),
        };
        var versatile = Man(Positions.CMF, 79, alsoPlays: Positions.LMF);
        squad.Add(versatile);
        var plan = SquadPlan.Of(FourFourTwo, squad, Settled);
        Assert.Equal(SquadRole.Starter, plan[versatile.Id]);
    }

    [Fact]
    public void A_club_keeps_three_keepers_and_not_a_fourth()
    {
        var squad = TwoDeep();
        var third = Man(Positions.GK, 72, age: 29);
        var fourth = Man(Positions.GK, 70, age: 31);
        squad.AddRange([third, fourth]);
        var plan = SquadPlan.Of(FourThreeThree, squad, Settled);
        Assert.Equal(SquadRole.Cover, plan[third.Id]);
        Assert.Equal(SquadRole.Surplus, plan[fourth.Id]);
    }

    [Fact]
    public void A_ceiling_kept_from_before_he_improved_does_not_count_against_him()
    {
        // his ceiling was written down when he was worse: he is 79 now, whatever it says
        var squad = TwoDeep(second: 80);
        var boy = Man(Positions.CF, 79, age: 23);
        squad.Add(boy);
        var plan = SquadPlan.Of(FourThreeThree, squad, p => p.Id == boy.Id ? 70 : p.Level);
        Assert.Equal(SquadRole.Prospect, plan[boy.Id]);
    }

    [Fact]
    public void A_boy_already_good_enough_to_start_is_kept_whoever_is_ahead_of_him()
    {
        // twenty and at the side's level already, but behind two full elevens: a prospect, not surplus
        var squad = TwoDeep(second: 80);
        var boy = Man(Positions.CF, 79, age: 20);
        squad.Add(boy);
        var plan = SquadPlan.Of(FourThreeThree, squad, Settled);
        Assert.Equal(SquadRole.Prospect, plan[boy.Id]);
    }

    [Fact]
    public void An_injured_or_tired_man_is_planned_as_if_he_were_fit()
    {
        // a club does not plan next season round who is hurt this week
        var squad = TwoDeep();
        var hurt = squad.First(p => p.Position == Positions.CF && p.Level == 80);
        squad[squad.IndexOf(hurt)] = hurt with { Available = false, Fitness = 40 };
        var plan = SquadPlan.Of(FourThreeThree, squad, Settled);
        Assert.Equal(SquadRole.Starter, plan[hurt.Id]);
    }
}
