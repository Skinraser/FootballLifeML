namespace FootballLifeModing.Engine.Sim;

/// <summary>A run a side can be on, counted back from its latest competitive match.</summary>
public enum RunKind { Unbeaten, Winning, Winless, Losing, CleanSheets, NoGoals }

/// <summary>
/// What a club's recent results add up to, and when that is worth saying (docs/history.md).
///
/// <para>
/// Everything here is counted from results the save already keeps: every match of the world is in
/// <c>fixture</c>, every goal in <c>fixture_goal</c>. The career began on a day and nothing before
/// it is known, so a run or a record is always "since the career began" — never a club's real
/// all-time figure, which nothing in the data says.
/// </para>
///
/// <para>
/// The rules about when to speak are the whole point. A run is mentioned under a match report
/// from a modest length, and makes news only at a milestone — its first big number, then every
/// few after — or when a long one ends. Otherwise an unbeaten side would be news every Saturday.
/// </para>
/// </summary>
public static class History
{
    /// <summary>Every run there is, in the order a report lists them.</summary>
    public static readonly RunKind[] Kinds = Enum.GetValues<RunKind>();

    /// <summary>The runs a side is on after these results, oldest first.</summary>
    public static Dictionary<RunKind, int> Runs(IReadOnlyList<(int For, int Against)> results)
    {
        var runs = Kinds.ToDictionary(k => k, _ => 0);
        foreach (var kind in Kinds)
        {
            var n = 0;
            for (var i = results.Count - 1; i >= 0 && Holds(kind, results[i].For, results[i].Against); i--) n++;
            runs[kind] = n;
        }
        return runs;
    }

    /// <summary>The longest run of a kind anywhere in these results, and the index of the match it ended on.</summary>
    public static (int Length, int Last) Longest(IReadOnlyList<(int For, int Against)> results, RunKind kind)
    {
        var (best, last, n) = (0, -1, 0);
        for (var i = 0; i < results.Count; i++)
        {
            n = Holds(kind, results[i].For, results[i].Against) ? n + 1 : 0;
            if (n > best) (best, last) = (n, i);
        }
        return (best, last);
    }

    /// <summary>Whether one result keeps a run of this kind going.</summary>
    public static bool Holds(RunKind kind, int forGoals, int against) => kind switch
    {
        RunKind.Unbeaten => forGoals >= against,
        RunKind.Winning => forGoals > against,
        RunKind.Winless => forGoals <= against,
        RunKind.Losing => forGoals < against,
        RunKind.CleanSheets => against == 0,
        RunKind.NoGoals => forGoals == 0,
        _ => false,
    };

    /// <summary>A run's length from which a match report mentions it.</summary>
    public static int ReportFrom(RunKind kind) => kind switch
    {
        RunKind.Unbeaten => 6, RunKind.Winning => 4, RunKind.Winless => 5,
        RunKind.Losing => 3, RunKind.CleanSheets => 3, RunKind.NoGoals => 3, _ => int.MaxValue,
    };

    /// <summary>The first length that is news, and how many more each milestone after it.</summary>
    static (int First, int Step) Milestones(RunKind kind) => kind switch
    {
        RunKind.Unbeaten => (10, 5), RunKind.Winning => (6, 2), RunKind.Winless => (8, 4),
        RunKind.Losing => (4, 2), RunKind.CleanSheets => (5, 2), RunKind.NoGoals => (4, 2), _ => (int.MaxValue, 1),
    };

    /// <summary>Whether a run reaching this length today is news.</summary>
    public static bool Milestone(RunKind kind, int length)
    {
        var (first, step) = Milestones(kind);
        return length >= first && (length - first) % step == 0;
    }

    /// <summary>Whether a run of this length coming to an end is news: only a long one is.</summary>
    public static bool EndIsNews(RunKind kind, int length) => length >= Milestones(kind).First;

    /// <summary>Whether a run is good news for the side on it.</summary>
    public static bool Good(RunKind kind) => kind is RunKind.Unbeaten or RunKind.Winning or RunKind.CleanSheets;

    /// <summary>A run as a report line says it: "Unbeaten in 8".</summary>
    public static string Line(RunKind kind, int n) => kind switch
    {
        RunKind.Unbeaten => $"Unbeaten in {n}",
        RunKind.Winning => $"{n} wins in a row",
        RunKind.Winless => $"Without a win in {n}",
        RunKind.Losing => $"{n} defeats in a row",
        RunKind.CleanSheets => $"{n} clean sheets in a row",
        RunKind.NoGoals => $"No goal in {n}",
        _ => "",
    };

    /// <summary>A run reaching a milestone, as the news says it.</summary>
    public static string Reached(RunKind kind, string club, int n) => kind switch
    {
        RunKind.Unbeaten => $"{club} are unbeaten in {n} matches.",
        RunKind.Winning => $"{club} have won {n} in a row.",
        RunKind.Winless => $"{club} have gone {n} matches without a win.",
        RunKind.Losing => $"{club} have lost {n} in a row.",
        RunKind.CleanSheets => $"{club} have kept {n} clean sheets in a row.",
        RunKind.NoGoals => $"{club} have not scored in {n} matches.",
        _ => "",
    };

    /// <summary>A long run coming to an end, as the news says it.</summary>
    public static string Ended(RunKind kind, string club, int n, string opponent) => kind switch
    {
        RunKind.Unbeaten => $"{club}'s {n}-match unbeaten run is over: {opponent} beat them.",
        RunKind.Winning => $"{club}'s run of {n} straight wins ended against {opponent}.",
        RunKind.Winless => $"{club} won at last, against {opponent}, after {n} matches without a win.",
        RunKind.Losing => $"{club} stopped the rot against {opponent} after {n} straight defeats.",
        RunKind.CleanSheets => $"{opponent} were the first to score against {club} in {n} matches.",
        RunKind.NoGoals => $"{club} scored at last, against {opponent}, after {n} matches without a goal.",
        _ => "",
    };

    // ---- somebody else's run ----

    /// <summary>
    /// The runs of the world's clubs that make the round-up, and from what length: higher bars than
    /// your own, because the round-up has room for four things a day from everywhere.
    /// </summary>
    static (int First, int Step)? WorldMilestones(RunKind kind) => kind switch
    {
        RunKind.Unbeaten => (15, 5), RunKind.Winning => (8, 2), RunKind.Winless => (10, 5), RunKind.Losing => (6, 2), _ => null,
    };

    /// <summary>Whether another club's run reaching this length is news.</summary>
    public static bool WorldMilestone(RunKind kind, int length) =>
        WorldMilestones(kind) is { } m && length >= m.First && (length - m.First) % m.Step == 0;

    /// <summary>Whether another club's good run coming to an end is news: only a long one is.</summary>
    public static bool WorldEndIsNews(RunKind kind, int length) =>
        Good(kind) && WorldMilestones(kind) is { } m && length >= m.First;

    /// <summary>What a run is worth in the round-up, beside an upset's weight.</summary>
    public static int RunWeight(int length, bool ended, int standing) => (ended ? 40 : 30) + length + standing / 4;

    /// <summary>And a boy scoring on his debut, a little under a hat-trick.</summary>
    public static int DebutGoalWeight(int age, int standing) => 28 + (Youngster - age) * 3 + standing / 5;

    // ---- one man's run ----

    /// <summary>Games in a row with a goal from which a report mentions it.</summary>
    public const int ScoringFrom = 3;

    /// <summary>Whether a scoring run reaching this length is news: five, then every other game.</summary>
    public static bool ScoringMilestone(int games) => games >= 5 && (games - 5) % 2 == 0;

    /// <summary>The games in a row a man has scored in, counted back from his latest, oldest first.</summary>
    public static int ScoringRun(IReadOnlyList<int> goalsPerGame)
    {
        var n = 0;
        for (var i = goalsPerGame.Count - 1; i >= 0 && goalsPerGame[i] > 0; i--) n++;
        return n;
    }

    // ---- firsts ----

    /// <summary>The age to and including which a first start or a first goal is a youngster's.</summary>
    public const int Youngster = 19;

    /// <summary>
    /// The age to and including which a real player is taken never to have played senior football
    /// before the career began. Nothing in the data says who had; a boy of seventeen mostly hadn't.
    /// </summary>
    public const int UnplayedBefore = 17;

    // ---- records ----

    /// <summary>
    /// How long a club must have been playing in the career before a record of its is news when
    /// broken: most of a season. Without it the first weeks break every record there is. Counted in
    /// days rather than matches, so a league of eight is held to the same as a league of twenty.
    /// </summary>
    public const int RecordsAfterDays = 240;

    /// <summary>The least a career-era total must be before passing it is news.</summary>
    public const int TopScorerAtLeast = 10, MostAppsAtLeast = 50;
}
