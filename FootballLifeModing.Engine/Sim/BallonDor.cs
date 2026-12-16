namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// The world's awards of the year (docs/news-and-stories.md): the Ballon d'Or, the keeper and the
/// manager. A rating alone does not win it. A season is weighed as the voters weigh one: how well
/// he played and how much he gave, how strong the league was, what his club and his country won and
/// how far they went, what he was named for at home, how much of it he was there for, and — a
/// little — who he already was. Each part is 0 to 1, and the reasons printed are the parts that
/// counted most for him.
/// </summary>
public static class BallonDor
{
    /// <param name="Form">His average rating where it is kept, else his level, as 0–1.</param>
    /// <param name="Output">Goals and goals made for his line: a defender's goal counts for more than a striker's.</param>
    /// <param name="Minutes">How much of the season he played.</param>
    /// <param name="League">How strong the league he played in is.</param>
    /// <param name="ClubTrophies">The league, the cup, a continental trophy, weighted in that order upwards.</param>
    /// <param name="ContinentalRun">How far his club went in Europe (or its continent's) beyond the groups.</param>
    /// <param name="International">His country's summer: a trophy, how far, and his goals in it.</param>
    /// <param name="Honours">What he was named for at home: player of the season, top scorer, team of the season, months.</param>
    /// <param name="Profile">Who he already was: his level and his club's standing.</param>
    public readonly record struct Season(double Form, double Output, double Minutes, double League, double ClubTrophies,
                                         double ContinentalRun, double International, double Honours, double Profile);

    /// <summary>The weights, summing to one. Trophies and form together are a third; no one part is more than a fifth.</summary>
    public static readonly (string Part, double Weight)[] Weights =
    [
        ("form", 0.17), ("output", 0.15), ("minutes", 0.07), ("league", 0.12), ("club", 0.18),
        ("continental", 0.09), ("international", 0.10), ("honours", 0.08), ("profile", 0.04),
    ];

    /// <summary>
    /// The season's parts, weighed, and then scaled by the stage he played them on. Voters barely
    /// watch a weak league: thirty goals and the title in Wales are not a season in Spain. A man in a
    /// weak league still reaches them through a long run in his continent's cup or a summer with his
    /// country, so the stage is the biggest of the three.
    /// </summary>
    public static double Score(Season s) =>
        Parts(s).Sum(p => p.Value * Weights.First(w => w.Part == p.Part).Weight) * Stage(s);

    /// <summary>How much of the world saw it, 0.25–1: the league, a continental run or his country's summer, whichever is biggest.</summary>
    public static double Stage(Season s) => 0.25 + 0.75 * Math.Max(s.League, Math.Max(s.ContinentalRun, s.International) * 0.9);

    static IEnumerable<(string Part, double Value)> Parts(Season s) =>
    [
        ("form", s.Form), ("output", s.Output), ("minutes", s.Minutes), ("league", s.League), ("club", s.ClubTrophies),
        ("continental", s.ContinentalRun), ("international", s.International), ("honours", s.Honours), ("profile", s.Profile),
    ];

    /// <summary>The parts that counted most for him, weighted, biggest first.</summary>
    public static List<string> Strongest(Season s, int most = 3) =>
        Parts(s).Select(p => (p.Part, Value: p.Value * Weights.First(w => w.Part == p.Part).Weight))
            .Where(p => p.Value >= 0.03).OrderByDescending(p => p.Value).Take(most).Select(p => p.Part).ToList();

    static double Clamp(double v) => Math.Clamp(v, 0, 1);

    /// <summary>An average rating as 0–1: 6.3 is nothing, 7.8 is everything.</summary>
    public static double FormOf(double? rating, int level) =>
        rating is { } r ? Clamp((r - 6.3) / 1.5) : Clamp((level - 72) / 20.0) * 0.7;

    /// <summary>Goals and goals made a game, against what his line is expected to give.</summary>
    /// <param name="line">0 keeper, 1 defence, 2 midfield, 3 attack.</param>
    public static double OutputOf(int line, int apps, int goals, int assists)
    {
        if (apps <= 0) return 0;
        var perGame = (goals + 0.6 * assists) / apps;
        return line switch
        {
            0 => 0,
            1 => Clamp(perGame / 0.25),
            2 => Clamp(perGame / 0.55),
            _ => Clamp(perGame / 0.9),
        };
    }

    /// <summary>Minutes against a full season of a top league.</summary>
    public static double MinutesOf(int minutes) => Clamp(minutes / 3000.0);

    /// <summary>A league's standing (0–100) as 0–1: below 50 counts for nothing.</summary>
    public static double LeagueOf(double standing) => Clamp((standing - 50) / 45.0);

    /// <param name="continental">0 none, 1 a second-tier continental trophy, 2 the top one.</param>
    public static double TrophiesOf(bool league, int cups, int continental) =>
        Clamp((league ? 0.35 : 0) + Math.Min(cups, 2) * 0.15 + (continental == 2 ? 0.6 : continental == 1 ? 0.3 : 0));

    /// <summary>Knockout rounds played beyond the groups, weighed by the cup: reaching the top cup's final is four of them.</summary>
    public static double RunOf(double knockoutRounds) => Clamp(knockoutRounds / 4.0);

    /// <param name="won">His country won its tournament.</param>
    /// <param name="rounds">Knockout rounds it played there.</param>
    /// <param name="goals">His goals at it.</param>
    public static double InternationalOf(bool won, int rounds, int goals, int games) =>
        games == 0 ? 0 : Clamp((won ? 0.6 : 0) + rounds * 0.08 + goals * 0.06);

    public static double HonoursOf(bool playerOfSeason, bool topScorer, bool teamOfSeason, int months) =>
        Clamp((playerOfSeason ? 0.45 : 0) + (topScorer ? 0.3 : 0) + (teamOfSeason ? 0.15 : 0) + months * 0.08);

    public static double ProfileOf(int level, double clubStanding) => Clamp((level - 75) / 20.0 * 0.6 + Clamp((clubStanding - 60) / 35.0) * 0.4);

    /// <summary>A keeper's season: goals let in a game by his club, against a top side's.</summary>
    public static double KeeperOutputOf(double conceded) => Clamp((1.6 - conceded) / 1.0);

    /// <summary>What a part means, as the paper words a reason.</summary>
    public static string Why(string part, string? detail) => part switch
    {
        "form" => detail ?? "the best form of anyone",
        "output" => detail ?? "the goals",
        "minutes" => "never out of the side",
        "league" => detail ?? "the strongest league",
        "club" => detail ?? "the trophies",
        "continental" => detail ?? "the run in Europe",
        "international" => detail ?? "his country's summer",
        "honours" => detail ?? "named the best at home",
        _ => "the name everybody knows",
    };

    /// <summary>The day the shortlist is out and the night the winners are named.</summary>
    public static readonly (int Month, int Day) Shortlist = (9, 20), Night = (12, 1);

    public const int ShortlistSize = 30, KeeperShortlist = 10, ManagerShortlist = 10;
}
