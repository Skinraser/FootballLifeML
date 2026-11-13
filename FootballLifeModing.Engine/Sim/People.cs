namespace FootballLifeModing.Engine.Sim;

/// <summary>Where a player stands in his squad, which sets his wage, his demands and how much he plays.</summary>
public static class SquadStatus
{
    public const string Key = "key", Regular = "regular", Rotation = "rotation", Backup = "backup", Youth = "youth";
    public static readonly string[] All = [Key, Regular, Rotation, Backup, Youth];

    /// <param name="rank">0 = the squad's best player.</param>
    public static string Of(int rank, int age) => rank switch
    {
        < 3 => Key,
        < 11 => Regular,
        < 18 => Rotation,
        _ when age <= 20 => Youth,
        _ => Backup,
    };

    /// <summary>
    /// How his wage compares with what his value alone would earn.
    ///
    /// The drop past the first eighteen is steep on purpose. A squad in this database is half as
    /// big again as a real one — a League Two club carries forty names where the real one carries
    /// twenty-three — and the men beyond the eighteen are reserves and academy boys, who in real
    /// football are paid a small fraction of a first-teamer rather than four fifths of him. Paying
    /// them four fifths was what made a club's wage bill come out at half what it should be for
    /// the eleven who play and twice what it should be for the squad as a whole (docs/economy.md).
    /// </summary>
    public static double WageFactor(string status) => status switch
    {
        Key => 1.30, Regular => 1.10, Rotation => 0.80, Backup => 0.35, _ => 0.25,
    };

    /// <summary>How much he plays, as far as growth is concerned, until minutes are counted (0–1).</summary>
    public static double Playing(string status) => status switch
    {
        Key => 1.0, Regular => 0.95, Rotation => 0.8, Youth => 0.75, _ => 0.55,
    };
}

/// <summary>What a contract looks like, and what a player asks for one.</summary>
public static class Contracts
{
    /// <summary>
    /// What a club pays him a week: what his value earns, and then where he stands in the squad.
    /// The floor is <see cref="Economy.WageFloor"/>, the one every wage in the world is held above;
    /// this used to hold its own floor of €500 on top of it, which was the floor the economy had
    /// before it was lowered and never followed here. Four of the five squad statuses came out
    /// under €500 for every player below level 70, so they were all paid exactly €500 — a Moldovan
    /// reserve the same as a Championship regular (docs/economy.md).
    /// </summary>
    public static long Wage(long value, string status) =>
        Economy.Round(Math.Max(Economy.WageFloor, Economy.Wage(value) * SquadStatus.WageFactor(status)));

    /// <summary>The longest contract he'll sign: older players only want short ones.</summary>
    public static int MaxYears(int age) => age >= 33 ? 1 : age >= 30 ? 3 : 5;

    /// <summary>How long a contract given to him at a club runs, in seasons.</summary>
    public static int Years(int age, Random rng) => Math.Min(MaxYears(age), age switch
    {
        <= 23 => rng.Next(2, 6),
        <= 29 => rng.Next(1, 5),
        _ => rng.Next(1, 3),
    });

    /// <summary>
    /// The wage he asks: what his value and place in the squad earn, and more than he has now
    /// (a little more to stay, more to move).
    /// </summary>
    public static long Demand(long value, string status, long currentWage, bool staying) =>
        Economy.Round(Math.Max(Wage(value, status), currentWage * (staying ? 1.05 : 1.15)));

    /// <summary>Some contracts have a release clause: a fee his club can't refuse.</summary>
    public static long? ReleaseClause(long value, Random rng) =>
        rng.NextDouble() < 0.35 ? Economy.Round(value * (2 + rng.NextDouble() * 2)) : null;

    /// <summary>The share of his remaining wages a club pays to end his contract early.</summary>
    public const double PayOff = 0.5;
}

/// <summary>
/// How players change: young ones grow towards a hidden potential, the more they play; from
/// about 30 they decline; the oldest retire. A step is half a season.
/// </summary>
public static class Growth
{
    /// <summary>
    /// How high this player could ever go, which is the most important number about a young one
    /// and the one the world is least sure of (docs/youth-and-potential.md).
    ///
    /// It is not a flat roll. Measured over the 164,446 real players in the database who are at
    /// their peak — 24 to 30, so where they ended up IS what they had in them — the world looks
    /// like this: 64% never get past 65, 9% reach 70-74, 4% reach 75-79, under half a percent
    /// reach 80, and sixteen players in the whole world are 85 or better. So the curve is a low
    /// hump with a long thin tail, and a roll that gives every boy the same chance of 22 points
    /// of headroom — which is what this used to do — makes every academy a wonderkid factory.
    ///
    /// The academy he was raised at does not hand out a number; it moves the odds. The same
    /// measurement by league bears that out: of the peak players in the four strongest leagues
    /// 72% are 78 or better, in the next tier 16%, in the middle 1.1%, and in the weakest 0.05% —
    /// each step about ten times rarer than the one above. Never zero, though. There is a 79 in
    /// Malaysia and a 78 in Thailand, and a world where there could not be is a poorer one.
    /// </summary>
    /// <param name="academy">How good the club that raised him is, 0-100 (CareerGame.Standing).</param>
    public static int Potential(int level, int age, int academy, Random rng)
    {
        // the most anyone of this age could still add, which nobody reaches
        var ceiling = age switch
        {
            <= 16 => 26,
            <= 18 => 23,
            <= 20 => 17,
            <= 23 => 10,
            <= 26 => 4,
            _ => 0,
        };
        if (ceiling == 0) return Math.Min(99, level);
        // u^shape pulls a flat roll down towards nothing: the bigger the shape, the rarer the
        // top of the band. A good academy is not generous, it is merely less brutal.
        var shape = TopShape + (BottomShape - TopShape) * (1 - Math.Clamp(academy, 0, 100) / 100.0);
        var room = ceiling * Math.Pow(rng.NextDouble(), shape);
        var reach = Math.Min(99, level + (int)Math.Round(room));
        // and the very top is thinner still, whoever you are and wherever you started. The first
        // roll says how much of his age's headroom he has; this one says that the last stretch of
        // it — the part that separates a very good player from one of the best in the world — is
        // not simply more of the same. Without it a boy who is already 78 walks into 85, and the
        // world ends up with ten times as many of them as it has.
        if (reach > RarefiedFrom)
            reach = RarefiedFrom + (int)Math.Round((reach - RarefiedFrom) * Math.Pow(rng.NextDouble(), RarefiedShape));
        return reach;
    }

    /// <summary>How the headroom roll is skewed at the best academy in the world, and at the worst.</summary>
    const double TopShape = 2.6, BottomShape = 8.5;

    /// <summary>Above this, every further point is rarer again.</summary>
    const int RarefiedFrom = 76;

    const double RarefiedShape = 1.6;

    /// <summary>Level points gained (or lost) in half a season.</summary>
    public static double Step(int level, int potential, int age, double playing, Random rng)
    {
        var room = Math.Max(0, potential - level);
        var change = age switch
        {
            <= 20 => room * 0.16 * playing,
            <= 23 => room * 0.12 * playing,
            <= 27 => room * 0.10 * playing,
            <= 30 => -0.1,
            <= 32 => -0.7,
            <= 34 => -1.3,
            _ => -2.0,
        };
        return change + (rng.NextDouble() - 0.5) * 0.8;
    }

    /// <summary>
    /// What a half-season out of the side costs a young player permanently.
    ///
    /// Potential is a ceiling, not a promise. A boy who does not play does not simply pause: the
    /// years when he could have learnt are the years he is losing, and at some point the club
    /// stops thinking of him as a prospect at all. So an unplayed half-season takes a bite out of
    /// the room he had left — he can still reach what is above him, but there is less of it than
    /// there was. It is why an 85 can retire at 74, and why giving a wonderkid minutes is a
    /// decision rather than a formality.
    ///
    /// Only the growing years count. A man of 28 who does not play is not wasting potential; he
    /// has none left to waste, and his decline is <see cref="Step"/>'s business.
    /// </summary>
    /// <param name="playing">His share of the minutes, 0 to 1.</param>
    /// <returns>Points of ceiling lost; 0 for a player who is playing enough, or too old to care.</returns>
    public static double Wasted(int level, int potential, int age, double playing)
    {
        if (age > 23) return 0;
        var room = Math.Max(0, potential - level);
        if (room == 0) return 0;
        var idle = Math.Max(0, Enough - playing) / Enough;
        return room * Wastage * idle * idle;
    }

    /// <summary>The share of the minutes a young player needs before none of his ceiling is lost.</summary>
    public const double Enough = 0.45;

    /// <summary>The most of his remaining room a wholly unplayed half-season can take.</summary>
    const double Wastage = 0.18;

    /// <summary>Whether he hangs up his boots this summer.</summary>
    public static bool Retires(int age, int level, Random rng) =>
        age >= 38 || age >= 34 && rng.NextDouble() < (age - 33) * 0.2 + (level < 65 ? 0.2 : 0);

    /// <summary>
    /// A potential as the staff would put it: a range around the hidden number, as wide as the
    /// club's judgement of a player is poor (TrainingRules.PotentialSpread).
    /// </summary>
    public static string Range(int potential, int level, int spread = 3) =>
        potential <= level + 1 ? $"{level}" : $"{Math.Max(level, potential - spread)}–{Math.Min(99, potential + spread)}";
}

/// <summary>Seeded randomness that's the same from one run to the next (HashCode isn't: it's seeded per process).</summary>
public static class Seeded
{
    public static Random Rng(long seed, long a, long b = 0) => new((int)(Mix(Mix(Mix((ulong)seed) ^ (ulong)a) ^ (ulong)b) & 0x7fffffff));

    /// <summary>SplitMix64's finaliser.</summary>
    static ulong Mix(ulong z)
    {
        z += 0x9e3779b97f4a7c15;
        z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9;
        z = (z ^ (z >> 27)) * 0x94d049bb133111eb;
        return z ^ (z >> 31);
    }
}
