using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Offering yourself to a club with no job open (docs/manager-market.md, "Offering yourself").
//
// Your agent tells a club you would take its job. Its board meets and answers within days, and
// what it answers follows from two things only: whether it would have you — the same case a board
// makes for any manager (CareerGame.JobCase), with the knowledge that you want it — and how secure
// its own manager is, his side against what its squad should do and how patient that board is
// (CareerGame.Patience). Nothing is drawn.
//
//   · It would not have you: a polite no, with what held it back. Asking while you are in a job
//     costs you with your own board when the club is in your own country, where word travels.
//   · It would have you, but its manager is new or doing his job: it keeps your name, and its
//     board stands less from him than it did (PitchPush places, for half a year). If his job
//     comes open, you are its first call.
//   · It would have you, and its manager is already in trouble: it makes the change now, and the
//     job is offered to you.
public sealed partial class CareerGame
{
    /// <summary>Places a board that would have you takes off its patience with its own manager.</summary>
    const int PitchPush = 2;

    /// <summary>How long a club remembers you offered yourself, and how long before you can ask it again.</summary>
    const int PitchMemoryDays = 180;

    /// <summary>Clubs your agent can be waiting on at once.</summary>
    const int MostPitches = 3;

    public sealed record PitchView(long ClubId, string Club, bool Can, string? Why, string Status, string? Date,
                                   string? AnswersOn, string? Outcome, string? Said, string? Fit, string? Manager, string? Risk);

    /// <summary>Whether you can offer yourself to a club, and where it stands if you already have.</summary>
    public PitchView Pitch(long clubId)
    {
        var c = Require();
        var day = c.Date;
        var name = ClubName(clubId);
        var last = LastPitch(clubId);
        if (last is { Outcome: null } waiting)
            return new(clubId, name, false, "Your agent is waiting for their answer.", "waiting", waiting.Date, waiting.AnswersOn,
                null, null, null, null, null);
        var (can, why) = CanPitch(c, clubId, last);
        string? fit = null, manager = null, risk = null;
        if (can)
        {
            var me = CaseFor(c);
            var (v, j) = PitchCase(c, me, clubId, day);
            fit = ReadFor(c, me, v, j).Sentence;
            manager = TheirManager(c, clubId);
            risk = Managing(c) && NationOfClub(clubId).Nation == NationOfClub(c.ClubId).Nation
                ? $"They are in {InSentenceCountry(NationOfClub(c.ClubId).Country)}, like {ClubName(c.ClubId)}: if they turn you down, word will get back to your board."
                : Managing(c) ? "Far enough from your own club that a no stays between the two agents." : null;
        }
        return new(clubId, name, can, why, last == null ? "none" : "answered", last?.Date, last?.AnswersOn,
            last?.Outcome, last?.Said, fit, manager, risk);
    }

    /// <summary>Everything you have offered yourself for, newest first.</summary>
    public List<PitchView> Pitches() =>
        _conn.Rows<(long Club, string Date, string AnswersOn, string? Outcome, string? Said)>(
                "SELECT club_id, date, answers_on, outcome, said FROM career_pitch ORDER BY date DESC, id DESC")
            .Select(p => new PitchView(p.Club, ClubName(p.Club), false, null, p.Outcome == null ? "waiting" : "answered",
                p.Date, p.AnswersOn, p.Outcome, p.Said, null, null, null))
            .ToList();

    /// <summary>Your agent tells a club you would take its job. Its board answers within days.</summary>
    public string OfferYourself(long clubId)
    {
        var c = Require();
        var day = c.Date;
        var last = LastPitch(clubId);
        if (last is { Outcome: null }) throw new InvalidOperationException("your agent is already waiting on that club");
        var (can, why) = CanPitch(c, clubId, last);
        if (!can) throw new InvalidOperationException(why ?? "you cannot offer yourself to that club");
        var me = CaseFor(c);
        var (_, j) = PitchCase(c, me, clubId, day);
        var margin = j.Score + j.Taste - j.Bar + 2;
        // a board that is sure either way says so quickly; one in two minds takes its time
        var days = margin <= -6 ? 3 : margin >= 4 ? 4 : 8;
        var answers = day.AddDays(days);
        _conn.Execute("INSERT INTO career_pitch (club_id, date, answers_on) VALUES (@clubId, @date, @answers)",
            new { clubId, date = Iso(day), answers = Iso(answers) });
        var name = ClubName(clubId).TrimEnd('.');
        return $"Your agent has told {name} you would take their job. Their board will answer by {answers.ToString("d MMMM", CultureInfo.InvariantCulture)}.";
    }

    (bool Can, string? Why) CanPitch(Row c, long clubId, (string Date, string AnswersOn, string? Outcome, string? Said)? last)
    {
        var day = c.Date;
        if (_beforeYouArrived || Arrives() != null) return (false, "Not before your first job has started.");
        if (Managing(c) && clubId == c.ClubId) return (false, "That is your own club.");
        var kind = _conn.ExecuteScalar<long?>("SELECT kind FROM club WHERE id = @clubId", new { clubId });
        var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @clubId", new { clubId });
        if (kind != 0 || competition == null) return (false, "Only a club in a league has a job to offer yourself for.");
        if (Vacancy(clubId) != null) return (false, "Their job is open: apply for it on the Jobs screen.");
        if (last is { } l && OnDay(l.Date).AddDays(PitchMemoryDays) > day)
            return (false, $"You offered yourself in {OnDay(l.Date).ToString("MMMM", CultureInfo.InvariantCulture)}: asking again so soon would look desperate.");
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_pitch WHERE outcome IS NULL") >= MostPitches)
            return (false, $"Your agent is already waiting on {Counted(MostPitches)} clubs.");
        return (true, null);
    }

    (string Date, string AnswersOn, string? Outcome, string? Said)? LastPitch(long clubId)
    {
        var rows = _conn.Rows<(string Date, string AnswersOn, string? Outcome, string? Said)>(
            "SELECT date, answers_on, outcome, said FROM career_pitch WHERE club_id = @clubId ORDER BY date DESC, id DESC LIMIT 1",
            new { clubId });
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>The club's case for you as if its job opened today.</summary>
    (VacancyRow V, JobCase J) PitchCase(Row c, ManagerCase me, long clubId, DateOnly day)
    {
        var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @clubId", new { clubId });
        var v = new VacancyRow(clubId, competition, Iso(day), Iso(day.AddDays(VacancyDays)), "",
            ClubStandings().GetValueOrDefault(clubId, 40), "club");
        v = v with { Need = NeedOf(c, v) };
        return (v, Weigh(c, me, v, day));
    }

    /// <summary>The clubs that would have you and are leaning on their own manager because of it.</summary>
    HashSet<long> PushedClubs(DateOnly day) =>
        _conn.Rows<long>("SELECT club_id FROM career_pitch WHERE outcome = 'list' AND date >= @from",
            new { from = Iso(day.AddDays(-PitchMemoryDays)) }).ToHashSet();

    /// <summary>The boards whose day it is answer.</summary>
    void AnswerPitches(DateOnly day)
    {
        var due = _conn.Rows<(long Id, long Club)>(
            "SELECT id, club_id FROM career_pitch WHERE outcome IS NULL AND answers_on <= @day", new { day = Iso(day) });
        if (due.Count == 0) return;
        var c = Require();
        var me = CaseFor(c);
        foreach (var (id, club) in due)
        {
            var name = ClubName(club).TrimEnd('.');
            // a job that came open while they thought about it is answered on the Jobs screen
            if (Vacancy(club) != null)
            {
                Settle(id, "list", $"Their job came open while they were thinking: it is on the Jobs screen.");
                continue;
            }
            var (v, j) = PitchCase(c, me, club, day);
            // they know you want it: you would come, and you would not need prising out
            var margin = j.Score + j.Taste - j.Bar + 2;
            var read = ReadFor(c, me, v, j);
            var situation = ClubSituation(c, club);
            var below = situation is { } s ? s.Place - s.Expected : 0;
            var isNew = StillNew(club, day, NewManagerDays);
            var trouble = !isNew && below >= ClubPatience(c, club) - 3;
            var needed = Managing(c) ? 4 : 2;
            if (margin >= needed && trouble)
            {
                var reason = $"{Ordinal(situation!.Value.Place)} {situation.Value.When} with a squad built for {Ordinal(situation.Value.Expected)}";
                OpenVacancyAt(club, day, $"Parted with their manager — {reason} — with you in mind");
                var vacancy = Vacancy(club)!;
                var offer = Offer(vacancy, "approach", day, decides: day, expires: day.AddDays(JobOfferDays),
                    note: $"{name} made room for you.");
                var said = $"{name} have parted with their manager — {reason} — and want you to take over. " +
                           (read.Likes.Count > 0 ? $"What decided it: {read.Likes[0]}. " : "") +
                           $"You have until {Iso(day.AddDays(JobOfferDays))} to answer.";
                Settle(id, "move", said);
                Send(day, "job", $"{name} have made room for you", said, "job", offer, Importance.Alert,
                    data: JobCard("approach", club, "club", offer, vacancy.Reason, day.AddDays(JobOfferDays)));
            }
            else if (margin >= -1)
            {
                var why = isNew
                    ? $"Their manager only came in recently, and they will not change him so soon. But they have your name."
                    : below >= 2
                        ? $"Their manager is under pressure — {Ordinal(situation!.Value.Place)} {situation.Value.When} with a squad built for {Ordinal(situation.Value.Expected)}. If it does not turn, you are their first call, and they will stand less from him now they know you would come."
                        : below <= -2
                            ? $"They are happy with their manager — {Ordinal(situation!.Value.Place)} {situation.Value.When}, better than the squad promised — but they liked what they heard. If the job ever comes open, they call you first."
                            : "Their manager is doing his job and they are not changing him, but they liked what they heard. If the job comes open, they call you first.";
                var said = $"{name} will keep you in mind. {why}" + (read.Likes.Count > 0 ? $" They like that {read.Likes[0]}." : "");
                Settle(id, "list", said);
                _conn.Execute("""
                    INSERT INTO career_watch (club_id, since, need, interest) VALUES (@club, @since, @need, 1)
                    ON CONFLICT (club_id) DO UPDATE SET interest = 1
                    """, new { club, since = Iso(day), need = j.Need });
                Send(day, "job", $"{name} will keep you in mind", said, "watching", importance: Importance.Normal);
            }
            else
            {
                var held = read.Worries.Count > 0 ? $"What held them back: {string.Join("; and ", read.Worries)}." : "They are not looking for what you offer.";
                var said = $"{name} have thanked your agent and said no. {held}";
                // asking while you have a job is noticed at home when the club is in your own country
                if (Managing(c) && NationOfClub(club).Nation == NationOfClub(c.ClubId).Nation)
                {
                    said += $" Word got back to {ClubName(c.ClubId)}: your board knows you went looking.";
                    BoardBy(day, -4, $"You asked {name} for their job", "Word got back that you offered yourself to another club.");
                }
                Settle(id, "no", said);
                _conn.Execute("DELETE FROM career_watch WHERE club_id = @club", new { club });
                Send(day, "job", $"{name} have said no", said, importance: Importance.Normal);
            }
        }
    }

    void Settle(long id, string outcome, string said) =>
        _conn.Execute("UPDATE career_pitch SET outcome = @outcome, said = @said WHERE id = @id", new { id, outcome, said });
}
