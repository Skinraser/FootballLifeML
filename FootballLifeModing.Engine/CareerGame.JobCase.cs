using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How a club makes up its mind about a manager: the case for you, laid against the manager it
// could get otherwise.
//
// Nothing here is a roll. Your case is your reputation moved by what a board can read about you —
// how your side is doing against what its squad promised, what you have won and how your name has
// moved lately, how big a leap this job is from anything you have held, and whether you are out
// of work or were lately shown the door. The club's bar is how big the job is: the manager it
// would get anyway. It comes down as the job stays open, because a club still looking in its last
// week takes a chance it would not take on the first day. Clear it and they offer you the job;
// fall short and they do not, and the same situation always gets the same answer.
//
// Each board also has a taste of its own, a few points either way that nobody tells you: fixed
// for that club in that career, like a player's temperament, not drawn again on the day. It is
// why the Jobs screen is your assistant's read of a job rather than the club's verdict — right
// almost always, and wrong only about a call that was close anyway.
public sealed partial class CareerGame
{
    /// <summary>How far above the job's size the bar starts, and how far below it it ends.</summary>
    const int BarAtOpening = 3, BarAtClosing = -5;

    /// <summary>The most a board's own taste moves its view of you, either way.</summary>
    const int Taste = 3;

    /// <summary>Days a club will not read another application from you after turning you down.</summary>
    const int ReapplyDays = 21;

    /// <summary>How far past its bar you must be before a club comes to you, in work and out of it.</summary>
    const int ApproachMarginInWork = 6, ApproachMarginOutOfWork = 2;

    /// <summary>One thing a board weighs, as your assistant would put it, and which way it pulls.</summary>
    /// <param name="Tone">"good", "bad" or "even".</param>
    /// <param name="Weight">How much the club cares about it: "most", "some" or "little" (CareerGame.ClubNeed).</param>
    public sealed record JobFactor(string Label, string Read, string Tone, string Weight = "some");

    /// <summary>
    /// What you bring, before any one job is looked at: the same for every club reading it today,
    /// so the market works it out once and weighs every job against it.
    /// </summary>
    internal sealed record ManagerCase(int Reputation, int Form, string FormRead, int Record, string RecordRead,
                                       int Biggest, int Availability, string AvailabilityRead, ManagerHistory History);

    /// <summary>A club's view of you for one job.</summary>
    /// <param name="Score">Your case for this job, on the job-size scale, without the board's own taste.</param>
    /// <param name="Bar">The manager it could get otherwise, on the day it would decide.</param>
    /// <param name="Need">What the club wants from its next manager (<see cref="ClubNeeds"/>).</param>
    internal sealed record JobCase(int Score, int Bar, int Taste, IReadOnlyList<JobFactor> Factors, string Need = ClubNeeds.Steady)
    {
        public bool Clears => Score + Taste >= Bar;
        public int Margin => Score - Bar;
    }

    /// <summary>What you bring, read today.</summary>
    internal ManagerCase CaseFor(Row c)
    {
        var day = c.Date;
        var (form, formRead) = FormCase(c);
        var (record, recordRead) = RecordCase(c);
        var biggest = _conn.Rows<(long Club, string Kind)>("SELECT club_id, kind FROM career_job")
            .Select(j => StandingOf(j.Club, j.Kind)).DefaultIfEmpty((int)c.Reputation).Max();

        var availability = 0;
        var reads = new List<string>();
        if (!Managing(c) && c.UnemployedSince is { } since)
        {
            var weeks = Math.Max(0, (day.DayNumber - DateOnly.ParseExact(since, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber) / 7);
            // out of work you can start tomorrow, which a club in trouble likes; a long gap it does not
            var cost = Math.Clamp(weeks / 6, 0, 6);
            availability -= cost;
            reads.Add(cost == 0 ? "You are out of work and can start tomorrow" : $"You have been out of work for {weeks} weeks");
        }
        var sacked = (int)_conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_job WHERE why = 'sacked' AND ended >= @from", new { from = Iso(day.AddDays(-730)) });
        if (sacked > 0)
        {
            availability -= Math.Min(6, sacked * 3);
            reads.Add(sacked == 1 ? "You were sacked in the last two years" : $"You were sacked {sacked} times in the last two years");
        }
        var availabilityRead = reads.Count == 0 ? "In work, with no sacking against your name" : string.Join("; ", reads);
        return new ManagerCase((int)c.Reputation, form, formRead, record, recordRead, biggest, availability, availabilityRead,
            HistoryFor(c));
    }

    /// <summary>
    /// How your side is doing against what its squad promised, and how pleased your board is: a
    /// club looking for a manager wants one whose team is beating its own expectations.
    /// </summary>
    (int Points, string Read) FormCase(Row c)
    {
        var confidence = Math.Clamp(((int)c.BoardConfidence - 50) / 8, -3, 3);
        if (!Managing(c)) return (0, "Out of work: no side of yours to judge");
        var club = c.ClubId;
        var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club });
        var table = competition is { } id ? Table(id, season: c.SeasonYear) : [];
        var me = table.FirstOrDefault(r => r.ClubId == club);
        if (me == null || me.Played < 6)
            return (confidence, confidence > 0 ? "Too early to judge your season; your board is pleased with you"
                               : confidence < 0 ? "Too early to judge your season; your board has doubts"
                               : "Too early in the season to judge your side");
        var strengths = Strengths(table.Select(r => r.ClubId));
        var expected = table.Select(r => r.ClubId).OrderByDescending(x => strengths.GetValueOrDefault(x))
            .Select((x, i) => (x, rank: i + 1)).First(x => x.x == club).rank;
        var beat = expected - me.Position;
        var points = Math.Clamp(beat, -5, 5) + confidence;
        var read = beat >= 2 ? $"{Ordinal(me.Position)} with a squad built for {Ordinal(expected)}: you are getting more out of it than it promised"
                 : beat <= -2 ? $"{Ordinal(me.Position)} with a squad built for {Ordinal(expected)}: below what it should do"
                 : $"{Ordinal(me.Position)}, about where your squad should be";
        return (Math.Clamp(points, -8, 8), read);
    }

    /// <summary>What you have won in the last three seasons, and how your name has moved since last season.</summary>
    (int Points, string Read) RecordCase(Row c)
    {
        var from = c.SeasonYear - 2;
        var titles = (int)_conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_season WHERE position = 1 AND left_on IS NULL AND season >= @from", new { from });
        var cups = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cup_won w WHERE w.season >= @from
              AND w.club_id IN (SELECT club_id FROM career_job WHERE kind = 'club')
            """, new { from });
        var climb = (int)_conn.ExecuteScalar<long>(
            "SELECT coalesce(sum(delta), 0) FROM career_reputation WHERE season >= @from", new { from = c.SeasonYear - 1 });
        var trophies = titles + cups;
        var points = Math.Min(6, trophies * 3) + Math.Clamp(climb / 2, -4, 4);
        var won = trophies == 0 ? "No trophies in the last three seasons"
                : trophies == 1 ? "A trophy in the last three seasons" : $"{trophies} trophies in the last three seasons";
        var moving = climb >= 3 ? "and your name is rising" : climb <= -3 ? "and your name is slipping" : "and your name is holding steady";
        return (Math.Clamp(points, -4, 10), $"{won}, {moving}");
    }

    /// <summary>The bar a club sets on a day: the job's size, coming down as its month runs out.</summary>
    internal static int BarOn(VacancyRow v, DateOnly day)
    {
        var opened = DateOnly.ParseExact(v.Opened, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var closes = DateOnly.ParseExact(v.Closes, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var span = Math.Max(1, closes.DayNumber - opened.DayNumber);
        var through = Math.Clamp((day.DayNumber - opened.DayNumber) / (double)span, 0, 1);
        return (int)v.Reputation + (int)Math.Round(BarAtOpening + (BarAtClosing - BarAtOpening) * through);
    }

    /// <summary>A board's own taste in you: fixed for that club in this career, never told to you.</summary>
    int TasteOf(Row c, long club) => Seeded.Rng(c.Seed, 36, club).Next(-Taste, Taste + 1);

    /// <summary>
    /// How a club sees you for its job, judged on <paramref name="decides"/>. Each factor counts as
    /// much as the club's need says (CareerGame.ClubNeed); your reputation is weighed as how far it
    /// is from the job's size, so a club that cares little about names neither rewards a big one
    /// much nor holds a small one against you much.
    /// </summary>
    internal JobCase Weigh(Row c, ManagerCase m, VacancyRow v, DateOnly decides)
    {
        var need = v.Need ?? NeedOf(c, v);
        var w = NeedTable[need];
        var size = (int)v.Reputation;
        // a leap far past the biggest job you have held is a risk a board prices in
        var leap = size - m.Biggest;
        var level = leap > 15 ? -Math.Min(8, (leap - 15 + 1) / 2) : 0;
        var gap = m.Reputation - size;
        var own = OwnFactor(need, m.History, v);
        var factors = new List<(JobFactor F, double W)>
        {
            (new("Reputation", gap >= 3 ? $"Your name ({m.Reputation}) is bigger than the job ({size})"
                             : gap <= -3 ? $"Your name ({m.Reputation}) is smaller than the job ({size})"
                             : $"Your name ({m.Reputation}) is about the size of the job ({size})", Tone(gap, 3)), w.Reputation),
            (new("Form", m.FormRead, Tone(m.Form, 2)), w.Form),
            (new("Record", m.RecordRead, Tone(m.Record, 2)), w.Record),
            (new("Experience", level < 0 ? $"A big step up: the biggest job you have held is {m.Biggest}"
                             : leap > 0 ? $"A step up from the biggest job you have held ({m.Biggest}), but not too far"
                             : "You have managed at this level before", level < 0 ? "bad" : leap > 0 ? "even" : "good"), w.Experience),
            (new("Availability", m.AvailabilityRead, Tone(m.Availability, 1)), w.Availability),
            (new(own.Label, own.Read, Tone(own.Points, 1)), w.Own),
        };
        var total = size + w.Reputation * gap + w.Form * m.Form + w.Record * m.Record + w.Experience * level
                  + w.Availability * m.Availability + w.Own * own.Points;
        if (v.Kind == "club")
        {
            // a club in a lower division looks harder for somebody who knows its football
            var lower = (WorldLeagues().FirstOrDefault(l => l.CompetitionId == v.CompetitionId)?.League.Level ?? 1) > 1;
            var local = LocalFactor(m.History, v.ClubId);
            var lw = lower ? 1.0 : 0.5;
            factors.Add((new("Local knowledge", local.Read, Tone(local.Points, 1)), lw));
            total += lw * local.Points;
        }
        // what the club cares about most comes first, in the order above among equals
        var ordered = factors.Select((x, i) => (x, i)).OrderByDescending(t => t.x.W).ThenBy(t => t.i)
            .Select(t => t.x.F with { Weight = WeightWord(t.x.W) }).ToList();
        return new JobCase((int)Math.Round(total), BarOn(v, decides), TasteOf(c, v.ClubId), ordered, need);
    }

    static string Tone(int points, int threshold) => points >= threshold ? "good" : points <= -threshold ? "bad" : "even";

    /// <summary>
    /// Your assistant's read of a job: will they have you if you apply today, and if it is close,
    /// what would tip it. The club's own taste is not in it — he cannot know it.
    /// </summary>
    /// <returns>The verdict, the read, and for a close call against you the first day an application would lean your way.</returns>
    internal (string Verdict, string Read, DateOnly? BetterFrom) Assess(JobCase j, VacancyRow v, DateOnly today)
    {
        var margin = j.Margin;
        if (margin >= Taste + 1) return ("yes", "They'll have you: your case is clearly better than anyone they could get otherwise.", null);
        if (margin >= -Taste)
        {
            if (margin >= 0) return ("close", "A close call that leans your way — the board's own taste will settle it.", null);
            // the day the bar would be low enough, if it comes before the job closes
            var closes = DateOnly.ParseExact(v.Closes, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            for (var d = today.AddDays(1); d.AddDays(DecideDays) <= closes; d = d.AddDays(1))
                if (BarOn(v, d.AddDays(DecideDays)) <= j.Score)
                    return ("close", $"A close call against you today. Apply on {d.ToString("d MMMM", CultureInfo.InvariantCulture)} or later, "
                                     + "when they are running out of time, and it leans your way — or win your next few games.", d);
            return ("close", "A close call against you: a run of wins would tip it.", null);
        }
        return ("no", margin >= -10
            ? "Not yet: they can find somebody better. A strong run, a trophy or a bigger job first would change that."
            : "Not yet: you are well short of what they want.", null);
    }
}
