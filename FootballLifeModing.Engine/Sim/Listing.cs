namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a club asks for a player it has put up for sale, and when it gives up and lets him go
/// (docs/contracts.md, parts 3 and 4). Nothing here is a schedule: the price opens at what the
/// player is worth and moves with the club's situation — how short of money and wage room it is,
/// what his wages weigh on its bill, how long he has gone without a buyer, and how long his deal has
/// left, since a man about to walk for nothing is worth less to sell every week.
/// </summary>
public static class Listing
{
    /// <summary>
    /// How much of his worth a man's contract leaves a buyer, by the months it has to run. From
    /// four years down to a year and a half it barely matters; over a man's last three windows it
    /// does, because his club is about to lose him for nothing and everybody knows it.
    /// </summary>
    public static double ContractFactor(int monthsLeft) => monthsLeft switch
    {
        >= 18 => 1.0,
        >= 12 => 0.92,
        >= 6 => 0.78,
        _ => 0.6,
    };

    /// <summary>The price a listed man opens at: what he is worth (Economy.Value) for the time left on his deal.</summary>
    public static long Opening(long value, int monthsLeft) => Economy.Round(value * ContractFactor(monthsLeft));

    /// <summary>
    /// How short a club is: of wage room (its bill over its budget) or of money (a balance below
    /// nothing, against half a season of its wage budget). 0 is a club at ease, 1 one in trouble,
    /// and up to <see cref="Desperate"/> one whose hole is a whole season deep — that cannot pay
    /// next month's wages without selling, and takes the best offer there is.
    /// </summary>
    public static double Need(long balance, long wageBudget, long wageBill)
    {
        if (wageBudget <= 0) return 0;
        var overWages = Math.Max(0, (wageBill - wageBudget) / (double)wageBudget) * 2;
        var overdrawn = balance < 0 ? -balance / (wageBudget * 26.0) : 0;
        return Math.Clamp(Math.Max(overWages, overdrawn), 0, Desperate);
    }

    /// <summary>The deepest a club's need goes: a hole of a whole season's wages.</summary>
    public const double Desperate = 2.0;

    /// <summary>
    /// What a club has to raise by selling (docs/world-market-plan.md, item 5): the money to bring
    /// its balance back to nothing, and half a season of whatever its wage bill runs over its budget.
    /// Nothing for a club at ease.
    /// </summary>
    public static long Shortfall(long balance, long wageBudget, long wageBill) =>
        Math.Max(0, -balance) + Math.Max(0, wageBill - wageBudget) * 26;

    /// <summary>
    /// The order a club in money trouble puts its men up for sale: the most money for the least the
    /// side loses. A man outside its eleven costs the side nothing; a starter costs it the gap to
    /// whoever would play instead; one of its three best goes only when the hole is deep (need of 1
    /// or more) and the rest would not cover it.
    /// </summary>
    /// <param name="loss">How many levels the eleven would lose without him.</param>
    public static double SellFirst(long fee, double loss) => fee / (1.0 + Math.Max(0, loss));

    /// <summary>
    /// What the club asks after <paramref name="weeksListed"/> window weeks without a sale. It comes
    /// down faster the more the club needs the money or the room, and the more of its bill his wages
    /// are, to what the time left on his deal makes worth holding out for — a man with years left
    /// is still worth a fair price, one leaving in the summer is worth whatever anybody will give.
    /// And if nobody has come for him even there, the club stops holding out: it keeps coming down,
    /// a third as fast, to two fifths of that — a man it cannot sell at a fair price it would rather
    /// sell cheaply than keep paying, or lose for nothing.
    /// </summary>
    /// <param name="wageWeight">His wages as a share of the club's wage bill.</param>
    public static long Asking(long opening, int weeksListed, double need, double wageWeight, int monthsLeft)
    {
        // the deeper the hole, the sooner and the further it comes down: past a need of 1 the floor
        // itself gives way, to half of it for a club that cannot pay next month's wages
        var trouble = Math.Min(need, 1);
        var pace = 0.015 + 0.03 * need + 0.5 * Math.Min(wageWeight, 0.1);
        var floor = (monthsLeft >= 12 ? 0.6 : monthsLeft >= 6 ? 0.45 : 0.25) * (1 - 0.3 * trouble)
                  * (1 - 0.5 * Math.Max(0, need - 1) / (Desperate - 1));
        var down = 1 - pace * Math.Max(0, weeksListed);
        var share = down >= floor ? down : Math.Max(floor * LastPrice, floor - (floor - down) / 3);
        return Economy.Round(opening * share);
    }

    /// <summary>How far under its fair floor a club will go for a man nobody wants even there.</summary>
    public const double LastPrice = 0.4;

    /// <summary>
    /// Whether a club lets a man it has failed to sell go, paying off half of what his contract still
    /// owes him (Contracts.PayOff): only a club short of money or room, for a man whose wages count
    /// on its bill, who has had a window on the list, and whose deal does not run out soon anyway.
    /// A club at ease keeps him on the list and waits.
    /// </summary>
    public static bool Releases(double need, double wageWeight, int monthsLeft, int weeksListed) =>
        need >= 0.15 && wageWeight >= 0.01 && monthsLeft > 6 && weeksListed >= 4;
}
