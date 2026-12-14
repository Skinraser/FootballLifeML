using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// A match you watch: the engine plays it a few minutes at a time, and between those minutes you
/// can make substitutions and change the instructions. What has happened so far is kept in
/// match_live as JSON, so it survives closing the app; the players themselves are looked up
/// again each call, so the state stays small.
/// </summary>
public sealed partial class CareerGame
{
    static readonly JsonSerializerOptions LiveJson = new(JsonSerializerDefaults.Web);

    /// <summary>Your match today, ready to kick off (or carrying on where you left it).</summary>
    public LiveView Live(long fixtureId)
    {
        var (c, f, squads) = YourMatch(fixtureId);
        var state = Load(fixtureId) ?? Kickoff(fixtureId, f, squads);
        return View(c, fixtureId, f, state, squads);
    }

    MatchState Kickoff(long fixtureId, (long Home, long Away) f, Dictionary<long, List<SquadPlayer>> squads)
    {
        var state = MatchEngine.Start(fixtureId, SideOf(f.Home, squads.GetValueOrDefault(f.Home) ?? []),
            SideOf(f.Away, squads.GetValueOrDefault(f.Away) ?? []));
        // the people in your ground, counted at kick-off (docs/fans.md)
        state.Crowd = HomeCrowdFor(fixtureId);
        Store(state);
        return state;
    }

    /// <summary>Plays on, stopping at half-time and at the end.</summary>
    public LiveView Advance(long fixtureId, int minutes = 1)
    {
        var (c, f, squads) = YourMatch(fixtureId);
        var state = Load(fixtureId) ?? Kickoff(fixtureId, f, squads);
        var yoursIsHome = f.Home == YourSideIn(c, f);
        // your instructions can have changed since kick-off: the country's own when it is the country's match
        var plan = YourSideIn(c, f) == c.NationClubId ? NationPlan() : MyPlan();
        if (yoursIsHome) state.HomePlan = plan; else state.AwayPlan = plan;
        // and the captain and takers you name during it count from the next minute
        var named = NamedFor(YourSideIn(c, f) == c.NationClubId);
        if (yoursIsHome) state.HomeNamed = named; else state.AwayNamed = named;
        var rules = RulesFor(fixtureId);
        var to = Math.Min(state.Minute + Math.Clamp(minutes, 1, 120), Stop(state.Minute, state.Minutes));
        MatchEngine.Play(state, to, Known(squads), m => Seeded.Rng(c.Seed, 20 + m, fixtureId),
            autoSubsHome: !yoursIsHome, autoSubsAway: yoursIsHome);
        // a tie level when the football is over plays on: extra time, and then a shoot-out
        if (state.Minute >= MatchEngine.FullTime && rules.ExtraTime && rules.Level(state.HomeGoals, state.AwayGoals))
            MatchEngine.GoToExtraTime(state);
        if (state.Minute >= state.Minutes && rules.Penalties && rules.Level(state.HomeGoals, state.AwayGoals))
            MatchEngine.Shootout(state, Known(squads), Seeded.Rng(c.Seed, 23, fixtureId));
        Store(state);
        return View(c, fixtureId, f, state, squads);
    }

    /// <summary>The next point the match waits for you: half-time, the ninety, then the end.</summary>
    static int Stop(int minute, int fullTime) =>
        minute < MatchEngine.HalfTime ? MatchEngine.HalfTime
        : minute < MatchEngine.FullTime ? MatchEngine.FullTime
        : minute < MatchEngine.FullTime + 15 ? MatchEngine.FullTime + 15
        : fullTime;

    public LiveView LiveSubstitute(long fixtureId, long off, long on)
    {
        var (c, f, squads) = YourMatch(fixtureId);
        var state = Load(fixtureId) ?? throw new InvalidOperationException("that match hasn't kicked off");
        var problem = MatchEngine.Substitute(state, f.Home == YourSideIn(c, f), off, on, Known(squads));
        if (problem != null) throw new InvalidOperationException(problem);
        Store(state);
        return View(c, fixtureId, f, state, squads);
    }

    /// <summary>The match is over: it goes into the record like any other, and the live state goes.</summary>
    public MatchView FinishLive(long fixtureId)
    {
        var (c, f, squads) = YourMatch(fixtureId);
        var state = Load(fixtureId) ?? throw new InvalidOperationException("that match hasn't kicked off");
        if (state.Minute < state.Minutes) throw new InvalidOperationException("the match isn't over yet");
        // a tie still level at the end has its shoot-out before it goes into the record
        var rules = RulesFor(fixtureId);
        if (rules.Penalties && rules.Level(state.HomeGoals, state.AwayGoals))
            MatchEngine.Shootout(state, Known(squads), Seeded.Rng(c.Seed, 23, fixtureId));
        var result = MatchEngine.Result(state, Known(squads), Seeded.Rng(c.Seed, 19, fixtureId));
        _conn.Execute("DELETE FROM match_live WHERE fixture_id = @fixtureId", new { fixtureId });
        return Finish(c, fixtureId, f, result, "live", squads);
    }

    /// <summary>Throws away a match you were watching, so it can be simulated or played in FL26 instead.</summary>
    public void AbandonLive(long fixtureId) => _conn.Execute("DELETE FROM match_live WHERE fixture_id = @fixtureId", new { fixtureId });

    // ---- storage ----

    static Dictionary<long, SquadPlayer> Known(Dictionary<long, List<SquadPlayer>> squads) =>
        squads.Values.SelectMany(s => s).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());

    MatchState? Load(long fixtureId)
    {
        var json = _conn.ExecuteScalar<string?>("SELECT state FROM match_live WHERE fixture_id = @fixtureId", new { fixtureId });
        return json == null ? null : JsonSerializer.Deserialize<MatchState>(json, LiveJson);
    }

    void Store(MatchState state) => _conn.Execute("""
        INSERT INTO match_live (fixture_id, minute, state) VALUES (@fixtureId, @minute, @json)
        ON CONFLICT(fixture_id) DO UPDATE SET minute = excluded.minute, state = excluded.state
        """, new { fixtureId = state.FixtureId, minute = state.Minute, json = JsonSerializer.Serialize(state, LiveJson) });

    // ---- the view ----

    LiveView View(Row c, long fixtureId, (long Home, long Away) f, MatchState state, Dictionary<long, List<SquadPlayer>> squads)
    {
        var known = Known(squads);
        var yoursIsHome = f.Home == YourSideIn(c, f);
        var fixture = NamedFixture(fixtureId);
        var pitch = state.Lines.Where(l => l.Home == yoursIsHome).OrderByDescending(l => l.OnPitch).ThenBy(l => l.Position)
            .Select(l => LivePlayer(l, known)).ToList();
        var benchIds = yoursIsHome ? state.HomeBench : state.AwayBench;
        // the places a man coming on could take: those of the side's men still out there
        var places = state.Lines.Where(l => l.Home == yoursIsHome && l.OnPitch).Select(l => l.Position).Distinct().ToList();
        var bench = benchIds.Select(id => known.GetValueOrDefault(id)).OfType<SquadPlayer>()
            .Select(p => new LivePlayerView(p.Id, p.Name, Positions.Names[p.Position], false, 0, 0, 0, 0, 0, 0, false,
                (int)Math.Round(p.Fitness), 0, p.LevelAt(p.Position),
                places.ToDictionary(pos => Positions.Names[pos], pos => p.LevelAt(pos)))).ToList();
        var used = yoursIsHome ? state.HomeSubs : state.AwaySubs;
        var finished = state.Minute >= state.Minutes && (!state.Shootout || state.HomePens != state.AwayPens);
        var st = MatchEngine.Stats(state);
        return new LiveView(
            fixture with
            {
                HomeGoals = state.HomeGoals, AwayGoals = state.AwayGoals, PlayedBy = "live", Yours = true,
                PensHome = state.Shootout ? state.HomePens : null, PensAway = state.Shootout ? state.AwayPens : null,
            },
            state.Minute, state.HomeGoals, state.AwayGoals, true, yoursIsHome,
            state.Feed.OrderByDescending(x => x.Minute).Select(x => new FeedView(x.Minute, x.Kind, x.Home, x.Text)).ToList(),
            new MatchStatsView(st.HomePossession, st.HomeShots, st.AwayShots, st.HomeOnTarget, st.AwayOnTarget, st.HomeCorners,
                st.AwayCorners, st.HomeFouls, st.AwayFouls, st.HomeXg, st.AwayXg),
            pitch, bench, used, MatchEngine.MaxSubs - used,
            // the instructions of the side playing: the country's in the country's match
            YourSideIn(c, f) == c.NationClubId ? Of(NationPlan()) : Instructions(), finished,
            // the break it is standing in, and only while it stands there. Advance never runs past
            // a break (Stop), so the clock lands exactly on one; reading these as "at or past"
            // made every minute of the second half report half-time, and the watching screen,
            // which pauses at a break, stopped again after each of them.
            finished ? state.Minutes > MatchEngine.FullTime || state.Shootout ? "the end" : "full-time"
            : state.Minute == MatchEngine.FullTime ? "full-time"
            : state.Minute == MatchEngine.FullTime + 15 ? "half-time in extra time"
            : state.Minute == MatchEngine.HalfTime ? "half-time" : null,
            state.Shootout ? state.HomePens : null, state.Shootout ? state.AwayPens : null);
    }

    static LivePlayerView LivePlayer(LiveLine l, Dictionary<long, SquadPlayer> known)
    {
        var p = known.GetValueOrDefault(l.PlayerId);
        return new LivePlayerView(l.PlayerId, p?.Name ?? "?", Positions.Names[l.Position], l.OnPitch, l.MinuteOn,
            l.OnPitch ? 0 : l.MinuteOff, l.Goals, l.Assists, l.Yellow, l.Red, l.InjuryDays > 0, (int)Math.Round(l.Fitness), l.Shots,
            p?.LevelAt(l.Position) ?? 0);
    }

}
