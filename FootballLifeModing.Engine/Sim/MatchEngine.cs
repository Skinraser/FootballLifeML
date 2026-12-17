namespace FootballLifeModing.Engine.Sim;

/// <summary>What a team did over a match.</summary>
public sealed class Tally
{
    /// <summary>Minutes with the ball (the ball in play only).</summary>
    public double PossessionMinutes { get; set; }
    public int Shots { get; set; }
    public int OnTarget { get; set; }
    public int Corners { get; set; }
    public int Fouls { get; set; }
    public double Xg { get; set; }
}

public sealed record MatchStats(double HomePossession, int HomeShots, int AwayShots, int HomeOnTarget, int AwayOnTarget,
                                int HomeCorners, int AwayCorners, int HomeFouls, int AwayFouls, double HomeXg, double AwayXg);

/// <summary>One player's match while it's still going on.</summary>
public sealed class LiveLine
{
    public long PlayerId { get; set; }
    public bool Home { get; set; }
    public int Position { get; set; }
    public bool Started { get; set; }
    public int MinuteOn { get; set; }
    public int MinuteOff { get; set; } = 90;
    public bool OnPitch { get; set; } = true;
    /// <summary>Off injured and already replaced, so his place isn't filled twice.</summary>
    public bool Replaced { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int Yellow { get; set; }
    public int Red { get; set; }
    public int InjuryDays { get; set; }
    /// <summary>His fitness now, and what it was when he came on: the difference is how tired he is.</summary>
    public double Fitness { get; set; } = 100;
    public double FitnessOn { get; set; } = 100;
    public int Shots { get; set; }
    // what he did with the ball and without it, for his rating
    public int Passes { get; set; }
    public int PassesDone { get; set; }
    public int KeyPasses { get; set; }
    public int Dribbles { get; set; }
    public int DribblesDone { get; set; }
    public int Tackles { get; set; }
    public int DuelsLost { get; set; }
    public int Saves { get; set; }
}

/// <summary>A shot: what it was worth, who had it, and whether it went in.</summary>
public sealed class Chance
{
    public int Minute { get; set; }
    public bool Home { get; set; }
    /// <summary>Its expected goals: what a shot like it is worth, whoever takes it.</summary>
    public double Quality { get; set; }
    public long? Scorer { get; set; }
    public long? Assist { get; set; }
    public bool Goal { get; set; }
    public bool OnTarget { get; set; }
    /// <summary>open, through, cross, header, cutback, long, corner, free-kick, penalty, rebound, counter.</summary>
    public string Kind { get; set; } = "open";
}

/// <summary>A line of commentary, as the match-day screen reads it out.</summary>
public sealed record FeedItem(int Minute, string Kind, bool? Home, string Text);

/// <summary>
/// A match as it stands: the clock, who has the ball and where, who is on the pitch, what has
/// happened. It's small enough to store as JSON between calls, because the players themselves
/// are looked up again each time.
/// </summary>
public sealed class MatchState
{
    public long FixtureId { get; set; }
    /// <summary>A final at a neutral ground: neither side has the home crowd.</summary>
    public bool Neutral { get; set; }
    /// <summary>
    /// How much of the home edge the crowd gives, as a multiple of the ordinary one: 1 everywhere
    /// but your own ground, where the people in it are counted (docs/fans.md, Fans.HomeCrowd).
    /// </summary>
    public double Crowd { get; set; } = 1;
    /// <summary>Whole minutes played.</summary>
    public int Minute { get; set; }
    /// <summary>The match clock in seconds.</summary>
    public int Clock { get; set; }
    public bool SecondHalf { get; set; }
    /// <summary>How long this match lasts: 90, or 120 once a level tie has gone to extra time.</summary>
    public int Minutes { get; set; } = MatchEngine.FullTime;
    /// <summary>The shoot-out, if it came to one: how many kicks each side put away.</summary>
    public int HomePens { get; set; }
    public int AwayPens { get; set; }
    public bool Shootout { get; set; }
    /// <summary>Which side has the ball, how far up the pitch (0 own third … 3 the other box), and how play restarts.</summary>
    public bool BallHome { get; set; } = true;
    public int Zone { get; set; } = 1;
    public string Restart { get; set; } = MatchEngine.Kickoff;
    public TeamPlan HomePlan { get; set; } = TeamPlan.Default;
    public TeamPlan AwayPlan { get; set; } = TeamPlan.Default;
    /// <summary>The captain and set-piece takers each manager named (Side.Named).</summary>
    public SetPieces HomeNamed { get; set; } = SetPieces.Auto;
    public SetPieces AwayNamed { get; set; } = SetPieces.Auto;
    /// <summary>How well each side knows the shape it plays, 0–1 (Side.Drill).</summary>
    public double HomeDrill { get; set; } = 1;
    public double AwayDrill { get; set; } = 1;
    public List<LiveLine> Lines { get; set; } = [];
    public List<long> HomeBench { get; set; } = [];
    public List<long> AwayBench { get; set; } = [];
    public int HomeSubs { get; set; }
    public int AwaySubs { get; set; }
    public List<Chance> Chances { get; set; } = [];
    public List<SimEvent> Events { get; set; } = [];
    public List<FeedItem> Feed { get; set; } = [];
    public Tally HomeTally { get; set; } = new();
    public Tally AwayTally { get; set; } = new();

    public int HomeGoals => Chances.Count(c => c.Home && c.Goal);
    public int AwayGoals => Chances.Count(c => !c.Home && c.Goal);
    public IEnumerable<LiveLine> OnPitch(bool home) => Lines.Where(l => l.Home == home && l.OnPitch);
}

/// <summary>
/// The match, played as possessions on a running clock. The side with the ball tries to move it
/// up the pitch, from its own third to the other box, one action at a time: a short pass, a pass
/// forward, a run with the ball, a long ball, a cross, a through ball, a shot. Every action is a
/// duel between two players, the one on the ball (or the one it's meant for) and the opponent
/// who meets him there, and its chance of coming off comes from the abilities that matter for it
/// on both sides, how tired they are, and the two managers' instructions. A lost duel is a
/// turnover, a foul or the ball out of play. A shot is worth what such a chance is usually worth
/// (its xG); the shooter's finishing and the keeper decide whether it goes in.
/// </summary>
public static class MatchEngine
{
    public const int FullTime = 90;
    public const int HalfTime = 45;
    public const int MaxSubs = 5;

    // how play restarts
    public const string Kickoff = "kickoff", Open = "open", Counter = "counter", GoalKick = "goal-kick", Throw = "throw",
        FreeKick = "free-kick", Corner = "corner", Penalty = "penalty";

    /// <summary>
    /// How much an ability point is worth in a duel, on the log-odds scale, for a small gap. It is
    /// set against how often the stronger side of a league wins (docs/match-engine.md): three
    /// levels better at home is about two matches in three.
    /// </summary>
    internal static double Skill = 0.08;

    /// <summary>
    /// Where a duel's ability gap stops counting in full: the gap is read as
    /// <c>DuelCap · tanh(gap / DuelCap)</c>, so an edge of a few points counts nearly in full and
    /// only a mismatch of fifteen or twenty is held back. A far better player still loses the ball
    /// now and then, and a Premier League side at a non-league one wins 3–0 rather than 7–0.
    /// <para>
    /// It was 4, which held every gap to the worth of about four points: a winger twenty points
    /// quicker than his full-back beat him barely more often than one five points quicker, so the
    /// stars of the best sides counted for little and a league's strongest squad won the title only
    /// now and then. Real Madrid's eleven was three levels better than mid-table Betis's and won
    /// 63% of those matches at home; it is 80% now.
    /// </para>
    /// </summary>
    internal static double DuelCap = 10;

    /// <summary>
    /// A shift every duel takes against the side with the ball, the same for every side and every
    /// level: how hard it is to get anywhere in football. With the gaps counting in full a side that
    /// beats its man creates more than one held back used to, and real squads were having 31
    /// shots a match between them rather than the 25–27 of a top league; this takes the game back
    /// there without favouring anybody.
    /// </summary>
    internal static double Difficulty = 0.15;
    const double HomeEdge = 0.07;
    /// <summary>Fouls per duel the defender takes on, before aggression and pressing.</summary>
    const double FoulPerDuel = 0.18;
    const double YellowPerFoul = 0.155, StraightRed = 0.0015;

    /// <summary>
    /// A captain with the Captaincy skill on the pitch: his side's tiredness weighs a tenth less
    /// and its fouls are a tenth less rash. Small on purpose: an armband is not a player.
    /// </summary>
    internal const double SteadyTiring = 0.9, SteadyTemper = 0.9;

    /// <summary>What the Penalty Specialist skill adds to a man's finishing from the spot.</summary>
    internal const double SpecialistBonus = 6;

    /// <summary>
    /// What a shape the side does not know costs each of its defenders and midfielders, in levels,
    /// at no familiarity at all (Side.Drill); in proportion above that.
    /// </summary>
    internal const double Unlearned = 4;

    /// <summary>
    /// The computer's substitutions (AutoSubs): the chance of a change at half-time, and a minute's
    /// chance from the 55th, which grows as the tiredest man's fitness falls under <see cref="SubFrom"/>.
    /// </summary>
    internal const double HalfTimeChange = 0.10, SubBase = 0.04, SubPerPoint = 0.004, SubFrom = 62;

    /// <summary>The places a shape is learned in: the back line and the midfield, not the keeper and the forwards.</summary>
    static bool Learning(int position) => position is Positions.CB or Positions.LB or Positions.RB or Positions.DMF or Positions.CMF
        or Positions.LMF or Positions.RMF or Positions.AMF;

    public static MatchState Start(long fixtureId, Side home, Side away)
    {
        var s = new MatchState
        {
            FixtureId = fixtureId, HomePlan = home.Plan, AwayPlan = away.Plan,
            HomeNamed = home.Named, AwayNamed = away.Named, HomeDrill = Math.Clamp(home.Drill, 0, 1), AwayDrill = Math.Clamp(away.Drill, 0, 1),
        };
        foreach (var (side, isHome) in new[] { (home, true), (away, false) })
        {
            foreach (var (player, slot) in side.Lineup.Filled)
                s.Lines.Add(new LiveLine
                {
                    PlayerId = player.Id, Home = isHome, Position = slot.Position, Started = true, MinuteOn = 0,
                    Fitness = player.Fitness, FitnessOn = player.Fitness,
                });
            var bench = side.Bench.Select(b => b.Id).ToList();
            if (isHome) s.HomeBench = bench; else s.AwayBench = bench;
        }
        s.Feed.Add(new FeedItem(0, "kickoff", null, "Kick-off."));
        return s;
    }

    /// <summary>
    /// Plays up to <paramref name="toMinute"/>. <paramref name="rngFor"/> gives each minute its
    /// own randomness (a possession uses the minute it starts in), so a match played in pieces
    /// comes out the same as one played at once.
    /// </summary>
    /// <param name="autoSubsHome">Whether the computer manages the home side (substitutions, and holding a lead or chasing a game).</param>
    public static void Play(MatchState s, int toMinute, IReadOnlyDictionary<long, SquadPlayer> players, Func<int, Random> rngFor,
                            bool autoSubsHome = true, bool autoSubsAway = true)
    {
        var limit = Math.Min(toMinute, s.Minutes);
        var cache = (Minute: -1, Rng: (Random?)null);
        Random Rng(int minute)
        {
            if (cache.Minute != minute) cache = (minute, rngFor(minute));
            return cache.Rng!;
        }
        var m = new Match(s, players, autoSubsHome, autoSubsAway);
        while (true)
        {
            // everything that happens once a minute, for each minute the clock has passed
            while (s.Minute < limit && s.Minute < s.Clock / 60)
            {
                var minute = s.Minute + 1;
                m.EndOfMinute(minute, Rng(minute));
                s.Minute = minute;
                if (minute == HalfTime) s.Feed.Add(new FeedItem(minute, "half", null, $"Half-time: {s.HomeGoals}–{s.AwayGoals}."));
            }
            if (s.Clock >= limit * 60) break;
            var before = s.Clock;
            m.Possession(Rng(s.Clock / 60 + 1));
            // a possession that takes no time at all would leave the clock where it was for ever;
            // whatever the reason, the match goes on rather than hanging
            if (s.Clock == before) m.Idle();
        }
        if (s.Minute >= FullTime && s.Feed.All(f => f.Kind != "full"))
            s.Feed.Add(new FeedItem(FullTime, "full", null, $"Ninety minutes: {s.HomeGoals}–{s.AwayGoals}."));
        if (s.Minute >= s.Minutes && s.Minutes > FullTime && s.Feed.All(f => f.Kind != "aet"))
            s.Feed.Add(new FeedItem(s.Minutes, "aet", null, $"After extra time: {s.HomeGoals}–{s.AwayGoals}."));
    }

    /// <summary>One match being played: the state, and the players it reads.</summary>
    sealed class Match(MatchState s, IReadOnlyDictionary<long, SquadPlayer> players, bool aiHome, bool aiAway)
    {
        int MinuteNow => Math.Min(s.Minutes, s.Clock / 60 + 1);

        /// <summary>The half ended during this possession: nothing more happens in it, and the kick-off stands.</summary>
        bool _whistle;

        // looked up thousands of times a match, so kept until something changes them: who is on
        // the pitch (until a substitution, a red card or an injury), what each man is worth now
        // (until the next minute's tiredness), and each side's instructions (until the score or the minute changes)
        readonly List<LiveLine>?[] _on = new List<LiveLine>?[2];
        readonly Dictionary<LiveLine, Playing> _now = [];
        readonly TeamPlan?[] _plan = new TeamPlan?[2];
        (int Minute, int Chances) _planKey = (-1, -1);

        List<LiveLine> On(bool home) => _on[home ? 1 : 0] ??= s.Lines.Where(l => l.Home == home && l.OnPitch).ToList();

        void Moved()
        {
            _on[0] = _on[1] = null;
            _now.Clear();
        }

        // ---- the clock ----

        /// <summary>The ball in play for some seconds: the side with it is credited with them.</summary>
        void Run(bool home, double seconds)
        {
            (home ? s.HomeTally : s.AwayTally).PossessionMinutes += seconds / 60;
            Tick(seconds);
        }

        /// <summary>The clock runs (with the ball in play or out of it). The half ends on the whistle.</summary>
        void Tick(double seconds)
        {
            s.Clock += (int)Math.Round(seconds);
            if (!s.SecondHalf && s.Clock >= HalfTime * 60)
            {
                s.Clock = HalfTime * 60;
                s.SecondHalf = true;
                Restart(home: false, zone: 1, Kickoff);
                _whistle = true;
            }
            if (s.Clock >= s.Minutes * 60)
            {
                s.Clock = s.Minutes * 60;
                _whistle = true;
            }
        }

        void Restart(bool home, int zone, string how)
        {
            if (_whistle) return;
            s.BallHome = home;
            s.Zone = zone;
            s.Restart = how;
        }

        /// <summary>The ball goes over to the other side where it was lost: a ball lost high up the pitch is near their goal.</summary>
        /// <summary>A possession that took no time: the clock still moves, so the match can end.</summary>
        public void Idle() => Tick(10);

        void Turnover(bool lostBy, int zone, Random rng, bool countable = true)
        {
            var winner = !lostBy;
            // a ball lost in a side's own third is won high up the pitch, but often still a way from goal
            var their = zone switch { >= 2 => 0, 1 => 1, _ => rng.NextDouble() < 0.45 ? 2 : 1 };
            // where a side wins the ball is how it is set up to win it: a high line and a hard press
            // squeeze the pitch and take it back further up, a deep block takes it back on its own
            // edge of the box. It is what a high line is for, and what sitting deep costs
            var height = WinHeight(Plan(winner));
            if (height != 0 && rng.NextDouble() < Math.Abs(height)) their = Math.Clamp(their + Math.Sign(height), 0, 2);
            var counter = countable && their <= 1 && rng.NextDouble() < CounterChance(winner, lostBy);
            Restart(winner, their, counter ? Counter : Open);
        }

        /// <summary>
        /// How often a side wins the ball a third higher (or lower) than it was lost: the share of
        /// turnovers moved, signed by which way.
        /// </summary>
        static double WinHeight(TeamPlan plan) =>
            plan.Line switch { DefensiveLine.High => 0.18, DefensiveLine.Deep => -0.3, _ => 0 }
            + plan.Pressing switch { Pressing.High => 0.15, Pressing.Low => -0.22, _ => 0 };

        /// <summary>A side breaks quickly more often when it's set up to, and when the other has men forward.</summary>
        double CounterChance(bool side, bool other) =>
            0.09 * (Plan(side).Counter ? 1.15 : 1) * (1 + Math.Max(0, Plan(other).Push) * 0.25) * (Plan(other).Line == DefensiveLine.High ? 1.3 : 1);

        // ---- a possession ----

        public void Possession(Random rng)
        {
            _whistle = false;
            var home = s.BallHome;
            var zone = s.Zone;
            var how = s.Restart;
            s.Restart = Open;
            switch (how)
            {
                case Corner: SetPieceCross(home, corner: true, rng); return;
                case Penalty: PenaltyKick(home, rng); return;
                case FreeKick when zone >= 2: FreeKickNearGoal(home, rng); return;
                case Kickoff: Tick(2); break;
            }

            var counter = how == Counter;
            for (var step = 0; step < 14 && s.Clock < s.Minutes * 60; step++)
            {
                if (zone >= 3)
                {
                    Shot(home, counter ? "counter" : "open", null, null, rng);
                    return;
                }
                var carrier = Carrier(home, zone, rng);
                // nobody of that side is on the pitch to take the ball. The other side simply has
                // it; the clock has to move anyway, or the match never reaches its last minute.
                if (carrier == null)
                {
                    Tick(rng.Next(8, 20));
                    if (!_whistle) Turnover(home, zone, rng, countable: false);
                    return;
                }
                var action = counter ? "break" : ChooseAction(home, zone, carrier, rng);
                counter = false;
                var result = action switch
                {
                    "recycle" => Pass(home, zone, carrier, forward: false, rng),
                    "forward" => Pass(home, zone, carrier, forward: true, rng),
                    "carry" => Carry(home, zone, carrier, rng),
                    "long" => LongBall(home, zone, carrier, rng),
                    "cross" => OpenPlayCross(home, carrier, rng),
                    "through" => ThroughBall(home, carrier, rng),
                    "dribble" => DribbleIntoBox(home, carrier, rng),
                    "break" => Break(home, zone, carrier, rng),
                    _ => LongShot(home, carrier, rng),
                };
                if (result < 0 || _whistle) return; // the possession ended, or the half did
                zone = result;
            }
            // nothing came of it: the ball is lost in the end
            if (s.Clock < s.Minutes * 60) Turnover(home, zone, rng);
        }

        /// <summary>What the man on the ball tries, from where he is and how his side is told to play.</summary>
        string ChooseAction(bool home, int zone, LiveLine carrier, Random rng)
        {
            var plan = Plan(home);
            var p = Now(carrier);
            var push = plan.Push;
            var tempo = plan.Tempo switch { Tempo.Fast => 0.6, Tempo.Slow => 1.5, _ => 1.0 };
            var shortStyle = plan.Passing switch { PassingStyle.Short => 1.25, PassingStyle.Direct => 0.65, _ => 1.0 };
            var direct = plan.Passing switch { PassingStyle.Direct => 1.25, PassingStyle.Short => 0.4, _ => 1.0 };
            var wide = plan.Width switch { TeamWidth.Wide => 1.5, TeamWidth.Narrow => 0.6, _ => 1.0 };
            var forward = 1 + push * 0.15;
            var dribbler = Math.Clamp(1 + (p.Carrying - 70) * 0.03, 0.4, 2.2);
            var wideMan = carrier.Position is Positions.LB or Positions.RB or Positions.LMF or Positions.RMF or Positions.LWF or Positions.RWF;
            (string, double)[] options = zone switch
            {
                0 => [("recycle", 0.55 * tempo * shortStyle), ("forward", 0.32 * forward), ("long", 0.14 * direct), ("carry", 0.06 * dribbler)],
                1 => [("recycle", 0.36 * tempo * shortStyle), ("forward", 0.36 * forward), ("carry", 0.14 * dribbler), ("long", 0.12 * direct)],
                _ => [("recycle", 0.30 * tempo * shortStyle), ("forward", 0.22 * forward), ("through", 0.10 * forward * (wide < 1 ? 1.2 : 1)),
                      ("cross", 0.21 * wide * (wideMan ? 2.0 : 0.5)), ("dribble", 0.18 * forward * dribbler),
                      ("shoot", 0.07 * Math.Clamp(1 + (p.LongShooting - 70) * 0.04, 0.3, 2.5))],
            };
            return Pick(options, rng);
        }

        // ---- the duels ----

        /// <summary>
        /// The chance an action comes off: its own base odds, then the two players' numbers for
        /// it, then the sides: home, being a man down, and the instructions passed in.
        /// </summary>
        double Duel(bool home, double attack, double defend, double baseOdds, double plan = 0)
        {
            var gap = attack - defend;
            var logit = baseOdds - Difficulty + Skill * DuelCap * Math.Tanh(gap / DuelCap) + plan + (s.Neutral ? 0 : (home ? HomeEdge : -HomeEdge * 0.4) * s.Crowd)
                        + 0.22 * (Men(home) - Men(!home))
                        // legs and concentration go in the last half hour, which favours whoever has the ball
                        + 0.16 * Math.Max(0, s.Clock / 60.0 - 60) / 30;
            return 1 / (1 + Math.Exp(-logit));
        }

        int Men(bool home) => Math.Min(11, On(home).Count);

        /// <summary>
        /// How the numbers stand around the other side's box: more men sent forward make it
        /// easier, more men kept back by the other side make it harder; and a side that passes
        /// its way up the pitch arrives a little better placed.
        /// </summary>
        double Final(bool home) => 0.06 * (Plan(home).Push + Plan(!home).Push) + (Plan(home).Passing == PassingStyle.Short ? 0.04 : 0);

        /// <summary>A pass to keep the ball (or to move it a third forward), against whoever presses or marks.</summary>
        int Pass(bool home, int zone, LiveLine carrier, bool forward, Random rng)
        {
            var p = Now(carrier);
            var plan = Plan(home);
            var theirs = Plan(!home);
            var receiver = Receiver(home, forward ? zone + 1 : zone, carrier, rng) ?? carrier;
            var opponent = Defender(!home, forward ? zone + 1 : zone, receiver, rng);
            var press = theirs.Pressing switch { Pressing.High => zone <= 1 ? 0.35 : 0.1, Pressing.Low => -0.2, _ => 0 };
            var style = (plan.Passing == PassingStyle.Short ? 0.07 : 0) + (plan.Tempo == Tempo.Fast ? -0.12 : plan.Tempo == Tempo.Slow ? 0.1 : 0);
            var chance = forward
                ? Duel(home, p.Passing * 0.55 + Now(receiver).Movement * 0.45, opponent == null ? 50 : Now(opponent).Marking, zone >= 2 ? -1.45 : 0.45 - zone * 0.45,
                       style - press * 0.6 + (theirs.Line == DefensiveLine.Deep && zone == 1 ? -0.15 : 0) + (zone >= 1 ? Final(home) : 0))
                : Duel(home, p.Passing, opponent == null ? 50 : Now(opponent).Pressing, 2.65 - zone * 0.15, style - press);
            carrier.Passes++;
            Run(home, (forward ? 6 : 5) * Pace(plan) * (0.7 + rng.NextDouble() * 0.6));
            if (rng.NextDouble() < chance)
            {
                carrier.PassesDone++;
                if (!forward || zone < 2) return forward ? zone + 1 : zone;
                // into the box: the man it was meant for shoots
                carrier.KeyPasses++;
                Shot(home, "open", receiver == carrier ? null : receiver, receiver == carrier ? null : carrier, rng);
                return -1;
            }
            if (opponent != null && Foul(!home, opponent, carrier, zone, rng)) return -1;
            if (opponent != null) opponent.Tackles++;
            var lostAt = forward ? zone + 1 : zone;
            if (rng.NextDouble() < 0.18) Out(home, lostAt, rng);
            else Turnover(home, lostAt, rng);
            return -1;
        }

        /// <summary>Running with the ball into the next third, past the man who comes to meet him.</summary>
        int Carry(bool home, int zone, LiveLine carrier, Random rng)
        {
            var p = Now(carrier);
            var opponent = Defender(!home, zone + 1, carrier, rng);
            var chance = Duel(home, p.Carrying * 0.7 + p.Pace * 0.3, opponent == null ? 50 : Now(opponent).Tackling, 0.3 - zone * 0.4,
                              zone >= 1 ? Final(home) : 0);
            carrier.Dribbles++;
            Run(home, 5 * Pace(Plan(home)) * (0.7 + rng.NextDouble() * 0.6));
            if (rng.NextDouble() < chance)
            {
                carrier.DribblesDone++;
                return zone + 1;
            }
            if (opponent != null && Foul(!home, opponent, carrier, zone, rng)) return -1;
            if (opponent != null) { opponent.Tackles++; carrier.DuelsLost++; }
            Turnover(home, zone, rng);
            return -1;
        }

        /// <summary>A long ball over the midfield: won in the air, or run onto, it skips a third.</summary>
        int LongBall(bool home, int zone, LiveLine carrier, Random rng)
        {
            var p = Now(carrier);
            var target = Receiver(home, 2, carrier, rng) ?? carrier;
            var opponent = Defender(!home, 2, target, rng);
            var t = Now(target);
            var aerial = Math.Max(t.Aerial, t.Pace - 4);
            var line = Plan(!home).Line switch { DefensiveLine.High => 0.2, DefensiveLine.Deep => -0.2, _ => 0 };
            var chance = Duel(home, p.LongPassing * 0.4 + aerial * 0.6, opponent == null ? 50 : Now(opponent).AerialDefending, -0.8, line);
            carrier.Passes++;
            Run(home, 6 * (0.7 + rng.NextDouble() * 0.6));
            if (rng.NextDouble() < chance)
            {
                carrier.PassesDone++;
                return Math.Min(2, zone + 2);
            }
            if (rng.NextDouble() < 0.3) Out(home, 2, rng);
            else Turnover(home, 2, rng);
            return -1;
        }

        /// <summary>A quick break after winning the ball: pace against men caught out of position.</summary>
        int Break(bool home, int zone, LiveLine carrier, Random rng)
        {
            var runner = Receiver(home, 2, carrier, rng) ?? carrier;
            var opponent = Defender(!home, 2, runner, rng);
            var chance = Duel(home, Now(runner).Pace * 0.6 + Now(carrier).Passing * 0.4, opponent == null ? 50 : Now(opponent).Marking, 0.35,
                              Plan(!home).Push * 0.08 + Final(home) * 0.5);
            Run(home, 6);
            if (rng.NextDouble() < chance)
            {
                // half the breaks get all the way through to a shot, the others reach the final third
                if (rng.NextDouble() < 0.24)
                {
                    Shot(home, "counter", runner, carrier, rng);
                    return -1;
                }
                return Math.Max(zone + 1, 2);
            }
            if (opponent != null && Foul(!home, opponent, runner, 2, rng, tactical: true)) return -1;
            Turnover(home, 2, rng);
            return -1;
        }

        /// <summary>A pass in behind the defence: a one-on-one if it comes off, offside or cut out if not.</summary>
        int ThroughBall(bool home, LiveLine carrier, Random rng)
        {
            var runner = Receiver(home, 3, carrier, rng) ?? carrier;
            var opponent = Defender(!home, 3, runner, rng);
            var line = Plan(!home).Line switch { DefensiveLine.High => 0.25, DefensiveLine.Deep => -0.3, _ => 0 };
            var chance = Duel(home, Now(carrier).Passing * 0.5 + Now(runner).Movement * 0.3 + Now(runner).Pace * 0.2,
                              opponent == null ? 50 : Now(opponent).Marking, -2.05, line + Final(home));
            carrier.Passes++;
            Run(home, 4);
            if (rng.NextDouble() < chance)
            {
                carrier.PassesDone++;
                carrier.KeyPasses++;
                Shot(home, "through", runner, carrier, rng);
                return -1;
            }
            // a run mistimed is offside: a free kick, not a turnover in play
            if (rng.NextDouble() < 0.3)
            {
                Tick(20);
                Restart(!home, 0, FreeKick);
                return -1;
            }
            Turnover(home, 2, rng);
            return -1;
        }

        /// <summary>Taking a man on at the edge of the box: in, a foul, or the ball lost.</summary>
        int DribbleIntoBox(bool home, LiveLine carrier, Random rng)
        {
            var p = Now(carrier);
            var opponent = Defender(!home, 3, carrier, rng);
            var chance = Duel(home, p.Carrying, opponent == null ? 50 : Now(opponent).Tackling, -1.25, Final(home));
            carrier.Dribbles++;
            Run(home, 4);
            if (rng.NextDouble() < chance)
            {
                carrier.DribblesDone++;
                // he either shoots himself or squares it to a team-mate
                if (rng.NextDouble() < 0.3)
                {
                    var mate = Receiver(home, 3, carrier, rng);
                    if (mate != null)
                    {
                        carrier.KeyPasses++;
                        Shot(home, "cutback", mate, carrier, rng);
                        return -1;
                    }
                }
                Shot(home, "open", carrier, null, rng);
                return -1;
            }
            if (opponent != null && Foul(!home, opponent, carrier, 3, rng)) return -1;
            if (opponent != null) { opponent.Tackles++; carrier.DuelsLost++; }
            if (rng.NextDouble() < 0.1) { Tick(25); Restart(home, 3, Corner); (home ? s.HomeTally : s.AwayTally).Corners++; return -1; }
            Turnover(home, 3, rng);
            return -1;
        }

        int OpenPlayCross(bool home, LiveLine carrier, Random rng)
        {
            var opponent = Defender(!home, 2, carrier, rng);
            // first the cross has to get past the man in front of him
            // a narrow side gives the flanks away, a wide one covers them; and a side that plays wide
            // has stretched the defence it is crossing against
            var flank = Plan(!home).Width switch { TeamWidth.Narrow => 0.5, TeamWidth.Wide => -0.25, _ => 0 }
                        + (Plan(home).Width == TeamWidth.Wide ? 0.3 : 0);
            var cross = Duel(home, Now(carrier).Crossing, opponent == null ? 50 : Now(opponent).Marking, 0.6, Final(home) + flank);
            carrier.Passes++;
            Run(home, 4);
            if (rng.NextDouble() >= cross)
            {
                if (rng.NextDouble() < 0.25) { Tick(25); Restart(home, 3, Corner); (home ? s.HomeTally : s.AwayTally).Corners++; }
                else Turnover(home, 2, rng);
                return -1;
            }
            carrier.PassesDone++;
            Aerial(home, carrier, Now(carrier).Crossing, setPiece: false, rng);
            return -1;
        }

        /// <summary>A ball into the box: someone has to win it in the air against the defenders and the keeper.</summary>
        void Aerial(bool home, LiveLine? taker, double delivery, bool setPiece, Random rng)
        {
            var target = Pick(On(home), l => Math.Pow(Math.Max(1, Now(l).Aerial - 40) / 30, 2) * (setPiece ? 1 : AttackWeight(l.Position, 3)), rng,
                l => l != taker && l.Position != Positions.GK);
            var marker = Defender(!home, 3, target, rng, aerial: true);
            var keeper = Keeper(!home);
            var defend = (marker == null ? 50 : Now(marker).AerialDefending) * 0.75 + (keeper == null ? 50 : Now(keeper).Claiming) * 0.25;
            var won = target != null && rng.NextDouble() < Duel(home, Now(target).Aerial * 0.7 + delivery * 0.3, defend, setPiece ? -1.65 : -1.5);
            if (won)
            {
                if (taker != null) taker.KeyPasses++;
                Shot(home, setPiece ? "corner" : "header", target, taker, rng);
                return;
            }
            if (marker != null) marker.Tackles++;
            Run(home, 3);
            var r = rng.NextDouble();
            if (r < 0.15) { Tick(25); Restart(home, 3, Corner); (home ? s.HomeTally : s.AwayTally).Corners++; }
            else if (r < 0.42) Restart(home, 2, Open); // the second ball falls to the attackers
            else Turnover(home, 3, rng);
        }

        int LongShot(bool home, LiveLine carrier, Random rng)
        {
            Shot(home, "long", carrier, null, rng);
            return -1;
        }

        // ---- set pieces ----

        void SetPieceCross(bool home, bool corner, Random rng)
        {
            var taker = corner ? Taker(home, n => n.Corners, l => Now(l).SetPiece) : Taker(home, n => n.FreeKicks, l => Now(l).SetPiece);
            // some corners are played short, which is the same as having the ball out wide
            if (corner && rng.NextDouble() < 0.18)
            {
                Restart(home, 2, Open);
                Possession(rng);
                return;
            }
            Aerial(home, taker, taker == null ? 60 : Now(taker).SetPiece, setPiece: true, rng);
        }

        void FreeKickNearGoal(bool home, Random rng)
        {
            Tick(30);
            var taker = Taker(home, n => n.FreeKicks, l => Now(l).SetPiece);
            if (rng.NextDouble() < 0.1) Shot(home, "free-kick", taker, null, rng);
            else SetPieceCross(home, corner: false, rng);
        }

        void PenaltyKick(bool home, Random rng)
        {
            Tick(60);
            var taker = Taker(home, n => n.Penalties, PenaltyWorth);
            Shot(home, "penalty", taker, null, rng);
        }

        // ---- shots ----

        /// <summary>What a shot like this is worth, before who takes it and who is in goal.</summary>
        static double BaseXg(string kind) => kind switch
        {
            "penalty" => 0.76,
            "through" => 0.28,
            "cutback" => 0.24,
            "counter" => 0.17,
            "rebound" => 0.30,
            "header" => 0.11,
            "corner" => 0.085,
            "free-kick" => 0.06,
            "long" => 0.032,
            _ => 0.105,
        };

        void Shot(bool home, string kind, LiveLine? shooter, LiveLine? assist, Random rng)
        {
            shooter ??= Shooter(home, rng);
            if (shooter == null) { Turnover(home, 3, rng); return; }
            var tally = home ? s.HomeTally : s.AwayTally;
            var p = Now(shooter);
            // how much room he had: a defender closing him down takes something off
            var marker = kind is "penalty" or "free-kick" ? null : Defender(!home, 3, shooter, rng);
            var room = marker == null ? 1 : Math.Clamp(Math.Exp((p.Movement - Now(marker).Marking) * 0.012 + (rng.NextDouble() - 0.5) * 0.5), 0.55, 1.6);
            var xg = Math.Clamp(BaseXg(kind) * room, 0.01, 0.95);
            var skill = kind switch
            {
                "header" or "corner" => p.Aerial,
                "long" or "free-kick" => kind == "long" ? p.LongShooting : p.SetPiece,
                "penalty" => p.Shooting + (players.GetValueOrDefault(shooter.PlayerId)?.PenaltySpecialist == true ? SpecialistBonus : 0),
                _ => p.Shooting,
            };
            var keeper = Keeper(!home);
            var stopping = keeper == null ? 45 : Now(keeper).Shotstopping;
            // a shooter is usually about 13 points below the keeper he faces (keepers rate above their
            // level, most shooters below theirs), so that is where his finishing makes no difference
            var odds = Math.Log(xg / (1 - xg)) + 0.035 * (skill - stopping + 13);
            // nothing is certain: even an open goal or a penalty is missed now and then
            var goal = Math.Clamp(1 / (1 + Math.Exp(-odds)), 0.005, 0.95);
            var blocked = kind is "long" or "open" or "counter" ? (kind == "long" ? 0.32 : 0.24) : kind == "cutback" ? 0.15 : 0;

            Run(home, 2);
            tally.Shots++;
            tally.Xg += xg;
            shooter.Shots++;
            var c = new Chance { Minute = MinuteNow, Home = home, Quality = xg, Scorer = shooter.PlayerId, Assist = assist?.PlayerId, Kind = kind };
            s.Chances.Add(c);

            if (rng.NextDouble() < blocked)
            {
                if (marker != null) marker.Tackles++;
                if (rng.NextDouble() < 0.3) { Tick(25); Restart(home, 3, Corner); tally.Corners++; }
                else if (rng.NextDouble() < 0.35) Restart(home, 2, Open);
                else Turnover(home, 3, rng);
                return;
            }
            // on target first, then past the keeper: the two together come to the chance of a goal
            var onTarget = Math.Min(0.97, Math.Max(goal, 0.30 + goal * 0.85));
            c.OnTarget = rng.NextDouble() < onTarget;
            if (c.OnTarget) tally.OnTarget++;
            c.Goal = c.OnTarget && rng.NextDouble() < goal / onTarget;
            if (c.Goal)
            {
                // a goal from a ball nobody passed (a penalty, a long shot, a solo run) has nobody to credit
                if (c.Assist == null && kind is "open" or "header" or "corner" or "counter" && rng.NextDouble() < 0.55)
                    c.Assist = Receiver(home, 2, shooter, rng)?.PlayerId;
                shooter.Goals++;
                if (c.Assist is { } a) s.Lines.FirstOrDefault(l => l.PlayerId == a && l.Home == home)?.Let(l => l.Assists++);
                Describe(c);
                Tick(50);
                Restart(!home, 1, Kickoff);
                return;
            }
            Describe(c);
            if (c.OnTarget)
            {
                if (keeper != null) keeper.Saves++;
                // parried: a corner, a rebound, or the keeper holds it
                var r = rng.NextDouble();
                if (r < 0.2) { Tick(25); Restart(home, 3, Corner); tally.Corners++; }
                else if (r < 0.27 && kind != "rebound") { Shot(home, "rebound", null, null, rng); }
                else { Tick(8); Restart(!home, 0, Open); }
            }
            else
            {
                Tick(25);
                Restart(!home, 0, GoalKick);
            }
        }

        void Describe(Chance c)
        {
            var who = c.Scorer is { } id ? players.GetValueOrDefault(id)?.Name ?? "Someone" : "Someone";
            var assist = c.Assist is { } a ? players.GetValueOrDefault(a)?.Name : null;
            var how = c.Kind switch
            {
                "penalty" => " from the penalty spot",
                "header" or "corner" => " with a header",
                "long" => " from distance",
                "free-kick" => " with a free kick",
                "through" => ", clean through",
                "counter" => " on the break",
                "rebound" => " from the rebound",
                _ => "",
            };
            if (c.Goal)
                s.Feed.Add(new FeedItem(c.Minute, "goal", c.Home,
                    $"GOAL! {who} scores{how}{(assist != null ? $", set up by {assist}" : "")} — {s.HomeGoals}–{s.AwayGoals}."));
            else if (c.Kind == "penalty")
                s.Feed.Add(new FeedItem(c.Minute, "save", c.Home, c.OnTarget ? $"{who}'s penalty is saved!" : $"{who} misses the penalty!"));
            else if (c.OnTarget && c.Quality >= 0.1)
                s.Feed.Add(new FeedItem(c.Minute, "save", c.Home, $"{who} forces a save{how}."));
            else if (!c.OnTarget && c.Quality >= 0.2)
                s.Feed.Add(new FeedItem(c.Minute, "chance", c.Home, $"{who} misses a good chance{how}."));
        }

        // ---- fouls and the ball going out ----

        /// <summary>
        /// Whether the defender brings his man down. Free kick where it happened, a penalty in the
        /// box; the referee books some, and sends a few off.
        /// </summary>
        bool Foul(bool foulingHome, LiveLine fouler, LiveLine fouled, int zone, Random rng, bool tactical = false)
        {
            var plan = Plan(foulingHome);
            var f = Now(fouler);
            // his temper next to his own level, so a higher division doesn't foul more just because its numbers are bigger
            var temper = Math.Clamp(1 + (f.Aggression - (players.GetValueOrDefault(fouler.PlayerId)?.Level ?? 65)) * 0.025, 0.5, 1.8)
                         * (Steadied(foulingHome) ? SteadyTemper : 1);
            var rate = FoulPerDuel * temper * plan.FoulRate * (foulingHome ? 0.94 : 1.06)
                       * (1 + (Now(fouled).Carrying - f.Tackling) * 0.015) * (tactical ? 2.2 : 1);
            if (rng.NextDouble() >= Math.Clamp(rate, 0, 0.5)) return false;
            (foulingHome ? s.HomeTally : s.AwayTally).Fouls++;
            var minute = MinuteNow;
            var booking = rng.NextDouble();
            var yellow = YellowPerFoul * (tactical ? 2.6 : 1) * temper * (fouler.Yellow >= 1 ? 0.25 : 1);
            if (booking < StraightRed && fouler.Red == 0)
            {
                fouler.Red = 1;
                SendOff(fouler, minute, "red", "is sent off");
            }
            else if (booking < yellow)
            {
                if (fouler.Yellow >= 1)
                {
                    fouler.Red = 1;
                    SendOff(fouler, minute, "red", "goes for a second yellow");
                }
                else
                {
                    fouler.Yellow = 1;
                    s.Events.Add(new SimEvent(minute, "yellow", foulingHome, fouler.PlayerId));
                    s.Feed.Add(new FeedItem(minute, "yellow", foulingHome, $"{Name(fouler)} is booked."));
                }
            }
            var attacking = !foulingHome;
            // only the last third of fouls in the box are penalties: most come in the challenges around it
            if (zone >= 3 && rng.NextDouble() < 0.12)
            {
                s.Feed.Add(new FeedItem(minute, "chance", attacking, $"Penalty! {Name(fouled)} is brought down."));
                Restart(attacking, 3, Penalty);
            }
            else
            {
                Tick(rng.Next(20, 45));
                Restart(attacking, Math.Min(zone, 2), FreeKick);
            }
            return true;
        }

        void Out(bool lostBy, int zone, Random rng)
        {
            Tick(rng.Next(10, 22));
            Restart(!lostBy, zone switch { >= 2 => 0, _ => 1 }, Throw);
        }

        void SendOff(LiveLine man, int minute, string kind, string what)
        {
            man.OnPitch = false;
            man.MinuteOff = minute;
            Moved();
            s.Events.Add(new SimEvent(minute, kind, man.Home, man.PlayerId));
            s.Feed.Add(new FeedItem(minute, kind, man.Home, $"{Name(man)} {what}."));
        }

        // ---- once a minute: legs, knocks, the bench, the score ----

        public void EndOfMinute(int minute, Random rng)
        {
            foreach (var l in s.Lines.Where(l => l.OnPitch).ToList())
            {
                var p = players.GetValueOrDefault(l.PlayerId);
                var effort = Plan(l.Home).Effort;
                var stamina = p?.Abilities?.Stamina ?? p?.Stamina ?? 70;
                l.Fitness = Math.Max(10, l.Fitness - FitnessRules.PerMinute(stamina, effort, l.Position));
                var risk = 0.0002 * (1.4 - 0.3 * (p?.InjuryResistance ?? 1)) * (l.Fitness < 30 ? 1.8 : 1) * effort;
                if (rng.NextDouble() >= risk) continue;
                l.InjuryDays = InjuryDays(rng);
                l.OnPitch = false;
                l.MinuteOff = minute;
                Moved();
                s.Events.Add(new SimEvent(minute, "injury", l.Home, l.PlayerId));
                s.Feed.Add(new FeedItem(minute, "injury", l.Home, $"{Name(l)} is hurt and can't carry on."));
            }
            if (aiHome) AutoSubs(true, minute, rng);
            if (aiAway) AutoSubs(false, minute, rng);
            // everybody is a minute more tired
            _now.Clear();
        }

        /// <summary>The computer's changes: first for anybody hurt, then tired legs in the last half hour.</summary>
        void AutoSubs(bool home, int minute, Random rng)
        {
            var bench = home ? s.HomeBench : s.AwayBench;
            // an injured man's place is filled once, at once
            foreach (var hurt in s.Lines.Where(l => l.Home == home && !l.OnPitch && l.InjuryDays > 0 && !l.Replaced).ToList())
            {
                hurt.Replaced = true;
                if ((home ? s.HomeSubs : s.AwaySubs) >= MaxSubs) continue;
                var on = BestFor(bench, hurt.Position);
                if (on != null) Bring(home, on.Value, hurt.Position, minute, $"{players.GetValueOrDefault(on.Value)?.Name ?? "A substitute"} comes on for {Name(hurt)}.", hurt.PlayerId);
            }
            // four or so changes, nearly all after the hour, the tiredest legs first: the more tired
            // the side, the sooner they come (real sides average about four of their five, a few at
            // half-time). Three are used by the 70th minute at most, four by the 80th, the fifth late
            var used = home ? s.HomeSubs : s.AwaySubs;
            var allowed = minute < 70 ? 3 : minute < 80 ? 4 : MaxSubs;
            if (minute is < 46 or > 88 || used >= allowed || bench.Count == 0) return;
            var tired = On(home).Where(l => l.Position != Positions.GK).OrderBy(l => l.Fitness + rng.NextDouble() * 12).FirstOrDefault();
            if (tired == null) return;
            var chance = minute == HalfTime + 1 ? HalfTimeChange
                : minute < 55 ? 0
                : SubBase + SubPerPoint * Math.Max(0, SubFrom - tired.Fitness);
            if (rng.NextDouble() >= chance) return;
            var fresh = BestFor(bench, tired.Position);
            if (fresh == null) return;
            tired.OnPitch = false;
            tired.MinuteOff = minute;
            Bring(home, fresh.Value, tired.Position, minute, $"{players.GetValueOrDefault(fresh.Value)?.Name ?? "A substitute"} replaces {Name(tired)}.", tired.PlayerId);
        }

        public void Bring(bool home, long onId, int position, int minute, string text, long offId)
        {
            (home ? s.HomeBench : s.AwayBench).Remove(onId);
            var fitness = players.GetValueOrDefault(onId)?.Fitness ?? 100;
            s.Lines.Add(new LiveLine
            {
                PlayerId = onId, Home = home, Position = position, Started = false, MinuteOn = minute, Fitness = fitness, FitnessOn = fitness,
            });
            if (home) s.HomeSubs++; else s.AwaySubs++;
            Moved();
            s.Events.Add(new SimEvent(minute, "sub", home, onId, offId));
            s.Feed.Add(new FeedItem(minute, "sub", home, text));
        }

        long? BestFor(IEnumerable<long> bench, int position) =>
            bench.Select(id => (Id: id, Player: players.GetValueOrDefault(id))).Where(x => x.Player is { Available: true })
                .OrderByDescending(x => x.Player!.LevelAt(position)).Select(x => (long?)x.Id).FirstOrDefault();

        // ---- who ----

        /// <summary>
        /// The instructions a side plays to at this moment: the manager's, but a computer-run side
        /// sits on a two-goal lead late on, and throws men forward when it's behind.
        /// </summary>
        TeamPlan Plan(bool home)
        {
            var key = (s.Clock / 60, s.Chances.Count);
            if (key != _planKey) { _plan[0] = _plan[1] = null; _planKey = key; }
            return _plan[home ? 1 : 0] ??= PlanNow(home);
        }

        TeamPlan PlanNow(bool home)
        {
            var plan = home ? s.HomePlan : s.AwayPlan;
            if (!(home ? aiHome : aiAway)) return plan;
            var lead = home ? s.HomeGoals - s.AwayGoals : s.AwayGoals - s.HomeGoals;
            var minute = s.Clock / 60;
            var shift = lead >= 2 && minute >= 60 ? -1 : lead >= 1 && minute >= 80 ? -1 : lead < 0 && minute >= 70 ? 1 : 0;
            if (shift == 0) return plan;
            var mentality = (Mentality)Math.Clamp((int)plan.Mentality + shift, 0, 4);
            return plan with { Mentality = mentality };
        }

        static double Pace(TeamPlan plan) => plan.Tempo switch { Tempo.Fast => 0.96, Tempo.Slow => 1.05, _ => 1 };

        Playing Now(LiveLine l)
        {
            if (_now.TryGetValue(l, out var known)) return known;
            var p = players.GetValueOrDefault(l.PlayerId);
            // legs going during the match, on the same scale as Fatigue
            // a captain who has it in him keeps heads up as legs go (Steadied)
            // what tiredness takes is read from his fitness now, which he started with and the match has
            // run down (FitnessRules): a little off everything, a good deal off his legs
            var tired = FitnessRules.General(l.Fitness) * (Steadied(l.Home) ? SteadyTiring : 1);
            var legs = FitnessRules.Legs(l.Fitness);
            // a shape the side has not learned costs its defenders and midfielders, who have to know where to stand
            var unlearned = Learning(l.Position) ? (1 - (l.Home ? s.HomeDrill : s.AwayDrill)) * Unlearned : 0;
            var now = p == null
                ? new Playing(PlayerAbilities.Typical(l.Position, Lineup.Empty), tired + unlearned, legs)
                : new Playing(p.Abilities ?? PlayerAbilities.Typical(p.Position, p.Level),
                              p.Penalty(l.Position) - p.FormBonus - p.MoraleBonus + tired + unlearned, legs);
            _now[l] = now;
            return now;
        }

        /// <summary>
        /// The side's captain on the pitch: the man the manager named while he is on it; otherwise
        /// the best player on it with the Captaincy skill, and failing that simply the best player.
        /// </summary>
        LiveLine? Captain(bool home)
        {
            var on = On(home);
            if ((home ? s.HomeNamed : s.AwayNamed).Captain is { } named && on.FirstOrDefault(l => l.PlayerId == named) is { } him) return him;
            return on.OrderByDescending(l => players.GetValueOrDefault(l.PlayerId)?.Captaincy == true)
                     .ThenByDescending(l => players.GetValueOrDefault(l.PlayerId)?.Level ?? 0).FirstOrDefault();
        }

        /// <summary>Whether the side has a captain on the pitch with the Captaincy skill: it tires less in the head and fouls less rashly.</summary>
        bool Steadied(bool home) => Captain(home) is { } c && players.GetValueOrDefault(c.PlayerId)?.Captaincy == true;

        /// <summary>The man for a set piece: the one named while he is on the pitch, otherwise the best on it for the job.</summary>
        LiveLine? Taker(bool home, Func<SetPieces, long?> named, Func<LiveLine, double> how)
        {
            if (named(home ? s.HomeNamed : s.AwayNamed) is { } id && On(home).FirstOrDefault(l => l.PlayerId == id && l.Position != Positions.GK) is { } him)
                return him;
            return On(home).Where(l => l.Position != Positions.GK).OrderByDescending(how).FirstOrDefault();
        }

        /// <summary>How good a man is at a penalty: his kicking and finishing, and the Penalty Specialist skill.</summary>
        double PenaltyWorth(LiveLine l) =>
            Now(l).SetPiece * 0.5 + Now(l).Shooting * 0.5 + (players.GetValueOrDefault(l.PlayerId)?.PenaltySpecialist == true ? SpecialistBonus : 0);

        /// <summary>The player on the ball in a third: defenders and keeper at the back, midfielders in the middle, the forwards up top.</summary>
        LiveLine? Carrier(bool home, int zone, Random rng) =>
            Pick(On(home), l => AttackWeight(l.Position, zone), rng);

        /// <summary>Who the ball is meant for: a team-mate in that third, more often one who moves well.</summary>
        LiveLine? Receiver(bool home, int zone, LiveLine from, Random rng) =>
            Pick(On(home), l => AttackWeight(l.Position, Math.Min(zone, 3)) * Math.Clamp(1 + (Now(l).Movement - 70) * 0.02, 0.5, 1.6), rng,
                 l => l != from);

        LiveLine? Shooter(bool home, Random rng) =>
            Pick(On(home), l => AttackWeight(l.Position, 3) * Math.Pow(Math.Max(1, Now(l).Shooting - 40) / 30, 2), rng,
                 l => l.Position != Positions.GK);

        /// <summary>
        /// The opponent who meets a player in a third of the pitch: in the other side's own third
        /// its defenders, in the middle its midfielders, high up its forwards pressing; on the
        /// same flank more often than not.
        /// </summary>
        LiveLine? Defender(bool home, int attackZone, LiveLine? against, Random rng, bool aerial = false) =>
            Pick(On(home), l =>
                DefendWeight(l.Position, attackZone) * (against != null && Flank(l.Position) == -Flank(against.Position) && Flank(l.Position) != 0 ? 3 : 1)
                * (aerial ? Math.Pow(Math.Max(1, Now(l).AerialDefending - 40) / 30, 2) : 1), rng, l => l.Position != Positions.GK);

        LiveLine? Keeper(bool home) => On(home).FirstOrDefault(l => l.Position == Positions.GK);

        string Name(LiveLine l) => players.GetValueOrDefault(l.PlayerId)?.Name ?? "A player";
    }

    // ---- where players play ----

    /// <summary>How much a position is in the game with the ball in each third (0 own third … 3 the other box).</summary>
    static double AttackWeight(int position, int zone) => (position, zone) switch
    {
        (Positions.GK, 0) => 0.6,
        (Positions.GK, _) => 0,
        (Positions.CB, 0) => 3,
        (Positions.CB, 1) => 1,
        (Positions.CB, 3) => 0.25,
        (Positions.CB, _) => 0.15,
        (Positions.LB or Positions.RB, 0) => 2,
        (Positions.LB or Positions.RB, 1) => 1.6,
        (Positions.LB or Positions.RB, 2) => 1,
        (Positions.LB or Positions.RB, _) => 0.3,
        (Positions.DMF, 0) => 2,
        (Positions.DMF, 1) => 2.6,
        (Positions.DMF, 2) => 0.8,
        (Positions.DMF, _) => 0.4,
        (Positions.CMF, 0) => 1,
        (Positions.CMF, 1) => 3,
        (Positions.CMF, 2) => 1.6,
        (Positions.CMF, _) => 0.9,
        (Positions.LMF or Positions.RMF, 0) => 0.4,
        (Positions.LMF or Positions.RMF, 1) => 2,
        (Positions.LMF or Positions.RMF, 2) => 2.5,
        (Positions.LMF or Positions.RMF, _) => 1.3,
        (Positions.AMF, 0) => 0.2,
        (Positions.AMF, 1) => 1.6,
        (Positions.AMF, 2) => 3,
        (Positions.AMF, _) => 2,
        (Positions.LWF or Positions.RWF, 0) => 0.1,
        (Positions.LWF or Positions.RWF, 1) => 1,
        (Positions.LWF or Positions.RWF, 2) => 3,
        (Positions.LWF or Positions.RWF, _) => 2.6,
        (Positions.SS, 0) => 0.1,
        (Positions.SS, 1) => 0.8,
        (Positions.SS, 2) => 2.5,
        (Positions.SS, _) => 3,
        (_, 0) => 0.05,
        (_, 1) => 0.5,
        (_, 2) => 2,
        _ => 4,
    };

    /// <summary>How likely a position is to be the one who meets an attacker in a third (the attacker's numbering).</summary>
    static double DefendWeight(int position, int attackZone) => (position, attackZone) switch
    {
        (Positions.CB, >= 2) => 3,
        (Positions.CB, _) => 0.3,
        (Positions.LB or Positions.RB, >= 2) => 2.2,
        (Positions.LB or Positions.RB, _) => 0.8,
        (Positions.DMF, >= 2) => 2,
        (Positions.DMF, _) => 2.5,
        (Positions.CMF, 3) => 0.8,
        (Positions.CMF, 2) => 1.6,
        (Positions.CMF, _) => 2.6,
        (Positions.LMF or Positions.RMF, 3) => 0.5,
        (Positions.LMF or Positions.RMF, 2) => 1.2,
        (Positions.LMF or Positions.RMF, _) => 2,
        (Positions.AMF, >= 2) => 0.3,
        (Positions.AMF, _) => 1.6,
        (_, >= 2) => 0.15,
        (_, 1) => 0.8,
        _ => 2.6,
    };

    /// <summary>-1 left, +1 right, 0 central: a left-sided attacker meets the other side's right-sided defender.</summary>
    static int Flank(int position) => position switch
    {
        Positions.LB or Positions.LMF or Positions.LWF => -1,
        Positions.RB or Positions.RMF or Positions.RWF => 1,
        _ => 0,
    };

    static int InjuryDays(Random rng)
    {
        var r = rng.NextDouble();
        return r < 0.5 ? rng.Next(3, 11) : r < 0.85 ? rng.Next(11, 31) : rng.Next(31, 121);
    }

    static T Pick<T>((T, double)[] options, Random rng)
    {
        var total = options.Sum(o => o.Item2);
        var at = rng.NextDouble() * total;
        foreach (var (o, w) in options)
        {
            at -= w;
            if (at <= 0) return o;
        }
        return options[^1].Item1;
    }

    /// <summary>One of the players, more likely the more weight he has; only those <paramref name="only"/> allows.</summary>
    static LiveLine? Pick(List<LiveLine> players, Func<LiveLine, double> weight, Random rng, Func<LiveLine, bool>? only = null)
    {
        // a pick happens several times a possession, so it allocates nothing
        Span<double> weights = stackalloc double[players.Count];
        double total = 0;
        var allowed = 0;
        for (var i = 0; i < players.Count; i++)
        {
            if (only != null && !only(players[i])) { weights[i] = -1; continue; }
            allowed++;
            weights[i] = Math.Max(0, weight(players[i]));
            total += weights[i];
        }
        if (allowed == 0) return null;
        if (total <= 0)
        {
            var k = rng.Next(allowed);
            for (var i = 0; i < players.Count; i++)
                if (weights[i] >= 0 && k-- == 0) return players[i];
        }
        var at = rng.NextDouble() * total;
        LiveLine? last = null;
        for (var i = 0; i < players.Count; i++)
        {
            if (weights[i] <= 0) continue;
            last = players[i];
            at -= weights[i];
            if (at <= 0) return players[i];
        }
        return last;
    }

    static void Let<T>(this T value, Action<T> act) => act(value);

    // ---- substitutions the manager makes ----

    /// <summary>Puts a bench player on for one on the pitch. Returns why not, if it can't be done.</summary>
    public static string? Substitute(MatchState s, bool home, long offId, long onId, IReadOnlyDictionary<long, SquadPlayer> players)
    {
        var used = home ? s.HomeSubs : s.AwaySubs;
        if (used >= MaxSubs) return "you have used all your substitutions";
        var bench = home ? s.HomeBench : s.AwayBench;
        if (!bench.Contains(onId)) return "that player isn't on the bench";
        var off = s.Lines.FirstOrDefault(l => l.PlayerId == offId && l.Home == home && l.OnPitch);
        if (off == null) return "that player isn't on the pitch";
        off.OnPitch = false;
        off.MinuteOff = s.Minute;
        new Match(s, players, false, false).Bring(home, onId, off.Position, s.Minute,
            $"{players.GetValueOrDefault(onId)?.Name ?? "A substitute"} replaces {players.GetValueOrDefault(offId)?.Name ?? "a player"}.", offId);
        return null;
    }

    // ---- a tie that is still level ----

    /// <summary>
    /// Sends a level tie to extra time: another half an hour, played like the rest of the match.
    /// Call it at full time, then play on to <see cref="MatchState.Minutes"/>.
    /// </summary>
    public const int ExtraTimeEnd = 120;

    public static void GoToExtraTime(MatchState s)
    {
        if (s.Minutes >= ExtraTimeEnd) return;
        s.Minutes = ExtraTimeEnd;
        s.Feed.Add(new FeedItem(FullTime, "extra", null, "Level after ninety minutes: we go to extra time."));
    }

    /// <summary>
    /// The shoot-out: five kicks each and then sudden death, taken by the men still on the pitch,
    /// best takers first. A kick goes in about three times in four, the better finisher more often
    /// and the better keeper's goal less. Returns the kicks each side put away.
    /// </summary>
    public static (int Home, int Away) Shootout(MatchState s, IReadOnlyDictionary<long, SquadPlayer> players, Random rng)
    {
        if (s.Shootout) return (s.HomePens, s.AwayPens);
        var takers = new Dictionary<bool, List<LiveLine>>
        {
            [true] = Takers(s, true),
            [false] = Takers(s, false),
        };
        var keeper = new Dictionary<bool, LiveLine?>
        {
            [true] = s.OnPitch(true).FirstOrDefault(l => l.Position == Positions.GK),
            [false] = s.OnPitch(false).FirstOrDefault(l => l.Position == Positions.GK),
        };
        var scored = new Dictionary<bool, int> { [true] = 0, [false] = 0 };
        var taken = new Dictionary<bool, int> { [true] = 0, [false] = 0 };
        s.Feed.Add(new FeedItem(s.Minutes, "shootout", null, "It goes to penalties."));
        for (var kick = 0; kick < 40; kick++)
        {
            var home = kick % 2 == 0;
            // the first five each, then one each until one side is ahead
            if (taken[home] >= 5 && taken[true] == taken[false] && scored[true] != scored[false]) break;
            if (Settled(scored, taken, home)) break;
            var list = takers[home];
            var taker = list.Count == 0 ? null : list[taken[home] % list.Count];
            if (Kick(taker, keeper[!home], players, rng))
            {
                scored[home]++;
                s.Feed.Add(new FeedItem(s.Minutes, "pen-scored", home,
                    $"{players.GetValueOrDefault(taker?.PlayerId ?? 0)?.Name ?? "The taker"} scores: {scored[true]}–{scored[false]}."));
            }
            else
                s.Feed.Add(new FeedItem(s.Minutes, "pen-missed", home,
                    $"{players.GetValueOrDefault(taker?.PlayerId ?? 0)?.Name ?? "The taker"} misses: {scored[true]}–{scored[false]}."));
            taken[home]++;
            if (taken[true] == taken[false] && taken[true] >= 5 && scored[true] != scored[false]) break;
        }
        // sudden death can't end level; if it somehow did, one more kick each until it doesn't
        while (scored[true] == scored[false])
        {
            var h = Kick(takers[true].ElementAtOrDefault(taken[true] % Math.Max(1, takers[true].Count)), keeper[false], players, rng);
            var a = Kick(takers[false].ElementAtOrDefault(taken[false] % Math.Max(1, takers[false].Count)), keeper[true], players, rng);
            if (h) scored[true]++;
            if (a) scored[false]++;
            taken[true]++;
            taken[false]++;
        }
        s.Shootout = true;
        s.HomePens = scored[true];
        s.AwayPens = scored[false];
        s.Feed.Add(new FeedItem(s.Minutes, "pens", s.HomePens > s.AwayPens,
            $"The shoot-out ends {s.HomePens}–{s.AwayPens}."));
        return (s.HomePens, s.AwayPens);
    }

    /// <summary>Whether the kicks still to come can no longer change the shoot-out (inside the first five each).</summary>
    static bool Settled(Dictionary<bool, int> scored, Dictionary<bool, int> taken, bool home)
    {
        if (taken[true] >= 5 && taken[false] >= 5) return taken[true] == taken[false] && scored[true] != scored[false];
        var left = new Dictionary<bool, int> { [true] = Math.Max(0, 5 - taken[true]), [false] = Math.Max(0, 5 - taken[false]) };
        return scored[home] + left[home] < scored[!home] || scored[!home] + left[!home] < scored[home];
    }

    /// <summary>Who takes the kicks: the men on the pitch, the best finishers first, the keeper last.</summary>
    static List<LiveLine> Takers(MatchState s, bool home) =>
        s.OnPitch(home).OrderBy(l => l.PlayerId == (home ? s.HomeNamed : s.AwayNamed).Penalties ? 0 : 1)
            .ThenBy(l => l.Position == Positions.GK ? 1 : 0)
            .ThenByDescending(l => AttackWeight(l.Position, 3)).ToList();

    static bool Kick(LiveLine? taker, LiveLine? keeper, IReadOnlyDictionary<long, SquadPlayer> players, Random rng)
    {
        var finishing = taker == null ? 60 : players.GetValueOrDefault(taker.PlayerId)?.Finishing ?? 60;
        var stopping = keeper == null ? 60 : players.GetValueOrDefault(keeper.PlayerId)?.Level ?? 60;
        var specialist = taker != null && players.GetValueOrDefault(taker.PlayerId)?.PenaltySpecialist == true ? SpecialistBonus * 0.004 : 0;
        var p = 0.76 + (finishing - 70) * 0.004 - (stopping - 70) * 0.003 + specialist;
        return rng.NextDouble() < Math.Clamp(p, 0.5, 0.92);
    }

    // ---- the finished match ----

    /// <summary>
    /// Makes the chances fit a score that is already known (a match played in FL26): the best of
    /// them go in, and if there weren't enough, a few more are invented.
    /// </summary>
    public static void ForceScore(MatchState s, int homeGoals, int awayGoals, IReadOnlyDictionary<long, SquadPlayer> players, Random rng)
    {
        foreach (var l in s.Lines) { l.Goals = 0; l.Assists = 0; }
        foreach (var (home, want) in new[] { (true, homeGoals), (false, awayGoals) })
        {
            var mine = s.Chances.Where(c => c.Home == home).ToList();
            var shooters = s.Lines.Where(l => l.Home == home && l.Position != Positions.GK).ToList();
            while (mine.Count < want && shooters.Count > 0)
            {
                var shooter = Pick(shooters, l => AttackWeight(l.Position, 3), rng);
                var c = new Chance
                {
                    Minute = rng.Next(1, s.Minutes + 1), Home = home, Quality = 0.3, Scorer = shooter?.PlayerId, OnTarget = true,
                    Assist = rng.NextDouble() < 0.72 ? Pick(shooters.Where(l => l != shooter).ToList(), l => AttackWeight(l.Position, 2), rng)?.PlayerId : null,
                };
                s.Chances.Add(c);
                mine.Add(c);
                (home ? s.HomeTally : s.AwayTally).Shots++;
                (home ? s.HomeTally : s.AwayTally).OnTarget++;
            }
            var chosen = mine.OrderByDescending(c => c.Quality).ThenBy(_ => rng.Next()).Take(want).ToHashSet();
            foreach (var c in mine)
            {
                c.Goal = chosen.Contains(c);
                if (c.Goal) c.OnTarget = true;
            }
        }
        s.Chances.Sort((a, b) => a.Minute.CompareTo(b.Minute));
    }

    /// <summary>The match as the career stores it: the score, the goals, every player's line and the events.</summary>
    public static SimResult Result(MatchState s, IReadOnlyDictionary<long, SquadPlayer> players, Random rng)
    {
        foreach (var l in s.Lines) { l.Goals = 0; l.Assists = 0; }
        var byId = s.Lines.GroupBy(l => (l.PlayerId, l.Home)).ToDictionary(g => g.Key, g => g.First());
        var goals = new List<SimGoal>();
        foreach (var c in s.Chances.Where(c => c.Goal).OrderBy(c => c.Minute))
        {
            goals.Add(new SimGoal(c.Minute, c.Home, c.Scorer, c.Assist));
            if (c.Scorer is { } sc && byId.TryGetValue((sc, c.Home), out var scorer)) scorer.Goals++;
            if (c.Assist is { } a && byId.TryGetValue((a, c.Home), out var assist)) assist.Assists++;
        }
        var hg = goals.Count(g => g.Home);
        var ag = goals.Count - hg;
        var mean = s.Lines.Where(l => l.Started).Select(l => (double)(players.GetValueOrDefault(l.PlayerId)?.LevelAt(l.Position) ?? Lineup.Empty))
            .DefaultIfEmpty(Lineup.Empty).Average();
        var lines = s.Lines.Select(l => Rate(l, hg, ag, goals, mean, players, rng, s.Minutes)).ToList();
        var events = s.Events.OrderBy(e => e.Minute).ToList();
        return new SimResult(hg, ag, goals, lines, events, Stats(s), s.HomePens, s.AwayPens);
    }

    public static MatchStats Stats(MatchState s)
    {
        var total = s.HomeTally.PossessionMinutes + s.AwayTally.PossessionMinutes;
        return new MatchStats(
            total > 0 ? Math.Round(s.HomeTally.PossessionMinutes / total * 100, 1) : 50,
            s.HomeTally.Shots, s.AwayTally.Shots, s.HomeTally.OnTarget, s.AwayTally.OnTarget,
            s.HomeTally.Corners, s.AwayTally.Corners, s.HomeTally.Fouls, s.AwayTally.Fouls,
            Math.Round(s.HomeTally.Xg, 2), Math.Round(s.AwayTally.Xg, 2));
    }

    /// <summary>
    /// 6.0 for turning up, then what he did: goals, assists, key passes, passes completed and
    /// lost, take-ons, tackles, saves; the result, and for keepers and defenders the goals let in
    /// while on the pitch; cards; a little for how good he is next to the others; the luck of the day.
    /// </summary>
    static SimPlayer Rate(LiveLine l, int hg, int ag, List<SimGoal> goals, double mean,
                          IReadOnlyDictionary<long, SquadPlayer> players, Random rng, int fullTime = FullTime)
    {
        var scored = l.Home ? hg : ag;
        var conceded = l.Home ? ag : hg;
        var off = l.OnPitch ? fullTime : l.MinuteOff;
        var r = 6.0 + 0.9 * l.Goals + 0.55 * l.Assists + 0.15 * l.KeyPasses;
        r += 0.012 * l.PassesDone - 0.06 * (l.Passes - l.PassesDone);
        r += 0.12 * l.DribblesDone - 0.04 * (l.Dribbles - l.DribblesDone) + 0.1 * l.Tackles - 0.05 * l.DuelsLost;
        r += l.Position == Positions.GK ? 0.18 * l.Saves : 0;
        r += scored > conceded ? 0.3 : scored < conceded ? -0.3 : 0;
        var against = goals.Count(g => g.Home != l.Home && g.Minute >= l.MinuteOn && g.Minute <= off);
        var minutes = off - l.MinuteOn;
        if (l.Position is Positions.GK or Positions.CB or Positions.LB or Positions.RB)
            r += against == 0 && minutes >= 60 ? 0.5 : -(l.Position == Positions.GK ? 0.25 : 0.15) * against;
        r -= 0.2 * l.Yellow + 1.5 * l.Red;
        r += 0.06 * Math.Min(l.Shots, 4);
        r += ((players.GetValueOrDefault(l.PlayerId)?.LevelAt(l.Position) ?? Lineup.Empty) - mean) * 0.03;
        r += Normal(rng) * 0.35;
        if (minutes < 30) r = 6 + (r - 6) * minutes / 30.0;
        return new SimPlayer(l.PlayerId, l.Home, l.Position, l.Started, l.MinuteOn, off, l.Goals, l.Assists, l.Yellow, l.Red,
            l.InjuryDays, Math.Round(Math.Clamp(r, 3, 10), 1),
            // what the rating was made of, carried out of the engine instead of thrown away with
            // the rest of the match. Whether any of it is KEPT is the career's business, not the
            // engine's (docs/match-detail.md)
            new SimDetail(l.Shots, l.Passes, l.PassesDone, l.KeyPasses, l.Dribbles, l.DribblesDone,
                l.Tackles, l.DuelsLost, l.Saves));
    }

    /// <summary>A standard normal draw (Box–Muller).</summary>
    static double Normal(Random rng) => Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
}
