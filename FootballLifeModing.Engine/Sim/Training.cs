namespace FootballLifeModing.Engine.Sim;

/// <summary>The jobs people do at a club besides managing it (docs/training-and-staff.md).</summary>
public static class StaffRole
{
    public const string Assistant = "assistant", Coach = "coach", Goalkeeping = "goalkeeping",
                        Fitness = "fitness", Physio = "physio", Youth = "youth", Scout = "scout";

    /// <summary>Every role, in the order a staff list reads.</summary>
    public static readonly string[] All = [Assistant, Coach, Goalkeeping, Fitness, Physio, Youth, Scout];

    /// <summary>How many of each a club will employ. Coaches and scouts work in a team; the rest are one man's job.</summary>
    public static int Room(string role) => role switch { Coach => 4, Scout => 3, _ => 1 };

    public static string Title(string role) => role switch
    {
        Assistant => "Assistant manager",
        Coach => "Coach",
        Goalkeeping => "Goalkeeping coach",
        Fitness => "Fitness coach",
        Physio => "Physio",
        Scout => "Scout",
        _ => "Head of youth",
    };

    public static string What(string role) => role switch
    {
        Assistant => "Reads your players better, and lends a little to every other role",
        Coach => "Brings on the outfield players; their average is what counts",
        Goalkeeping => "Brings on the keepers",
        Fitness => "Fitness back each day, and how safe hard training is",
        Physio => "How long an injury keeps a player out",
        Scout => "Goes and watches the players you have only heard of, and tells you what he saw",
        _ => "The youth you bring through, and growth for anyone 21 or under",
    };
}

/// <summary>What the squad works on. The emphasis decides which abilities rise as a player improves.</summary>
public static class Emphasis
{
    public const string Balanced = "balanced", Attacking = "attacking", Defensive = "defensive",
                        Technical = "technical", Physical = "physical";
    public const string None = "none";

    public static readonly string[] All = [Balanced, Attacking, Defensive, Technical, Physical];
    /// <summary>What one player may work on: the same, or nothing of his own.</summary>
    public static readonly string[] Focuses = [None, .. All];

    /// <summary>The ability columns an emphasis puts the extra work into.</summary>
    public static IReadOnlyList<string> Columns(string emphasis) => emphasis switch
    {
        Attacking => ["finishing", "heading", "place_kicking", "curl", "offensive_awareness", "dribbling", "kicking_power"],
        Defensive => ["defensive_awareness", "tackling", "aggression", "defensive_engagement", "ball_winning"],
        Technical => ["ball_control", "dribbling", "tight_possession", "low_pass", "lofted_pass", "curl"],
        Physical => ["speed", "acceleration", "stamina", "physical_contact", "jump", "balance"],
        _ => [],
    };

    /// <summary>Whether this is the work a player in that position needs: he comes on a little faster for it.</summary>
    public static bool Suits(string emphasis, int position) => emphasis switch
    {
        Attacking => position >= Positions.AMF,
        Defensive => position <= Positions.DMF,
        Technical => position is >= Positions.DMF and <= Positions.AMF,
        Physical => true,
        _ => true,
    };
}

/// <summary>How hard the squad is worked.</summary>
public static class Intensity
{
    public const string Light = "light", Normal = "normal", Hard = "hard";
    public static readonly string[] All = [Light, Normal, Hard];

    public static double Work(string intensity) => intensity switch { Hard => 1.25, Light => 0.75, _ => 1.0 };
}

/// <summary>What a club's staff are worth at each of the six jobs, 0–100.</summary>
public sealed record Coaching(int Assistant, int Coach, int Goalkeeping, int Fitness, int Physio, int Youth, int Scout = 0)
{
    /// <summary>A club with nobody at all: its players still train, but nobody is making them better.</summary>
    public static readonly Coaching None = new(0, 0, 0, 0, 0, 0);

    public int Of(string role) => role switch
    {
        StaffRole.Assistant => Assistant,
        StaffRole.Coach => Coach,
        StaffRole.Goalkeeping => Goalkeeping,
        StaffRole.Fitness => Fitness,
        StaffRole.Physio => Physio,
        StaffRole.Scout => Scout,
        _ => Youth,
    };

    /// <summary>
    /// A good assistant makes everyone else a little better at their job, which is what an
    /// assistant is for. Never more than a few points, and never past 99.
    /// </summary>
    public int With(string role) => Math.Min(99, Of(role) + Assistant / 12);
}

/// <summary>
/// What training and the people who run it change (docs/training-and-staff.md): how fast players
/// come on, how quickly they get their breath back, how often they are hurt doing it, and how
/// long they are out. Everything is a pure function of the staff's quality and the week's work,
/// so it can be read and tuned in one place.
/// </summary>
public static class TrainingRules
{
    /// <summary>
    /// What a half-season of growth is multiplied by. Coaching is the bulk of it, the week's work
    /// a push either way, and work that suits a player a little more. A club with nobody coaching
    /// at all brings players on a fifth slower than a good one brings them on faster.
    /// </summary>
    /// <param name="coachShare">
    /// How much of the coaches' quality counts at the club's training ground against an average one
    /// (Facilities.StaffShare): a top coach at a poor ground works like an ordinary one.
    /// </param>
    public static double GrowthFactor(Coaching staff, bool keeper, string emphasis, string intensity, int position, int age,
                                      double coachShare = 1)
    {
        var quality = (keeper ? staff.With(StaffRole.Goalkeeping) : staff.With(StaffRole.Coach)) * coachShare;
        var factor = 0.8 + quality / 100.0 * 0.4;                       // 0.80 … 1.20
        factor *= intensity switch { Intensity.Hard => 1.08, Intensity.Light => 0.93, _ => 1.0 };
        if (emphasis != Emphasis.Balanced && Emphasis.Suits(emphasis, position)) factor *= 1.05;
        // the head of youth has the young ones, whatever the rest of the staff are doing
        if (age <= 21) factor *= 0.95 + staff.With(StaffRole.Youth) / 100.0 * 0.25;
        return factor;
    }

    /// <summary>
    /// How much faster than a club of no particular care a player gets his fitness back: the factor
    /// <see cref="FitnessRules.Recover"/> takes, from about 0.7 to 1.3 by fitness coach and the week's work.
    /// </summary>
    public static double Recovery(Coaching staff, string intensity) =>
        (0.8 + staff.With(StaffRole.Fitness) / 100.0 * 0.35)
                     * intensity switch { Intensity.Hard => 0.88, Intensity.Light => 1.15, _ => 1.0 };

    /// <summary>
    /// The same as the share of what a tired man is short of that comes back overnight, in percent,
    /// for the screens: a man on 70, the morning after a match.
    /// </summary>
    public static double RecoveryPercent(Coaching staff, string intensity) =>
        (1 - FitnessRules.KeptOvernight(70, Recovery(staff, intensity))) * 100;

    /// <summary>
    /// The chance, in one week, that a player is hurt in training. Working them hard is what does
    /// it, and a fitness coach is what keeps it from happening.
    /// </summary>
    public static double InjuryChance(Coaching staff, string intensity) =>
        intensity switch { Intensity.Hard => 0.012, Intensity.Light => 0.002, _ => 0.005 }
        * (1.3 - staff.With(StaffRole.Fitness) / 100.0 * 0.6);

    /// <summary>How long a training injury keeps him out, before the physio sees him.</summary>
    public static int InjuryDays(Random rng) => rng.NextDouble() switch { < 0.6 => rng.Next(3, 11), < 0.9 => rng.Next(11, 29), _ => rng.Next(29, 85) };

    /// <summary>What a physio makes of an injury: a good one has a player back a third sooner.</summary>
    /// <param name="physioShare">
    /// How much of his quality counts at the club's medical centre against an average one
    /// (Facilities.StaffShare), and nothing for a man waiting for his turn on the table.
    /// </param>
    public static int Treated(int days, Coaching staff, double physioShare = 1) =>
        Math.Max(1, (int)Math.Round(days * (1.15 - staff.With(StaffRole.Physio) * physioShare / 100.0 * 0.45)));

    /// <summary>
    /// How sure the club is of what a player can become. With nobody to judge him it is a guess
    /// either side of the truth; a good assistant all but names the number.
    /// </summary>
    public static int PotentialSpread(Coaching staff) => (int)Math.Round(4 - staff.Assistant / 100.0 * 3);

    // ---- the staff themselves ----

    /// <summary>
    /// What a club of this standing has at each job, before you change anything. It is the number
    /// the career uses for every club it has not made staff for, and the quality it makes them at
    /// when it does — so a club coaches exactly as well the day before you join as the day after.
    /// </summary>
    public static Coaching Derived(int standing)
    {
        var level = Math.Clamp(standing, 0, 100);
        int At(int offset) => Math.Clamp(level + offset, 5, 95);
        return new Coaching(At(-4), At(0), At(-6), At(-2), At(-3), At(-8), At(-6));
    }

    /// <summary>
    /// What a man asks a week to do this job at a club whose first team earns
    /// <paramref name="firstTeamWage"/> a week on average. Staff are paid by the club, not by a
    /// world scale: the same quality of physio costs Real Madrid far more than Dynamo Kyiv, because
    /// he is a physio at Real Madrid. Their pay rises far more slowly than the players' do — a
    /// Premier League first-team coach earns about €3k a week against players' €80k, a League One
    /// coach about €800 against €2.3k, and at a club paying €300 a week the coach earns what the
    /// players do — which is what <see cref="StaffScale"/> and <see cref="StaffExponent"/> are
    /// fitted to (docs/training-and-staff.md). A man of middling quality (50) is paid that;
    /// the best half as much again, the worst half of it.
    /// </summary>
    public static long Wage(string role, int quality, long firstTeamWage)
    {
        var pay = Math.Max(firstTeamWage, Economy.WageFloor);
        var coach = StaffScale * Math.Pow(pay, StaffExponent);
        var skill = 0.5 + Math.Clamp(quality, 0, 100) / 100.0;
        return Math.Max(Economy.WageFloor, Economy.Round(coach * RoleWeight(role) * skill));
    }

    public const double StaffScale = 30;
    public const double StaffExponent = 0.4;

    /// <summary>
    /// What each job pays against a first-team coach: the assistant is the manager's number two,
    /// a physio is paid least (about 0.4 of a coach in the Premier League, 0.9 in League One).
    /// </summary>
    public static double RoleWeight(string role) => role switch
    {
        StaffRole.Assistant => 1.6,
        StaffRole.Scout => 0.7,
        StaffRole.Goalkeeping => 0.9,
        StaffRole.Fitness => 0.85,
        StaffRole.Physio => 0.6,
        _ => 1.0,
    };

    /// <summary>How many coaches a club of this standing keeps: a small club has one, a big one four.</summary>
    public static int CoachCount(int standing) => Math.Clamp(1 + standing / 30, 1, 4);

    /// <summary>
    /// Whether a club of this standing employs anyone at a job at all. A club near the bottom of
    /// the pyramid has a manager, someone to take training and someone with a sponge; it has no
    /// head of youth, and that is why its youngsters never become anything.
    /// </summary>
    public static bool Keeps(string role, int standing) => role switch
    {
        StaffRole.Goalkeeping => standing >= 20,
        StaffRole.Fitness => standing >= 10,
        StaffRole.Youth => standing >= 35,
        // a club too small to run a scouting network relies on who it has seen for itself
        StaffRole.Scout => standing >= 25,
        _ => true,
    };
}
