using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>What a player himself wants: to leave, and whether to go where a fee is agreed (Sim/Wishes.cs).</summary>
public class WishesTests
{
    static readonly Personality Ordinary = new(10, 10, 10, 10, 10);
    static readonly Personality Ambitious = new(19, 10, 10, 10, 10);
    static readonly Personality Content = new(3, 10, 10, 10, 10);
    static readonly Personality Loyal = new(10, 19, 10, 10, 10);

    [Fact]
    public void An_ambitious_man_not_playing_asks_to_leave_and_a_content_one_does_not()
    {
        // good enough to start here, playing a third of the time
        Assert.True(Wishes.AsksToLeave(Ambitious, played: 0.35, expects: 0.85, aboveClub: 0, wanted: true).Asks);
        Assert.False(Wishes.AsksToLeave(Content, played: 0.35, expects: 0.85, aboveClub: 0, wanted: true).Asks);
    }

    [Fact]
    public void An_ambitious_man_far_better_than_his_side_asks_to_move_up()
    {
        var (asks, why) = Wishes.AsksToLeave(Ambitious, played: 0.85, expects: 0.85, aboveClub: 8, wanted: true);
        Assert.True(asks);
        Assert.Equal(RenewalReason.StepUp, why);
    }

    [Fact]
    public void Nobody_asks_to_leave_when_nobody_else_would_have_him()
    {
        Assert.False(Wishes.AsksToLeave(Ambitious, played: 0.0, expects: 0.85, aboveClub: 8, wanted: false).Asks);
    }

    [Fact]
    public void A_club_lets_go_a_man_it_can_do_without_and_keeps_one_it_cannot()
    {
        Assert.True(Wishes.ClubLetsGo(SquadRole.Cover, replaced: false, need: 0));
        Assert.True(Wishes.ClubLetsGo(SquadRole.Starter, replaced: true, need: 0));
        Assert.False(Wishes.ClubLetsGo(SquadRole.Starter, replaced: false, need: 0));
        // unless it needs the money
        Assert.True(Wishes.ClubLetsGo(SquadRole.Starter, replaced: false, need: 0.5));
    }

    [Fact]
    public void An_ambitious_man_will_not_drop_down_and_an_older_one_minds_less()
    {
        // he is 82 and the club that has agreed a fee plays at 72
        var young = Wishes.AcceptsMove(Ambitious, level: 82, buyer: 72, age: 26, offered: 20_000, paid: 15_000, wantedHome: false);
        Assert.False(young.Goes);
        Assert.Equal(Wishes.StepDown, young.Why);
        Assert.True(Wishes.AcceptsMove(Content, level: 82, buyer: 72, age: 26, offered: 20_000, paid: 15_000, wantedHome: false).Goes);
        // a few levels down is nothing
        Assert.True(Wishes.AcceptsMove(Ambitious, level: 82, buyer: 80, age: 26, offered: 20_000, paid: 15_000, wantedHome: false).Goes);
    }

    [Fact]
    public void Nobody_moves_for_less_money()
    {
        var r = Wishes.AcceptsMove(Ordinary, level: 75, buyer: 76, age: 27, offered: 7_000, paid: 15_000, wantedHome: false);
        Assert.False(r.Goes);
        Assert.Equal(Wishes.LessMoney, r.Why);
    }

    [Fact]
    public void A_loyal_man_stays_with_a_club_that_still_wants_him_and_goes_when_it_does_not()
    {
        var wanted = Wishes.AcceptsMove(Loyal, level: 75, buyer: 76, age: 27, offered: 15_000, paid: 15_000, wantedHome: true);
        Assert.False(wanted.Goes);
        Assert.Equal(Wishes.Stays, wanted.Why);
        Assert.True(Wishes.AcceptsMove(Loyal, level: 75, buyer: 76, age: 27, offered: 15_000, paid: 15_000, wantedHome: false).Goes);
    }

    [Fact]
    public void Past_thirty_a_big_rise_draws_a_man_down_a_level_he_would_not_drop_for_less()
    {
        // an 84 at 32 asked to go to a side of 72 for what he earns now, and for twice it
        var same = Wishes.AcceptsMove(Ordinary, level: 84, buyer: 72, age: 32, offered: 200_000, paid: 200_000, wantedHome: true);
        var twice = Wishes.AcceptsMove(Ordinary, level: 84, buyer: 72, age: 32, offered: 400_000, paid: 200_000, wantedHome: true);
        Assert.False(same.Goes);
        Assert.True(twice.Goes);
        // at 26 the same money does not buy his best years
        Assert.False(Wishes.AcceptsMove(Ambitious, level: 84, buyer: 72, age: 26, offered: 400_000, paid: 200_000, wantedHome: true).Goes);
    }

    [Fact]
    public void A_veteran_goes_home_for_less_than_he_would_go_anywhere_else()
    {
        // the same step down for the same money: to a stranger no, to the club he started at yes
        var talk = (level: 84, buyer: 74, age: 33, offered: 150_000L, paid: 150_000L);
        Assert.False(Wishes.AcceptsMove(Ambitious, talk.level, talk.buyer, talk.age, talk.offered, talk.paid, wantedHome: true).Goes);
        Assert.True(Wishes.AcceptsMove(Ambitious, talk.level, talk.buyer, talk.age, talk.offered, talk.paid, wantedHome: true, homecoming: Wishes.HisClub).Goes);
        // his country counts for something, but less than his own club: an ordinary man goes home
        // for it, an ambitious one does not
        Assert.True(Wishes.AcceptsMove(Ordinary, talk.level, talk.buyer, talk.age, talk.offered, talk.paid, wantedHome: true, homecoming: Wishes.HisCountry).Goes);
        Assert.False(Wishes.AcceptsMove(Ambitious, talk.level, talk.buyer, talk.age, talk.offered, talk.paid, wantedHome: true, homecoming: Wishes.HisCountry).Goes);
    }

    [Fact]
    public void Moving_abroad_costs_a_man_something_unless_it_is_a_step_up_or_home()
    {
        // the same move, at home and abroad: abroad he minds it, further away more
        var home = Wishes.MoveScore(Ordinary, 70, 70, 26, 10_000, 10_000, wantedHome: false).Score;
        var near = Wishes.MoveScore(Ordinary, 70, 70, 26, 10_000, 10_000, wantedHome: false, abroad: Wishes.Abroad).Score;
        var far = Wishes.MoveScore(Ordinary, 70, 70, 26, 10_000, 10_000, wantedHome: false, abroad: Wishes.FarAbroad).Score;
        Assert.True(home > near && near > far);
        // a club well above him takes it away, and going to his own country is no move abroad
        Assert.Equal(0, Wishes.AwayPull(Wishes.FarAbroad, 70, 76, 0, Wishes.Elsewhere));
        Assert.Equal(0, Wishes.AwayPull(Wishes.FarAbroad, 70, 70, 0, Wishes.HisCountry));
        // an ambitious man minds it less
        Assert.True(Wishes.AwayPull(Wishes.Abroad, 70, 70, 1, Wishes.Elsewhere) > Wishes.AwayPull(Wishes.Abroad, 70, 70, 0, Wishes.Elsewhere));
    }
}
