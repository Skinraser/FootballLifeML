namespace FootballLifeModing.Engine.Sim;

/// <summary>What the other side does with an offer (docs/negotiation.md).</summary>
public enum Haggle
{
    /// <summary>They take it. The deal is done at what you offered.</summary>
    Agreed,

    /// <summary>They name a number. It may be the one they named last time, or it may have come down.</summary>
    Countered,

    /// <summary>
    /// Nowhere near. They restate their price and tell you so, and it costs you twice the
    /// patience a real offer does — but it does not end the talks, because a first bid that is
    /// too low is how a negotiation usually opens rather than how one ends.
    /// </summary>
    Rejected,

    /// <summary>They have had enough: the talks are over, and reopening them will cost you.</summary>
    BrokenOff,
}

/// <summary>
/// One side's position in a negotiation: what they say they want, the least they would actually
/// take, and how hard they will hold out for the first against the second.
/// <para>
/// Every number here runs the same way round — <b>more is better for whoever holds the stance</b> —
/// so a transfer fee, a weekly wage and a share of wages on a loan are all the same problem, and
/// <see cref="Haggling"/> does not need to know which it is looking at.
/// </para>
/// </summary>
/// <param name="Asking">What they open with: the number they say out loud.</param>
/// <param name="Floor">The least they would sign for. Never shown to you.</param>
/// <param name="Resolve">
/// 0 to 1. At 0 they come to their floor almost at once; at 1 the asking price <em>is</em> the
/// floor and no amount of talking moves it. That is the case the whole of this exists for: some
/// deals are not negotiable, and a manager should find that out by being told no twice.
/// </param>
public readonly record struct Stance(long Asking, long Floor, double Resolve)
{
    /// <summary>Whether this is a side that will not move at all, which is worth saying in words.</summary>
    public bool Firm => Floor >= Asking || Resolve >= 0.9;
}

/// <summary>
/// Haggling: how a demand becomes a conversation instead of a wall (docs/negotiation.md).
///
/// <para>
/// Before this, every number the world named was final. A club wanted 1.1× a player's value and
/// would take not one euro less; a player wanted a wage and an offer a euro under it was refused
/// outright; a club lending a player wanted 60% of his wages and 59% was a flat no. Nothing
/// anywhere asked whether the other side actually <em>wanted</em> the deal — a club about to lose
/// a man on a free in June held out for the same price as one that had just turned down three
/// bids, and a player who loved the place asked exactly what a mercenary asked.
/// </para>
///
/// <para>
/// So: a demand is a <see cref="Stance"/>, not a number. Behind what they ask sits what they would
/// take, and between the two sits how hard they will hold. How far apart those are is the whole
/// model — and it comes from how badly that side wants the deal done (<see cref="From"/>). A club
/// that must sell has a floor well under its asking price and comes down fast. A club that would
/// rather keep him has no floor under its asking price at all, and will tell you so until you stop
/// asking.
/// </para>
/// </summary>
public static class Haggling
{
    /// <summary>The share of the gap between asking and floor that a wholly keen side gives up each round.</summary>
    const double Concession = 0.45;

    /// <summary>Under this much of their floor an offer is not a bid, it is an insult.</summary>
    const double Insulting = 0.6;

    /// <summary>
    /// How many goes they will give you before they walk. A side that needs the deal will talk all
    /// day; one that does not want it loses patience quickly, which is the other half of being firm.
    /// </summary>
    public static int Patience(double resolve) => (int)Math.Round(6 - Math.Clamp(resolve, 0, 1) * 3);

    /// <summary>
    /// A stance from how badly a side wants the deal.
    /// </summary>
    /// <param name="asking">What they open with.</param>
    /// <param name="keenness">
    /// 0 to 1: how much they want it done. At 0 the floor is the asking price and nothing moves;
    /// at 1 they would go <paramref name="mostGivenAway"/> under what they asked.
    /// </param>
    /// <param name="mostGivenAway">
    /// The furthest under the asking price this kind of deal ever goes. A transfer fee has a lot
    /// of air in it; a wage has much less, because a player who has said what he wants has usually
    /// worked it out.
    /// </param>
    public static Stance From(long asking, double keenness, double mostGivenAway)
    {
        var keen = Math.Clamp(keenness, 0, 1);
        var floor = Economy.Round(asking * (1 - keen * mostGivenAway));
        // how stubborn they are follows from how badly they want it, and nothing else: it used to
        // have a roll on top, so two clubs in the same position could haggle differently
        var resolve = Math.Clamp(1 - keen, 0, 1);
        return new Stance(asking, Math.Max(1, Math.Min(floor, asking)), resolve);
    }

    /// <summary>Where a side sits when nothing is pulling it either way.</summary>
    public const double Middle = 0.45;

    /// <summary>Above this a side is one that wants the deal, which a closing window helps rather than hurts.</summary>
    public const double Middling = 0.45;

    /// <summary>
    /// What a closing window does to how badly a side wants this.
    ///
    /// <para>
    /// It does not make everybody keener, which is the obvious reading and the wrong one. It makes
    /// everybody <b>more of what they already were</b>. A club that wants rid of a man has days
    /// left to get money for him and starts taking what it can; a club that does not want to sell
    /// has no time left to replace him, so the last week of a window is exactly when it stops
    /// listening. Deadline day is both of those at once, which is why it looks like chaos.
    /// </para>
    /// </summary>
    /// <param name="daysLeft">Days until the window shuts — or until the clock that matters runs out.</param>
    public static double Pressed(double keenness, int daysLeft)
    {
        var squeeze = daysLeft switch { <= 3 => 0.50, <= 7 => 0.35, <= 14 => 0.20, <= 28 => 0.08, _ => 0 };
        return squeeze == 0 ? keenness : Math.Clamp(keenness + (keenness - Middle) * 2 * squeeze, 0, 1);
    }

    /// <summary>
    /// How the clock is reported, when it is doing anything at all. Which clock it is depends on
    /// the deal: a transfer runs out of window, and a contract runs out of contract.
    /// </summary>
    public static string? Clock(int daysLeft, bool keen, bool contract = false) => (contract, daysLeft) switch
    {
        (true, <= 3) => keen ? "and his contract is all but up" : "and he is days from signing where he likes",
        (true, <= 7) => keen ? "and his contract has a week to run" : "and he is a week from signing where he likes",
        (true, <= 14) => keen ? "with a fortnight left on his deal" : null,
        (false, <= 3) => keen ? "and the window shuts in days" : "and there is no time left to replace him",
        (false, <= 7) => keen ? "and the window is nearly shut" : "and it is too late in the window to replace him",
        (false, <= 14) => keen ? "with under a fortnight of the window left" : null,
        _ => null,
    };

    /// <summary>
    /// What somebody else being in for him does. A seller with another buyer in the room does not
    /// need to come down, and does not have all day: it can simply take the other offer.
    /// </summary>
    public const double RivalHardens = 0.55;

    /// <summary>
    /// What they want <em>now</em>, after this many rounds of being pushed. It falls from the
    /// asking price towards the floor and never reaches it, by a share of what is left each time:
    /// so the first no costs them the most ground and the fourth barely any, which is how a real
    /// negotiation runs out of road.
    /// </summary>
    public static long AskAt(Stance s, int round)
    {
        if (round <= 0 || s.Firm) return s.Asking;
        var gap = s.Asking - s.Floor;
        if (gap <= 0) return s.Asking;
        var held = Math.Pow(1 - Concession * (1 - s.Resolve), round);
        var asked = Math.Max(s.Floor, Economy.Round(s.Floor + gap * held));
        // Money reads to two significant figures, which can round a concession straight back to
        // the number they named last time. A "lower" price that is the price they already quoted
        // is not an answer, it is the same answer — so when the arithmetic runs out of room they
        // name what they would actually take and have done with it.
        var before = AskAt(s, round - 1);
        return asked < before ? asked : s.Floor;
    }

    /// <summary>
    /// What they say to an offer.
    /// <list type="bullet">
    ///   <item><b>Agreed</b> — you have met what they want today, and the deal is done at your number.</item>
    ///   <item><b>Countered</b> — they name what they want, which is this round's number. Offer it
    ///     and it is yours; push again and it may come down a little further.</item>
    ///   <item><b>BrokenOff</b> — you have offered something derisory, or gone back to them once too
    ///     often, and they are done talking.</item>
    /// </list>
    /// </summary>
    /// <param name="s">Their position.</param>
    /// <param name="offered">What you have put to them.</param>
    /// <param name="round">How many times you have already been to them. 0 is your first word.</param>
    /// <param name="insult">
    /// The figure under which an offer ends the talks at once, to a side that did not want the deal
    /// in the first place (<see cref="Insulted"/>). 0 for none.
    /// </param>
    public static (Haggle Answer, long Wants) Weigh(Stance s, long offered, int round, long insult = 0)
    {
        var wants = AskAt(s, round);
        if (offered >= wants) return (Haggle.Agreed, wants);
        if (Insulted(s, offered, insult)) return (Haggle.BrokenOff, wants);
        if (round >= Patience(s.Resolve)) return (Haggle.BrokenOff, wants);
        return (offered < s.Floor * Insulting ? Haggle.Rejected : Haggle.Countered, wants);
    }

    /// <summary>A fee under this share of what they would take is no bid at all to a club that did not want to sell.</summary>
    public const double FeeInsult = 0.5;

    /// <summary>And a wage under this share of what a man is paid now, to one who is not keen.</summary>
    public const double WageInsult = 0.7;

    /// <summary>Whether an offer is one they get up and leave over: under the line, to a side less keen than the middle.</summary>
    public static bool Insulted(Stance s, long offered, long insult) => offered < insult && 1 - s.Resolve < Middle;

    /// <summary>What a round of this costs them in patience. An insult costs double.</summary>
    public static int Spends(Haggle answer) => answer switch
    {
        Haggle.Rejected => 2,
        Haggle.Countered => 1,
        _ => 0,
    };

    /// <summary>
    /// How keen a side is, in words, which is all you ever see of it. The number itself is never
    /// shown: a manager reads the room, he does not read a percentage.
    /// </summary>
    /// <param name="person">
    /// A man rather than a club, because a player negotiates his own wages and "they want this
    /// done" said of one person reads like a clerical error.
    /// </param>
    public static string Read(double keenness, bool person = false) => keenness switch
    {
        >= 0.75 => person ? "he wants this done" : "they want this done",
        >= 0.5 => person ? "he is open to it" : "they are open to it",
        >= 0.28 => person ? "he is in no hurry" : "they are in no hurry",
        >= 0.12 => person ? "he would rather not" : "they would rather not",
        _ => person ? "he does not want to do this at all" : "they do not want to do this at all",
    };
}
