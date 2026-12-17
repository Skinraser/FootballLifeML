namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// A club's training ground and its medical and sports science (docs/facilities.md). Each is a
/// 0-100 rating that moves each summer the way the academy's does (Intake.Move), and what it does is
/// measured from the club's standing: a facility exactly where a club of its size keeps one does
/// nothing, so every club that never touches them plays as it always did. Above it helps; below it
/// costs, a little less than above helps, as money does for an academy (Intake.MoneyLift). None of
/// it is worth as much as a good coach.
/// </summary>
public static class Facilities
{
    public const string Training = "training";
    public const string Medical = "medical";
    public static readonly string[] Kinds = [Training, Medical];

    /// <summary>How far a facility stands above (+1) or below (−1) a club of its standing, fifteen points being the most.</summary>
    public static double Lift(double rating, int standing) => Math.Clamp((rating - standing) / Intake.AboveStanding, -1, 1);

    static double Lopsided(double d, double up, double down) => d >= 0 ? 1 + up * d : 1 + down * d;

    /// <summary>The training ground on growth: four percent more at its best, three less at its worst.</summary>
    public static double Growth(double d) => Lopsided(d, 0.04, 0.03);

    /// <summary>Medical on the chance of a training injury: fifteen percent fewer at its best, ten more at its worst.</summary>
    public static double InjuryChance(double d) => Lopsided(d, -0.15, -0.10);

    /// <summary>Medical on how long an injury keeps a man out: a tenth shorter at best, seven percent longer at worst.</summary>
    public static int Treated(int days, double d) => days <= 0 ? days : Math.Max(1, (int)Math.Round(days * Lopsided(d, -0.10, -0.07)));

    /// <summary>Medical on the fitness won back a day: three percent more at best, two less at worst.</summary>
    public static double Recovery(double d) => Lopsided(d, 0.03, 0.02);

    /// <summary>
    /// What a summer's money aims a facility at, in points on a club of its standing: an academy's money
    /// lift (Intake.MoneyLift) three times over, so that what a club keeps anyway holds it level, an
    /// ordinary year more on top lifts it five, and no amount takes it past fifteen. Each euro buys
    /// less than the one before.
    /// </summary>
    public static double MoneyLift(long total, long runningCosts, bool inDebt) =>
        inDebt && total <= 0 ? -6 : 3 * Intake.MoneyLift(total, runningCosts, false);

    /// <summary>
    /// A facility a summer on: a third of the way to where its money aims it, four points at most —
    /// quicker than an academy, which grows players rather than buildings.
    /// </summary>
    public static double Move(double rating, int standing, double money)
    {
        var target = Math.Clamp(standing + money, 0, Math.Min(100, standing + Intake.AboveStanding));
        return Math.Clamp(rating + Math.Clamp((target - rating) / 3, -4, 4), 0, 100);
    }

    // ---- building the ground ----

    /// <summary>The three sizes of stand the board can be asked for, as a share of the seats there are now.</summary>
    public static readonly (string Size, double Share, string Name)[] Stands =
    [
        ("small", 0.10, "A new corner"),
        ("medium", 0.25, "A new stand"),
        ("large", 0.50, "A rebuilt ground"),
    ];

    /// <summary>No ground is built past this.</summary>
    public const int MostSeats = 90_000;

    /// <summary>
    /// What new seats cost: about eight seasons of what a full seat takes at the going rate. A €60
    /// ticket is about €9k a seat, a €10 one €1.5k — Anfield's Main Stand was about €15k a seat.
    /// </summary>
    public static long StandCost(int seats, long going) => Economy.Round(Math.Max(0, seats) * Math.Max(1, going) * ClubFinance.HomeMatches * 8.0);

    /// <summary>
    /// Who comes when there are more seats than the ground used to hold: the crowd the old ground
    /// would have drawn, with nothing capping it at full, up to the seats there now. A club that never
    /// filled its ground gets nobody more for building.
    /// </summary>
    /// <param name="demand">How many a club like this draws, which is what the ground held before it was built on.</param>
    /// <param name="moodFill">The share of it the mood, the visitors and the derby bring, before any cap (Fans.Mood and the rest).</param>
    /// <param name="price">What the price does (Fans.Price).</param>
    public static int CrowdWithStands(int demand, int seats, double moodFill, double price) =>
        (int)Math.Round(Math.Min(seats, demand * Math.Max(0.22, moodFill) * price));
}
