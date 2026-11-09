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

    /// <summary>How his wage compares with what his value alone would earn.</summary>
    public static double WageFactor(string status) => status switch
    {
        Key => 1.3, Regular => 1.1, Rotation => 0.95, Backup => 0.8, _ => 0.6,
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
    public static long Wage(long value, string status) => Economy.Round(Math.Max(500, Economy.Wage(value) * SquadStatus.WageFactor(status)));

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
    public static int Potential(int level, int age, Random rng)
    {
        var room = age switch
        {
            <= 18 => rng.Next(8, 22),
            <= 20 => rng.Next(5, 17),
            <= 23 => rng.Next(2, 10),
            <= 26 => rng.Next(0, 4),
            _ => 0,
        };
        return Math.Min(99, level + room);
    }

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
