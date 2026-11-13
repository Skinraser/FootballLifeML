namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// How much your people could tell you about the other side (docs/opposition.md). The same
/// reasoning as a player's level: what you are shown depends on who you employ to find out.
/// </summary>
public enum Depth
{
    /// <summary>The table and the results. Anybody can read a league table.</summary>
    Thin,

    /// <summary>And the shape they play, and the men who hurt you.</summary>
    Fair,

    /// <summary>And their instructions, what the chances have really been worth, and where the goals come from.</summary>
    Full,
}

/// <summary>
/// Reading the other side (docs/opposition.md).
///
/// <para>
/// Every match in the world is played by the real engine and leaves possession, shots, corners,
/// fouls and expected goals behind it, and every player's part in it. Almost none of that was
/// ever read back: you walked into a match knowing the other club's name and its position, which
/// is what a newspaper tells you.
/// </para>
///
/// <para>
/// Nothing here invents anything. Every number in a report is one the world actually produced,
/// and every sentence is drawn from those numbers — which is why the report can be about the
/// opposition's season rather than about its star rating.
/// </para>
/// </summary>
public static class Opposition
{
    /// <summary>What your scouting department is worth decides how much of this you get.</summary>
    public static Depth DepthOf(int scouting) => scouting >= 65 ? Depth.Full : scouting >= 30 ? Depth.Fair : Depth.Thin;

    public static string Says(Depth depth) => depth switch
    {
        Depth.Full => "Your scouts have been to watch them",
        Depth.Fair => "Your scouts know roughly what they do",
        _ => "Nobody has been to watch them",
    };

    // ---- their instructions, in the words a report would use ----

    public static string Read(TeamPlan p) => string.Join(", ", Phrases(p));

    static IEnumerable<string> Phrases(TeamPlan p)
    {
        yield return p.Mentality switch
        {
            Mentality.VeryAttacking => "they throw everybody forward",
            Mentality.Attacking => "they come at you",
            Mentality.Defensive => "they sit back",
            Mentality.VeryDefensive => "they defend in numbers",
            _ => "they are balanced",
        };
        if (p.Pressing == Pressing.High) yield return "they press high";
        if (p.Pressing == Pressing.Low) yield return "they drop off and let you have it";
        if (p.Line == DefensiveLine.High) yield return "the line is high";
        if (p.Line == DefensiveLine.Deep) yield return "the line is deep";
        if (p.Tempo == Tempo.Fast) yield return "they play quickly";
        if (p.Tempo == Tempo.Slow) yield return "they slow it down";
        if (p.Width == TeamWidth.Wide) yield return "they stretch the pitch";
        if (p.Width == TeamWidth.Narrow) yield return "they play narrow";
        if (p.Passing == PassingStyle.Direct) yield return "they go long";
        if (p.Passing == PassingStyle.Short) yield return "they keep it on the floor";
        if (p.Counter) yield return "and they break on you the moment you lose it";
    }

    // ---- what the numbers say ----

    /// <summary>Over this much of the ball a side is one that keeps it.</summary>
    const double KeepsIt = 54, GivesItAway = 46;

    /// <summary>How far goals and expected goals have to part company before it is worth saying.</summary>
    const double Luck = 0.28;

    /// <summary>
    /// The handful of sentences a report is actually for: what the season says about them that
    /// the table does not. Each one is a measured thing — goals against the chances that made
    /// them, who keeps the ball, how they give it away — not a verdict on how good they are.
    /// </summary>
    /// <param name="scored">Goals they have scored per match.</param>
    /// <param name="xgFor">What their chances were worth per match.</param>
    /// <param name="conceded">Goals they have let in per match.</param>
    /// <param name="xgAgainst">What the chances against them were worth per match.</param>
    /// <param name="possession">Their share of the ball, 0–100.</param>
    /// <param name="foulsPerGame">How often they give it away.</param>
    /// <param name="knowsPlan">
    /// Whether your people have got close enough to know how they set up. Without it the verdict
    /// is drawn from the measured numbers alone — otherwise a middling scouting department would
    /// be quoting instructions it was not told, which is the tier above it.
    /// </param>
    public static IReadOnlyList<string> Verdict(TeamPlan plan, double scored, double xgFor, double conceded,
                                                double xgAgainst, double possession, double foulsPerGame, string form,
                                                bool knowsPlan = true)
    {
        var said = new List<string>();

        // the one thing a table cannot tell you: whether the results have been deserved
        if (scored - xgFor > Luck)
            said.Add($"They are scoring more than their chances deserve — {scored:F1} a game from {xgFor:F1} of chances. "
                   + "It is unlikely to hold.");
        else if (xgFor - scored > Luck)
            said.Add($"They are making {xgFor:F1} a game and scoring {scored:F1}. Somebody is missing them, "
                   + "and that can stop being true on any given afternoon.");

        if (conceded - xgAgainst > Luck)
            said.Add($"They have let in {conceded:F1} a game off {xgAgainst:F1} of chances: they are being punished for "
                   + "what they give up.");
        else if (xgAgainst - conceded > Luck)
            said.Add($"They give up {xgAgainst:F1} of chances a game and concede {conceded:F1}. Their keeper has been "
                   + "keeping them in it.");

        if (possession >= KeepsIt)
            said.Add($"They will have the ball — {possession:F0}% of it so far. Decide now whether you want it.");
        else if (possession <= GivesItAway)
            said.Add($"They do not want the ball: {possession:F0}% of it, and they are happy with that.");

        if (knowsPlan)
        {
            if (plan.Counter && possession <= KeepsIt)
                said.Add("Everything they have is in the first six seconds after they win it back.");
            if (plan.Line == DefensiveLine.High)
                said.Add("The line is high, so there is room in behind it for anybody quick.");
            if (plan.Pressing == Pressing.High)
                said.Add("They press, which means your defenders will be asked questions on the ball.");
        }
        if (foulsPerGame >= 14)
            said.Add($"They foul: {foulsPerGame:F0} a game. There will be set pieces.");

        if (form.StartsWith("WWW", StringComparison.OrdinalIgnoreCase))
            said.Add("And they are on a run, which is its own problem.");
        else if (form.StartsWith("LLL", StringComparison.OrdinalIgnoreCase))
            said.Add("And they have lost three in a row, which will have been said to them all week.");

        return said;
    }
}
