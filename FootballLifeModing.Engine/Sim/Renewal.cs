namespace FootballLifeModing.Engine.Sim;

/// <summary>What a player says to a new contract (docs/contracts.md, part 2).</summary>
public enum RenewalAnswer
{
    /// <summary>He signs.</summary>
    Signs,
    /// <summary>He wants to wait and see: the club asks again next window.</summary>
    Waits,
    /// <summary>He will not sign: he runs his deal down and leaves when it ends, unless he is sold first.</summary>
    Refuses,
}

/// <summary>Why a player said what he did: the thing that weighed most with him.</summary>
public static class RenewalReason
{
    public const string Happy = "happy where he is", Minutes = "wants first-team football", StepUp = "wants a bigger club",
        Wages = "wants more money than the club offers", Options = "wants to see what else is out there";
}

/// <summary>
/// Everything a player weighs when his club offers him a new deal. Each is a fact about him and
/// the club, not a chance: what he says follows from them and from who he is.
/// </summary>
/// <param name="Played">His share of the club's minutes, 0 to 1.</param>
/// <param name="Expects">The share a man of his level at this club expects to play, 0 to 1.</param>
/// <param name="AboveClub">How many levels he is above the club's eleven (below it is negative).</param>
/// <param name="Offer">What the club offers a week.</param>
/// <param name="Demand">What he asks a week.</param>
/// <param name="Age">His age.</param>
/// <param name="Wanted">Whether other clubs would come in for him: he has somewhere else to go.</param>
/// <param name="LastWindow">Whether this is the last window before his contract runs out: waiting is no longer an answer.</param>
public sealed record RenewalTalk(double Played, double Expects, double AboveClub, long Offer, long Demand, int Age, bool Wanted, bool LastWindow);

/// <summary>
/// A player's answer to a new contract. Most men sign: the club wants them and they know it. What
/// stops one is something about his situation — he is not playing as much as a man of his level
/// should, he is better than the side and ambitious enough to mind, the money is short of what he
/// asks, or he has little to keep him here and clubs that would have him. His personality
/// (Sim/Dressing.cs) decides how much each of those weighs.
///
/// It replaces a roll of the dice on 30 June: 85% of a club's key players kept, 25% of its
/// backups, and nobody asked. Kudus, Caicedo and Isak left their clubs on a free that way.
/// </summary>
public static class Renewal
{
    /// <summary>How far he has to lean either way to answer now rather than wait.</summary>
    const double Sure = 0.5;

    /// <summary>Where a man stands who has nothing for or against: a club that wants him is a reason to stay.</summary>
    const double Settled = 1.0;

    public static (RenewalAnswer Answer, string Reason) Answer(Personality who, RenewalTalk t)
    {
        double Trait(int value) => (value - 10.5) / 9.5;   // -1 to +1, 0 for an ordinary man
        var ambition = Trait(who.Ambition);
        var loyalty = Trait(who.Loyalty);

        // not playing what his level here says he should: an ambitious man minds it most
        var minutes = -Math.Max(0, t.Expects - t.Played) * 3.0 * (1 + 0.6 * ambition);
        // better than the side he plays in: only an ambitious man wants out for that
        var stepUp = -Math.Max(0, t.AboveClub) * 0.35 * Math.Max(0, ambition + 0.3);
        // the money: short of what he asks is held against the club, more than he asks is welcome
        var ratio = t.Demand <= 0 ? 1 : (double)t.Offer / t.Demand;
        var wages = ratio < 1 ? -(1 - ratio) * 6.0 : Math.Min(0.3, (ratio - 1) * 2);
        // what the club itself is to him, and more so when somebody else would have him
        var options = loyalty * (t.Wanted ? 0.9 : 0.4);
        // a man past thirty wants to know where he will be next year
        var security = t.Age >= 32 ? 0.6 : t.Age >= 30 ? 0.3 : 0;

        var lean = Settled + minutes + stepUp + wages + options + security;
        var reason = new[] { (RenewalReason.Minutes, minutes), (RenewalReason.StepUp, stepUp), (RenewalReason.Wages, wages), (RenewalReason.Options, options) }
            .Where(x => x.Item2 < 0).OrderBy(x => x.Item2).Select(x => x.Item1).FirstOrDefault() ?? RenewalReason.Happy;

        if (lean >= Sure || (t.LastWindow && lean >= 0)) return (RenewalAnswer.Signs, RenewalReason.Happy);
        if (lean <= -Sure || t.LastWindow) return (RenewalAnswer.Refuses, reason);
        return (RenewalAnswer.Waits, reason);
    }

    /// <summary>
    /// What a man asks to stay: what he is worth and has been playing (Contracts.Demand), and
    /// then himself — an ambitious man asks more, a loyal one less. It is the same pull as in a
    /// haggle over your own players' wages (docs/negotiation.md), at about half the weight, because
    /// here nobody is haggling: it is his first word.
    /// </summary>
    public static long Demand(Personality who, long value, long currentWage, int age, bool star = false, Pay? scale = null,
                              double market = 0, double playing = 1) =>
        Economy.Round(Contracts.Demand(value, currentWage, staying: true, age, star: star, scale: scale, market: market, playing: playing)
                      * (1 + 0.08 * (who.Ambition - 10.5) / 9.5 - 0.12 * (who.Loyalty - 10.5) / 9.5));

    /// <summary>
    /// What a club offers a man it wants to keep: from what it would pay a man in his place, as far
    /// towards what he asks as it needs him — all the way for a man in its eleven, halfway for its
    /// cover, nothing for a prospect, who is offered the going rate and can take it or leave it.
    /// Past his prime it goes less of the way, whatever his level: he may still be good, but the
    /// club is paying for the years he has left, not the ones he has had — unless he is still a
    /// star, who is paid as one. Never more than he asked.
    /// </summary>
    public static long Offer(long going, long demand, SquadRole role, int age, bool star = false)
    {
        if (demand <= going) return going;
        var share = role switch { SquadRole.Starter => 1.0, SquadRole.Cover => 0.5, _ => 0.0 } * (star ? 1.0 : PastPrime(age));
        return Economy.Round(going + (demand - going) * share);
    }

    /// <summary>How much of a rise a club still gives a man for his age: all of it to 30, half at 31 and 32, none after.</summary>
    public static double PastPrime(int age) => age switch { <= 30 => 1.0, <= 32 => 0.5, _ => 0.0 };

    /// <summary>
    /// The least a club offers a man it wants to keep: what he earns now while he is in his prime —
    /// a club does not open by cutting the pay of a man at his best — and past it somewhere in the
    /// range a man of his age keeps (Contracts.PastPrime): the top of it for a man in its eleven,
    /// the middle for its cover, the bottom for anyone else. A star keeps it all.
    /// </summary>
    public static long Keeps(long currentWage, int age, SquadRole role = SquadRole.Starter, bool star = false)
    {
        var (floor, top) = Contracts.PastPrime(age, star);
        var at = role switch { SquadRole.Starter => 1.0, SquadRole.Cover => 0.5, _ => 0.0 };
        return Economy.Round(currentWage * (floor + (top - floor) * at));
    }

    /// <summary>The share of a club's minutes a man in each role of its plan plays (Sim/SquadPlan.cs).</summary>
    public static double Plays(SquadRole role) => role switch
    {
        SquadRole.Starter => 0.85,
        SquadRole.Cover => 0.35,
        SquadRole.Prospect => 0.15,
        _ => 0.05,
    };

    /// <summary>
    /// The share a man expects to play, from where his level puts him against the club's eleven: as
    /// good as it, he expects to start; well below it, he knows he is a squad player. A boy expects
    /// less than a man of the same level, because everybody tells him to wait his turn.
    /// </summary>
    public static double Expects(int level, double eleven, int age)
    {
        var gap = level - eleven;
        var share = gap >= 0 ? 0.85 : gap >= -3 ? 0.6 : gap >= -6 ? 0.35 : 0.15;
        return age <= 21 ? share * 0.6 : share;
    }

    /// <summary>The squad status a man of a role is paid as (Contracts.Wage).</summary>
    public static string StatusOf(SquadRole role, bool best) => role switch
    {
        SquadRole.Starter => best ? SquadStatus.Key : SquadStatus.Regular,
        SquadRole.Cover => SquadStatus.Rotation,
        SquadRole.Prospect => SquadStatus.Youth,
        _ => SquadStatus.Backup,
    };
}
