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
        Stays = "wants to stay where he is";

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
    /// </summary>
    /// <param name="level">His level.</param>
    /// <param name="buyer">The level of the buying club's eleven.</param>
    /// <param name="offered">The wage the buying club offers.</param>
    /// <param name="paid">The wage he is paid now (0 for a free agent).</param>
    /// <param name="wantedHome">Whether his club still wants him (not listed, not let go).</param>
    public static (bool Goes, string Why) AcceptsMove(Personality who, int level, double buyer, int age, long offered, long paid, bool wantedHome)
    {
        var ambition = Trait(who.Ambition);
        // a club well below him: a few levels is nothing, a different class of football is
        var drop = Math.Max(0, level - buyer - 3);
        var stepDown = -drop * 0.3 * Math.Max(0, ambition + 0.5) * (age >= 31 ? 0.5 : 1.0);
        var money = paid > 0 && offered < paid ? -(1 - (double)offered / paid) * 6.0 : 0;
        var home = wantedHome ? -Math.Max(0, Trait(who.Loyalty)) * 1.2 : 0.5;
        var why = new[] { (StepDown, stepDown), (LessMoney, money), (Stays, home) }
            .Where(x => x.Item2 < 0).OrderBy(x => x.Item2).Select(x => x.Item1).FirstOrDefault() ?? "";
        return (0.6 + stepDown + money + home >= 0, why);
    }
}
