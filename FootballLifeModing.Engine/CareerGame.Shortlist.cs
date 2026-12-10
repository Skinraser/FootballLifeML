using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// A job is a contest, not a pass mark (docs/manager-market.md).
//
// The bar a club used to set was its own size on a 0-100 scale, and you cleared it or you did not.
// A board does not hire against a number; it hires the best of the managers it could get. So every
// open job has a shortlist: you, if you applied, and the three others a board in that country would
// think of — the manager of a club nearby doing more than its squad promised, a man who lost his job
// this year, and somebody from inside the club. None of them is invented: each is a dugout of the
// world, read off a real club and a real season, and named by what he did, since the world's
// managers have no names. The best of them is the bar; the longer the job stays open, the more the
// board settles, as it always did.
//
// Applying brings an interview. Three questions, each out of what the board wants and what it
// already thinks of you, each answer judged by the situation when the board decides — never a right
// answer on its own.
public sealed partial class CareerGame
{
    /// <summary>A name on a shortlist: you, or a manager of the world named by what he has done.</summary>
    /// <param name="Score">His case for the job, on the job-size scale: the board's view of him.</param>
    public sealed record Rival(string Name, string Line, IReadOnlyList<string> Tags, string Known, int Score,
                                   bool You = false, long? ClubId = null);

    /// <summary>Where the board leans on each name, in words, best first.</summary>
    public sealed record ShortlistEntry(string Name, string Line, IReadOnlyList<string> Tags, string Known,
                                        string Lean, string Why, bool You = false);

    /// <summary>How the board's settling moves the bar: above the best rival at first, below him by the end.</summary>
    const int UrgencyAtOpening = 2, UrgencyAtClosing = -6;

    Dictionary<(long Club, int Day), List<Rival>>? _rivals;

    /// <summary>
    /// The three other names a board would put on its list, strongest first. Read off the country's
    /// football today: its clubs, their tables, and the managers who have changed this year.
    /// </summary>
    internal List<Rival> RivalsFor(Row c, VacancyRow v, string need)
    {
        _rivals ??= [];
        var key = (v.ClubId, c.Date.DayNumber);
        if (_rivals.TryGetValue(key, out var kept)) return kept;
        var size = (int)v.Reputation;
        var (nation, _, country) = NationOfClub(v.ClubId);
        var rivals = new List<Rival>();
        int Leap(int from) => size - from > 15 ? (size - from - 15 + 1) / 2 : 0;

        if (v.Kind == "nation")
        {
            // a country looks at the man in charge of its best club, a former national manager and its own youth
            var top = _conn.Rows<long>("""
                SELECT id FROM club WHERE nation_id = @nation AND kind = 0 AND parent_club_id IS NULL AND competition_id IS NOT NULL
                """, new { nation }).OrderByDescending(ReputationOf).FirstOrDefault();
            if (top != 0)
                rivals.Add(new($"{ClubName(top)}'s manager", $"Manages the strongest club in {country}", ["Knows the players"],
                    $"Well known in {country}", size + 2, ClubId: top));
            rivals.Add(new("A former national manager", $"Has had the job before", ["International manager"],
                $"Well known in {country}", size - 2));
            rivals.Add(new("The under-21 coach", "Knows the next generation", ["Brings through youth"],
                $"Known in {country}", size - 6 + (need == ClubNeeds.Build ? 4 : 0)));
            return _rivals[key] = rivals.OrderByDescending(r => r.Score).ToList();
        }

        var standings = ClubStandings();
        var clubs = _conn.Rows<(long Id, long Competition)>("""
            SELECT id, competition_id FROM club
            WHERE nation_id = @nation AND kind = 0 AND parent_club_id IS NULL AND competition_id IS NOT NULL AND id <> @club
            """, new { nation, club = v.ClubId }).Where(x => x.Id != (Managing(c) ? c.ClubId : 0)).ToList();
        var tables = new Dictionary<long, (List<StandingRow> Table, Dictionary<long, int> Expected)>();
        // early in a season nobody has done anything yet: a board reads last season instead
        (List<StandingRow> Table, Dictionary<long, int> Expected) TableOf(long competition)
        {
            if (tables.TryGetValue(competition, out var t)) return t;
            var table = Table(competition, season: c.SeasonYear);
            if (table.Count == 0 || table.Max(r => r.Played) < 6) table = Table(competition, season: c.SeasonYear - 1);
            var strengths = Strengths(table.Select(r => r.ClubId));
            var expected = table.Select(r => r.ClubId).OrderByDescending(x => strengths.GetValueOrDefault(x))
                .Select((x, i) => (x, i)).ToDictionary(x => x.x, x => x.i + 1);
            return tables[competition] = (table, expected);
        }

        // the manager of a club nearby doing more with his squad than it promised
        Rival? best = null;
        foreach (var (id, competition) in clubs.Where(x => standings.GetValueOrDefault(x.Id, 40) is var s && s >= size - 25 && s <= size + 3))
        {
            var (table, expected) = TableOf(competition);
            if (table.FirstOrDefault(r => r.ClubId == id) is not { Played: >= 6 } row) continue;
            var over = expected.GetValueOrDefault(id, row.Position) - row.Position;
            if (over < 1) continue;
            var theirs = standings.GetValueOrDefault(id, 40);
            var score = Math.Min(size + 4, theirs + (int)Math.Round(1.5 * Math.Min(over, 5)) - Leap(theirs)
                                           + (need == ClubNeeds.Promotion && row.Position <= 3 ? 2 : 0));
            if (best != null && best.Score >= score) continue;
            var league = _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @competition", new { competition }) ?? "league";
            var tags = new List<string>();
            if (over >= 2) tags.Add("Does more than asked");
            if (competition == v.CompetitionId) tags.Add("Knows the division");
            best = new($"{ClubName(id)}'s manager",
                $"{Ordinal(row.Position)} in the {league} with a squad built for {Ordinal(expected.GetValueOrDefault(id, row.Position))}",
                tags, theirs >= size - 5 ? $"Well known in {country}" : $"Known in {country}", score, ClubId: id);
        }
        if (best != null) rivals.Add(best);

        // a man who lost his job this year
        var changed = _conn.Rows<(long Club, string Date)>(
            "SELECT club_id, date FROM career_manager_change WHERE date >= @from AND club_id <> @club",
            new { from = Iso(c.Date.AddDays(-365)), club = v.ClubId });
        var gone = changed
            .Where(x => clubs.Any(k => k.Id == x.Club) && standings.GetValueOrDefault(x.Club, 40) <= size + 5)
            .OrderByDescending(x => standings.GetValueOrDefault(x.Club, 40)).FirstOrDefault();
        if (gone.Club != 0)
        {
            var theirs = standings.GetValueOrDefault(gone.Club, 40);
            rivals.Add(new($"The man {ClubName(gone.Club)} let go",
                $"Out of work since {OnDay(gone.Date).ToString("MMMM yyyy", CultureInfo.InvariantCulture)}", ["Sacked", "Can start tomorrow"],
                $"Known in {country}", Math.Min(size + 3, theirs + 2 - Leap(theirs) + (need == ClubNeeds.Survival ? 2 : 0)), ClubId: gone.Club));
        }

        // and there is always a manager of about the job's size between jobs: the one a board
        // gets if nobody better wants it, a little better than the job, as a board always hopes
        rivals.Add(new("An experienced manager out of work", "Between jobs, with a long career at clubs like this one",
            ["Safe pair of hands"], $"Well known in {country}", size + 1 + (need == ClubNeeds.Steady ? 2 : 0)));

        // and somebody from inside the club
        rivals.Add(need is ClubNeeds.Build or ClubNeeds.Promotion
            ? new("Their own under-19 coach", "Has never managed a first team", ["Brings through youth"], "Known at the club",
                size - 5 + (need == ClubNeeds.Build ? 4 : 0))
            : new("Their assistant manager", "Knows the squad and the dressing room", ["Knows the club"], "Known at the club",
                size - 4 + (need == ClubNeeds.Survival ? 3 : 0)));
        return _rivals[key] = rivals.OrderByDescending(r => r.Score).Take(3).ToList();
    }

    /// <summary>How much the board has settled on a day: from a little above its best name to well below him.</summary>
    internal static int Urgency(VacancyRow v, DateOnly day)
    {
        var opened = DateOnly.ParseExact(v.Opened, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var closes = DateOnly.ParseExact(v.Closes, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var span = Math.Max(1, closes.DayNumber - opened.DayNumber);
        var through = Math.Clamp((day.DayNumber - opened.DayNumber) / (double)span, 0, 1);
        return (int)Math.Round(UrgencyAtOpening + (UrgencyAtClosing - UrgencyAtOpening) * through);
    }

    /// <summary>
    /// The shortlist as your assistant reads it: every name, and where the board leans on each.
    /// Your own case is read without the board's taste, which nobody can tell you.
    /// </summary>
    internal List<ShortlistEntry> Shortlist(JobCase j, int interview, string? youWhy = null)
    {
        var you = j.Score + interview;
        var names = j.Rivals.Select(r => (r.Name, r.Line, r.Tags, r.Known, Score: r.Score, You: false, Why: ""))
            .Append(("You", "", (IReadOnlyList<string>)[], "", you, true, youWhy ?? YouRead(j))).OrderByDescending(x => x.Item5).ToList();
        var top = names[0].Item5;
        return names.Select((x, i) => new ShortlistEntry(x.Item1, x.Item2, x.Item3, x.Item4,
                i == 0 ? "Front-runner" : top - x.Item5 <= 3 ? "In with a chance" : "Outsider",
                x.Item6 ? x.Item7 : x.Item2, x.Item6))
            .ToList();
    }

    /// <summary>What the board likes about you and what holds it back, in your assistant's words.</summary>
    static string YouRead(JobCase j)
    {
        var like = j.Factors.FirstOrDefault(f => f.Tone == "good" && f.Weight == "most") ?? j.Factors.FirstOrDefault(f => f.Tone == "good");
        var worry = j.Factors.FirstOrDefault(f => f.Tone == "bad" && f.Weight == "most") ?? j.Factors.FirstOrDefault(f => f.Tone == "bad");
        var parts = new List<string>();
        if (like != null) parts.Add($"They like: {Lower(like.Read)}.");
        if (worry != null) parts.Add($"They worry: {Lower(worry.Read)}.");
        return parts.Count == 0 ? "Nothing about you stands out to them, either way." : string.Join(" ", parts);
    }

    /// <summary>A rival's name inside a sentence: "the man Hannover let go", "our own under-19 coach".</summary>
    static string AsNamed(string? name) => name switch
    {
        null => "somebody else",
        _ when name.StartsWith("Their ", StringComparison.Ordinal) => "our " + name["Their ".Length..],
        _ when name.StartsWith("The ", StringComparison.Ordinal) || name.StartsWith("An ", StringComparison.Ordinal)
               || name.StartsWith("A ", StringComparison.Ordinal) => char.ToLowerInvariant(name[0]) + name[1..],
        _ => name,
    };

    static string Lower(string s) => s.Length > 1 && char.IsUpper(s[0]) && !char.IsUpper(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    // ---- the interview ----

    /// <summary>One answer to an interview question, and what kind of answer it is.</summary>
    /// <param name="Kind">plan, record, ask, own, deflect, blame, now or long: how the board will read it.</param>
    /// <param name="Gist">The answer in a few words, for how it landed.</param>
    public sealed record InterviewAnswer(string Text, string Kind, string Gist);

    public sealed record InterviewQuestion(int N, string Who, string Question, IReadOnlyList<InterviewAnswer> Answers, int? Answer);

    public sealed record InterviewView(long OfferId, long ClubId, string Club, string Decides, IReadOnlyList<InterviewQuestion> Questions);

    /// <summary>Sets an application's three questions: what the board wants, what worries it, and why you.</summary>
    void SetInterview(long offerId, Row c, VacancyRow v, JobCase j, ManagerCase me)
    {
        var nation = v.Kind == "nation";
        var chair = nation ? "The association's president" : "The chairman";
        var director = nation ? "The technical director" : "The sporting director";
        var questions = new List<(string Who, string Question, InterviewAnswer[] Answers)>
        {
            NeedQuestion(chair, j.Need, ClubName(v.ClubId)),
            ConcernQuestion(director, c, v, me),
            (chair, $"Why you, and not {AsNamed(j.Rivals.FirstOrDefault()?.Name)}?",
            [
                new("Because I'll win you matches from the first week. You don't have a season to wait.", "now", "winning at once"),
                new("Because I'll still be here in three years, and the club will be better for it.", "long", "staying and building"),
                new("Because of what I have already done. Look at my record.", "record", "pointing at your record"),
            ]),
        };
        for (var i = 0; i < questions.Count; i++)
            _conn.Execute("""
                INSERT OR IGNORE INTO career_interview (offer_id, n, who, question, answers)
                VALUES (@offerId, @n, @who, @question, @answers)
                """, new { offerId, n = i + 1, who = questions[i].Who, question = questions[i].Question,
                           answers = JsonSerializer.Serialize(questions[i].Answers) });
    }

    static (string, string, InterviewAnswer[]) NeedQuestion(string who, string need, string club) => need switch
    {
        ClubNeeds.Survival => (who, "We are in a fight to stay up. What do you change first?",
        [
            new("We make ourselves hard to beat. We defend first and take what comes.", "now", "a plan to stop the rot"),
            new("I know what a side in trouble needs; I'd start on the training ground tomorrow.", "plan", "your plan for the fight"),
            new("I'd need the next window to bring in two players who've been in a fight like this.", "ask", "asking for signings"),
        ]),
        ClubNeeds.Promotion => (who, "This squad is built to go up. How do you get us there?",
        [
            new("We attack every game. A squad like this should be winning most weeks.", "now", "going for it at once"),
            new("Promotion is won in the run-in: I keep the squad fresh and peak in spring.", "plan", "your plan for the run-in"),
            new("Two seasons, and a say on who is sold.", "ask", "asking for time and a say"),
        ]),
        ClubNeeds.Honours => (who, $"{club} expects trophies. Why should we trust you with that?",
        [
            new("Look at what I have won. I know how to win things.", "record", "pointing at your trophies"),
            new("We win now. I don't need a year to settle in.", "now", "promising to win at once"),
            new("We build a side that wins for years, not for one summer.", "long", "a long-term plan"),
        ]),
        ClubNeeds.Build => (who, "We can't spend. How do you make us better?",
        [
            new("Young players and coaching. I make players better than they were.", "plan", "your plan for the squad"),
            new("Give me three seasons and you'll have a club worth more than it is now.", "long", "asking them to build with you"),
            new("I'd need a say on every sale. Selling our best players every summer is how clubs stand still.", "ask", "asking for a say on sales"),
        ]),
        ClubNeeds.Country => (who, "What do you know about our football?",
        [
            new("I've watched your players for years. I know who should be in the squad.", "plan", "knowing the players"),
            new("Look at what I have done in the game. The rest I will learn quickly.", "record", "pointing at your record"),
            new("I'd want a say on the under-21s as well. It all has to fit together.", "ask", "asking for the youth sides too"),
        ]),
        _ => (who, "What kind of club do you want us to be?",
        [
            new("One that plays well and stays where it belongs, season after season.", "long", "steadiness"),
            new("One that does more than its money says. Every club can.", "plan", "your plan for the club"),
            new("A winning one, starting this season.", "now", "winning at once"),
        ]),
    };

    (string, string, InterviewAnswer[]) ConcernQuestion(string who, Row c, VacancyRow v, ManagerCase me)
    {
        var sacked = me.Labels.FirstOrDefault(l => l.Key.StartsWith("sacked-", StringComparison.Ordinal));
        if (sacked != null)
        {
            var where = sacked.Why.Split(',')[0];
            return (who, $"You were sacked by {where}. What went wrong?",
            [
                new("We didn't do well enough, and that was on me. I've learned from it.", "own", "owning the sacking"),
                new("Look at the rest of my record, not one bad spell.", "deflect", "pointing past it"),
                new("The board never gave me the players I needed.", "blame", "blaming the board"),
            ]);
        }
        if (me.Labels.FirstOrDefault(l => l.Key == "walked") is { } walked)
            return (who, $"You {Lower(walked.Why).TrimEnd('.')}. Why would you stay here?",
            [
                new("I left for a bigger job, and I'd tell you the truth if that ever happened again.", "own", "being straight about leaving"),
                new("Because this is a club I'd want to build something at, for years.", "long", "promising to stay"),
                new("Every manager moves on sometime. Look at what I did while I was there.", "deflect", "shrugging it off"),
            ]);
        if ((int)v.Reputation - me.Biggest > 15)
            return (who, "You've never managed at this level. Why should we be the club that finds out whether you can?",
            [
                new("You're right, I haven't. I know what I'd have to learn, and I'd want a staff who's been here.", "own", "admitting it"),
                new("Nobody had until they did. Look at what I did with less.", "record", "pointing at what you did with less"),
                new("I'd want an experienced assistant beside me.", "ask", "asking for an experienced assistant"),
            ]);
        var nation = NationOfClub(v.ClubId);
        if (FameLevel(FameIn(me.Fame, nation.Nation)) == 0)
            return (who, $"What do you know about football in {nation.Country}?",
            [
                new("Not enough yet. I'd learn it fast, and I'd listen to the people who know it.", "own", "being honest about it"),
                new("I've watched your league, and I know what wins in it.", "plan", "your plan for the league"),
                new("Football is football, wherever it is played.", "deflect", "brushing it aside"),
            ]);
        if (Managing(c))
            return (who, $"Why would you leave {ClubName(c.ClubId)}?",
            [
                new("I've taken them as far as I can. Here I can go further.", "own", "being straight about it"),
                new("Because I want to build something bigger, and I want to do it here.", "long", "wanting to build here"),
                new("Because you can win now, and they can't.", "now", "wanting to win now"),
            ]);
        return (who, "What have you done since your last job?",
        [
            new("Watched a lot of football and thought hard about what went wrong.", "own", "being honest about it"),
            new("Prepared for a job exactly like this one.", "plan", "your preparation"),
            new("Look at what I did before. That hasn't changed.", "record", "pointing at your record"),
        ]);
    }

    /// <summary>An application's interview, as far as it has gone.</summary>
    public InterviewView Interview(long offerId)
    {
        var o = JobOffer(offerId) ?? throw new InvalidOperationException("no such application");
        var questions = _conn.Rows<(long N, string Who, string Question, string Answers, long? Answer)>(
                "SELECT n, who, question, answers, answer FROM career_interview WHERE offer_id = @offerId ORDER BY n", new { offerId })
            .Select(q => new InterviewQuestion((int)q.N, q.Who, q.Question,
                JsonSerializer.Deserialize<List<InterviewAnswer>>(q.Answers) ?? [], q.Answer is { } a ? (int)a : null))
            .ToList();
        return new InterviewView(o.Id, o.ClubId, ClubName(o.ClubId), o.Decides, questions);
    }

    /// <summary>Gives an answer; it is judged when the board decides, by what the board wants then.</summary>
    public InterviewView AnswerInterview(long offerId, int n, int answer)
    {
        var o = JobOffer(offerId) ?? throw new InvalidOperationException("no such application");
        if (o.Status != "open" || o.Kind != "application") throw new InvalidOperationException("the board has already decided");
        var changed = _conn.Execute(
            "UPDATE career_interview SET answer = @answer WHERE offer_id = @offerId AND n = @n AND answer IS NULL",
            new { offerId, n, answer });
        if (changed == 0) throw new InvalidOperationException("that question has been answered");
        return Interview(offerId);
    }

    /// <summary>
    /// How the interview landed, read when the board decides: each answer against what the club
    /// wants and what it knows of you. A question left unanswered is a manager who did not turn up.
    /// </summary>
    internal (int Points, List<string> Said) InterviewLanded(long offerId, VacancyRow v, string need, ManagerCase me)
    {
        var rows = _conn.Rows<(string Who, string Answers, long? Answer)>(
            "SELECT who, answers, answer FROM career_interview WHERE offer_id = @offerId ORDER BY n", new { offerId });
        var known = FameLevel(FameIn(me.Fame, NationOfClub(v.ClubId).Nation));
        var fits = KnownFor(need, me.Labels).Points > 0;
        var against = me.Labels.Any(l => l.Tone == "bad");
        var total = 0;
        var said = new List<string>();
        foreach (var (who, json, answer) in rows)
        {
            if (answer is not { } a)
            {
                total -= 2;
                said.Add($"{who} noticed you left a question unanswered.");
                continue;
            }
            var given = (JsonSerializer.Deserialize<List<InterviewAnswer>>(json) ?? [])[(int)a];
            var points = given.Kind switch
            {
                "plan" => fits ? 2 : 1,
                "record" => known >= 3 || fits ? 2 : against ? -1 : 0,
                "ask" => need is ClubNeeds.Build or ClubNeeds.Steady ? 1 : need is ClubNeeds.Survival or ClubNeeds.Honours ? -2 : 0,
                "own" => need is ClubNeeds.Build or ClubNeeds.Steady or ClubNeeds.Country ? 2 : 1,
                "deflect" => known >= 3 ? 1 : -1,
                "blame" => -2,
                "now" => need is ClubNeeds.Survival or ClubNeeds.Promotion or ClubNeeds.Honours ? 2 : need == ClubNeeds.Build ? -1 : 0,
                "long" => need is ClubNeeds.Build or ClubNeeds.Steady ? 2 : need is ClubNeeds.Survival or ClubNeeds.Honours ? -1 : 0,
                _ => 0,
            };
            total += points;
            said.Add(points >= 2 ? $"{who} liked {given.Gist}."
                   : points < 0 ? $"{who} did not like {given.Gist}."
                   : $"{who} was not moved either way by {given.Gist}.");
        }
        return (Math.Clamp(total, -6, 6), said);
    }

    /// <summary>The interview so far, for the shortlist: only what has been answered counts yet.</summary>
    internal int InterviewSoFar(long? offerId, VacancyRow v, string need, ManagerCase me)
    {
        if (offerId is not { } id) return 0;
        var answered = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_interview WHERE offer_id = @id AND answer IS NOT NULL", new { id });
        if (answered == 0) return 0;
        var (points, _) = InterviewLanded(id, v, need, me);
        var unanswered = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_interview WHERE offer_id = @id AND answer IS NULL", new { id });
        return points + 2 * (int)unanswered;
    }
}
