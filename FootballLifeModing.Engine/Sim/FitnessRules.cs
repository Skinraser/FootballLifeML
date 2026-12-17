namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// A player's fitness, 0–100, in one place (docs/match-engine.md, "Fitness"): what a match takes out
/// of him minute by minute, what he plays like when it is gone, and how it comes back on the days
/// after. 100 is fresh; a midfielder who has just played the whole 90 is about 35, and three days
/// later, if it was his only match, about 80.
/// <para>
/// It is set against real football. A full 90 leaves a runner on 30–40 — by the last quarter of an
/// hour his high-speed running is well below the first — and though breath and fuel come back in
/// hours, it takes most of a week to be all himself again: sprint tests come back in two or three
/// days, muscle damage and soreness in three to five. So a side that plays Saturday, Wednesday, Saturday
/// starts the third match thirty points down, and one that never rotates through a winter of them
/// sinks further, yards slower and at more risk of injury late in matches than a side that changed
/// four or five men.
/// </para>
/// </summary>
public static class FitnessRules
{
    // ---- what a match takes ----

    /// <summary>
    /// Fitness a minute of standard football costs a man of ordinary stamina (70) in an ordinary role:
    /// a midfielder who plays the whole 90 finishes on about 35, a wide man under 30, a centre-back
    /// about 45, and a side that presses high and fast runs its men down to the floor.
    /// </summary>
    public const double PerMinuteBase = 0.72;

    /// <summary>
    /// How much faster than ordinary he tires for his stamina: a fifth slower at 90, a quarter faster
    /// at 50. Real players finish a match far apart — a box-to-box midfielder with a big engine and a
    /// winger without one are not at the same place at the whistle.
    /// </summary>
    public static double StaminaFactor(int stamina) => Math.Clamp(1 - (stamina - 70) * 0.012, 0.6, 1.5);

    /// <summary>
    /// How much running his place asks of him: wide men and the midfield run most, centre-backs less,
    /// and a keeper hardly at all — he is not the man a manager takes off for tired legs.
    /// </summary>
    public static double Workload(int position) => position switch
    {
        Positions.GK => 0.25,
        Positions.CB => 0.85,
        Positions.CF or Positions.SS => 0.95,
        Positions.LB or Positions.RB or Positions.LMF or Positions.RMF or Positions.LWF or Positions.RWF => 1.1,
        _ => 1.0,
    };

    /// <summary>
    /// One minute on the pitch, as the side is asked to play it (<see cref="TeamPlan.Effort"/>). The
    /// plan counts by its square root: a high, fast press runs its men a fifth harder, not half as
    /// hard again, or it would leave them on the floor by the hour and no side could play it.
    /// </summary>
    public static double PerMinute(int stamina, double effort, int position) =>
        PerMinuteBase * Math.Sqrt(effort) * StaminaFactor(stamina) * Workload(position);

    /// <summary>
    /// The part of what a match took that he carries into the days after. Much of the drop on the
    /// pitch is breath and fuel, back within hours; the rest is muscle damage and soreness, which
    /// peak a day or two later and take most of a week to go.
    /// </summary>
    public const double CarriedHome = 0.6;

    /// <summary>
    /// What a match leaves him short of in the days after: what it took on the pitch at the standard
    /// effort, times <see cref="CarriedHome"/> — about 38 points for a midfielder's full 90.
    /// </summary>
    public static double Drain(int minutes, int stamina, int position = -1) =>
        minutes * PerMinute(stamina, 1, position < 0 ? Positions.CMF : position) * CarriedHome;

    // ---- what it costs him ----

    /// <summary>
    /// What tiredness takes off everything he does, in points: concentration and touch go a little,
    /// about a point and a half by the time he is down to 35.
    /// </summary>
    public static double General(double fitness) => Math.Max(0, 100 - fitness) * 0.025;

    /// <summary>
    /// What it takes off his legs on top — speed, acceleration, spring and strength — which is what
    /// tiredness is in football: six or seven points down at 35, so a fresh winger runs past a tired full-back.
    /// The duels read it ability by ability (<see cref="Playing"/>), so it is a footrace he loses,
    /// not a flat penalty on the side.
    /// </summary>
    public static double Legs(double fitness) => Math.Max(0, 100 - fitness) * 0.10;

    /// <summary>
    /// The same in levels, for picking a side: the legs count for the share of a player's game they
    /// are. A man at 80 plays about a level below himself, one at 60 two.
    /// </summary>
    public static double Levels(double fitness) => General(fitness) + Legs(fitness) * 0.25;

    // ---- what comes back ----

    /// <summary>
    /// The share of what he is short of that comes back in a night, by how far down he is: two-fifths
    /// when he is nearly fresh, falling by 0.6 for every hundred points short, to no less than 0.15.
    /// A man a little tired is soon himself; one deep in it — a match on top of a match, the muscle
    /// not yet mended — comes back slowly at first. So a 90 that left him 38 short has him at about
    /// 80 three days later and 96 after a week; a week of one match costs a regular little, while
    /// Saturday, Wednesday, Saturday has him on 68 for the third, and a winter of them without a rest
    /// sinks him to about 55.
    /// </summary>
    public const double FreshShare = 0.40, ShareLostPerPoint = 0.006, LeastShare = 0.15;

    /// <summary>The share that comes back tonight at this fitness, for a club of no particular care.</summary>
    public static double Share(double fitness) =>
        Math.Clamp(FreshShare - ShareLostPerPoint * Math.Max(0, 100 - fitness), LeastShare, FreshShare);

    /// <summary>
    /// The share of what he is short of that he still is after a night. <paramref name="factor"/> is
    /// what the club puts into it, multiplied together — the fitness coach and the week's training
    /// (<see cref="TrainingRules.Recovery"/>), the medical department (<see cref="Facilities.Recovery"/>),
    /// and whatever else is to scale it later (docs/facilities-plan.md); 1 is a club of no particular
    /// care, which is what every club of the world is.
    /// </summary>
    public static double KeptOvernight(double fitness, double factor = 1) => 1 - Math.Clamp(Share(fitness) * factor, 0, 0.9);

    /// <summary>His fitness after a night.</summary>
    public static double Recover(double fitness, double factor = 1) => 100 - (100 - fitness) * KeptOvernight(fitness, factor);

    /// <summary>
    /// <see cref="Recover"/> as an SQL expression over a column <c>fitness</c>, for the whole world in
    /// one statement; <paramref name="factor"/> is an SQL expression too. Parameters
    /// <c>@freshShare</c>, <c>@shareLost</c>, <c>@leastShare</c> come from <see cref="SqlArgs"/>.
    /// </summary>
    public static string RecoverSql(string factor) =>
        $"100 - (100 - fitness) * (1 - min(0.9, max(@leastShare, min(@freshShare, @freshShare - @shareLost * max(0, 100 - fitness))) * ({factor})))";

    /// <summary>The constants <see cref="RecoverSql"/> reads.</summary>
    public static (double freshShare, double shareLost, double leastShare) SqlArgs => (FreshShare, ShareLostPerPoint, LeastShare);
}
