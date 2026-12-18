namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// A club's three facilities (docs/facilities-plan.md): the training ground, the medical centre and
/// the youth facilities, each a level from 1 to 10 that every club of the world keeps. What a level
/// does is measured against the world's average level of that facility, so the world's calibrated
/// growth, injuries and recovery stay where they were and what a level changes is the gap between a
/// club that built and one that did not. Nothing here touches ageing, and nothing is drawn.
/// </summary>
public static class Facilities
{
    public const string Training = "training";
    public const string Medical = "medical";
    public const string Youth = "youth";
    public static readonly string[] Kinds = [Training, Medical, Youth];

    public const int Lowest = 1, Highest = 10;

    public static string Name(string kind) => kind switch
    {
        Training => "Training ground",
        Medical => "Medical centre",
        _ => "Youth facilities",
    };

    /// <summary>
    /// What a level comes to between its two ends: <paramref name="atOne"/> at level 1, nothing at the
    /// world's average, <paramref name="atTen"/> at level 10, in a straight line either side.
    /// </summary>
    public static double Scale(double level, double average, double atOne, double atTen)
    {
        var avg = Math.Clamp(average, Lowest + 0.5, Highest - 0.5);
        return level >= avg ? atTen * (level - avg) / (Highest - avg) : atOne * (avg - level) / (avg - Lowest);
    }

    // ---- where a club starts ----

    /// <summary>The highest level any club starts a career with: 9 and 10 are only ever built.</summary>
    public const int HighestStart = 8;

    /// <summary>The highest level the world's clubs build to on their own; only your club goes to 10.</summary>
    public const int HighestWorld = 9;

    /// <summary>How much of the gap between their elevens a country's divisions, and a league's clubs, keep in prestige.</summary>
    public const double WithinCountry = 0.75;

    /// <summary>The prestige that starts at level 1, and the span up to the highest start.</summary>
    const double FloorPrestige = 55, PrestigeSpan = 41;

    /// <summary>
    /// A club's level when the career begins, from its prestige: how highly its country's top flight
    /// stands in the world (Sim/LeaguePrestige.cs) and how far the club stands above or below that
    /// league's level, division by division (CareerGame.ClubPrestige). A prestige of 55 or less (San
    /// Marino, the lowest divisions) starts at 1; a big Premier League club (about 96) at 8, the most
    /// anyone starts with. The three differ by what each depends on:
    /// - the training ground on prestige alone, a level lower for a club in debt;
    /// - the medical centre also on money: up to a level higher for a club far richer than its
    ///   league's typical club, a level lower for one far poorer, and a level lower in debt;
    /// - the youth facilities on the academy: a level for every eight points it stands above or below the club.
    /// </summary>
    public static int StartLevel(string kind, double prestige, bool inDebt, int academyAboveStanding, double moneyAboveLeague)
    {
        var level = 1 + (HighestStart - 1) * Math.Clamp((prestige - FloorPrestige) / PrestigeSpan, 0, 1);
        if (kind == Youth) level += academyAboveStanding / 8.0;
        else
        {
            if (inDebt) level -= 1;
            if (kind == Medical) level += Math.Clamp(moneyAboveLeague * 1.2, -1, 1);
        }
        return Math.Clamp((int)Math.Round(level), Lowest, HighestStart);
    }

    // ---- building ----

    /// <summary>
    /// What the next level costs: it grows with the level and with the club's going rate, so a
    /// mid-table Bundesliga club pays about €6m for level 5 and €25m for level 9.
    /// </summary>
    public static long Cost(int to, long going) =>
        Economy.Round(Math.Max(1, going) * 200_000.0 * Math.Pow(Math.Clamp(to, Lowest, Highest) / 5.0, 2.43));

    /// <summary>How long a level takes to build, in months: three up to level 5, six to 8, a year for 9 and 10.</summary>
    public static int Months(int to) => to <= 5 ? 3 : to <= 8 ? 6 : 12;

    /// <summary>
    /// What keeping a level costs a season: level 1 almost nothing, level 10 about six percent of what
    /// the club costs to run. A club pays only what its levels cost above the ones it started with,
    /// which are in its running costs already.
    /// </summary>
    public static long Upkeep(int level, long runningCosts) =>
        Economy.Round(Math.Max(0, runningCosts) * 0.06 * Math.Pow(Math.Max(0, level - 1) / 9.0, 1.5));

    /// <summary>Seasons a club can go short of its upkeep, in debt or under an owner taking money out, before a level wears away.</summary>
    public const int WearsAfter = 2;

    // ---- the training ground: the football ----

    /// <summary>Players improve faster: what a growth step realises, 9% slower at level 1 to 15% faster at 10.</summary>
    public static double Growth(int level, double avg) => 1 + Scale(level, avg, -0.09, 0.15);

    /// <summary>How much of a coach's (or physio's) quality counts: 70% at level 1, all of it at 10.</summary>
    public static double StaffShare(int level) => 0.7 + 0.3 * (Math.Clamp(level, Lowest, Highest) - 1) / 9.0;

    /// <summary>
    /// Learning (a skill, a position, a formation): 30% slower at level 1 to 40% faster at 10.
    /// It only speeds learning up or slows it down; how long it takes comes from the player.
    /// </summary>
    public static double Learning(int level, double avg) => 1 + Scale(level, avg, -0.30, 0.40);

    // ---- the medical centre: the body ----

    /// <summary>Injured players return sooner: days out 10% longer at level 1 to 20% shorter at 10.</summary>
    public static int Treated(int days, int level, double avg) =>
        days <= 0 ? days : Math.Max(1, (int)Math.Round(days * (1 + Scale(level, avg, 0.10, -0.20))));

    /// <summary>More players treated at once: two at level 1 to nine at 10. The rest wait, and heal with no physio's help.</summary>
    public static int TreatedAtOnce(int level) => 2 + (int)Math.Round((Math.Clamp(level, Lowest, Highest) - 1) * 7 / 9.0);

    /// <summary>Players recover faster between matches: what a night gives back, 8% slower at level 1 to 10% faster at 10.</summary>
    public static double Recovery(int level, double avg) => 1 + Scale(level, avg, -0.08, 0.10);

    /// <summary>Fewer injuries in hard training weeks: 12% more at level 1 to 25% fewer at 10.</summary>
    public static double HardWeekInjuries(int level, double avg) => 1 + Scale(level, avg, 0.12, -0.25);

    // ---- the youth facilities: the academy ----

    /// <summary>The academy can get better: how far above or below its club an academy can be held, three points a level from the average.</summary>
    public static double AcademyRoom(int level, double avg) => (level - avg) * 3;

    /// <summary>More youngsters come up each year: one fewer at level 1 to two more at 10.</summary>
    public static double IntakeMore(int level, double avg) => Scale(level, avg, -1, 2);

    // ---- who wants to come ----

    /// <summary>
    /// What a club's training ground against his own club's does to a player's wish to move: a
    /// quarter for every two levels, more for an ambitious man under 26, nothing for a veteran.
    /// </summary>
    public static double Pull(int buyerLevel, int ownLevel, int age, double ambition)
    {
        if (age >= 31) return 0;
        var pull = (buyerLevel - ownLevel) / 2.0 * 0.25;
        return age < 26 ? pull * (1 + Math.Max(0, ambition)) : pull;
    }

    /// <summary>
    /// The level of his trade's facility a member of staff of a quality looks for: a 50 the
    /// world's middle, an 85 a training ground of 8 or more.
    /// </summary>
    public static int Wanted(int quality) => Math.Clamp((int)Math.Round(1 + quality / 100.0 * 9), Lowest, Highest);

    /// <summary>The facility a member of staff works in, or none for an assistant or a scout.</summary>
    public static string? Of(string role) => role switch
    {
        StaffRole.Coach or StaffRole.Goalkeeping or StaffRole.Fitness => Training,
        StaffRole.Physio => Medical,
        StaffRole.Youth => Youth,
        _ => null,
    };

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
