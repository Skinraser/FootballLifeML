namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a player himself wants (docs/contracts.md, part 5): to leave a club he has outgrown or that
/// does not play him, and whether to go to a club that has agreed a fee for him. Like his answer to a
/// new deal (Sim/Renewal.cs), it follows from his situation and from who he is — never from a roll.
/// </summary>
public static class Wishes
{
    public const string Reason = "asked to leave";

    /// <summary>Why a man will not go to a club that has agreed a fee for him.</summary>
    public const string StepDown = "does not want to drop down", LessMoney = "will not take less money than he is paid",
        Stays = "wants to stay where he is", StaysHome = "does not want to move abroad";

    /// <summary>Where a move takes a man: within the country he plays in, abroad, or to another part of the world.</summary>
    public const int SameCountry = 0, Abroad = 1, FarAbroad = 2;

    static double Trait(int value) => (value - 10.5) / 9.5;   // -1 to +1, 0 for an ordinary man

    /// <summary>
    /// Whether a man asks his club to let him go, and why: the same pulls as a man weighing a new
    /// deal — the minutes his level here expects and does not get, being better than the side when he
    /// is ambitious, and little to keep him when other clubs would have him — with no money on the
    /// table and nothing pending to wait for. He asks only when somebody would take him.
    /// </summary>
    /// <param name="played">His share of the club's minutes.</param>
    /// <param name="expects">The share a man of his level here expects.</param>
    /// <param name="aboveClub">How far he is above the club's eleven.</param>
    /// <param name="wanted">Whether other clubs would come in for him.</param>
    public static (bool Asks, string Why) AsksToLeave(Personality who, double played, double expects, double aboveClub, bool wanted)
    {
        if (!wanted) return (false, RenewalReason.Happy);
        var ambition = Trait(who.Ambition);
        var minutes = -Math.Max(0, expects - played) * 3.0 * (1 + 0.6 * ambition);
        var stepUp = -Math.Max(0, aboveClub) * 0.35 * Math.Max(0, ambition + 0.3);
        var options = Trait(who.Loyalty) * 0.9;
        var lean = 1.0 + minutes + stepUp + options;
        var why = new[] { (RenewalReason.Minutes, minutes), (RenewalReason.StepUp, stepUp), (RenewalReason.Options, options) }
            .Where(x => x.Item2 < 0).OrderBy(x => x.Item2).Select(x => x.Item1).FirstOrDefault() ?? RenewalReason.Happy;
        // asking to leave is a bigger thing than not signing again: he leans further before he does
        return (lean <= -1.0, why);
    }

    /// <summary>
    /// Whether a club lets a man who has asked to go: if he is not in its eleven, if it has a man in
    /// his line close enough to take his place, or if it needs the money badly enough. A club that
    /// cannot replace him and is not short says no — and a man refused will not sign a new deal there.
    /// </summary>
    /// <param name="need">How short the club is of money or wage room (Listing.Need).</param>
    public static bool ClubLetsGo(SquadRole role, bool replaced, double need) =>
        role != SquadRole.Starter || replaced || need >= 0.3;

    /// <summary>
    /// Whether a man goes to a club that has agreed a fee for him. He starts out willing — he is wanted —
    /// and three things pull him back: a club well below him, which an ambitious man minds and an older
    /// one minds less; less money than he is paid now; and a club at home that still wants him, which
    /// a loyal man minds. A man his club has put up for sale, or who asked to leave, is keener to go.
    ///
    /// Two things draw him on, and both weigh most once he is past his best. Money: a man of thirty
    /// knows this is his last big contract, and a club that pays him well over what he earns is how
    /// Benzema, Kanté and Neymar came to play in Saudi Arabia. And home: the country he comes from,
    /// and above all the club he started at — Suárez back at Nacional, Di María at Rosario Central,
    /// Cavani at Boca — the more so for a loyal man.
    /// </summary>
    /// <param name="level">His level.</param>
    /// <param name="buyer">The level of the buying club's eleven.</param>
    /// <param name="offered">The wage the buying club offers.</param>
    /// <param name="paid">The wage he is paid now (0 for a free agent).</param>
    /// <param name="wantedHome">Whether his club still wants him (not listed, not let go).</param>
    /// <param name="homecoming">Whether the buyer is home to him: <see cref="HisCountry"/> or <see cref="HisClub"/>.</param>
    /// <param name="abroad">Where the move takes him: <see cref="SameCountry"/>, <see cref="Abroad"/> or <see cref="FarAbroad"/>.</param>
    public static (bool Goes, string Why) AcceptsMove(Personality who, int level, double buyer, int age, long offered, long paid, bool wantedHome,
                                                      int homecoming = 0, int groundGap = 0, int abroad = SameCountry)
    {
        var (score, why) = MoveScore(who, level, buyer, age, offered, paid, wantedHome, homecoming, groundGap, abroad);
        return (score >= 0, why);
    }

    /// <summary>
    /// How far a move pulls him (<see cref="AcceptsMove"/>): at or above 0 he goes, and the further
    /// above, the keener he is. What the search reads as "would join" (CareerGame.TransferSearch).
    /// </summary>
    /// <param name="groundGap">The buying club's training ground level less his own club's (Facilities.Pull).</param>
    /// <param name="abroad">Where the move takes him (<see cref="AcceptsMove"/>).</param>
    public static (double Score, string Why) MoveScore(Personality who, int level, double buyer, int age, long offered, long paid,
                                                       bool wantedHome, int homecoming = 0, int groundGap = 0, int abroad = SameCountry)
    {
        var ambition = Trait(who.Ambition);
        var loyalty = Trait(who.Loyalty);
        // a club well below him: a few levels is nothing, a different class of football is
        var drop = Math.Max(0, level - buyer - 3);
        var stepDown = -drop * 0.3 * Math.Max(0, ambition + 0.5) * (age >= 31 ? 0.5 : 1.0);
        var money = paid > 0 && offered < paid ? -(1 - (double)offered / paid) * 6.0
            // well over what he earns is a pull, and a strong one past thirty
            : paid > 0 ? Math.Min(MostRaise, (offered / (double)paid - 1) * 1.2) * (age >= VeteranAge ? 1.0 : 0.4) : 0;
        var home = wantedHome ? -Math.Max(0, loyalty) * 1.2 : 0.5;
        var returning = age < VeteranAge ? 0
            : homecoming switch { HisClub => 0.9 + 0.6 * Math.Max(0, loyalty), HisCountry => 0.4 + 0.4 * Math.Max(0, loyalty), _ => 0 };
        // and where he would train: a better training ground draws a young man on
        var ground = Facilities.Pull(groundGap, 0, age, ambition);
        var away = AwayPull(abroad, level, buyer, ambition, homecoming);
        var why = new[] { (StepDown, stepDown), (LessMoney, money), (Stays, home), (WorseGround, ground), (StaysHome, away) }
            .Where(x => x.Item2 < 0).OrderBy(x => x.Item2).Select(x => x.Item1).FirstOrDefault() ?? "";
        return (0.6 + stepDown + money + home + returning + ground + away, why);
    }

    /// <summary>
    /// What moving abroad costs him: a new country, a new language, his family uprooted — more for
    /// another part of the world than for the next country. A step up takes most of it away: a man
    /// goes abroad readily to play at a higher level, and an ambitious man minds the move least. Money
    /// counts on its own (<see cref="MoveScore"/>), and a man going home is not going abroad. No roll:
    /// his personality and the facts.
    /// </summary>
    public static double AwayPull(int abroad, int level, double buyer, double ambition, int homecoming)
    {
        if (abroad == SameCountry || homecoming == HisCountry || homecoming == HisClub) return 0;
        var step = Math.Clamp((buyer - level) / StepUpTakesAll, 0, 1);
        return -(abroad == FarAbroad ? FarCost : NearCost) * (1 - step) * (1 - 0.5 * Math.Max(0, ambition));
    }

    /// <summary>What moving abroad costs a man who gains no level by it, in the terms of <see cref="MoveScore"/>: next door and far away.</summary>
    public const double NearCost = 0.3, FarCost = 0.6;

    /// <summary>How many levels up the buying club's side must be for a move abroad to cost him nothing.</summary>
    public const double StepUpTakesAll = 5;

    /// <summary>Why a young man would rather stay where he trains better.</summary>
    public const string WorseGround = "trains better where he is";

    /// <summary>Why a man will not sign again at a club that turned down the move he wanted (<see cref="WantsMove"/>).</summary>
    public const string Turned = "wants the move his club turned down";

    /// <summary>
    /// Whether a man wants a move badly enough to hold it against his club when it says no: a
    /// bigger club, which matters to an ambitious man, or a good deal more money, which matters to
    /// everybody and most past thirty — against what the club he is at means to him. Nothing
    /// happening is the default: a man has to want the move to mind losing it.
    /// </summary>
    /// <param name="level">His level.</param>
    /// <param name="own">The level of his own club's eleven.</param>
    /// <param name="buyer">The level of the eleven of the club that bid.</param>
    /// <param name="offered">The wage it offered him.</param>
    /// <param name="paid">The wage he is paid now.</param>
    public static bool WantsMove(Personality who, int level, double own, double buyer, int age, long offered, long paid)
    {
        var ambition = Trait(who.Ambition);
        var bigger = Math.Max(0, buyer - own) * 0.25 * Math.Max(0, ambition + 0.5);
        var money = paid <= 0 ? 0
            : offered < paid ? -(1 - (double)offered / paid) * 6.0
            : Math.Min(MostRaise, (offered / (double)paid - 1) * 1.2) * (age >= VeteranAge ? 1.0 : 0.6);
        var attachment = Math.Max(0, Trait(who.Loyalty));
        return bigger + money - attachment - Content >= 0;
    }

    /// <summary>How much a move has to offer before a man minds being kept from it.</summary>
    const double Content = 0.3;

    /// <summary>The age from which money and home weigh most with a man (<see cref="AcceptsMove"/>).</summary>
    public const int VeteranAge = 30;

    /// <summary>The most a rise can count for: past that, more money changes nothing.</summary>
    const double MostRaise = 1.5;

    /// <summary>What a buying club is to him: nothing in particular, his own country, or the club he started at.</summary>
    public const int Elsewhere = 0, HisCountry = 1, HisClub = 2;
}
