using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// When a man who has just moved may move again, and when a club may buy back a man it sold
/// (CareerGame.WorldMarket: SettlingSince, BuyBackReason).
/// </summary>
public class TransferWindowRulesTests
{
    [Fact]
    public void A_window_opens_on_its_first_day_and_there_is_none_between_them()
    {
        Assert.Equal(new DateOnly(2026, 6, 1), SeasonCalendar.WindowOpened(new DateOnly(2026, 8, 24)));
        Assert.Equal(new DateOnly(2026, 6, 1), SeasonCalendar.WindowOpened(new DateOnly(2026, 9, 1)));
        Assert.Equal(new DateOnly(2027, 1, 1), SeasonCalendar.WindowOpened(new DateOnly(2027, 1, 31)));
        Assert.Null(SeasonCalendar.WindowOpened(new DateOnly(2026, 11, 10)));
    }

    [Fact]
    public void A_summer_signing_can_go_in_january_but_not_again_in_the_same_summer()
    {
        // a man bought on 24 August is still settling on 31 August, and free on 4 January
        var bought = "2026-08-24";
        Assert.True(string.CompareOrdinal(bought, CareerGame.SettlingSince(new DateOnly(2026, 8, 31))) >= 0);
        Assert.True(string.CompareOrdinal(bought, CareerGame.SettlingSince(new DateOnly(2027, 1, 4))) < 0);
    }

    [Fact]
    public void A_club_buys_back_a_man_it_sold_only_for_a_reason()
    {
        // sold at 80: no reason to have him back at 81
        Assert.False(CareerGame.BuyBackReason(80, 81, free: false, wantedForLine: false));
        // he has become a better player
        Assert.True(CareerGame.BuyBackReason(80, 83, free: false, wantedForLine: false));
        // he comes on a free
        Assert.True(CareerGame.BuyBackReason(80, 80, free: true, wantedForLine: false));
        // the club is short in his line and he would start in it
        Assert.True(CareerGame.BuyBackReason(80, 80, free: false, wantedForLine: true));
        // a sale from before levels were kept with transfers is judged on the other reasons
        Assert.False(CareerGame.BuyBackReason(null, 90, free: false, wantedForLine: false));
    }
}
