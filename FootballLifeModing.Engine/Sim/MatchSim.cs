namespace FootballLifeModing.Engine.Sim;

public sealed record SimGoal(int Minute, bool Home, long? Scorer, long? Assist);

/// <summary>
/// The rest of a player's match: what he did with the ball and without it. The engine has always
/// counted these — they are what his rating is made of — and has always thrown them away
/// (docs/match-detail.md). They are kept only for the club you manage.
/// <para>
/// They count what happens in the <b>moves the engine plays out</b>, not every touch of the ball:
/// a full back's 85 passes over twenty matches is the build-up it simulated, not his real pass
/// count. The ratios are the honest part — accuracy, duels, dribbles got away with.
/// </para>
/// </summary>
/// <param name="PassesDone">Of <paramref name="Passes"/>, how many found a team-mate.</param>
/// <param name="KeyPasses">Passes that made a chance for somebody else.</param>
/// <param name="DribblesDone">Of <paramref name="Dribbles"/>, how many he got away from.</param>
/// <param name="DuelsLost">Times he was beaten, on the ball or off it.</param>
public sealed record SimDetail(int Shots, int Passes, int PassesDone, int KeyPasses, int Dribbles, int DribblesDone,
                               int Tackles, int DuelsLost, int Saves);

/// <summary>One player's match: when he was on, what he did, and his rating (3–10).</summary>
/// <param name="InjuryDays">How long he's out, if he was injured; 0 if not.</param>
/// <param name="Detail">Everything else he did. Always worked out; stored only for your own club.</param>
public sealed record SimPlayer(long PlayerId, bool Home, int Position, bool Started, int MinuteOn, int MinuteOff,
                               int Goals, int Assists, int Yellow, int Red, int InjuryDays, double Rating,
                               SimDetail? Detail = null)
{
    public int Minutes => Math.Max(0, MinuteOff - MinuteOn);
}

/// <param name="Kind">yellow, red, injury, or sub (PlayerId comes on for OtherId).</param>
public sealed record SimEvent(int Minute, string Kind, bool Home, long PlayerId, long? OtherId = null);

/// <summary>
/// A match as the career stores it, whoever played it: the sim, or FL26 (with the detail the
/// Sider module sends, or the sim's to fit the score). The same shape as the FL26 result file.
/// </summary>
/// <param name="HomePens">The shoot-out, when the tie came to one; 0–0 when it didn't.</param>
public sealed record SimResult(int HomeGoals, int AwayGoals, IReadOnlyList<SimGoal> Goals, IReadOnlyList<SimPlayer> Players,
                               IReadOnlyList<SimEvent> Events, MatchStats? Stats = null, int HomePens = 0, int AwayPens = 0)
{
    /// <summary>Who won it: the score, or, level, the shoot-out. Null when nothing separates them.</summary>
    public bool? Winner => HomeGoals != AwayGoals ? HomeGoals > AwayGoals
        : HomePens != AwayPens ? HomePens > AwayPens : null;
}

/// <summary>A side for a match: the XI, who is on the bench, and the manager's instructions.</summary>
public sealed record Side(Lineup Lineup, IReadOnlyList<SquadPlayer> Bench, TeamPlan Plan)
{
    public Side(Lineup lineup, IReadOnlyList<SquadPlayer> bench) : this(lineup, bench, TeamPlan.Default) { }

    /// <summary>Who the manager named for the armband and the set pieces; whoever is left out is picked on the pitch.</summary>
    public SetPieces Named { get; init; } = SetPieces.Auto;

    /// <summary>How well the side knows the shape it plays, 0–1 (CareerGame.Drill): 1 is drilled.</summary>
    public double Drill { get; init; } = 1;
}

/// <summary>
/// The captain and the set-piece takers a manager named. A man named takes it while he is on the
/// pitch; off it, or when nobody was named, the best on the pitch for the job does.
/// </summary>
public sealed record SetPieces(long? Captain = null, long? Penalties = null, long? FreeKicks = null, long? Corners = null)
{
    public static readonly SetPieces Auto = new();
}

/// <summary>
/// Playing a whole match in one go, for the matches you don't watch. The match itself is
/// <see cref="MatchEngine"/>; this only sets it going and collects the result.
/// </summary>
public static class MatchSim
{
    public const int MaxSubs = MatchEngine.MaxSubs;

    /// <param name="score">The score when it's known (a match played in FL26); the chances are then fitted to it.</param>
    /// <param name="rules">
    /// What a level match does here. A league match is over at ninety minutes; a tie that has to
    /// have a winner today plays extra time and, if that leaves it level, a shoot-out.
    /// </param>
    /// <param name="neutral">A final at a neutral ground, where the home side has no crowd behind it.</param>
    /// <param name="crowd">How much of the home edge the crowd gives: 1 but at your own ground (Fans.HomeCrowd).</param>
    public static SimResult Play(Side home, Side away, Random rng, (int Home, int Away)? score = null, TieRules? rules = null, bool neutral = false,
                                 double crowd = 1)
    {
        var players = PlayersOf(home, away);
        var state = MatchEngine.Start(0, home, away);
        state.Neutral = neutral;
        state.Crowd = crowd;
        MatchEngine.Play(state, MatchEngine.FullTime, players, _ => rng);
        if (score is { } s) MatchEngine.ForceScore(state, s.Home, s.Away, players, rng);
        Decide(state, players, rng, rules, score != null);
        return MatchEngine.Result(state, players, rng);
    }

    /// <summary>
    /// A tie that was level when its matches were over and still has to be settled: what is left
    /// of it is played, half an hour of extra time and, if that settles nothing, a shoot-out, or
    /// only the shoot-out. The result holds just that part: the goals of extra time (minutes
    /// 91–120) and the kicks.
    /// </summary>
    public static SimResult Settle(Side home, Side away, Random rng, bool extraTime)
    {
        var players = PlayersOf(home, away);
        var state = MatchEngine.Start(0, home, away);
        state.Minute = MatchEngine.FullTime;
        state.Clock = MatchEngine.FullTime * 60;
        state.SecondHalf = true;
        if (extraTime)
        {
            MatchEngine.GoToExtraTime(state);
            MatchEngine.Play(state, MatchEngine.ExtraTimeEnd, players, _ => rng);
        }
        if (state.HomeGoals == state.AwayGoals) MatchEngine.Shootout(state, players, rng);
        return MatchEngine.Result(state, players, rng);
    }

    internal static Dictionary<long, SquadPlayer> PlayersOf(Side home, Side away) =>
        home.Lineup.Filled.Select(x => x.Player).Concat(home.Bench)
            .Concat(away.Lineup.Filled.Select(x => x.Player)).Concat(away.Bench)
            .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());

    /// <summary>
    /// A match that can't be left level: extra time, then penalties. A score played in FL26 is
    /// the score after extra time, so only the shoot-out is left to take.
    /// </summary>
    public static void Decide(MatchState state, IReadOnlyDictionary<long, SquadPlayer> players, Random rng, TieRules? rules, bool scoreKnown = false)
    {
        if (rules is not { Decides: true }) return;
        if (rules.ExtraTime && !scoreKnown && rules.Level(state.HomeGoals, state.AwayGoals))
        {
            MatchEngine.GoToExtraTime(state);
            MatchEngine.Play(state, MatchEngine.ExtraTimeEnd, players, _ => rng);
        }
        if (rules.Penalties && rules.Level(state.HomeGoals, state.AwayGoals)) MatchEngine.Shootout(state, players, rng);
    }

    /// <summary>
    /// What a match takes out of him: a full 90 costs about a quarter of his fitness, less with
    /// good stamina. It comes back day by day (<see cref="Recovery"/>).
    /// </summary>
    public static double Drain(int minutes, int stamina) => minutes / 90.0 * Math.Clamp(30 - (stamina - 60) * 0.25, 15, 35);

    public const double Recovery = 8;
    public const int YellowsForBan = 5;

    /// <summary>His form after a match: mostly what it was, a quarter his rating.</summary>
    public static double NextForm(double form, double rating) => Math.Round(0.75 * form + 0.25 * rating, 2);
}
