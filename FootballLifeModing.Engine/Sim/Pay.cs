namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a club pays (docs/economy.md, the wage floor): its league's pay scale on the going rate,
/// and the least it pays any senior player.
///
/// The going rate follows a man's value alone, and a reserve worth a few thousand euros came out
/// at €15–50 a week — at a Premier League club as much as in a Georgian one. Professional leagues
/// do not pay that: France sets the least a first professional contract may pay at €2,800 a month
/// in Ligue 1, €2,170 in Ligue 2 and €1,680 in National (LFP charter, 2024-25), Argentina's basic
/// wages are €120–250 a week across its professional divisions, and the A-League's minimum is
/// about €600 a week. Those minimums hardly move between divisions — they are agreed, not paid by
/// the market — so the curve here is flat: a league's base comes from what its first elevens are
/// paid, at a small power, fitted to the French figures. Where football is part-time the base
/// can't be more than a fifth of what a first-eleven man earns, so a semi-professional league
/// still pays semi-professional money. A club pays its league's base, a little more or less as
/// its own first eleven is paid more or less than the league's; and a man is paid between 70%
/// and all of it as his value comes up to his league's typical player's.
/// </summary>
public readonly record struct Pay(double Scale, long Base = 0, long Typical = 0, long Cap = 0)
{
    /// <summary>
    /// The most one man is paid a week in a league, as a share of what its top clubs (the best-off
    /// quarter) take in a year. A league's pay scale is one number for everybody, and in a league
    /// with a few far better players than the rest it handed them nearly the world's going rate:
    /// Georgian clubs paying €17–27k a week, more than Ukraine's best. In a small league the best-paid
    /// man of a top club takes something like a tenth of what it turns over — a Georgian club of a
    /// million euros a year pays its star a hundred-odd thousand — and it never touches a big league,
    /// whose top clubs earn hundreds of millions.
    /// </summary>
    public const double CapShare = 0.12;

    /// <summary>
    /// A wage held to the league's most, where it has one — except for a man worth what a
    /// world-class player in his prime is (<see cref="StarValue"/>). Those are paid as stars
    /// wherever they go: Messi at Inter Miami and Neymar at Santos earn many times what anybody
    /// else in their leagues does, and the clubs sign them for exactly that.
    /// </summary>
    public long Capped(long wage, long value = 0) => Cap > 0 && value < StarValue ? Math.Min(wage, Cap) : wage;

    /// <summary>What a man of 80 is worth at 27: from there, a star, whom no league's most holds (Contracts.StarStill).</summary>
    public static readonly long StarValue = Economy.Value(Contracts.StarStill, 27);

    /// <summary>A club whose league can pay the going rate in full, and that has no floor yet.</summary>
    public static readonly Pay Full = new(1.0);

    public static implicit operator Pay(double scale) => new(scale);

    /// <summary>The least the club pays a senior player of this value.</summary>
    public long Floor(long value) => Base <= 0 ? 0 : Economy.Round(Base * Spread(value, Typical));

    /// <summary>A league's base where its first elevens' median wage is <see cref="AnchorEleven"/>: Ligue 1's minimum.</summary>
    public const double AnchorBase = 650;
    /// <summary>Ligue 1's median first-eleven wage as the career starts.</summary>
    public const double AnchorEleven = 46_000;
    /// <summary>How fast the base follows what the first elevens are paid: barely, as real minimums do.</summary>
    public const double Curve = 0.16;
    /// <summary>The most of a first-eleven man's wage the base can be: where football is part-time, part-time money.</summary>
    public const double MostOfEleven = 0.2;
    /// <summary>How much a club's own pay moves its floor from its league's.</summary>
    public const double ClubTilt = 0.3;
    /// <summary>The share of the base a man of next to no value is paid.</summary>
    public const double Least = 0.7;
    /// <summary>How fast a man's share of the base climbs with his value.</summary>
    public const double ValueCurve = 0.2;

    /// <summary>A league's base, from the median wage of its clubs' first elevens.</summary>
    public static double LeagueBase(double elevenMedian) =>
        elevenMedian <= 0 ? 0 : Math.Min(AnchorBase * Math.Pow(elevenMedian / AnchorEleven, Curve), MostOfEleven * elevenMedian);

    /// <summary>
    /// The least a club's base can be, however poor its country's football: a professional in a
    /// top flight is paid something like €100–150 a week at the very least, and a lower division
    /// pays its men a little less. Everything else about the floor moves with the league's money —
    /// a country's football brought down to what it really pays (CareerGame.Money) takes its floor
    /// down with it — and without this a Georgian club paid its reserves €3 to €24 a week.
    /// </summary>
    public static double LeastBase(int tier) => tier <= 1 ? 150 : 100;

    /// <summary>
    /// <see cref="LeastBase"/> as far as the league can pay it: where paying it to every senior
    /// man would take more than half of what its clubs may spend on wages, the league is not a
    /// professional one, whatever its tier — a part-time lower division, a top flight of amateurs —
    /// and its least comes down to what that half pays. Held to the full amount there, its clubs'
    /// bills ran to five times their budgets and nobody could sign anybody.
    /// </summary>
    /// <param name="afford">What the league's clubs may spend on wages a week, together.</param>
    /// <param name="seniors">How many senior men they pay.</param>
    public static double AffordableLeast(int tier, double afford, double seniors)
    {
        var least = LeastBase(tier);
        var need = least * seniors;
        return afford <= 0 || need <= 0.5 * afford ? (afford <= 0 ? 0 : least) : least * 0.5 * afford / need;
    }

    /// <summary>The least and most of its league's base a club's can be.</summary>
    public const double ClubLeast = 0.7, ClubMost = 1.4;

    /// <summary>
    /// A club's base: its league's, tilted by how its first eleven is paid against the league's —
    /// but within 70% to 140% of it. The league decides what a professional there is paid at
    /// least: a club promoted from the part-time game pays its new league's minimum, not the
    /// €40–60 it paid below. It used to be held to a fifth of the club's own first eleven, which
    /// left Sydney United, up from the NSW league, paying A-League reserves €42 a week.
    /// </summary>
    public static double ClubBase(double leagueBase, double clubEleven, double leagueEleven) =>
        leagueBase <= 0 || leagueEleven <= 0 ? 0
            : leagueBase * Math.Clamp(Math.Pow(Math.Max(0, clubEleven) / leagueEleven, ClubTilt), ClubLeast, ClubMost);

    /// <summary>A man's share of the base: <see cref="Least"/> for one of no value, all of it from his league's typical player up.</summary>
    public static double Spread(long value, long typical) =>
        typical <= 0 ? 1.0 : Math.Clamp(Math.Pow(Math.Max(1, value) / (double)typical, ValueCurve), Least, 1.0);
}
