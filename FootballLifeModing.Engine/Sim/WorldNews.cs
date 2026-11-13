namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What is worth telling you about somebody else's match (docs/world-news.md).
///
/// <para>
/// Every league in the world plays a full season and every match of it is played by the real
/// engine, and none of it ever reached you. You could manage ten years in Ukraine without once
/// hearing that the European champions had been knocked out by a third-division side.
/// </para>
///
/// <para>
/// The hard part is not finding things, it is <b>not</b> telling you about them. Twelve thousand
/// clubs play on a Saturday; a feed of everything is a feed of nothing. So a result has to clear
/// two bars at once — it has to be remarkable <em>and</em> it has to involve somebody you would
/// have heard of — and the second bar is lower in your own country, because that is where you
/// work.
/// </para>
/// </summary>
public static class WorldNews
{
    /// <summary>A club anybody in football has heard of, on the 0–100 the manager market ranks clubs on.</summary>
    public const int Famous = 62;

    /// <summary>And the bar in your own country, where a club two divisions down is still news to you.</summary>
    public const int AtHome = 28;

    /// <summary>How far apart two sides have to be before beating one is an upset.</summary>
    public const int Upset = 18;

    /// <summary>The margin that makes a scoreline worth repeating.</summary>
    public const int Thrashing = 4;

    /// <summary>Goals in one match that make it one man's afternoon.</summary>
    public const int ManyGoals = 3;

    /// <summary>And the same for making them for somebody else.</summary>
    public const int ManyAssists = 3;

    /// <summary>The most items one day's news will carry. A feed nobody finishes is a feed nobody reads.</summary>
    public const int MostInADay = 4;

    /// <summary>
    /// And how many of those may be one-man hauls. Without a cap the whole round-up is four men
    /// who scored four, because somebody somewhere does that every single week.
    /// </summary>
    public const int MostHauls = 2;

    /// <summary>Whether a match is worth looking at at all, before anything about the result is known.</summary>
    public static bool WorthWatching(int home, int away, bool yourCountry) =>
        Math.Max(home, away) >= (yourCountry ? AtHome : Famous);

    /// <summary>
    /// How big a story a result is, or 0 for none. Everything is ranked on this and only the best
    /// few of a day survive, so a quiet Tuesday says nothing and a Saturday says four things.
    /// </summary>
    /// <param name="winner">The winning side's standing.</param>
    /// <param name="loser">The losing side's standing.</param>
    /// <param name="margin">How many goals in it.</param>
    /// <param name="cup">A cup tie, where an upset is the whole point of the competition.</param>
    public static int Weight(int winner, int loser, int margin, bool cup)
    {
        var gap = loser - winner;
        var story = 0;
        // A side beating one well above it. This is the result people remember, and it has to
        // outrank a four-goal haul in a one-sided game: left level with them, a day's news was
        // four men scoring four against relegation sides and not one shock anywhere.
        if (gap >= Upset) story += gap * (cup ? 6 : 4);
        // and a scoreline that does not belong to the two names either side of it
        if (margin >= Thrashing) story += (margin - Thrashing + 1) * 10;
        return story == 0 ? 0 : story + Math.Max(winner, loser) / 4;
    }

    /// <summary>
    /// What one man's afternoon is worth. Deliberately below an upset: a hat-trick is a good line
    /// in a round-up, not the thing you would have heard about.
    /// </summary>
    public static int HaulWeight(int goals, int assists, int standing) =>
        (goals >= 5 ? 60 : goals >= 4 ? 45 : goals >= ManyGoals ? 30 : 25) + standing / 5;

    /// <param name="turn">
    /// The match id, so four shocks on one afternoon are not four copies of the same sentence.
    /// A round-up that says "on paper X were far the better side" four times reads like a
    /// template, which is exactly what it is.
    /// </param>
    public static string Result(string winner, string loser, int winnerGoals, int loserGoals, bool winnerHome,
                                int gap, int margin, bool cup, long turn = 0)
    {
        var score = winnerHome ? $"{winner} {winnerGoals}–{loserGoals} {loser}" : $"{loser} {loserGoals}–{winnerGoals} {winner}";
        if (gap >= Upset && margin >= Thrashing)
            return $"{score} — and {loser} are not supposed to lose like that{(cup ? ", let alone in a cup tie" : "")}.";
        if (gap >= Upset)
            return cup
                ? $"{score}: {loser} are out, and to a side they would not have expected to meet."
                : $"{score}. " + Shocks[(int)(Math.Abs(turn) % Shocks.Length)]
                      .Replace("{loser}", loser, StringComparison.Ordinal)
                      .Replace("{winner}", winner, StringComparison.Ordinal);
        return $"{score}. " + Scorelines[(int)(Math.Abs(turn) % Scorelines.Length)];
    }

    static readonly string[] Shocks =
    [
        "On paper {loser} were far the better side.",
        "Nobody had {winner} down for that.",
        "{loser} will not want to see that one again.",
        "{winner} were not given a prayer beforehand.",
        "A result {loser} will be asked about all week.",
    ];

    static readonly string[] Scorelines =
    [
        "One of the scorelines of the weekend.",
        "Not a scoreline anybody saw coming.",
        "That will take some explaining.",
    ];

    public static string Haul(string player, string club, int goals, string opponent, int forGoals, int againstGoals) =>
        goals >= 4
            ? $"{player} scored {Words(goals)} for {club} in their {forGoals}–{againstGoals} against {opponent}."
            : $"{player} helped himself to a hat-trick as {club} beat {opponent} {forGoals}–{againstGoals}.";

    public static string Made(string player, string club, int assists, string opponent) =>
        $"{player} made {Words(assists)} of {club}'s goals against {opponent}.";

    static string Words(int n) => n switch
    {
        3 => "three", 4 => "four", 5 => "five", 6 => "six",
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
