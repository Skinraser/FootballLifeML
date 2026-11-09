namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a player is worth and what he is paid: a market value from his level and age, and a
/// weekly wage from that value. What a <em>club</em> earns and pays is <see cref="ClubFinance"/>
/// (docs/economy.md); this is the one number both of them are built on.
/// </summary>
public static class Economy
{
    // What a player is worth, against his level. The whole of world football sits inside about
    // thirty levels here — the weakest professional is 40 and the best player alive is 89 — and
    // the money across that span is not a straight line on any scale. It is flat at the bottom,
    // where thousands of players are worth much the same little, very steep through the levels
    // where the leagues with money bid for each other's players, and flat again at the very top,
    // where there is nobody left to pay more.
    //
    // It used to be a straight line in the log: ten times the money every twelve levels, all the
    // way up. That made a third-division squad worth a hundred million and Mohamed Salah worth
    // fifteen, and since a club's commercial income is a share of what its squad is worth and a
    // player's wage is a share of what HE is worth, the whole lower pyramid was inflated on both
    // sides at once (docs/economy.md).

    /// <summary>The level the money moves fastest at, and how many levels it takes to turn.</summary>
    const double ValuePivot = 78, ValueWidth = 5.5;

    /// <summary>The log of what a player at the pivot is worth, and how far the curve reaches either way.</summary>
    const double ValueCentre = 6.6, ValueSpread = 1.75;

    /// <summary>
    /// What a player of this level and age is worth. About €70k at level 62 (a second division
    /// in a small country), €350k at 74 (a third division in a big one), €30m at 81 (a first
    /// eleven in one of the five big leagues) and €190m at 89 (the best player in the world).
    /// </summary>
    public static long Value(int level, int age)
    {
        var value = Math.Pow(10, ValueCentre + ValueSpread * Math.Tanh((level - ValuePivot) / ValueWidth));
        value *= age switch { <= 20 => 1.4, <= 23 => 1.2, <= 27 => 1.0, <= 30 => 0.7, <= 32 => 0.45, _ => 0.25 };
        return Round(value);
    }

    /// <summary>
    /// What a player is paid a week. The floor is what the lowest full-time professional earns
    /// anywhere in the world: at €500 it was more than a whole Moldovan second-division squad
    /// could be paid out of what the club takes (docs/economy.md).
    /// </summary>
    public static long Wage(long value) => Round(Math.Max(200, value / WagePerValue));

    /// <summary>
    /// What a player's value divides by to give his week's wage. Arsenal's squad is worth about
    /// a billion and its wage bill is about six million a week; Mbappé is worth about a hundred
    /// and eighty million and earns about a million. Both land near 180. At 260, which is what
    /// this was, a club's whole payroll came to barely a third of its turnover at every level of
    /// the world, where real football spends half to two thirds (docs/economy.md).
    /// </summary>
    const double WagePerValue = 180;

    /// <summary>Two significant figures, so money reads like money.</summary>
    public static long Round(double v)
    {
        if (v < 100) return (long)Math.Round(v);
        var scale = Math.Pow(10, Math.Floor(Math.Log10(v)) - 1);
        return (long)(Math.Round(v / scale) * scale);
    }

}

public enum OfferAnswer { Accepted, Countered, Rejected }

/// <summary>What a bidding club does when you ask it for more than it offered.</summary>
public enum BidAnswer
{
    /// <summary>It pays what you asked, and the player goes.</summary>
    Paid,
    /// <summary>It will not go that far, but it puts more on the table.</summary>
    Improved,
    /// <summary>It is out: the bid is withdrawn.</summary>
    WalkedAway,
}

public static class TransferRules
{
    /// <summary>
    /// How a club answers a fee for one of its players. A club asks more for one of its three
    /// best players, and a lot more when it couldn't replace him.
    /// </summary>
    public static (OfferAnswer Answer, long Asking) Answer(long fee, long value, bool keyPlayer)
    {
        var asking = Economy.Round(value * (keyPlayer ? 1.5 : 1.1));
        if (fee >= asking) return (OfferAnswer.Accepted, asking);
        if (fee >= asking * 0.7) return (OfferAnswer.Countered, asking);
        return (OfferAnswer.Rejected, asking);
    }

    /// <summary>
    /// The other way round: a club has bid for one of your players and you have asked for more.
    ///
    /// A buyer has a ceiling — what it thinks he is worth, and what it actually has to spend,
    /// whichever is lower. Ask at or under the ceiling and it pays. Ask a little over and it will
    /// not go there, but it splits the difference between its bid and its ceiling rather than lose
    /// him. Ask far over and it walks away, and the bid is gone.
    ///
    /// That ceiling is what keeps haggling honest: every improvement moves the fee toward it and
    /// never past it, so asking again and again cannot invent money. It is also why there is no
    /// count of how many times you have haggled — the limit is the club's, not the clock's.
    /// </summary>
    /// <param name="asked">What you have asked for him.</param>
    /// <param name="bid">What they have offered so far.</param>
    /// <param name="ceiling">The most this club would go to for this player (<see cref="Ceiling"/>).</param>
    public static (BidAnswer Answer, long Fee) Counter(long asked, long bid, long ceiling)
    {
        if (asked <= ceiling) return (BidAnswer.Paid, asked);
        // over the ceiling, but close enough that he is still worth a push. A "better" bid that
        // rounds back to what they already offered is no answer at all, so that is a walk-away
        var more = Economy.Round((bid + ceiling) / 2.0);
        if (asked <= ceiling * 1.3 && more > bid) return (BidAnswer.Improved, more);
        return (BidAnswer.WalkedAway, bid);
    }

    /// <summary>
    /// The most a club would go to for one player: no fixed multiple of his value, but what this
    /// club would pay for this player on this day.
    ///
    /// What moves it:
    /// <list type="bullet">
    ///   <item>How much he improves them. A player well above their first eleven is worth
    ///     stretching for; one no better than what they have is not.</item>
    ///   <item>His age. A 20-year-old is an asset for years; a 32-year-old is a season or two.</item>
    ///   <item>What they are sitting on. A club whose budget dwarfs his value hardly feels the
    ///     fee; one scraping it together feels every euro.</item>
    ///   <item>How late it is. With days left in the window and nobody else to buy, clubs pay
    ///     what in July they would have laughed at.</item>
    ///   <item>The club itself, through <paramref name="roll"/>: drawn once per bid from the
    ///     career's seed, so the same club is the same club however often you ask, and two clubs
    ///     in the same position are not the same buyer.</item>
    /// </list>
    /// Whatever it comes to, it is still capped by the money they actually have.
    /// </summary>
    /// <param name="value">What he is worth.</param>
    /// <param name="budget">What the buying club has left to spend.</param>
    /// <param name="level">His level.</param>
    /// <param name="strength">The level of the buying club's best eleven.</param>
    /// <param name="age">His age.</param>
    /// <param name="daysLeft">Days until the window shuts.</param>
    /// <param name="roll">A number in [0,1) drawn once for this bid.</param>
    public static long Ceiling(long value, long budget, int level, int strength, int age, int daysLeft, double roll)
    {
        var want = 1.15;
        // what he would do for their side, which is most of it
        want += Math.Clamp((level - strength) * 0.06, -0.25, 0.45);
        want += age switch { <= 21 => 0.2, <= 24 => 0.12, <= 28 => 0.0, <= 31 => -0.1, _ => -0.25 };
        // money they can hardly feel, against money they would have to find
        want += budget > value * 6 ? 0.15 : budget < value * 1.5 ? -0.1 : 0.0;
        // the last days of a window, when there is nobody else left to buy
        want += daysLeft <= 7 ? 0.18 : daysLeft <= 21 ? 0.08 : 0.0;
        want += (roll - 0.4) * 0.3;
        return Math.Min(budget, Economy.Round(value * Math.Clamp(want, 0.75, 2.2)));
    }
}
