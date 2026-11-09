namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What happens when a match is level when the football is over. A league match is simply drawn;
/// a knockout tie that has to have a winner today plays extra time, and then penalties. Which of
/// them a match gets comes from the competition (a cup round's "if level" rule, a European
/// knockout stage), not from the match itself.
/// </summary>
/// <param name="Minutes">How long it can last: 90, or 120 when extra time is played.</param>
/// <param name="ExtraTime">Whether a level match plays another half an hour.</param>
/// <param name="Penalties">Whether a shoot-out settles it when it's still level at the end.</param>
/// <param name="Carry">
/// What the tie already stands at, from the home side's view: the goals it is ahead by over the
/// first leg (negative when it is behind). 0 for a one-off match and for a first leg.
/// </param>
public sealed record TieRules(int Minutes, bool ExtraTime, bool Penalties, int Carry = 0)
{
    /// <summary>A league match, a group match, or a first leg: a draw is a draw.</summary>
    public static readonly TieRules Draw = new(MatchEngine.FullTime, false, false);

    /// <summary>The usual knockout: extra time, then a shoot-out.</summary>
    public static readonly TieRules ExtraTimeThenPenalties = new(MatchEngine.ExtraTimeEnd, true, true);

    /// <summary>Straight to penalties, as some cups do (and as a replayed tie never needs).</summary>
    public static readonly TieRules StraightToPenalties = new(MatchEngine.FullTime, false, true);

    /// <summary>Whether this match must end with a winner.</summary>
    public bool Decides => ExtraTime || Penalties;

    /// <summary>Whether the tie is level with this score, the first leg counted in.</summary>
    public bool Level(int homeGoals, int awayGoals) => homeGoals + Carry == awayGoals;
}
