namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// How a manager has his side play, and what he looks for when he buys. Every club of the world
/// has one, so the leagues are not eleven copies of the same team in three formations: a side set
/// up to counter really does sit deep and break, and the manager who does it signs quick players
/// to break with.
///
/// A style is three things, and they hang together:
/// <list type="bullet">
///   <item>the <see cref="Formation"/> he plays, which is also what his squad needs — a back five
///     needs five defenders, wing play needs wingers (<see cref="Wants"/>);</item>
///   <item>the <see cref="Plan"/> he plays it with, the instructions the match engine reads;</item>
///   <item>what he pays attention to in a player: the abilities in <see cref="Looks"/> and the
///     age he leans towards in <see cref="AgeTilt"/>.</item>
/// </list>
/// </summary>
/// <param name="Name">What the style is called on screen: "Counter-attack".</param>
/// <param name="How">One line saying what it means, for the club screen.</param>
/// <param name="Formation">The shape he sets up in.</param>
/// <param name="Plan">The instructions, as the match engine takes them.</param>
/// <param name="Looks">
/// The abilities he weighs beyond a player's level, each worth <c>Weight</c> level points at an
/// ability of 99 against 50 (see <see cref="Fit"/>).
/// </param>
/// <param name="AgeTilt">
/// Which way he leans on age: negative builds with young players, positive buys men who have done
/// it before. Worth about this many level points at either end of a career.
/// </param>
public sealed record ManagerStyle(string Name, string How, string Formation, TeamPlan Plan,
                                  IReadOnlyList<(Func<PlayerAbilities, int> Of, double Weight)> Looks, double AgeTilt)
{
    /// <summary>How many players of each position the shape asks for, which is what his squad wants to hold.</summary>
    public IReadOnlyDictionary<int, int> Wants => _wants ??= Formations.ByName(Formation).Slots
        .GroupBy(s => s.Position).ToDictionary(g => g.Key, g => g.Count());

    IReadOnlyDictionary<int, int>? _wants;

    /// <summary>
    /// What this player is worth to this manager, in level points above or below his level: what
    /// he is good at that the manager cares about, and whether he is the age the manager buys.
    /// A player whose abilities are unknown is judged on his level and his age alone.
    /// </summary>
    public double Fit(int level, int age, PlayerAbilities? abilities)
    {
        var fit = 0.0;
        if (abilities != null)
            foreach (var (of, weight) in Looks)
                fit += (of(abilities) - 50) / 49.0 * weight;
        // youth and experience, as a slope rather than a cliff: 20 and 34 are the ends of it. A
        // manager who builds with young players has a negative tilt, so a young player (negative
        // years) gains by it and an old one loses
        var years = Math.Clamp((age - 27) / 7.0, -1, 1);
        return fit + years * AgeTilt;
    }
}

/// <summary>The styles themselves, and which club plays which.</summary>
public static class ManagerStyles
{
    static (Func<PlayerAbilities, int>, double)[] Looks(params (Func<PlayerAbilities, int>, double)[] looks) => looks;

    /// <summary>
    /// Eight ways of going about it. They are deliberately few and plain: a manager you never meet
    /// needs to be recognisable from the touchline, not modelled to the last detail.
    /// </summary>
    public static readonly IReadOnlyList<ManagerStyle> All =
    [
        new("Possession", "Keeps the ball, plays out, squeezes the pitch up.", "4-3-3",
            new TeamPlan(Mentality.Balanced, Pressing.High, DefensiveLine.High, Tempo.Slow, TeamWidth.Wide, PassingStyle.Short),
            Looks((a => a.LowPass, 2.0), (a => a.TightPossession, 1.6), (a => a.BallControl, 1.2)), AgeTilt: 0.4),

        new("Gegenpress", "Hunts the ball high up and goes straight at them.", "4-2-3-1",
            new TeamPlan(Mentality.Attacking, Pressing.High, DefensiveLine.High, Tempo.Fast, TeamWidth.Normal, PassingStyle.Short),
            Looks((a => a.Stamina, 2.0), (a => a.Speed, 1.4), (a => a.BallWinning, 1.4)), AgeTilt: -1.2),

        new("Counter-attack", "Sits off, wins it back and breaks at pace.", "4-4-2",
            new TeamPlan(Mentality.Defensive, Pressing.Low, DefensiveLine.Deep, Tempo.Fast, TeamWidth.Narrow, PassingStyle.Direct, Counter: true),
            Looks((a => a.Speed, 2.2), (a => a.Acceleration, 1.6), (a => a.DefensiveAwareness, 0.8)), AgeTilt: 0.6),

        new("Low block", "Five at the back, two banks, nothing given away.", "5-3-2",
            new TeamPlan(Mentality.Defensive, Pressing.Standard, DefensiveLine.Deep, Tempo.Slow, TeamWidth.Narrow, PassingStyle.Mixed),
            Looks((a => a.DefensiveAwareness, 2.2), (a => a.PhysicalContact, 1.4), (a => a.Heading, 1.2)), AgeTilt: 1.2),

        new("Direct", "Forward early, second balls, two up top.", "4-4-2",
            new TeamPlan(Mentality.Balanced, Pressing.Standard, DefensiveLine.Normal, Tempo.Fast, TeamWidth.Wide, PassingStyle.Direct),
            Looks((a => a.Heading, 1.8), (a => a.KickingPower, 1.4), (a => a.PhysicalContact, 1.4)), AgeTilt: 0.4),

        new("Wing play", "Width, crosses, and a man in the middle to meet them.", "4-2-3-1",
            new TeamPlan(Mentality.Attacking, Pressing.Standard, DefensiveLine.Normal, Tempo.Normal, TeamWidth.Wide, PassingStyle.Mixed),
            Looks((a => a.Speed, 1.6), (a => a.Curl, 1.4), (a => a.Dribbling, 1.6)), AgeTilt: -0.4),

        new("Youth project", "Builds a young side and lets it grow up together.", "4-3-3",
            new TeamPlan(Mentality.Balanced, Pressing.High, DefensiveLine.Normal, Tempo.Normal, TeamWidth.Normal, PassingStyle.Mixed),
            Looks((a => a.Speed, 1.0), (a => a.Stamina, 1.0), (a => a.BallControl, 1.0)), AgeTilt: -2.6),

        new("Pragmatist", "Takes the game as it comes and picks his best eleven.", "4-1-2-1-2",
            new TeamPlan(Mentality.Balanced, Pressing.Standard, DefensiveLine.Normal, Tempo.Normal, TeamWidth.Normal, PassingStyle.Mixed),
            Looks((a => a.Balance, 0.8), (a => a.Stamina, 0.8)), AgeTilt: 0.0),
    ];

    /// <summary>
    /// The style a club's manager has, drawn from the career's seed so it is the same manager every
    /// time the club is looked at, in that career. He is not stored anywhere: a club and a career
    /// are enough to say who he is, which is why every club of the world can have one.
    /// </summary>
    public static ManagerStyle Of(int seed, long clubId) => All[(int)(Seeded.Rng(seed, 12, clubId).Next(All.Count * 97) % All.Count)];
}
