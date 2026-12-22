using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>What a club asks for a man it has listed, and when it lets him go (Sim/Listing.cs).</summary>
public class ListingTests
{
    [Fact]
    public void A_contract_barely_matters_until_its_last_windows()
    {
        Assert.Equal(1.0, Listing.ContractFactor(48));
        Assert.Equal(1.0, Listing.ContractFactor(18));
        Assert.True(Listing.ContractFactor(14) < 1.0);
        Assert.True(Listing.ContractFactor(8) < Listing.ContractFactor(14));
        Assert.True(Listing.ContractFactor(3) < Listing.ContractFactor(8));
    }

    [Fact]
    public void A_listed_man_opens_at_what_he_is_worth_for_his_deal()
    {
        Assert.Equal(10_000_000, Listing.Opening(10_000_000, 36));
        Assert.True(Listing.Opening(10_000_000, 4) < 10_000_000);
    }

    [Fact]
    public void A_club_in_trouble_comes_down_faster()
    {
        var easy = Listing.Asking(10_000_000, 6, need: 0, wageWeight: 0.02, monthsLeft: 30);
        var hard = Listing.Asking(10_000_000, 6, need: 1, wageWeight: 0.02, monthsLeft: 30);
        Assert.True(hard < easy, $"{hard} is not under {easy}");
        // and nothing moves before he has been on the list a week
        Assert.Equal(10_000_000, Listing.Asking(10_000_000, 0, need: 1, wageWeight: 0.05, monthsLeft: 30));
    }

    [Fact]
    public void A_man_on_big_wages_is_let_go_cheaper()
    {
        var light = Listing.Asking(10_000_000, 8, need: 0, wageWeight: 0.005, monthsLeft: 30);
        var heavy = Listing.Asking(10_000_000, 8, need: 0, wageWeight: 0.08, monthsLeft: 30);
        Assert.True(heavy < light);
    }

    [Fact]
    public void A_man_leaving_in_the_summer_goes_for_whatever_anybody_will_give()
    {
        // the price comes down to what his deal leaves to hold out for: a fair price with years left
        Assert.Equal(6_000_000, Listing.Asking(10_000_000, 16, need: 0, wageWeight: 0.02, monthsLeft: 30));
        // and a man leaving in the summer is worth whatever anybody will give
        Assert.True(Listing.Asking(10_000_000, 60, need: 0, wageWeight: 0.02, monthsLeft: 4) <= 1_000_000);
    }

    [Fact]
    public void A_man_nobody_wants_even_at_a_fair_price_goes_cheaper_still()
    {
        var fair = Listing.Asking(10_000_000, 16, need: 0, wageWeight: 0.02, monthsLeft: 30);
        var later = Listing.Asking(10_000_000, 30, need: 0, wageWeight: 0.02, monthsLeft: 30);
        var last = Listing.Asking(10_000_000, 200, need: 0, wageWeight: 0.02, monthsLeft: 30);
        // past the floor it keeps coming down, more slowly than it came to it
        Assert.True(later < fair);
        Assert.True(fair - later < 10_000_000 * 0.025 * 14);
        // to a last price, under which the club would rather keep him
        Assert.Equal((long)(fair * Listing.LastPrice), last);
    }

    [Fact]
    public void A_club_is_short_of_room_or_of_money_or_at_ease()
    {
        Assert.Equal(0, Listing.Need(balance: 5_000_000, wageBudget: 100_000, wageBill: 90_000));
        Assert.True(Listing.Need(balance: 5_000_000, wageBudget: 100_000, wageBill: 130_000) > 0.5);
        Assert.True(Listing.Need(balance: -2_000_000, wageBudget: 100_000, wageBill: 90_000) > 0.5);
    }

    [Fact]
    public void Only_a_club_in_need_lets_an_unsold_man_go()
    {
        Assert.False(Listing.Releases(need: 0, wageWeight: 0.05, monthsLeft: 30, weeksListed: 10));
        Assert.True(Listing.Releases(need: 0.5, wageWeight: 0.05, monthsLeft: 30, weeksListed: 10));
        // not before he has had a window on the list, nor when his deal is about to end anyway
        Assert.False(Listing.Releases(need: 0.5, wageWeight: 0.05, monthsLeft: 30, weeksListed: 2));
        Assert.False(Listing.Releases(need: 0.5, wageWeight: 0.05, monthsLeft: 4, weeksListed: 10));
        // nor for a man whose wages are nothing to it
        Assert.False(Listing.Releases(need: 0.5, wageWeight: 0.002, monthsLeft: 30, weeksListed: 10));
    }

    [Fact]
    public void A_club_in_debt_has_a_shortfall_to_sell_for()
    {
        Assert.Equal(0, Listing.Shortfall(balance: 5_000_000, wageBudget: 100_000, wageBill: 90_000));
        // the money to get back to nothing, and half a season of wages over its budget
        Assert.Equal(2_000_000, Listing.Shortfall(balance: -2_000_000, wageBudget: 100_000, wageBill: 90_000));
        Assert.Equal(2_000_000 + 10_000 * 26, Listing.Shortfall(balance: -2_000_000, wageBudget: 100_000, wageBill: 110_000));
    }

    [Fact]
    public void The_deeper_the_debt_the_further_under_his_worth_he_goes()
    {
        // a few weeks short, half a season in, a whole season in
        var littleShort = Listing.Need(balance: -300_000, wageBudget: 100_000, wageBill: 90_000);
        var halfSeason = Listing.Need(balance: -2_600_000, wageBudget: 100_000, wageBill: 90_000);
        var wholeSeason = Listing.Need(balance: -5_200_000, wageBudget: 100_000, wageBill: 90_000);
        Assert.True(littleShort < 0.2);
        Assert.Equal(1.0, halfSeason, 3);
        Assert.Equal(Listing.Desperate, wholeSeason, 3);
        long After(double need) => Listing.Asking(10_000_000, weeksListed: 40, need, wageWeight: 0.02, monthsLeft: 30);
        Assert.True(After(littleShort) > After(halfSeason));
        Assert.True(After(halfSeason) > After(wholeSeason));
        // a club a few weeks short still holds out for most of his worth
        Assert.True(After(littleShort) >= 10_000_000 * 0.5 * Listing.LastPrice);
    }

    [Fact]
    public void A_club_short_of_money_sells_the_men_it_misses_least_first()
    {
        // the same fee: a man outside the eleven before a starter with nobody behind him
        Assert.True(Listing.SellFirst(1_000_000, loss: 0) > Listing.SellFirst(1_000_000, loss: 4));
        // and a big fee for a little loss before a small fee for none
        Assert.True(Listing.SellFirst(5_000_000, loss: 1) > Listing.SellFirst(1_000_000, loss: 0));
    }
}
