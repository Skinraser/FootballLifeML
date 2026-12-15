using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The manager market: the jobs of the world that fall open, the ones you ask for and the ones
// you are offered, leaving a club and being asked to leave one.
//
// The world has no managers of its own — the database holds nations, competitions, clubs and
// players, and nobody else — so a vacancy here is not a man being sacked but a club between
// managers, which is all the career needs to know about it. A job nobody takes is filled by
// somebody unnamed when its month is up, exactly as a job you turn down would be.
//
// How big a job a club is, and how big a manager you are, are both read on the same 0-100 scale:
// a club's is where the strength of its first eleven places it among every club of the world, and
// yours is the reputation the board years have given you. A club will not look at a manager far
// below it, and will not be looked at by one far above.
public sealed partial class CareerGame
{
    /// <summary>
    /// How far above your own reputation a club will consider you before anything else is taken
    /// into account. <see cref="ReachFor"/> is the one the market actually uses.
    /// </summary>
    const int Reach = 20;

    /// <summary>Days a vacancy stays open before the club appoints somebody else.</summary>
    const int VacancyDays = 28;

    /// <summary>Days a club takes over an application, and days an approach stays on the table.</summary>
    const int DecideDays = 7;
    const int JobOfferDays = 14;

    /// <summary>Open jobs the world holds at once; past this the news has nothing new to report.</summary>
    const int MostVacancies = 60;

    /// <param name="Kind">"club", or "nation" for a country, which has no competition.</param>
    internal sealed record VacancyRow(long ClubId, long? CompetitionId, string Opened, string Closes, string Reason,
                                      long Reputation, string Kind, string? Need = null);

    /// <param name="Kind">application (you asked them) or approach (they asked you).</param>
    /// <param name="Job">"club" or "nation".</param>
    internal sealed record JobOfferRow(long Id, long ClubId, long? CompetitionId, string Kind, string Date, string Decides,
                                       string Expires, string Status, string? Note, string Job);

    // ---- how big a job is ----

    /// <summary>The best eleven a club of no standing at all can field, and the span above it.</summary>
    const double WeakestEleven = 55;
    const double ElevenSpan = 30;

    Dictionary<long, int>? _clubStandings;
    Dictionary<long, int>? _pyramidPlaces;

    /// <summary>
    /// How big a job every club is, 0-100: the strength of its best eleven laid straight on the
    /// one scale the manager market reads, where 0 is as weak as club football gets and 100 as
    /// strong as it gets.
    ///
    /// This used to be a percentile — how many of the world's clubs this one is better than — and
    /// that is the wrong question to ask here. Four thousand of the five thousand clubs in a world
    /// file are lower-division and reserve sides whose elevens sit within a few points of each
    /// other, so a percentile spent nearly its whole range on them and squeezed every league worth
    /// managing into the top three points of it: the Premier League came out 97-100 and the
    /// Championship 84-99, which told a manager nothing and left the ladder from 40 to 90 running
    /// through leagues nobody wants. Read off the strength itself the same clubs come out 80-98
    /// and 70-86, Moldova's top flight 27-57, and the rungs are where a career can stand on them
    /// (docs/reputation.md).
    /// </summary>
    internal Dictionary<long, int> ClubStandings()
    {
        if (_clubStandings != null) return _clubStandings;
        return _clubStandings = _conn.Rows<(long Club, double Strength)>(
                "SELECT club_id, strength FROM career_strength")
            .ToDictionary(r => r.Club, r => Standing(r.Strength));
    }

    /// <summary>One eleven's strength on that scale.</summary>
    internal static int Standing(double strength) =>
        Math.Clamp((int)Math.Round((strength - WeakestEleven) / ElevenSpan * 100), 0, 100);

    /// <summary>
    /// Where a club sits in the pyramid as a percentile: how many of the world's clubs it is
    /// better than. A different question from how big a job it is, and the right one for what a
    /// club's coaching looks like, which is about how far up the pyramid its money comes from.
    /// </summary>
    internal Dictionary<long, int> PyramidPlaces()
    {
        if (_pyramidPlaces != null) return _pyramidPlaces;
        var rows = _conn.Rows<(long Club, double Strength)>(
            "SELECT club_id, strength FROM career_strength ORDER BY strength").ToList();
        var result = new Dictionary<long, int>();
        for (var i = 0; i < rows.Count; i++)
            result[rows[i].Club] = rows.Count < 2 ? 50 : (int)Math.Round(i * 100.0 / (rows.Count - 1));
        return _pyramidPlaces = result;
    }

    internal int PyramidPlaceOf(long club) => PyramidPlaces().GetValueOrDefault(club, 50);

    /// <summary>The strengths are stored again every season, so what they rank is dropped with them.</summary>
    void ForgetClubReputations()
    {
        _clubStandings = null;
        _pyramidPlaces = null;
    }

    int ReputationOf(long club) => ClubStandings().GetValueOrDefault(club, 40);

    /// <summary>How big a job this is, whichever kind it is.</summary>
    internal int StandingOf(long club, string kind) => kind == "nation" ? NationReputationOf(club) : ReputationOf(club);

    // ---- the state ----

    /// <summary>Whether you are in a job. A career between jobs still names the club it was last at.</summary>
    internal bool Managing(Row c) => c.UnemployedSince == null && !_beforeYouArrived && Arrives() == null;

    /// <summary>
    /// Set while a new career plays through the football of its season that came before its first
    /// day. A league played over the calendar year is half way through on 1 July — Georgia's
    /// opens in February — and those matches, your club's and its cup ties among them, were
    /// played before you were appointed: by the world, like anybody else's, not left for you.
    /// </summary>
    bool _beforeYouArrived;

    /// <summary>The club whose matches are yours to play: none while you are between jobs.</summary>
    internal long? MyClub(Row c) => Managing(c) ? c.ClubId : null;

    /// <summary>
    /// The same for a caller outside the engine: the club whose matches are yours, and null while
    /// you are between jobs. <c>Info().ClubId</c> is not it — a career out of work still names the
    /// club it was last at, so that the screens can say whose manager you were.
    /// </summary>
    public long? MyClubId() => Current is { } c ? MyClub(c) : null;

    /// <summary>
    /// The club you are running, for the work only a manager in a job can do: picking a side,
    /// training it, hiring its staff, spending its money. Between jobs there is no such club —
    /// the career still names the one you were last at, but it is not yours to run any more, so
    /// everything that would run it refuses rather than quietly running your old one.
    /// </summary>
    internal long AtWork(Row c) => MyClub(c)
        ?? throw new InvalidOperationException("you are between jobs; that club isn't yours to run any more");

    /// <inheritdoc cref="AtWork(Row)"/>
    internal long AtWork() => AtWork(Require());

    /// <summary>Opens the first spell, when a career begins.</summary>
    void BeginFirstJob(Row c, DateOnly day) => _conn.Execute("""
        INSERT INTO career_job (club_id, competition_id, started, why) VALUES (@club, @competition, @day, 'appointed')
        """, new { club = c.ClubId, competition = c.CompetitionId, day = Iso(day) });

    // ---- the jobs of the world falling open ----

    /// <summary>
    /// The clubs whose season has gone badly enough wrong to cost a manager his job. A club is
    /// judged against what its own squad says it should be doing: a strong side in the bottom
    /// half is in trouble where a weak one is not.
    /// </summary>
    internal int OpenVacancies(DateOnly day, int season)
    {
        var c = Require();
        if (WorldLeagues().Count == 0) return 0;
        var room = MostVacancies - (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy");
        if (room <= 0) return 0;
        var already = _conn.Rows<long>("SELECT club_id FROM career_vacancy").ToHashSet();
        var pushed = PushedClubs(day);
        var reputations = ClubStandings();
        var candidates = new List<(long Club, long Competition, int Behind, string Reason)>();
        foreach (var run in ClubRuns(season))
        {
            // your own job is not in the world's gift, and a club already between managers
            // cannot part with one
            if (Managing(c) && run.Club == c.ClubId) continue;
            if (already.Contains(run.Club)) continue;
            // a board parts with its manager once the side is further below where its squad
            // should be than that board will stand, and not while the man is new to it
            // a board you have offered yourself to and that would have you stands less
            if (run.Behind < ClubPatience(c, run.Club) - (pushed.Contains(run.Club) ? PitchPush : 0)) continue;
            if (StillNew(run.Club, day, NewManagerDays)) continue;
            candidates.Add((run.Club, run.Competition, run.Behind, run.Final
                ? $"Finished {Ordinal(run.Position)} in the {run.League}, with a squad built for {Ordinal(run.Expected)}"
                : $"{Ordinal(run.Position)} in the {run.League} after {run.Played} matches, with a squad built for {Ordinal(run.Expected)}"));
        }
        if (candidates.Count == 0) return 0;
        // The whole world is looked at before any job is opened, and only then are they cut to
        // the few the news can hold. Taking the first ones found instead would mean the same
        // leagues every month — the big European ones, which come first — and a manager starting
        // at the bottom would never see a job he could actually take.
        // the worst crises first: a club furthest below its squad is the story of the month. Among
        // crises as deep as each other the order is spread over the world by a fixed mix of the
        // club's id, so the European leagues, whose ids come first, do not take every place
        var taken = candidates.OrderByDescending(t => t.Behind)
            .ThenBy(t => unchecked((ulong)t.Club * 0x9E3779B97F4A7C15UL)).Take(room).ToList();
        _conn.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@club, @competition, @opened, @closes, @reason, @reputation, 'club')
            ON CONFLICT(club_id) DO NOTHING
            """, taken.Select(t => new
        {
            club = t.Club, competition = t.Competition, opened = Iso(day), closes = Iso(day.AddDays(VacancyDays)),
            reason = t.Reason, reputation = reputations.GetValueOrDefault(t.Club, 40),
        }));
        foreach (var t in taken) ManagerLeaves(t.Club, day, "sacked", t.Reason);
        return taken.Count;
    }

    /// <param name="Behind">Places below where its squad should have it: below 0 it is doing better.</param>
    /// <param name="Competition">The league the club plays in now, which after a season over may not be the one it finished in.</param>
    internal sealed record ClubRun(long Club, long Competition, string League, int Position, int Played, int Expected, bool Final)
    {
        public int Behind => Position - Expected;
    }

    /// <summary>
    /// Every club of the world's leagues against where its squad should have it: the table as it
    /// stands once a league is a few weeks in, and the season just finished before that. This goes
    /// over every league of the world, so a caller reads it once.
    /// </summary>
    internal List<ClubRun> ClubRuns(int season)
    {
        var runs = new List<ClubRun>();
        foreach (var league in WorldLeagues())
        {
            var live = Table(league.CompetitionId, season: season);
            // a league a few weeks in has told you nothing yet about this season — but between one
            // season and the next it is the one just finished that boards judge their managers on,
            // which is when most of them go
            var table = live.Count >= 4 && live.Max(r => r.Played) >= 6
                ? live.Select(r => (r.ClubId, r.Position, r.Played, Final: false)).ToList()
                : FinishedTable(league.CompetitionId);
            if (table.Count < 4) continue;
            // where each club was expected to finish, read from the strengths the season stored
            // rather than from its squad: loading a few thousand squads would cost the season minutes
            var strengths = Strengths(table.Select(r => r.ClubId));
            var ranks = table.Select(r => r.ClubId).OrderByDescending(id => strengths.GetValueOrDefault(id))
                .Select((id, i) => (id, rank: i + 1)).ToDictionary(x => x.id, x => x.rank);
            List<long> finals = table.Where(r => r.Final).Select(r => r.ClubId).ToList();
            var now = finals.Count == 0 ? [] : _conn.Rows<(long Id, long? Competition)>(
                    "SELECT id, competition_id FROM club WHERE id IN @finals", new { finals })
                .ToDictionary(x => x.Id, x => x.Competition);
            foreach (var row in table)
                runs.Add(new ClubRun(row.ClubId,
                    row.Final ? now.GetValueOrDefault(row.ClubId) ?? league.CompetitionId : league.CompetitionId,
                    league.Name, row.Position, row.Played, ranks.GetValueOrDefault(row.ClubId, table.Count), row.Final));
        }
        return runs;
    }

    /// <summary>
    /// A league's last finished season as it ended, for the weeks before the next has told anyone
    /// anything. Only one the career played: the real season before it began is already history,
    /// and its managers were judged on it in the real world. A club that has gone down or up since
    /// is judged with the clubs it finished among.
    /// </summary>
    List<(long ClubId, int Position, int Played, bool Final)> FinishedTable(long competition)
    {
        var last = _conn.ExecuteScalar<long?>("SELECT max(season) FROM career_league_final WHERE competition_id = @competition",
            new { competition });
        if (last is not { } season) return [];
        var played = _conn.ExecuteScalar<long>("""
            SELECT EXISTS (SELECT 1 FROM fixture WHERE season = @season AND competition_id = @competition AND home_goals IS NOT NULL)
            """, new { season, competition }) != 0;
        if (!played) return [];
        return _conn.Rows<(long Club, long Position)>(
                "SELECT club_id, position FROM career_league_final WHERE season = @season AND competition_id = @competition ORDER BY position",
                new { season, competition })
            .Select(r => (r.Club, (int)r.Position, 0, true)).ToList();
    }

    /// <summary>A job nobody took: the club appoints somebody else, and anything you had in for it falls away.</summary>
    void FillVacancies(DateOnly day, int season)
    {
        var gone = _conn.Rows<(long Club, string Name)>("""
            SELECT v.club_id, cl.name FROM career_vacancy v JOIN club cl ON cl.id = v.club_id WHERE v.closes <= @day
            """, new { day = Iso(day) });
        if (gone.Count == 0) return;
        foreach (var (club, name) in gone)
        {
            var mine = _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_job_offer WHERE club_id = @club AND status = 'open'", new { club }) > 0;
            _conn.Execute("UPDATE career_job_offer SET status = 'gone' WHERE club_id = @club AND status = 'open'", new { club });
            if (mine)
                Send(day, "job", $"{name} have appointed a manager",
                     $"{name} have given the job to someone else. Your interest in it has come to nothing.", importance: Importance.Stop,
                     data: JobCard("filled", club));
        }
        // whoever takes a job came from somewhere: the man doing best a step below it moves up, and
        // the job he leaves falls open in turn (CareerGame.ManagerMoves); failing him, one of the men
        // out of work, or somebody new (CareerGame.ManagerPeople). Each is given his time like anybody else
        var filled = _conn.Rows<(long Club, string Kind, long Reputation)>(
            "SELECT club_id, kind, reputation FROM career_vacancy WHERE closes <= @day", new { day = Iso(day) });
        _conn.Execute("DELETE FROM career_vacancy WHERE closes <= @day", new { day = Iso(day) });
        MoveManagersUp(day, season, filled);
    }

    // ---- being approached ----

    /// <summary>
    /// A club with a job open that likes the look of you. It asks rather than waits: a manager
    /// doing well, or one out of work and within its reach, is worth a call.
    /// </summary>
    void ApproachMe(DateOnly day)
    {
        // a manager whose first job is waiting for him in January is not on the market
        if (_beforeYouArrived) return;
        var c = Require();
        // one conversation at a time: a club will not talk to a manager who is already talking
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_job_offer WHERE status = 'open' AND kind = 'approach'") > 0) return;
        var me = CaseFor(c);
        var (candidates, watching) = MayCall(c, me, day);
        if (candidates.Count == 0) return;
        // a club asks when you clear its bar by enough to be worth the call: by more when you are
        // in a job, which it would have to prise you out of, than when you are free. A club that
        // has been watching you needs less, and one you told you were interested needs less again.
        var margin = Managing(c) ? ApproachMarginInWork : ApproachMarginOutOfWork;
        var pick = candidates
            .Select(v => (v, j: Weigh(c, me, v, day), w: watching.TryGetValue(v.ClubId, out var w) ? w : (bool?)null))
            .Where(x => x.j.Score + x.j.Taste >= x.j.Bar + margin - (x.w is { } told ? told ? 4 : 2 : 0))
            .OrderByDescending(x => x.w == true).ThenByDescending(x => x.w != null)
            .ThenByDescending(x => x.v.Reputation).ThenBy(x => x.v.ClubId)
            .Select(x => x.v).FirstOrDefault();
        if (pick == null) return;
        var name = ClubName(pick.ClubId);
        // a club job while you hold one: your board is asked first (CareerGame.Contract)
        var permission = pick.Kind == "club" ? PermissionToTalk(c, pick.ClubId, day) : (Granted: true, Said: "");
        if (!permission.Granted)
        {
            var blocked = Offer(pick, "approach", day, decides: day, expires: day, note: permission.Said);
            _conn.Execute("UPDATE career_job_offer SET status = 'blocked' WHERE id = @blocked", new { blocked });
            Send(day, "job", $"Your board would not let {name} talk to you", permission.Said, data: JobCard("blocked", pick.ClubId, pick.Kind));
            return;
        }
        var id = Offer(pick, "approach", day, decides: day, expires: day.AddDays(JobOfferDays),
            note: $"{name} would like you to take over.");
        Send(day, "job", $"{name} want to talk to you",
             $"{name} are looking for a manager — {pick.Reason} — and have asked whether you would take the job. " +
             (permission.Said.Length > 0 ? permission.Said + " " : "") +
             $"You have until {Iso(day.AddDays(JobOfferDays))} to answer.", "job", id, Importance.Alert,
             data: JobCard("approach", pick.ClubId, pick.Kind, id, pick.Reason, day.AddDays(JobOfferDays)));
    }

    /// <summary>
    /// The open jobs whose club may call you this week, before any of them has weighed you: near
    /// enough the size of what you have held, not yours already, not asked before, and of a kind
    /// you said you are looking for. With them, the clubs watching you and whether you told them.
    /// </summary>
    internal (List<VacancyRow> Jobs, Dictionary<long, bool> Watching) MayCall(Row c, ManagerCase me, DateOnly day)
    {
        // the longer you are out of work the further down you will look, as a manager does: a
        // career with nothing near its last job would otherwise never be offered anything
        var weeksOut = c.UnemployedSince is { } since
            ? Math.Max(0, (c.Date.DayNumber - DateOnly.ParseExact(since, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber) / 7)
            : 0;
        var floor = me.Biggest - 30 - weeksOut * 3;
        // a club that has already talked to you about this job, either way, does not ask again
        var asked = _conn.Rows<(long Club, string Date)>("SELECT club_id, date FROM career_job_offer")
            .ToLookup(x => x.Club, x => x.Date);
        var watching = WatchList();
        // a club you offered yourself to that said it would keep you in mind counts as one you told
        foreach (var club in PushedClubs(day)) watching[club] = true;
        // a manager who has said he is not looking is not called — except by a club he told he
        // would listen to, or one he offered himself to, which is him asking
        var looking = Looking();
        var candidates = Vacancies()
            .Where(v => (v.Kind == "nation" ? looking.Nation : looking.Club) || watching.GetValueOrDefault(v.ClubId))
            .Where(v => v.Reputation >= floor || watching.ContainsKey(v.ClubId))
            .Where(v => v.ClubId != c.NationClubId && (!Managing(c) || v.ClubId != c.ClubId))
            .Where(v => !asked[v.ClubId].Any(d => string.CompareOrdinal(d, v.Opened) >= 0))
            .ToList();
        return (candidates, watching);
    }

    /// <summary>Whether you want clubs, and countries, to come to you with their jobs. Both until you say otherwise.</summary>
    internal (bool Club, bool Nation) Looking()
    {
        var row = _conn.Rows<(long Club, long Nation)>("SELECT club, nation FROM career_looking WHERE id = 1");
        return row.Count == 0 ? (true, true) : (row[0].Club != 0, row[0].Nation != 0);
    }

    /// <summary>
    /// Tells the market whether you are looking for a club job, or a national one. Not looking,
    /// nobody calls you about one — only a club you told you would listen to, or offered yourself
    /// to. You can still apply for any job yourself.
    /// </summary>
    public JobsView SetLooking(string job, bool on)
    {
        if (job is not ("club" or "nation")) throw new InvalidOperationException("job is club or nation");
        Require();
        var (club, nation) = Looking();
        if (job == "club") club = on; else nation = on;
        _conn.Execute("""
            INSERT INTO career_looking (id, club, nation) VALUES (1, @club, @nation)
            ON CONFLICT(id) DO UPDATE SET club = excluded.club, nation = excluded.nation
            """, new { club = club ? 1 : 0, nation = nation ? 1 : 0 });
        return Jobs();
    }

    long Offer(VacancyRow v, string kind, DateOnly date, DateOnly decides, DateOnly expires, string? note) =>
        _conn.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note, job)
            VALUES (@club, @competition, @kind, @date, @decides, @expires, 'open', @note, @job)
            RETURNING id
            """, new
        {
            club = v.ClubId, competition = v.CompetitionId, kind, date = Iso(date),
            decides = Iso(decides), expires = Iso(expires), note, job = v.Kind,
        });

    // ---- asking for a job ----

    /// <summary>Puts your name in for a job that is open. The club answers within the week.</summary>
    public string Apply(long clubId)
    {
        var c = Require();
        var day = c.Date;
        var v = Vacancy(clubId) ?? throw new InvalidOperationException("that job is not open");
        if (v.Kind == "club" ? Managing(c) && clubId == c.ClubId : c.NationClubId == clubId)
            throw new InvalidOperationException("you already have that job");
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_job_offer WHERE club_id = @club AND status = 'open'", new { club = clubId }) > 0)
            throw new InvalidOperationException("you are already talking to that club");
        if (TurnedDownUntil(clubId, day) is { } again)
            throw new InvalidOperationException(
                $"they turned you down lately and will not read another application before {again.ToString("d MMMM", CultureInfo.InvariantCulture)}");
        var name = ClubName(clubId);
        var decides = DecidesOn(v, day);
        var id = Offer(v, "application", day, decides: decides, expires: decides.AddDays(1),
            note: $"You have applied to manage {name}.");
        // the board asks to see you: three questions, answered before it decides (CareerGame.Shortlist)
        var me = CaseFor(c);
        SetInterview(id, c, v, Weigh(c, me, v, decides), me);
        // "Argentinos Jrs." already ends a sentence; a second full stop after it reads as a typo
        return $"Your application is with {name.TrimEnd('.')}. They want to interview you, and will answer by "
               + $"{decides.ToString("d MMMM", CultureInfo.InvariantCulture)}.";
    }

    /// <summary>The day a club answers an application made today: a week, or the day before the job closes.</summary>
    internal static DateOnly DecidesOn(VacancyRow v, DateOnly day)
    {
        var closes = DateOnly.ParseExact(v.Closes, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var week = day.AddDays(DecideDays);
        return week < closes ? week : closes.AddDays(-1) < day ? day : closes.AddDays(-1);
    }

    /// <summary>
    /// The first day a club that turned you down will read you again: a board that said no does
    /// not change its mind because the same letter came back the next morning.
    /// </summary>
    internal DateOnly? TurnedDownUntil(long clubId, DateOnly day)
    {
        var last = _conn.ExecuteScalar<string?>(
            "SELECT max(decides) FROM career_job_offer WHERE club_id = @clubId AND kind = 'application' AND status = 'rejected'", new { clubId });
        if (last == null) return null;
        var until = DateOnly.ParseExact(last, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(ReapplyDays);
        return until > day ? until : null;
    }

    /// <summary>The applications a club has had long enough to think about.</summary>
    void DecideApplications(DateOnly day)
    {
        var c = Require();
        var due = _conn.Rows<JobOfferRow>($"""
            SELECT {JobOfferColumns} FROM career_job_offer WHERE kind = 'application' AND status = 'open' AND decides <= @day
            """, new { day = Iso(day) });
        if (due.Count == 0) return;
        var me = CaseFor(c);
        foreach (var o in due)
        {
            var name = ClubName(o.ClubId);
            // a job that has gone was settled by FillVacancies, which tells you so itself
            if (Vacancy(o.ClubId) is not { } v) continue;
            // the case for you against the best of the others they could get (CareerGame.JobCase),
            // and how the interview went, judged by what the board wants today
            var weighed = Weigh(c, me, v, day);
            var (points, said) = InterviewLanded(o.Id, SceneFor(c, v, weighed.Need, me, weighed.Rivals));
            var interview = said.Count == 0 ? "" : " " + string.Join(" ", said);
            var allowed = o.Job == "club" ? PermissionToTalk(c, o.ClubId, day) : (Granted: true, Said: "");
            if (weighed.Score + weighed.Taste + points >= weighed.Bar && !allowed.Granted)
            {
                // they wanted you; your board would not let them have you (CareerGame.Contract)
                _conn.Execute("UPDATE career_job_offer SET status = 'blocked', decides = @day, note = @note WHERE id = @id",
                    new { id = o.Id, day = Iso(day), note = allowed.Said });
                Send(day, "job", $"Your board would not let {name} talk to you",
                     $"{name} liked your application.{interview} {allowed.Said}", importance: Importance.Stop,
                     data: JobCard("blocked", o.ClubId, o.Job));
            }
            else if (weighed.Score + weighed.Taste + points >= weighed.Bar)
            {
                _conn.Execute("UPDATE career_job_offer SET status = 'open', kind = 'approach', expires = @expires, note = @note WHERE id = @id",
                    new { id = o.Id, expires = Iso(day.AddDays(JobOfferDays)), note = $"{name} have offered you the job." });
                Send(day, "job", $"{name} have offered you the job",
                     $"{name} liked your application and would like you to take over.{interview} You have until {Iso(day.AddDays(JobOfferDays))} to answer.",
                     "job", o.Id, Importance.Alert, data: JobCard("offered", o.ClubId, o.Job, o.Id, null, day.AddDays(JobOfferDays)));
            }
            else
            {
                _conn.Execute("UPDATE career_job_offer SET status = 'rejected', decides = @day WHERE id = @id", new { id = o.Id, day = Iso(day) });
                Send(day, "job", $"{name} have turned you down",
                     $"{name} have thanked you for your interest and gone with {AsNamed(weighed.Rivals.FirstOrDefault()?.Name)}.{interview}",
                     importance: Importance.Stop,
                     data: JobCard("refused", o.ClubId, o.Job));
            }
        }
    }

    /// <summary>An offer you neither took nor turned down goes off the table.</summary>
    void ExpireJobOffers(DateOnly day)
    {
        var late = _conn.Rows<JobOfferRow>($"""
            SELECT {JobOfferColumns} FROM career_job_offer WHERE status = 'open' AND kind = 'approach' AND expires < @day
            """, new { day = Iso(day) });
        foreach (var o in late)
        {
            _conn.Execute("UPDATE career_job_offer SET status = 'expired' WHERE id = @id", new { id = o.Id });
            Send(day, "job", $"{ClubName(o.ClubId)} have withdrawn their offer",
                 $"{ClubName(o.ClubId)} waited as long as they could and have moved on.", importance: Importance.Stop,
                 data: JobCard("withdrawn", o.ClubId, o.Job));
        }
    }

    // ---- taking a job, and leaving one ----

    /// <summary>Takes a job you have been offered. You leave your club the same day.</summary>
    public string AcceptJob(long offerId)
    {
        var c = Require();
        var o = JobOffer(offerId) ?? throw new InvalidOperationException("no such offer");
        if (o.Status != "open" || o.Kind != "approach") throw new InvalidOperationException("that offer is no longer open");
        return o.Job == "nation" ? TakeTheCountry(c, o) : TakeTheClub(c, o);
    }

    string TakeTheClub(Row c, JobOfferRow o)
    {
        var day = c.Date;
        var from = Managing(c) ? ClubName(c.ClubId) : null;
        var to = ClubName(o.ClubId);
        var competition = o.CompetitionId ?? throw new InvalidOperationException("that club plays in no league");
        // the new club's league keeps the career's books from here on, so its clubs need the
        // contracts and the budgets that until now only your own league had
        var squads = Squads(competition, day);
        if (!squads.ContainsKey(o.ClubId)) throw new InvalidOperationException("that club has no squad to manage");
        EnsurePeople(squads, c.SeasonYear, day);
        EnsureFinances(squads, day);

        if (Managing(c)) WriteSeasonLeft(c, day, "left for " + to);
        using (var tx = _conn.BeginTransaction())
        {
            if (Managing(c))
            {
                _conn.Execute("UPDATE career_job SET ended = @day, why = @why WHERE ended IS NULL AND kind = 'club'",
                    new { day = Iso(day), why = "left for " + to }, tx);
                CloseContract(day, "left for " + to, tx);
            }
            _conn.Execute("""
                INSERT INTO career_job (club_id, competition_id, started, why, kind)
                VALUES (@club, @competition, @day, 'appointed', 'club')
                """, new { club = o.ClubId, competition, day = Iso(day) }, tx);
            _conn.Execute("""
                UPDATE career SET club_id = @club, competition_id = @competition, board_confidence = @confidence, unemployed_since = NULL
                WHERE id = 1
                """, new { club = o.ClubId, competition, confidence = Board.StartConfidence }, tx);
            // a new league is a new set of clubs whose football you read numbers about
            // (docs/match-detail.md)
            ForgetRecorded();
            ForgetFans();
            CloseOffer(tx, o.Id, o.ClubId);
            // the squad you have just left behind is not yours to pick
            _conn.Execute("DELETE FROM career_lineup", transaction: tx);
            // nor are its warnings yours to answer: an injury or an unhappy player at the club
            // you walked out on is filed, not put in front of you at the new one
            _conn.Execute("UPDATE message SET read = 1 WHERE read = 0 AND importance = @alert",
                new { alert = Importance.Alert }, tx);
            tx.Commit();
        }
        // the ties drawn while you were elsewhere: those of the club you left are the world's,
        // those of the club you have taken are yours (CareerGame.Draws)
        if (from != null) ReleaseDrawnTies(c.ClubId);
        ClaimDrawnTies(o.ClubId, day);
        BoardStarts(day, "Your first day");
        // the contract agreed before you signed, or the board's own figure (CareerGame.Contract)
        var (seasons, relegation) = AgreedJobContract(o.Id);
        EnsureContract(Require(), day, seasons ?? ReadContractLength(Require(), o.ClubId, day, first: true).Seasons, relegation);
        // the coaching team the club has always had becomes a team of people you can change
        EnsureStaffAt(o.ClubId, day);
        // the deals you inherit are reviewed against your new club's place, not your old one's
        ForgetSponsorReview();
        // the club you walked out on now has a job open of its own
        if (from != null) OpenVacancyAt(c.ClubId, day, $"{from} are looking for a manager");
        // what the board expects of you here, asked on the day you walk in rather than whenever a
        // screen is next opened: a season taken over in January is read from the table as it
        // stands today (CareerGame.MidSeason)
        if (Current is { } now)
        {
            EnsureObjectives(now, day);
            // and what it promised you before you signed becomes its word (CareerGame.JobPromises)
            PromisesOnJoining(now, o, day);
        }
        AutoPick();
        Send(day, "board", $"Welcome to {to}", $"The board welcomes {c.ManagerName} as the new manager of {to}.", data: JobCard("appointed", o.ClubId));
        return from == null ? $"You are the manager of {to}." : $"You have left {from} for {to}.";
    }

    /// <summary>
    /// Takes a country. A national job is held beside a club one rather than instead of it: the
    /// country plays only in its windows, and your club's season goes on around them.
    /// </summary>
    string TakeTheCountry(Row c, JobOfferRow o)
    {
        var day = c.Date;
        var from = c.NationClubId is { } had ? ClubName(had) : null;
        var to = ClubName(o.ClubId);
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE career_job SET ended = @day, why = @why WHERE ended IS NULL AND kind = 'nation'",
                new { day = Iso(day), why = "left for " + to }, tx);
            _conn.Execute("""
                INSERT INTO career_job (club_id, competition_id, started, why, kind)
                VALUES (@club, NULL, @day, 'appointed', 'nation')
                """, new { club = o.ClubId, day = Iso(day) }, tx);
            _conn.Execute("UPDATE career SET nation_club_id = @club WHERE id = 1", new { club = o.ClubId }, tx);
            CloseOffer(tx, o.Id, o.ClubId);
            tx.Commit();
        }
        if (c.NationClubId is { } left) OpenVacancyAt(left, day, $"{from} are looking for a manager", "nation");
        // the stages already drawn are yours from today: the old country's go back to the world
        SyncCountryNights();
        SyncCountryFriendlies();
        Send(day, "board", $"You are the manager of {to}",
             $"The association has appointed {c.ManagerName} manager of {to}. Your squad is yours to pick when the next window opens.",
             data: JobCard("appointed", o.ClubId, "nation"));
        return from == null ? $"You are the manager of {to}." : $"You have left {from} for {to}.";
    }

    void CloseOffer(Microsoft.Data.Sqlite.SqliteTransaction tx, long offerId, long club)
    {
        _conn.Execute("UPDATE career_job_offer SET status = 'accepted' WHERE id = @id", new { id = offerId }, tx);
        // every other conversation is over the moment you sign
        _conn.Execute("UPDATE career_job_offer SET status = 'declined' WHERE status = 'open' AND id <> @id", new { id = offerId }, tx);
        _conn.Execute("DELETE FROM career_vacancy WHERE club_id = @club", new { club }, tx);
        _conn.Execute("""
            INSERT INTO career_manager_change (club_id, date) SELECT @club, game_date FROM career WHERE id = 1
            ON CONFLICT(club_id) DO UPDATE SET date = excluded.date
            """, new { club }, tx);
    }

    /// <summary>Turns a job down. It stays open for someone else.</summary>
    public string DeclineJob(long offerId)
    {
        var o = JobOffer(offerId) ?? throw new InvalidOperationException("no such offer");
        if (o.Status != "open") throw new InvalidOperationException("that offer is no longer open");
        _conn.Execute("UPDATE career_job_offer SET status = 'declined' WHERE id = @id", new { id = offerId });
        return $"You have turned {ClubName(o.ClubId)} down.";
    }

    /// <summary>
    /// Walks away from your club. You keep managing nobody until another job comes: the world
    /// plays on without you, and your old club's matches are played for it like any other.
    /// </summary>
    public string Resign(string job = "club")
    {
        var c = Require();
        if (job == "nation")
        {
            var country = c.NationClubId ?? throw new InvalidOperationException("you manage no country");
            var name = ClubName(country);
            LeaveJob(c, c.Date, "resigned", "nation");
            Send(c.Date, "board", $"You have resigned as manager of {name}",
                 $"{c.ManagerName} has stepped down as manager of {name}.", data: JobCard("resigned", country, "nation"));
            return $"You have resigned as manager of {name}.";
        }
        if (!Managing(c)) throw new InvalidOperationException("you have no club to resign from");
        var club = ClubName(c.ClubId);
        // a board that broke its word to you lately cannot hold the walk-out against you (CareerGame.JobPromises)
        var wronged = BoardBrokeItsWord(c, c.Date);
        LeaveJob(c, c.Date, "resigned", "club");
        if (!wronged) ReputationResigned(c, c.Date, club);
        Send(c.Date, "board", $"You have resigned as manager of {club}",
             wronged
                 ? $"{c.ManagerName} has left {club}, who broke their word to him. Nobody holds it against him. You are out of work until another club comes for you."
                 : $"{c.ManagerName} has left {club} by mutual consent. You are out of work until another club comes for you.",
             data: JobCard("resigned", c.ClubId));
        return $"You have resigned as manager of {club}.";
    }

    /// <summary>A board that has run out of patience. The same ending, written the other way round.</summary>
    void Sack(Row c, DateOnly day, string why)
    {
        var name = ClubName(c.ClubId);
        LeaveJob(c, day, "sacked", "club");
        ReputationSacked(c, day, name);
        Send(day, "board", $"{name} have sacked you",
             $"The board has lost patience: {why} {c.ManagerName} leaves {name} with immediate effect.", importance: Importance.Alert,
             data: JobCard("sacked", c.ClubId, why: why));
    }

    /// <summary>Ends the spell of one kind, and puts the club or the country back on the market.</summary>
    void LeaveJob(Row c, DateOnly day, string why, string kind)
    {
        var leaving = kind == "nation" ? c.NationClubId!.Value : c.ClubId;
        if (kind == "club") WriteSeasonLeft(c, day, why);
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE career_job SET ended = @day, why = @why WHERE ended IS NULL AND kind = @kind",
                new { day = Iso(day), why, kind }, tx);
            if (kind == "club") CloseContract(day, why, tx);
            if (kind == "nation")
            {
                _conn.Execute("UPDATE career SET nation_club_id = NULL WHERE id = 1", transaction: tx);
                // its qualifiers still to play are the world's again (CareerGame.NationSide)
                DropCountryNights(leaving, tx);
            }
            else
            {
                _conn.Execute("UPDATE career SET unemployed_since = @day WHERE id = 1", new { day = Iso(day) }, tx);
                _conn.Execute("DELETE FROM career_lineup", transaction: tx);
                // the ties the club is drawn into are the world's to play now (CareerGame.Draws)
                _conn.Execute("""
                    DELETE FROM fixture
                    WHERE cup_tie_id IS NOT NULL AND home_goals IS NULL AND (home_club_id = @club OR away_club_id = @club)
                      AND cup_tie_id IN (SELECT id FROM career_cup_tie WHERE winner_club_id IS NULL AND home_goals IS NULL)
                    """, new { club = leaving }, tx);
                // the club's warnings went with the job (TakeTheClub)
                _conn.Execute("UPDATE message SET read = 1 WHERE read = 0 AND importance = @alert",
                    new { alert = Importance.Alert }, tx);
            }
            tx.Commit();
        }
        OpenVacancyAt(leaving, day, $"{ClubName(leaving)} are looking for a manager", kind);
    }

    /// <param name="how">How the man in the job, if there is one, leaves it: sacked, not renewed, left, retired.</param>
    void OpenVacancyAt(long club, DateOnly day, string reason, string kind = "club", string how = "left")
    {
        _conn.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            SELECT id, competition_id, @opened, @closes, @reason, @reputation, @kind FROM club
            WHERE id = @club AND (competition_id IS NOT NULL OR @kind = 'nation')
            ON CONFLICT(club_id) DO NOTHING
            """, new { club, opened = Iso(day), closes = Iso(day.AddDays(VacancyDays)), reason, kind, reputation = StandingOf(club, kind) });
        ManagerLeaves(club, day, how, reason);
    }

    /// <summary>
    /// Whether the board has seen enough. It only ever looks once your season has had time to
    /// say something, and acts once its confidence has fallen past what that board will stand.
    /// </summary>
    internal bool SackCheck(DateOnly day)
    {
        var c = Require();
        if (!Managing(c) || c.BoardConfidence >= Board.WarningBelow) return false;
        // time it promised you when you signed, or its word broken lately (CareerGame.JobPromises)
        if (Sheltered(c, day)) return false;
        // The crowd does not sack anybody on its own, and it does not put you in danger either —
        // the board's own patience is still the only thing that decides whether you are in
        // trouble. What a turned ground does is make trouble you are already in worse, which is
        // why it is counted after that gate and not before it (docs/fans.md). Counting it before
        // meant a weak side with a restless crowd could not survive a season at all.
        var crowd = MyClub(c) is { } at ? Sim.Fans.Pressure(Confidence(at)) : 0;
        var played = _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture f WHERE season = @s AND home_goals IS NOT NULL
              AND (home_club_id = @club OR away_club_id = @club) AND {NotFriendly("f")}
            """, new { s = YourSeason(c), club = c.ClubId });
        if (played < 8) return false;
        // A man who took the club over part-way through a season is judged against the season he
        // walked into. If the club stands higher than it did on the day he arrived, the run that
        // has the board grumbling has still carried it forward, and nobody is sacked for that —
        // whatever number the board named back in August, when the club was somewhere else
        // (CareerGame.MidSeason, docs/objectives.md).
        if (AboveWhereYouFoundThem(c)) return false;
        // how far below the warning line the board's confidence has fallen, with a turned crowd
        // pushing it further, against how much of that this board will stand
        if (Board.WarningBelow - c.BoardConfidence + crowd < BoardPatience(c, c.ClubId)) return false;
        var position = Table().FirstOrDefault(r => r.Yours)?.Position;
        var why = position == null
            ? "the results have not been good enough."
            : $"you are {Ordinal(position.Value)} after {played} matches.";
        if (crowd > 0) why += " The supporters have made their feelings plain, and the board has listened.";
        Sack(c, day, why);
        return true;
    }

    /// <summary>
    /// The market's day: jobs falling open, clubs making up their minds, and one being put to
    /// you. Returns the line the career stops on when something wants an answer from you.
    /// </summary>
    internal string? JobsDay(DateOnly day, int season)
    {
        var before = OpenOfferIds();
        FillVacancies(day, season);
        ExpireJobOffers(day);
        DecideApplications(day);
        // your contract: run out, read by the board, an offer waiting on you (CareerGame.Contract)
        // (its message stops the calendar itself; the rest of the day's market still runs)
        ContractDay(day);
        if (day.Day == 1) OpenVacancies(day, season);
        // a country's association decides the day after a campaign is over, or on the first day
        // after the tournament it was waiting out (CareerGame.NationReputation, CareerGame.Patience)
        SetNationalObjectives(day);
        JudgeNationalCampaigns(day);
        if (NationSackCheck(day)) return "Your country has sacked you.";
        OpenNationVacancies(day);
        // and the day after a qualifying campaign or a finals tournament, whether the association
        // keeps its manager for the next one (CareerGame.ManagerMoves)
        if (RenewNationalManagers(day)) return "Your country has not renewed your contract.";
        if (day.Day == 1) UpdateWatchList(day);
        WatchedJobsOpened(day);
        AnswerPitches(day);
        if (day.DayOfWeek == DayOfWeek.Monday)
        {
            if (SackCheck(day)) return "You have been sacked.";
            ApproachMe(day);
        }
        // an offer that was not there this morning is yours to answer, and the career stops on it
        var now = OpenOfferIds();
        var fresh = now.Except(before).ToList();
        if (fresh.Count == 0) return null;
        var o = JobOffer(fresh[0])!;
        return $"{ClubName(o.ClubId)} have offered you the job";
    }

    internal long OpenJobCount() => _conn.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy");

    List<long> OpenOfferIds() => _conn.Rows<long>("SELECT id FROM career_job_offer WHERE status = 'open' AND kind = 'approach'");

    /// <summary>The clubs of a league you have just joined get the budgets your old league's had.</summary>
    void EnsureFinances(Dictionary<long, List<SquadPlayer>> squads, DateOnly day)
    {
        using var tx = _conn.BeginTransaction();
        foreach (var (club, squad) in squads)
        {
            var value = squad.Sum(p => Economy.Value(p.Level, p.Age));
            _conn.Execute("""
                INSERT INTO career_club (club_id, balance, transfer_budget, wage_budget, wage_bill, running_cost)
                VALUES (@club, @balance, @transfer, @wage, @bill, @running)
                ON CONFLICT(club_id) DO NOTHING
                """, new
            {
                club, balance = Economy.Round(value * 0.3), transfer = Economy.Round(value * 0.15),
                wage = Economy.Round(WageBill(club, squad) * 1.15),
                bill = WageBill(club, squad), running = Sim.ClubFinance.Running(WageBill(club, squad)),
            }, tx);
        }
        tx.Commit();
    }

    // ---- what the screen shows ----

    const string JobOfferColumns = "id AS Id, club_id AS ClubId, competition_id AS CompetitionId, kind AS Kind, date AS Date, " +
                                   "decides AS Decides, expires AS Expires, status AS Status, note AS Note, job AS Job";

    /// <summary>Every open job. One the market has not looked at before gets its need here, read off the club's situation today.</summary>
    internal List<VacancyRow> Vacancies()
    {
        var list = _conn.Rows<VacancyRow>("""
            SELECT club_id AS ClubId, competition_id AS CompetitionId, opened AS Opened, closes AS Closes,
                   reason AS Reason, reputation AS Reputation, kind AS Kind, need AS Need
            FROM career_vacancy ORDER BY reputation DESC
            """).ToList();
        if (list.Any(v => v.Need == null) && Current is { } c) FillNeeds(c, list);
        return list;
    }

    VacancyRow? Vacancy(long club) => Vacancies().FirstOrDefault(v => v.ClubId == club);

    JobOfferRow? JobOffer(long id) =>
        _conn.Rows<JobOfferRow>($"SELECT {JobOfferColumns} FROM career_job_offer WHERE id = @id", new { id }).FirstOrDefault();

    /// <summary>Your standing, the jobs open to you, what is on the table, and the spells you have had.</summary>
    public JobsView Jobs()
    {
        _memo = [];
        try { return JobsNow(); }
        finally { _memo = null; }
    }

    JobsView JobsNow()
    {
        var c = Require();
        // only the clubs this screen mentions: the world has tens of thousands of them
        var wanted = Vacancies().Select(v => v.ClubId)
            .Concat(_conn.Rows<long>("SELECT club_id FROM career_job_offer WHERE status = 'open'"))
            .Concat(_conn.Rows<long>("SELECT club_id FROM career_job"))
            .Append(c.ClubId).Concat(c.NationClubId is { } n ? [n] : Array.Empty<long>()).Distinct().ToList();
        var names = _conn.Rows<(long Id, string Club, string? Competition, string? Nation, long? Confederation)>("""
            SELECT cl.id, cl.name, co.name, n.name, n.confederation FROM club cl
            LEFT JOIN competition co ON co.id = cl.competition_id LEFT JOIN nation n ON n.id = cl.nation_id
            WHERE cl.id IN @wanted
            """, new { wanted }).ToDictionary(x => x.Id);
        string Name(long id) => names.TryGetValue(id, out var x) ? x.Club : "?";

        var talking = _conn.Rows<JobOfferRow>($"SELECT {JobOfferColumns} FROM career_job_offer WHERE status = 'open'")
            .Select(o => new JobOfferView(o.Id, o.ClubId, Name(o.ClubId), names.GetValueOrDefault(o.ClubId).Competition,
                o.Kind, o.Date, o.Kind == "application" ? o.Decides : o.Expires, StandingOf(o.ClubId, o.Job), o.Note, o.Job,
                Place: o.Job == "club" ? LeaguePlaceOf(o.ClubId, c.SeasonYear) : null))
            .OrderBy(o => o.Kind == "approach" ? 0 : 1).ThenBy(o => o.Club, StringComparer.OrdinalIgnoreCase).ToList();
        // the latest no from each club still not reading you, so the screen can say who and until when
        var refused = _conn.Rows<JobOfferRow>($"""
                SELECT {JobOfferColumns} FROM career_job_offer WHERE kind = 'application' AND status = 'rejected' AND decides >= @from
                ORDER BY decides DESC
                """, new { from = Iso(c.Date.AddDays(-ReapplyDays)) })
            .GroupBy(o => o.ClubId).Select(g => g.First())
            .Where(o => TurnedDownUntil(o.ClubId, c.Date) != null)
            .Select(o => new JobOfferView(o.Id, o.ClubId, ClubName(o.ClubId), names.GetValueOrDefault(o.ClubId).Competition,
                o.Kind, o.Decides, Iso(TurnedDownUntil(o.ClubId, c.Date)!.Value), StandingOf(o.ClubId, o.Job), o.Note, o.Job,
                Status: "rejected"))
            .ToList();
        var open = talking.Select(o => o.ClubId).ToHashSet();
        var talkingOffer = talking.Where(o => o.Kind == "application").GroupBy(o => o.ClubId).ToDictionary(g => g.Key, g => (long?)g.First().Id);

        // the league the job is in is the one the vacancy was opened in, not the one the club is
        // in now: a club relegated since has already been moved, and naming its new division
        // beside a reason that speaks of the old one reads like a mistake
        var leagues = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM competition")
            .ToDictionary(x => x.Id, x => x.Name);
        var me = CaseFor(c);
        var vacancies = Vacancies()
            .Where(v => v.ClubId != c.NationClubId && (!Managing(c) || v.ClubId != c.ClubId))
            .Select(v =>
            {
                // the club's view of you, on the day it would answer if you applied today
                var decides = DecidesOn(v, c.Date);
                var weighed = Weigh(c, me, v, decides);
                var sl = Shortlist(weighed, talkingOffer.GetValueOrDefault(v.ClubId) is { } offer
                        ? InterviewSoFar(offer, SceneFor(c, v, weighed.Need, me, weighed.Rivals)) : 0,
                    ReadFor(c, me, v, weighed).Sentence);
                var (verdict, read, better) = Assess(weighed, v, c.Date);
                return new VacancyView(v.ClubId, Name(v.ClubId),
                    v.CompetitionId is { } id ? leagues.GetValueOrDefault(id) : null,
                    names.GetValueOrDefault(v.ClubId).Nation, v.Reason, v.Closes, (int)v.Reputation,
                    Within: true, Talking: open.Contains(v.ClubId), Kind: v.Kind,
                    Confederation: ConfederationName(names.GetValueOrDefault(v.ClubId).Confederation ?? 0),
                    Verdict: verdict, Read: read, Factors: weighed.Factors, Decides: Iso(decides),
                    TurnedDownUntil: TurnedDownUntil(v.ClubId, c.Date) is { } until ? Iso(until) : null,
                    Opened: v.Opened, BetterFrom: better is { } b ? Iso(b) : null,
                    Need: weighed.Need, NeedTitle: NeedWords(weighed.Need).Title, Wants: NeedWords(weighed.Need).Wants,
                    Shortlist: sl,
                    Interview: talkingOffer.GetValueOrDefault(v.ClubId));
            })
            .ToList();

        var spells = SpellViews();

        var managing = Managing(c);
        var looking = Looking();
        var league = managing && _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club = c.ClubId }) is { } lg
            ? leagues.GetValueOrDefault(lg) : null;
        return new JobsView(managing, managing ? ClubName(c.ClubId) : null, (int)c.Reputation, c.UnemployedSince,
            vacancies, talking, spells, c.NationClubId is { } team ? ClubName(team) : null, CeilingFor(c),
            ClubId: managing ? c.ClubId : null, ClubSize: managing ? StandingOf(c.ClubId, "club") : 0,
            ClubPlace: managing ? LeaguePlaceOf(c.ClubId, c.SeasonYear) : null, League: league,
            Board: (int)c.BoardConfidence, FormRead: me.FormRead, RecordRead: me.RecordRead, Biggest: me.Biggest,
            Refused: refused, LookingForClub: looking.Club, LookingForNation: looking.Nation, Contract: Contract());
    }

    /// <summary>Every job you have held, newest first, with your record in it.</summary>
    List<SpellView> SpellViews() =>
        _conn.Rows<(long Id, long Club, string Started, string? Ended, string? Why, string Kind)>("""
            SELECT id, club_id, started, ended, why, kind FROM career_job ORDER BY started DESC, id DESC
            """).Select(s => new SpellView(ClubName(s.Club), s.Started, s.Ended, s.Why ?? "",
                s.Kind == "nation" ? InternationalRecord(s.Club, s.Started) : RecordIn(s.Club, s.Started, s.Ended), s.Kind, s.Club)).ToList();

    /// <summary>A club's place in its league this season, once it has played a few games; null before that or with no league.</summary>
    int? LeaguePlaceOf(long club, int season)
    {
        if (_conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is not { } id) return null;
        var row = Table(id, season: season).FirstOrDefault(r => r.ClubId == club);
        return row is { Played: >= 3 } ? row.Position : null;
    }

    /// <summary>Takes back an application before the club has answered it.</summary>
    public string WithdrawApplication(long offerId)
    {
        var o = JobOffer(offerId) ?? throw new InvalidOperationException("no such application");
        if (o.Kind != "application" || o.Status != "open") throw new InvalidOperationException("that application is no longer open");
        _conn.Execute("UPDATE career_job_offer SET status = 'withdrawn' WHERE id = @id", new { id = offerId });
        return $"You have withdrawn your application to {ClubName(o.ClubId).TrimEnd('.')}.";
    }

    /// <summary>
    /// What you did at a club between two dates: the record of the spell, not of the club. The
    /// day's football is played before you walk in, so a match on the day you joined belongs to
    /// the man before you — which is also what keeps the two spells of a move on the same day
    /// from both claiming it.
    /// </summary>
    internal (int Played, int Won, int Drawn, int Lost) RecordIn(long club, string from, string? to)
    {
        var r = _conn.Rows<(long Won, long Drawn, long Lost)>($"""
            SELECT coalesce(sum((home_club_id = @club AND home_goals > away_goals) OR (away_club_id = @club AND away_goals > home_goals)), 0),
                   coalesce(sum(home_goals = away_goals), 0),
                   coalesce(sum((home_club_id = @club AND home_goals < away_goals) OR (away_club_id = @club AND away_goals < home_goals)), 0)
            FROM fixture f WHERE home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
              AND date > @from AND (@to IS NULL OR date <= @to) AND {NotFriendly("f")}
            """, new { club, from, to }).First();
        return ((int)(r.Won + r.Drawn + r.Lost), (int)r.Won, (int)r.Drawn, (int)r.Lost);
    }

    /// <summary>
    /// The season of the club you are leaving, as it stood the day you went: its league, its place
    /// and points, and how many matches it had played. A season you leave is still a season you
    /// managed, so it has its row beside the one of the club you finish it at. Nothing is written
    /// when the season was already written up (its league over before you left) or the club had
    /// played no league match of it yet.
    /// </summary>
    void WriteSeasonLeft(Row c, DateOnly day, string why)
    {
        var club = c.ClubId;
        var ys = YourSeason(c);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_season WHERE season = @ys AND club_id = @club", new { ys, club }) > 0) return;
        var played = _conn.ExecuteScalar<long?>("""
            SELECT competition_id FROM fixture
            WHERE season = @ys AND competition_id IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            GROUP BY competition_id ORDER BY count(*) DESC LIMIT 1
            """, new { ys, club });
        if (played is not { } competition) return;
        var table = Table(competition, season: ys);
        var mine = table.FirstOrDefault(r => r.ClubId == club);
        if (mine == null || mine.Played == 0) return;
        var group = mine.Group is { Length: > 0 } ? table.Where(r => r.Group == mine.Group).ToList() : table;
        var place = group.FindIndex(r => r.ClubId == club) + 1;
        var where = mine.Group is { Length: > 0 } g ? $" of the {g}" : "";
        var how = why == "sacked" ? "Sacked" : why == "resigned" ? "Resigned" : char.ToUpperInvariant(why[0]) + why[1..];
        var summary = $"{how} on {day.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} with {ClubName(club)} {Ordinal(place)}{where} on {mine.Points} points after {mine.Played} matches.";
        _conn.Execute("""
            INSERT INTO career_season (season, club_id, competition_id, position, points, board_confidence, summary, left_on, why, played)
            VALUES (@ys, @club, @competition, @place, @points, @confidence, @summary, @left, @why, @played)
            """, new { ys, club, competition, place, points = mine.Points, confidence = c.BoardConfidence, summary,
                       left = Iso(day), why, played = mine.Played });
    }
}
