using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// One contest per job (docs/manager-standing.md, step 5).
//
// Every open job, a club's or a country's, goes to the best of the men a board could get, read the
// way you are read: the men out of work its country has heard of, and the men a step below doing
// better than their jobs, unless their club holds them to their contract on a knife-edge. Each is
// weighed with the same factors as you (CareerGame.JobCase), and the best is asked. He says yes or
// no from his own situation: a bigger job he takes; a smaller one only if it is not too far below
// the biggest he has held, and how far that is depends on what he has won, his age, whether it is
// at home, and how long he has been out of work. Failing anybody, the club's own assistant steps
// up — a man new to the game.
//
// The shortlist you are compared with is this same contest: its first three names are real men.
public sealed partial class CareerGame
{
    /// <summary>A man a board considers, his case as it reads it, and his score on the job-size scale.</summary>
    internal sealed record JobCandidate(WorldManager Man, ManagerCase Case, int Score, bool InWork);

    /// <summary>How far below a job the club's own assistant is read: the man a board settles for when nobody better will come.</summary>
    const int AssistantBelow = 5;

    /// <summary>How much bigger than his own a job has to be before a man in work is looked at for it.</summary>
    const int MoveUpGap = 6;

    /// <summary>How far above anything he has held a job has to be before a man in work leaves his own for it.</summary>
    const int InWorkStep = 4;

    /// <summary>How far below the biggest job he has held a man takes one, before anything about him moves it.</summary>
    const int TakesBelow = 12;

    Dictionary<(long Club, string Opened, int Day), List<JobCandidate>>? _contests;

    /// <summary>A job as a contest reads it, whether or not it is on the market.</summary>
    VacancyRow JobAt(long club, string kind, DateOnly day, long? size = null) => new(club,
        _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }),
        Iso(day), Iso(day.AddDays(30)), "", size ?? StandingOf(club, kind), kind);

    /// <summary>
    /// Every man a board would consider for a job on <paramref name="day"/> who would say yes,
    /// best first. You are not among them: your application is weighed against them (CareerGame.Jobs).
    /// </summary>
    internal List<JobCandidate> CandidatesFor(VacancyRow v, DateOnly day, string? need = null)
    {
        _contests ??= [];
        var key = (v.ClubId, v.Opened, day.DayNumber);
        if (_contests.TryGetValue(key, out var kept)) return kept;
        var c = Require();
        need ??= v.Need ?? NeedOf(c, v);
        var size = (int)v.Reputation;
        var nation = NationOfClub(v.ClubId).Nation;
        var men = new List<(WorldManager Man, bool InWork)>();

        // men out of work (the job's country has to have heard of them, below)
        foreach (var m in _conn.Rows<WorldManager>($"SELECT {ManagerColumns} FROM career_manager WHERE status = 'free'"))
        {
            if (m.AgeIn(day.Year) >= OldestManager) continue;
            men.Add((m, false));
        }

        // men a step below doing better than their jobs, while the market has room for the job they
        // leave — half of it, so that contracts running out and sackings always find a place
        var open = _conn.Rows<string>("SELECT kind FROM career_vacancy").ToList();
        if (open.Count(k => k == "club") < MostVacancies / 2)
        {
            if (_contestRuns == null || _contestRunsDay != day.DayNumber) (_contestRuns, _contestRunsDay) = (ClubRuns(YourSeason(c)), day.DayNumber);
            var standings = ClubStandings();
            foreach (var r in _contestRuns)
            {
                if (r.Club == v.ClubId || (Managing(c) && r.Club == c.ClubId)) continue;
                var standing = standings.GetValueOrDefault(r.Club, 40);
                if (standing > size - MoveUpGap || standing < size - MoveUpReach) continue;
                if (r.Behind > -MoveUpPlaces || StillNew(r.Club, day, NewManagerDays) || HeldToContract(r, day)) continue;
                if (ManagerAt(r.Club) is { } m) men.Add((m, true));
            }
        }
        if (open.Count(k => k == "nation") < MostNationVacancies / 2)
            foreach (var (team, total, _) in NationVerdicts(day, c))
            {
                if (total > -MoveUpCredit || team == v.ClubId || team == c.NationClubId) continue;
                var standing = NationReputationOf(team);
                if (standing > size - MoveUpGap || standing < size - MoveUpReach) continue;
                if (StillNew(team, day, NewManagerDays) || InATournament(team, day)) continue;
                if (ManagerAt(team) is { } m) men.Add((m, true));
            }

        var list = new List<JobCandidate>();
        // a club does not take back a man whose spell there has just ended
        var gone = _conn.Rows<long>("SELECT manager_id FROM career_manager_spell WHERE club_id = @club AND ended >= @since",
            new { club = v.ClubId, since = Iso(day.AddYears(-2)) }).ToHashSet();
        foreach (var (m, inWork) in men.DistinctBy(x => x.Man.Id))
        {
            if (gone.Contains(m.Id)) continue;
            var k = ManagerCaseFor(m, day);
            // a man out of work has to be a name there; one in work is found by his results
            if (!inWork && FameLevel(FameIn(k.Fame, nation)) == 0) continue;
            // a man in work leaves his own job only for a real step above anything he has held
            if (inWork ? (int)v.Reputation < k.StepFrom + InWorkStep : !WouldTake(m, k, v, nation, day)) continue;
            var (score, _) = ScoreCase(k, v, need, 0);
            list.Add(new JobCandidate(m, k, score, inWork));
        }
        return _contests[key] = list.OrderByDescending(x => x.Score).ThenBy(x => x.Man.Id).ToList();
    }

    List<ClubRun>? _contestRuns;
    int _contestRunsDay;

    /// <summary>
    /// Whether a club keeps its man from a bigger job: on the knife-edge it would hold you on
    /// (CareerGame.Contract.ReleaseRefused) — a third of the season gone, a drop fight or a title
    /// race, and his contract not in its last six months.
    /// </summary>
    bool HeldToContract(ClubRun r, DateOnly day)
    {
        if (r.Final || r.Played < 10) return false;
        var ends = _conn.ExecuteScalar<string?>("SELECT contract_ends FROM career_manager WHERE club_id = @club AND status = 'work'",
            new { club = r.Club });
        if (ends is { Length: >= 10 } e && OnDay(e) <= day.AddDays(182)) return false;
        var clubs = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM club WHERE competition_id = @id", new { id = r.Competition });
        var drop = DropFrom(r.Competition) is var d and > 1 ? d : clubs;
        return r.Position >= drop - 2 || r.Position <= 2;
    }

    /// <summary>
    /// His answer, from his own situation: a job as big as the biggest he has held he takes; a
    /// smaller one only so far below it — less far for a man who has won things, further for an
    /// older one, further again at home and most of all his own country's team, and further the
    /// longer he has been out of work, at a pace set by his drive.
    /// </summary>
    internal bool WouldTake(WorldManager m, ManagerCase k, VacancyRow v, long nation, DateOnly day)
    {
        var size = (int)v.Reputation;
        if (size >= k.StepFrom) return true;
        var gap = (double)TakesBelow;
        gap -= Math.Min(9, 3 * k.Labels.Count(l => l.Key is "title" or "cups" or "continental" or "international" && l.Size >= size));
        var age = m.AgeIn(day.Year);
        if (age >= 55) gap += age - 55;
        if (m.NationId == nation)
        {
            gap += age >= 55 ? 15 : 5;
            if (v.Kind == "nation") gap += 20;
        }
        if (m.Status == "free" && m.Since is { } since)
        {
            var who = Personality.Of(Require().Seed, -m.Id);
            var drive = (who.DeterminationShare + who.AmbitionShare) / 2;
            var months = Math.Max(0, (day.DayNumber - OnDay(since).DayNumber) / 30.4);
            gap += months * (0.5 + 1.5 * drive);
        }
        return size >= k.StepFrom - gap;
    }

    /// <summary>
    /// Who a job goes to: the best man who will take it, whose own job falls open in turn while
    /// there is room on the market, or failing anybody better than the club's assistant, the
    /// assistant — a man new to the game.
    /// </summary>
    /// <param name="size">The job's size as the market had it, where it was on the market; its size today otherwise.</param>
    internal long FillJob(long club, string kind, DateOnly day, long? size = null)
    {
        var v = JobAt(club, kind, day, size);
        var best = CandidatesFor(v, day).FirstOrDefault(x => x.Score >= (int)v.Reputation - AssistantBelow);
        // a club with a B team thinks first of the man who runs it, as Madrid did of Zidane and
        // Barcelona of Guardiola: he has the job unless a name bigger than the job wants it
        // (docs/b-team-plan.md, More from real life 1)
        if (kind == "club" && LowerSides(club).FirstOrDefault() is > 0 and var reserve && ManagerAt(reserve) is { } coach
            && coach.AgeIn(day.Year) < OldestManager - 5 && (best == null || best.Score < (int)v.Reputation))
        {
            Appoint(coach.Id, club, day);
            ForgetContests();
            OpenVacancyAt(reserve, day, $"Their coach, {coach.Name}, has stepped up to run {ClubName(club)}", ClubKindOf(reserve));
            return coach.Id;
        }
        if (best == null) return NewManagerFor(club, kind, (int)v.Reputation, day);
        if (best.InWork && best.Man.ClubId is { } left)
        {
            Appoint(best.Man.Id, club, day);
            ForgetContests();
            OpenVacancyAt(left, day, $"Their manager, {best.Man.Name}, has left to take over {ClubName(club)}", ClubKindOf(left));
            return best.Man.Id;
        }
        Appoint(best.Man.Id, club, day);
        ForgetContests();
        return best.Man.Id;
    }

    /// <summary>A man taken by one job is not in the next contest: the day's readings start again.</summary>
    void ForgetContests()
    {
        _contests = null;
        _rivals = null;
        _worldCases = null;
        _worldCasesDay = null;
        _contestRuns = null;
    }
}
