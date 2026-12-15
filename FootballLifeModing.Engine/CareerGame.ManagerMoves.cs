using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The two ways a job falls open besides a sacking (docs/manager-market.md, "Jobs that fall open").
//
//   a country's contract  A national manager has a contract in seasons, like a club's
//                         (docs/manager-standing.md, step 6). It runs out at the close of the
//                         first campaign after its end — never between qualifying and the finals —
//                         and the association then renews it or lets it run out, for the reasons a
//                         club board does (CareerGame.Endings).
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

    /// <summary>Places above where its squad should be that make a club's manager the one bigger jobs look at.</summary>
    internal const int MoveUpPlaces = 4;

    /// <summary>A country's credit, in disappointments below zero, that makes its manager wanted elsewhere.</summary>
    internal const double MoveUpCredit = 0.5;

    /// <summary>How far below a job, on the standing scale, a manager can be and still be the one it takes.</summary>
    internal const int MoveUpReach = 12;

    /// <summary>Whether an association lets a contract run out on what it holds against him: half its patience or more.</summary>
    internal static bool LetsItRunOut(double held, double patience) => held >= patience * RenewalShare;

    /// <summary>When the manager a country had on the career's first day was appointed: up to three seasons before it.</summary>
    static DateOnly AppointedBeforeTheCareer(Row c, long team) =>
        OnDay(c.StartedAt).AddDays(-Seeded.Rng(c.Seed, 39, team).Next(PastSeasons * 365));

    /// <summary>
    /// The nominal end of a national contract of so many seasons signed on a day: the end of the
    /// season it was signed in (30 June), so many seasons on. It runs out at the close of the first
    /// campaign on or after that day.
    /// </summary>
    internal static DateOnly NationalContractEnd(DateOnly signed, int seasons) =>
        WorldContractEnd(false, signed, seasons);

    /// <summary>Your national contract's end, written from the day you took the job if it is missing.</summary>
    DateOnly YourNationalContract(Row c, DateOnly day)
    {
        var job = _conn.Rows<(long Id, string Started, string? Ends)>(
            "SELECT id, started, contract_ends FROM career_job WHERE kind = 'nation' AND ended IS NULL ORDER BY id DESC LIMIT 1").FirstOrDefault();
        if (job.Id == 0) return DateOnly.MaxValue;
        if (job.Ends is { Length: >= 10 } e) return OnDay(e);
        var ends = RunningContractEnd(false, OnDay(job.Started), day, 2);
        _conn.Execute("UPDATE career_job SET contract_ends = @ends WHERE id = @id", new { ends = Iso(ends), id = job.Id });
        return ends;
    }

    /// <summary>
    /// The day after a country's qualifying campaign or finals tournament is judged, each national
    /// contract that has run out is decided — yours too: renewed, or let run out because the
    /// association holds too much against him or wants a fresh start, or ended by the man himself.
    /// A side still in a tournament, or waiting on its finals, decides after them. Returns true when
    /// it is you who goes.
    /// </summary>
    internal bool NationalContractsDue(DateOnly day)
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
        var vacant = _conn.Rows<long>("SELECT club_id FROM career_vacancy").ToHashSet();
        var room = MostNationVacancies - _conn.Rows<string>("SELECT kind FROM career_vacancy").Count(k => k == "nation");
        var waiting = WaitingForFinals(day);
        var mine = false;
        foreach (var (team, line) in closed)
        {
            if (vacant.Contains(team) || InATournament(team, day) || waiting.Contains(team)) continue;
            var yours = team == c.NationClubId;
            var held = verdicts.GetValueOrDefault(team);
            var standing = NationReputationOf(team);
            var name = ClubName(team);
            if (yours)
            {
                if (YourNationalContract(c, day) > day) continue;
                var since = NationSince() is { Length: >= 10 } st ? OnDay(st) : day;
                var why = LetsItRunOut(held, NationPatience(c, team)) ? "the association has not renewed your contract"
                        : FreshStart(c, team, "nation", Iso(since), day) ? "the association wants a fresh start and has not renewed your contract"
                        : null;
                if (why == null)
                {
                    var seasons = WorldContractSeasons(standing, StatureOf(PastOfYou(), day), (int)Math.Round(-held * 2));
                    _conn.Execute("UPDATE career_job SET contract_ends = @ends WHERE kind = 'nation' AND ended IS NULL",
                        new { ends = Iso(NationalContractEnd(day, seasons)) });
                    Send(day, "board", $"{name} renew your contract",
                         $"{UpperFirst(name)} {line}. The association has renewed your contract for {SeasonsWord(seasons)}.",
                         importance: Importance.Stop, data: JobCard("renewed", team, "nation"));
                    continue;
                }
                LeaveJob(c, day, "contract not renewed", "nation");
                var text = $"{name} {line}, and {why}.";
                Send(day, "board", $"{name} will not renew your contract",
                     $"{UpperFirst(text)} {c.ManagerName} leaves {name}.", importance: Importance.Alert,
                     data: JobCard("not-renewed", team, "nation", why: text));
                mine = true;
                vacant.Add(team);
                continue;
            }

            if (ManagerAt(team) is not { } m) continue;
            var ends = _conn.ExecuteScalar<string?>("SELECT contract_ends FROM career_manager WHERE id = @id", new { id = m.Id });
            var started = _conn.ExecuteScalar<string?>(
                "SELECT started FROM career_manager_spell WHERE manager_id = @id AND club_id = @team AND ended IS NULL", new { id = m.Id, team });
            var from = started is { Length: >= 10 } s0 ? OnDay(s0) : AppointedBeforeTheCareer(c, team);
            if (ends == null)
            {
                // a save from before national contracts: one from the day he took over
                var running = RunningContractEnd(false, from, day, WorldContractSeasons(standing, StatureOf(PastOf(m.Id, day), day), 0));
                _conn.Execute("UPDATE career_manager SET contract_ends = @ends WHERE id = @id", new { ends = Iso(running), id = m.Id });
                if (running > day) continue;
                ends = Iso(running);
            }
            if (OnDay(ends) > day) continue;
            // over the market's room the decision waits for the next campaign's close
            var (how, reason) = SpellEnds(c, m, team, "nation", held, from, day);
            if (how != null && room <= 0) continue;
            if (how == null)
            {
                var seasons = WorldContractSeasons(standing, StatureOf(PastOf(m.Id, day), day), (int)Math.Round(-held * 2));
                _conn.Execute("UPDATE career_manager SET contract_ends = @ends WHERE id = @id",
                    new { ends = Iso(NationalContractEnd(day, seasons)), id = m.Id });
                continue;
            }
            OpenVacancyAt(team, day, $"{UpperFirst(line)}, and {Lower(reason)}", "nation", how);
            vacant.Add(team);
            room--;
        }
        return mine;
    }

    /// <summary>
    /// The jobs just filled, each by the best man its contest finds (CareerGame.Contest): one doing
    /// better than his job a step below, whose own job falls open in turn, or one out of work, or
    /// failing them a man new to the game. The biggest jobs choose first.
    /// </summary>
    internal void MoveManagersUp(DateOnly day, int season, List<(long Club, string Kind, long Reputation)> filled)
    {
        if (filled.Count == 0 || Current is null) return;
        foreach (var job in filled.OrderByDescending(f => f.Reputation).ThenBy(f => f.Club))
            FillJob(job.Club, job.Kind, day, job.Reputation);
    }

}
