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
    // The shape has been right for a while; where it SAT was wrong. It was fitted against guessed
    // levels — a Championship starter at 77, a Moldovan second-division one at 62 — and the
    // database does not look like that. Its levels are far more tightly packed: the 99th
    // percentile of every player in the world is 77 and the median is 62, so the whole steep part
    // of the curve stood above almost everybody, and every player from 40 to 65 came out worth the
    // same €71k and paid the same wage (docs/economy.md).
    //
    // It is now fitted against the real thing: the average market value of the squads in fifty-odd
    // real divisions, from the Premier League to the English sixth tier, paired with the levels
    // THIS database gives those same divisions, plus what the most valuable player in each one
    // really fetches. Two sides, because the fall below the pivot is much steeper than the climb
    // above it: a man below the level at which anybody pays a fee is worth almost nothing, while
    // at the top there is a ceiling. The two halves meet at the same slope, so the curve has no
    // corner in it.

    /// <summary>The level the money moves fastest at.</summary>
    const double ValuePivot = 75.0;

    /// <summary>The log of what a player at the pivot is worth.</summary>
    const double ValueCentre = 6.23;

    /// <summary>How far the curve reaches above the pivot, and how many levels it takes to get there.</summary>
    const double ValueSpreadUp = 2.28, ValueWidthUp = 9.10;

    /// <summary>The same below it, where the money falls away faster than it climbs.</summary>
    const double ValueSpreadDown = 3.15, ValueWidthDown = 12.57;

    /// <summary>
    /// What a player of this level and age is worth. About €6k at level 62 (a second division in a
    /// small country), €300k at 72 (a good second division in a big one), €8m at 78, €35m at 81 (a
    /// first eleven in one of the five big leagues) and €200m at 89 (the best player in the world).
    /// </summary>
    /// <param name="potential">
    /// The highest he could ever reach, if it is known; 0 or less than his level for a player
    /// nobody has formed a view about, who is then priced on what he is today.
    /// </param>
    public static long Value(int level, int age, int potential = 0)
    {
        var (spread, width) = level < ValuePivot
            ? (ValueSpreadDown, ValueWidthDown)
            : (ValueSpreadUp, ValueWidthUp);
        var priced = level + Upside(level, age, potential);
        var value = Math.Pow(10, ValueCentre + spread * Math.Tanh((priced - ValuePivot) / width));
        value *= age switch { <= 20 => 1.15, <= 23 => 1.10, <= 27 => 1.0, <= 30 => 0.7, <= 32 => 0.45, _ => 0.25 };
        return Round(value);
    }

    /// <summary>
    /// How much of a young player's unrealised ceiling the market actually pays for.
    ///
    /// A seventeen-year-old who can reach 85 is not priced as an 85, because he might not get
    /// there — he might not play, he might get hurt, he might simply stop improving — and he is
    /// not priced as what he is today either, because everyone can see where he is going. Clubs
    /// pay for the bet, discounted: the further off the ceiling is and the less career he has
    /// left to reach it in, the more of it is discounted away.
    ///
    /// This is also why the raw age multipliers above are modest now. The real data says a boy
    /// of twenty is worth five times a man of twenty-five at the same ability, but that premium
    /// is not about his birthday: it is the ceiling, showing up through age because age was the
    /// only place it could show up. With potential in hand it goes where it belongs, and a
    /// twenty-year-old with nothing above him is priced like the squad player he is.
    /// </summary>
    public static double Upside(int level, int age, int potential)
    {
        var room = potential - level;
        if (room <= 0) return 0;
        // how much of the ceiling he still has the career to reach
        var time = age switch { <= 17 => 0.92, <= 19 => 0.85, <= 21 => 0.74, <= 23 => 0.55, <= 26 => 0.30, _ => 0.0 };
        // and how sure anyone is of a long climb: a man two points short is nearly certain to
        // make it, one twenty points short is a story somebody is telling themselves
        var certainty = 1.0 / (1.0 + room / UpsideDoubt);
        return room * time * certainty;
    }

    /// <summary>The points of headroom at which half the climb is discounted away.</summary>
    const double UpsideDoubt = 11.0;


    /// <summary>
    /// What a player is paid a week, before where he stands in his squad (<see cref="SquadStatus"/>).
    ///
    /// It is not a fixed share of what he is worth, because real football is not: a non-league
    /// player worth €10,000 still earns a living wage, about a fiftieth of his value every week,
    /// while the best-paid man in the world earns about a hundred and eightieth of his. A man near
    /// the bottom is paid what it takes to have him at all; a man at the top is paid out of what
    /// his club earns, and no club earns in proportion to what its squad would fetch. So the share
    /// falls as the value rises, which is one curve in the log rather than one divisor.
    ///
    /// Fitted against both ends of the real thing at once: the average first-team wage in each
    /// English division from the Premier League down to the sixth tier, and the whole season's
    /// wage bill of a club in nine real divisions (docs/economy.md).
    /// </summary>
    public static long Wage(long value)
    {
        var worth = Math.Log10(Math.Max(1.0, value));
        var inside = Math.Min(worth, WageTop);
        var wage = WageA + WageB * inside + WageC * inside * inside;
        // above the level the fit covers the curve would keep steepening for ever, so it runs on
        // straight at the slope it has reached, which is where the handful of players worth more
        // than a hundred million sit
        if (worth > WageTop) wage += (WageB + 2 * WageC * WageTop) * (worth - WageTop);
        // no floor: a man worth next to nothing is paid next to nothing, as part-timers are
        return Round(Math.Pow(10, wage));
    }

    /// <summary>The curve of a week's wage against the log of a player's value.</summary>
    const double WageA = 0.3046, WageB = 0.4100, WageC = 0.03373;

    /// <summary>The value above which the wage curve runs on straight rather than keeping its bend.</summary>
    const double WageTop = 8.0;

    /// <summary>
    /// The least a member of a club's staff is paid a week (Sim/Training.cs). Players have no such
    /// floor: it used to be theirs too, and it left every semi-professional club in the world paying
    /// a full-time wage to thirty part-timers — the Australian state leagues and the Romanian third
    /// division paid out more in wages than they earned. A player is paid what his worth, his place
    /// and his league say (Contracts.Wage), however little that is.
    /// </summary>
    public const long WageFloor = 120;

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
    /// What a club opens with for a man, against what he is worth for the time left on his deal:
    /// his worth, more when it needs him for a place it is short of or a man it is losing, more as
    /// the window runs out, and a little more when the money is nothing to it. It used to be his
    /// worth and a random nought to thirty in a hundred on top.
    /// </summary>
    public static long Opening(long worth, bool needed, int daysLeft, long budget)
    {
        var keen = 1.0 + (needed ? 0.15 : 0) + (daysLeft <= 7 ? 0.1 : daysLeft <= 21 ? 0.05 : 0) + (budget > worth * 6 ? 0.05 : 0);
        return Economy.Round(worth * keen);
    }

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
    /// </list>
    /// Whatever it comes to, it is still capped by the money they actually have.
    /// </summary>
    /// <param name="value">What he is worth.</param>
    /// <param name="budget">What the buying club has left to spend.</param>
    /// <param name="level">His level.</param>
    /// <param name="strength">The level of the buying club's best eleven.</param>
    /// <param name="age">His age.</param>
    /// <param name="daysLeft">Days until the window shuts.</param>
    public static long Ceiling(long value, long budget, int level, int strength, int age, int daysLeft)
    {
        var want = 1.15;
        // what he would do for their side, which is most of it
        want += Math.Clamp((level - strength) * 0.06, -0.25, 0.45);
        want += age switch { <= 21 => 0.2, <= 24 => 0.12, <= 28 => 0.0, <= 31 => -0.1, _ => -0.25 };
        // money they can hardly feel, against money they would have to find
        want += budget > value * 6 ? 0.15 : budget < value * 1.5 ? -0.1 : 0.0;
        // the last days of a window, when there is nobody else left to buy
        want += daysLeft <= 7 ? 0.18 : daysLeft <= 21 ? 0.08 : 0.0;
        return Math.Min(budget, Economy.Round(value * Math.Clamp(want, 0.75, 2.2)));
    }
}
