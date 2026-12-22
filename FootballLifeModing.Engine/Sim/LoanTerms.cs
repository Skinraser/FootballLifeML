namespace FootballLifeModing.Engine.Sim;

/// <summary>Why a club lets a man go out on loan (docs/world-market-plan.md, item 3).</summary>
public enum LendReason
{
    /// <summary>A young man not getting a game, who needs minutes: it wants him back better.</summary>
    Development,
    /// <summary>A man its plan has no place for, whose wage it wants off its bill.</summary>
    Relief,
    /// <summary>A club in money trouble: the loan is a sale with the fee next summer.</summary>
    Money,
}

/// <summary>
/// The terms of a loan between two clubs of the world, read off why the lender lets him go and how
/// much he plays for the borrower. Pure: no database, so the rules can be tested on their own.
/// </summary>
public static class LoanTerms
{
    /// <summary>Up to this age a man not getting a game goes out to develop; past it, to be off the bill.</summary>
    public const int DevelopmentAge = 23;

    /// <summary>
    /// Why a club would lend a man, or null when it would not. The age decides the reason, not
    /// whether: a young man its plan has no place for, or one well below its side who is not getting
    /// a game, goes out to play; an older one its plan has no place for goes out to be off its bill.
    /// </summary>
    /// <param name="notPlaying">He has not been getting a game.</param>
    /// <param name="belowSide">He is well below the side (the club's cut for a man it can spare).</param>
    /// <param name="surplus">The club's plan has no place for him (it has listed him as surplus).</param>
    /// <param name="moneyTrouble">The club is short of money and has listed him to cover it.</param>
    public static LendReason? Why(int age, bool notPlaying, bool belowSide, bool surplus, bool moneyTrouble)
    {
        if (moneyTrouble) return LendReason.Money;
        if (surplus) return age <= DevelopmentAge ? LendReason.Development : LendReason.Relief;
        return notPlaying && belowSide && age <= DevelopmentAge ? LendReason.Development : null;
    }

    /// <summary>
    /// The share of his wages the borrower pays, as a percentage: what a club wants for a young man
    /// it lends to play, more the better he is; most of it for a man it wants off its bill.
    /// </summary>
    public static int WageShare(LendReason why, int age, int level)
    {
        var young = Math.Clamp(30 + (level - 55) * 2 + (23 - age) * -2, 20, 90);
        return why == LendReason.Development ? young : Math.Max(young, ReliefShare);
    }

    /// <summary>What a borrower pays of a man's wages when his club lends him to be rid of them.</summary>
    public const int ReliefShare = 80;

    /// <summary>
    /// The loan fee, on what he is worth to a buyer: nothing for a boy his club wants playing; a
    /// share for a man it can do without, more when he walks into the borrower's side.
    /// </summary>
    public static long Fee(LendReason why, long worth, bool starts) =>
        why == LendReason.Development ? 0 : Economy.Round(worth * (starts ? FeeStarter : FeeCover));

    public const double FeeStarter = 0.08, FeeCover = 0.04;

    /// <summary>
    /// What follows the loan: an obligation when the lender needs the money; an option when its plan
    /// has no place for him and he would start for the borrower, so it would want to keep him; and
    /// neither for a boy his club wants back.
    /// </summary>
    public static (bool Option, bool Obligation) After(LendReason why, bool starts) => why switch
    {
        LendReason.Money => (true, true),
        LendReason.Relief => (starts, false),
        _ => (false, false),
    };
}
