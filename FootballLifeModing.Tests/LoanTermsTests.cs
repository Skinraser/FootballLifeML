using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Why the world's clubs lend, and on what terms (docs/world-market-plan.md, item 3).</summary>
public class LoanTermsTests
{
    [Fact]
    public void The_age_decides_the_reason_not_whether()
    {
        // a boy not getting a game, well below the side: out to play
        Assert.Equal(LendReason.Development, LoanTerms.Why(20, notPlaying: true, belowSide: true, surplus: false, moneyTrouble: false));
        // the same at 28 is a man the club still has a place for: not lent
        Assert.Null(LoanTerms.Why(28, notPlaying: true, belowSide: true, surplus: false, moneyTrouble: false));
        // but a man of 28 the plan has no place for goes, to be off the bill
        Assert.Equal(LendReason.Relief, LoanTerms.Why(28, notPlaying: false, belowSide: false, surplus: true, moneyTrouble: false));
        // and a club short of money lends to raise it, whoever he is
        Assert.Equal(LendReason.Money, LoanTerms.Why(30, notPlaying: false, belowSide: false, surplus: true, moneyTrouble: true));
        // a boy playing his football at home stays
        Assert.Null(LoanTerms.Why(19, notPlaying: false, belowSide: true, surplus: false, moneyTrouble: false));
    }

    [Fact]
    public void A_man_lent_to_be_off_the_bill_has_most_of_his_wages_paid()
    {
        Assert.True(LoanTerms.WageShare(LendReason.Relief, 28, 60) >= LoanTerms.ReliefShare);
        Assert.True(LoanTerms.WageShare(LendReason.Development, 19, 55) < LoanTerms.ReliefShare);
        // and a better boy costs the borrower more of his wages
        Assert.True(LoanTerms.WageShare(LendReason.Development, 20, 70) > LoanTerms.WageShare(LendReason.Development, 20, 58));
    }

    [Fact]
    public void A_fee_for_a_man_worth_having_none_for_a_boy_lent_to_play()
    {
        Assert.Equal(0, LoanTerms.Fee(LendReason.Development, 5_000_000, starts: true));
        Assert.True(LoanTerms.Fee(LendReason.Relief, 5_000_000, starts: true) > LoanTerms.Fee(LendReason.Relief, 5_000_000, starts: false));
        Assert.True(LoanTerms.Fee(LendReason.Relief, 5_000_000, starts: false) > 0);
    }

    [Fact]
    public void An_option_when_he_would_start_an_obligation_when_the_lender_needs_the_money()
    {
        Assert.Equal((true, true), LoanTerms.After(LendReason.Money, starts: false));
        Assert.Equal((true, false), LoanTerms.After(LendReason.Relief, starts: true));
        Assert.Equal((false, false), LoanTerms.After(LendReason.Relief, starts: false));
        Assert.Equal((false, false), LoanTerms.After(LendReason.Development, starts: true));
    }
}
