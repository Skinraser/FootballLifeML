using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The two ways a job falls open besides a sacking (docs/manager-market.md, "Jobs that fall open").
//
//   a country's contract  A national manager is hired for a campaign. The day after a qualifying
//                         campaign or a finals tournament is judged, the association decides
//                         whether to keep him for the next one: not after a campaign that fell
//                         well short, and past four years not after any shortfall at all.
//   moving up             Whoever takes a job came from somewhere. When a job is filled, the
//                         manager doing best a step below it — a club well above where its squad
//                         should be, a country with credit from its campaigns — is the one who
//                         takes it, and the job he leaves falls open in turn.
//
// Neither is drawn on the day: both follow from how the job has gone and how long he has held it.
public sealed partial class CareerGame
{
    /// <summary>Of its patience, how much an association holds against its manager before it lets his contract run out.</summary>
    internal const double RenewalShare = 0.5;

    /// <summary>Years after which an association looks for somebody new unless the manager has earned more.</summary>
    internal const double NationTermYears = 4;

    /// <summary>Places above where its squad should be that make a club's manager the one bigger jobs look at.</summary>
    internal const int MoveUpPlaces = 4;

    /// <summary>A country's credit, in disappointments below zero, that makes its manager wanted elsewhere.</summary>
    internal const double MoveUpCredit = 0.5;

    /// <summary>How far below a job, on the standing scale, a manager can be and still be the one it takes.</summary>
    internal const int MoveUpReach = 12;

    /// <summary>
    /// Whether an association keeps its manager for the next campaign, from what it holds against
    /// him (in disappointments, below zero credit), what it stands, and how long he has had the job.
    /// Null when it keeps him; otherwise what it says.
    /// </summary>
    internal static string? NotRenewed(double held, double patience, double years)
    {
        if (held >= patience * RenewalShare) return "the association has not renewed the manager's contract";
        if (years >= NationTermYears && held > 0)
            return $"after {(int)Math.Floor(years)} years the association and its manager have gone their separate ways";
        return null;
    }

    /// <summary>When the manager a country had on the career's first day was appointed: up to four years before it.</summary>
    static DateOnly AppointedBeforeTheCareer(Row c, long team) =>
        OnDay(c.StartedAt).AddDays(-Seeded.Rng(c.Seed, 39, team).Next((int)(NationTermYears * 365)));

    /// <summary>
    /// The day after a country's qualifying campaign or finals tournament is judged, its association
    /// decides whether its manager stays for the next one — yours too. Returns true when it is you
    /// who is let go.
    /// </summary>
    internal bool RenewNationalManagers(DateOnly day)
    {
        var c = Require();
        var closed = _conn.Rows<(long Team, string Line)>("""
                SELECT team, result_text FROM career_nation_ask
                WHERE closed_on = @day AND kind IN ('qualifying', 'finals') AND outcome IN ('met', 'missed')
                ORDER BY id
                """, new { day = Iso(day) })
            .GroupBy(x => x.Team).Select(g => g.Last()).ToList();
        if (closed.Count == 0) return false;
        var verdicts = NationVerdicts(day, c).ToDictionary(r => r.Team, r => r.Total);
        var changes = _conn.Rows<(long Club, string Date)>("SELECT club_id, date FROM career_manager_change")
            .ToDictionary(x => x.Club, x => x.Date);
        var vacant = _conn.Rows<long>("SELECT club_id FROM career_vacancy").ToHashSet();
        var waiting = WaitingForFinals(day);
        var mine = false;
        foreach (var (team, line) in closed)
        {
            if (vacant.Contains(team)) continue;
            // a country still playing in another tournament decides once it is out of it
            if (InATournament(team, day)) continue;
            // one that has qualified keeps its manager for the finals and decides after them
            if (waiting.Contains(team)) continue;
            var yours = team == c.NationClubId;
            var since = yours ? NationSince() : changes.GetValueOrDefault(team);
            // one appointed for this campaign is not judged on it; one in the job when the career
            // began came in some time before it — fixed per country, so they do not all reach
            // their fourth year on the same day
            var from = since is { Length: >= 10 } s ? OnDay(s) : AppointedBeforeTheCareer(c, team);
            var years = (day.DayNumber - from.DayNumber) / 365.25;
            if (since != null && years < NewManagerDays / 365.25) continue;
            var why = NotRenewed(verdicts.GetValueOrDefault(team), NationPatience(c, team), years);
            if (why == null) continue;
            var name = ClubName(team);
            if (yours)
            {
                LeaveJob(c, day, "contract not renewed", "nation");
                var text = $"{name} {line}, and {why.Replace("the manager's", "your")}.";
                Send(day, "board", $"{name} will not renew your contract",
                     $"{UpperFirst(text)} {c.ManagerName} leaves {name}.", importance: Importance.Alert,
                     data: JobCard("not-renewed", team, "nation", why: text));
                mine = true;
            }
            else OpenVacancyAt(team, day, $"{UpperFirst(line)}, and {why}", "nation", "not renewed");
            vacant.Add(team);
        }
        return mine;
    }

    /// <summary>
    /// The jobs just filled, each by the manager doing best a step below it, whose own job falls
    /// open in turn, or failing him by the best of the men out of work (<see cref="HireFor"/>).
    /// The biggest jobs choose first; a manager moves once.
    /// </summary>
    internal void MoveManagersUp(DateOnly day, int season, List<(long Club, string Kind, long Reputation)> filled)
    {
        if (filled.Count == 0 || Current is not { } c) return;
        var vacant = _conn.Rows<(long Club, string Kind)>("SELECT club_id, kind FROM career_vacancy").ToList();
        var taken = vacant.Select(v => v.Club).Concat(filled.Select(f => f.Club)).ToHashSet();
        var clubsOpen = vacant.Count(v => v.Kind == "club");
        var nationsOpen = vacant.Count(v => v.Kind == "nation");
        var standings = ClubStandings();
        List<(long Team, double Total)>? nations = null;
        List<ClubRun>? clubs = null;
        foreach (var job in filled.OrderByDescending(f => f.Reputation).ThenBy(f => f.Club))
        {
            var low = job.Reputation - MoveUpReach;
            var movers = new List<(long Club, string Kind, int Standing, double Ahead)>();
            if (clubsOpen < MostVacancies)
            {
                clubs ??= ClubRuns(season);
                foreach (var r in clubs)
                {
                    if (r.Behind > -MoveUpPlaces || taken.Contains(r.Club)) continue;
                    if (Managing(c) && r.Club == c.ClubId) continue;
                    var standing = standings.GetValueOrDefault(r.Club, 40);
                    if (standing >= job.Reputation || standing < low) continue;
                    movers.Add((r.Club, "club", standing, -r.Behind / (double)MoveUpPlaces));
                }
            }
            if (nationsOpen < MostNationVacancies)
            {
                nations ??= NationVerdicts(day, c).Select(v => (v.Team, v.Total)).ToList();
                foreach (var (team, total) in nations)
                {
                    if (total > -MoveUpCredit || taken.Contains(team) || team == c.NationClubId) continue;
                    var standing = NationReputationOf(team);
                    if (standing >= job.Reputation || standing < low) continue;
                    movers.Add((team, "nation", standing, -total / MoveUpCredit));
                }
            }
            // the biggest of the jobs doing well below it, and of those the one doing best; a man
            // who has only just arrived is not the one anybody comes for
            var pick = movers.OrderByDescending(m => m.Standing).ThenByDescending(m => m.Ahead)
                .ThenBy(m => unchecked((ulong)m.Club * 0x9E3779B97F4A7C15UL))
                .Where(m => !StillNew(m.Club, day, NewManagerDays) && (m.Kind == "club" || !InATournament(m.Club, day)))
                .Select(m => ((long Club, string Kind)?)(m.Club, m.Kind)).FirstOrDefault();
            if (pick is { } p && ManagerAt(p.Club) is { } man)
            {
                Appoint(man.Id, job.Club, day);
                OpenVacancyAt(p.Club, day, $"Their manager, {man.Name}, has left to take over {ClubName(job.Club)}", p.Kind);
                taken.Add(p.Club);
                if (p.Kind == "club") clubsOpen++; else nationsOpen++;
            }
            else Appoint(HireFor(job.Club, job.Kind, (int)job.Reputation, day), job.Club, day);
        }
    }

}
