using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The interview a board holds when you apply (docs/manager-market.md).
//
// Three questions: what the board wants, what worries it about you, and why you and not the name
// at the top of its list. None of them is a fixed line. Each is asked out of what the board can see
// on the day you apply — where the club stands against the drop or the promotion places, how many
// games are left, whether the window is open, what you are doing at your own club, what you have
// won, who the man ahead of you is — and the answers offered are the ones you could honestly give:
// a record you do not have is not offered as your record.
//
// Nothing is marked right or wrong when you answer. The board reads your answers when it decides,
// against its situation then, which may have moved since: a side that has dropped into the bottom
// three in the meantime likes "two seasons to build" even less than it did. Each reaction says why
// it landed as it did, in the board's own terms.
public sealed partial class CareerGame
{
    /// <summary>One answer to an interview question, and what kind of answer it is.</summary>
    /// <param name="Kind">plan, record, ask, own, deflect, blame, now or long: how the board will read it.</param>
    /// <param name="Gist">The answer in a few words, for how it landed.</param>
    /// <param name="Topic">What the answer is about where that changes how it lands: signings, an assistant, a rival.</param>
    public sealed record InterviewAnswer(string Text, string Kind, string Gist, string? Topic = null);

    public sealed record InterviewQuestion(int N, string Who, string Question, IReadOnlyList<InterviewAnswer> Answers, int? Answer);

    public sealed record InterviewView(long OfferId, long ClubId, string Club, string Decides, IReadOnlyList<InterviewQuestion> Questions);

    /// <summary>
    /// What a board can see on a day, of itself and of you: what its questions are made of and
    /// what its reactions are judged by.
    /// </summary>
    /// <param name="Row">The club's line in its table, or null for a country or a club with no table.</param>
    /// <param name="Expected">Where its squad should finish; 0 when there is no table.</param>
    /// <param name="Safety">Points above the first place that goes down; below zero, points from safety.</param>
    /// <param name="UpGap">Points off the promotion places; 0 when in them or when the league has none.</param>
    /// <param name="Window">The transfer window open today, or null.</param>
    /// <param name="Known">How well known you are in the job's country, 0 to 4.</param>
    /// <param name="Fits">The board's wants match something you are known for.</param>
    /// <param name="Leap">How much bigger the job is than anything you have held.</param>
    internal sealed record InterviewScene(bool Nation, string Club, string Country, string Need,
                                          StandingRow? Row, int Clubs, int Expected, int GamesLeft, int Safety, int UpPlaces, int UpGap,
                                          bool CameDown, string? Window, string? YourClub, string FormRead, int Form, int? WeeksOut,
                                          ManagerHistory History, IReadOnlyList<ManagerLabel> Labels, bool KnowsCountry, bool KnowsRegion,
                                          int Known, bool Fits, Rival? Rival, int Leap)
    {
        /// <summary>The season has said enough for the table to mean something.</summary>
        public bool TableSays => Row is { Played: >= 6 };
        public ManagerLabel? Wanted(string key) => Labels.FirstOrDefault(l => l.Key == key);
        public IEnumerable<ManagerLabel> Bad => Labels.Where(l => l.Tone == "bad");
    }

    internal InterviewScene SceneFor(Row c, VacancyRow v, string need, ManagerCase me, IReadOnlyList<Rival> rivals)
    {
        var (nation, confederation, country) = NationOfClub(v.ClubId);
        StandingRow? row = null;
        int clubs = 0, expected = 0, left = 0, safety = 0, upPlaces = 0, upGap = 0;
        var cameDown = false;
        if (v.Kind == "club" && v.CompetitionId is { } competition)
        {
            var table = Table(competition, season: c.SeasonYear);
            clubs = table.Count;
            row = table.FirstOrDefault(r => r.ClubId == v.ClubId);
            if (row != null && clubs >= 2)
            {
                var strengths = Strengths(table.Select(r => r.ClubId));
                expected = table.Select(r => r.ClubId).OrderByDescending(x => strengths.GetValueOrDefault(x))
                    .Select((x, i) => (x, rank: i + 1)).First(x => x.x == v.ClubId).rank;
                int PointsAt(int place) => table.FirstOrDefault(r => r.Position == place)?.Points ?? row.Points;
                // the first place that goes down, as the club's need reads it (NeedOf)
                var drop = DropFrom(competition);
                if (drop <= 1) drop = clubs - 1;
                safety = row.Position >= drop ? row.Points - PointsAt(drop - 1) - 1 : row.Points - PointsAt(drop);
                upPlaces = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition)?.League
                    .Promotion.SelectMany(m => m.Places).DefaultIfEmpty(0).Max() ?? 0;
                upGap = upPlaces == 0 || row.Position <= upPlaces ? 0 : PointsAt(upPlaces) - row.Points;
                left = (int)_conn.ExecuteScalar<long>("""
                    SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @competition AND home_goals IS NULL
                      AND (home_club_id = @club OR away_club_id = @club)
                    """, new { season = c.SeasonYear, competition, club = v.ClubId });
            }
            cameDown = _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_division_move WHERE club_id = @club AND up = 0 AND season >= @from",
                new { club = v.ClubId, from = c.SeasonYear - 1 }) > 0;
        }
        int? weeksOut = !Managing(c) && c.UnemployedSince is { } since
            ? Math.Max(0, (c.Date.DayNumber - DateOnly.ParseExact(since, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber) / 7)
            : null;
        return new InterviewScene(v.Kind == "nation", ClubName(v.ClubId), country, need,
            row, clubs, expected, left, safety, upPlaces, upGap, cameDown, SeasonCalendar.Window(c.Date),
            Managing(c) ? ClubName(c.ClubId) : null, me.FormRead, me.Form, weeksOut,
            me.History, me.Labels, me.History.Countries.Contains(nation), me.History.Confederations.Contains(confederation),
            FameLevel(FameIn(me.Fame, nation)), KnownFor(need, me.Labels, (int)v.Reputation).Points > 0,
            rivals.FirstOrDefault(), (int)v.Reputation - me.Biggest);
    }

    /// <summary>Sets an application's three questions: what the board wants, what worries it, and why you.</summary>
    void SetInterview(long offerId, Row c, VacancyRow v, JobCase j, ManagerCase me)
    {
        var s = SceneFor(c, v, j.Need, me, j.Rivals);
        var chair = s.Nation ? "The association's president" : "The chairman";
        var director = s.Nation ? "The technical director" : "The sporting director";
        var questions = new List<(string Who, string Question, InterviewAnswer[] Answers)>
        {
            NeedQuestion(chair, s),
            ConcernQuestion(director, c, s),
            RivalQuestion(chair, s),
        };
        for (var i = 0; i < questions.Count; i++)
            _conn.Execute("""
                INSERT OR IGNORE INTO career_interview (offer_id, n, who, question, answers)
                VALUES (@offerId, @n, @who, @question, @answers)
                """, new { offerId, n = i + 1, who = questions[i].Who, question = questions[i].Question,
                           answers = JsonSerializer.Serialize(questions[i].Answers) });
    }

    static string Points(int n) => n == 1 ? "a point" : $"{n} points";
    static string Games(int n) => n == 1 ? "one game" : $"{n} games";

    /// <summary>"with 9 games left", or nothing when the count says nothing.</summary>
    static string GamesLeftPart(InterviewScene s) => s.GamesLeft is > 0 and <= 20 ? $" with {Games(s.GamesLeft)} left" : "";

    /// <summary>Signings, said as the calendar allows: this week while a window is open, at the next one otherwise.</summary>
    static string WhenSigning(InterviewScene s) => s.Window != null ? $"while the {s.Window.ToLowerInvariant()} is open" : "when the window opens";

    // ---- the first question: what the board wants ----

    internal static (string, string, InterviewAnswer[]) NeedQuestion(string who, InterviewScene s) => s.Need switch
    {
        ClubNeeds.Survival => (who, SurvivalAsked(s),
        [
            new(s.GamesLeft is > 0 and <= 15
                    ? $"We make ourselves hard to beat. {Games(s.GamesLeft)} is enough if we stop conceding."
                    : "We make ourselves hard to beat. We defend first and take what comes.",
                "now", "a plan to stop the rot"),
            s.Wanted("survival") is { } kept
                ? new($"I've done this before. {kept.Why} I know what the last weeks of a fight feel like.", "record", "having kept a side up before")
                : new("I'd start on the training ground tomorrow: shape, set pieces, fitness. Fights are lost on those.", "plan", "your plan for the fight"),
            new($"I'd want two players who've been in a fight like this, {WhenSigning(s)}.", "ask", "asking for signings", "signings"),
        ]),
        ClubNeeds.Promotion => (who, PromotionAsked(s),
        [
            new(s.UpGap > 0 ? $"{Points(s.UpGap)} is nothing for a squad like this. We attack every game." : "We attack every game. A squad like this should be winning most weeks.",
                "now", "going for it at once"),
            s.Wanted("promotion") is { } up
                ? new($"I've taken a side up before. {up.Why} I know what spring asks of a squad.", "record", "having taken a side up")
                : new("Promotion is won in the run-in: I keep the squad fresh and peak in spring.", "plan", "your plan for the run-in"),
            new("Two seasons, and a say on who is sold.", "ask", "asking for time and a say"),
        ]),
        ClubNeeds.Honours => (who, HonoursAsked(s),
        [
            Trophies(s) is { } won
                ? new($"Look at what I have won. {won} I know how to win things.", "record", "pointing at your trophies")
                : new("I haven't won the big ones yet. I want to win them here, and I'll be judged on it.", "own", "admitting you have won nothing yet"),
            new("We win now. I don't need a year to settle in.", "now", "promising to win at once"),
            new("We build a side that wins for years, not for one summer.", "long", "a long-term plan"),
        ]),
        ClubNeeds.Build => (who, s.TableSays
                ? $"We are {Ordinal(s.Row!.Position)}, and we can't spend. How do you make us better?"
                : "We can't spend. How do you make us better?",
        [
            s.Wanted("above") is { } above
                ? new($"I get more out of squads than they promise. {above.Why}", "plan", "your plan for the squad")
                : new("Young players and coaching. I make players better than they were.", "plan", "your plan for the squad"),
            new("Give me three seasons and you'll have a club worth more than it is now.", "long", "asking them to build with you"),
            new("I'd need a say on every sale. Selling our best players every summer is how clubs stand still.", "ask", "asking for a say on sales"),
        ]),
        ClubNeeds.Country => (who, s.KnowsCountry
                ? $"You have worked in {s.Country} before. What did it teach you about our football?"
                : $"What do you know about football in {s.Country}?",
        [
            s.KnowsCountry || s.Known >= 2
                ? new("I know who should be in the squad, and who is close. I've watched them every week.", "plan", "knowing the players")
                : new("Not as much as I will. I'd be at a ground every weekend from tomorrow.", "own", "being honest about what you know"),
            s.Wanted("international") is { } intl
                ? new($"I've done this job before. {intl.Why} A country is a different job from a club, and I know how.", "record", "having managed a country before")
                : new("Look at what I have done in the game. The rest I will learn quickly.", "record", "pointing at your record"),
            new("I'd want a say on the under-21s as well. It all has to fit together.", "ask", "asking for the youth sides too"),
        ]),
        _ => (who, s.TableSays
                ? $"We are {Ordinal(s.Row!.Position)}, about where we should be. What kind of club do you want us to be?"
                : "What kind of club do you want us to be?",
        [
            new("One that plays well and stays where it belongs, season after season.", "long", "steadiness"),
            new("One that does more than its money says. Every club can.", "plan", "your plan for the club"),
            new("A winning one, starting this season.", "now", "winning at once"),
        ]),
    };

    static string SurvivalAsked(InterviewScene s)
    {
        if (!s.TableSays) return "Everyone has us down to go down this season. What do you change first?";
        var at = Ordinal(s.Row!.Position);
        return s.Safety < 0 ? $"We are {at}, {Points(-s.Safety)} from safety{GamesLeftPart(s)}. What do you change first?"
             : s.Safety == 0 ? $"We are {at}, level with the drop{GamesLeftPart(s)}. What do you change first?"
             : $"We are {at}, {Points(s.Safety)} above the drop, and it is getting closer. What do you change first?";
    }

    static string PromotionAsked(InterviewScene s)
    {
        if (s.TableSays && s.UpPlaces > 0)
            return s.UpGap <= 0
                ? $"We are {Ordinal(s.Row!.Position)}, in the promotion places{GamesLeftPart(s)}. How do you keep us there?"
                : $"We are {Ordinal(s.Row!.Position)}, {Points(s.UpGap)} off the promotion places. How do you get us up?";
        return s.CameDown ? "We came down last season, and everybody expects us straight back up. How?"
             : "This squad is built to go up. How do you get us there?";
    }

    static string HonoursAsked(InterviewScene s)
    {
        if (!s.TableSays) return $"{s.Club} expects trophies. Why should we trust you with that?";
        var at = s.Row!.Position;
        return at == 1 ? "We are top, and anything but the title is failure now. Can you deliver it?"
             : at <= 3 ? $"We are {Ordinal(at)}, in the race. Why should we trust you with a title race?"
             : $"{s.Club} expects trophies, and we are {Ordinal(at)}. Why should we trust you to turn that round?";
    }

    /// <summary>What you have won, as you would say it, or null with nothing to show.</summary>
    static string? Trophies(InterviewScene s) =>
        s.Wanted("title")?.Why is { } t ? $"Titles: {t}" : s.Wanted("cups")?.Why is { } c ? c
        : s.Wanted("continental")?.Why is { } e ? e : null;

    // ---- the second question: what worries the board ----

    (string, string, InterviewAnswer[]) ConcernQuestion(string who, Row c, InterviewScene s)
    {
        var good = s.Labels.FirstOrDefault(l => l.Tone == "good");
        var pointAt = good != null ? $"Look at the rest of my record: {Lower(good.Title)}." : "Look at the rest of my record, not one bad spell.";
        var sacked = s.Labels.FirstOrDefault(l => l.Key.StartsWith("sacked-", StringComparison.Ordinal));
        if (sacked != null)
        {
            var parts = sacked.Why.Split(',');
            var when = parts.Length > 1 ? $" in {parts[1].Split('.')[0].Trim()}" : "";
            return (who, $"{parts[0]} sacked you{when}. What went wrong?",
            [
                new("We didn't do well enough, and that was on me. I've learned from it.", "own", "owning the sacking"),
                new(pointAt, "deflect", "pointing past it"),
                new("The board never gave me the players I needed.", "blame", "blaming the board"),
            ]);
        }
        if (s.Wanted("walked") is { } walked)
            return (who, $"You {Lower(walked.Why).TrimEnd('.')}. Why would you stay here?",
            [
                new("I left for a bigger job, and I'd tell you the truth if that ever happened again.", "own", "being straight about leaving"),
                new(s.Nation ? "Because a country is not a job you walk out of." : "Because this is a club I'd want to build something at, for years.",
                    "long", "promising to stay"),
                new("Every manager moves on sometime. Look at what I did while I was there.", "deflect", "shrugging it off"),
            ]);
        if (s.Leap > 15)
            return (who, s.Nation ? "You've never had a job this size. Why should a country find out with you whether you can?"
                                  : "You've never managed at this level. Why should we be the club that finds out whether you can?",
            [
                new("You're right, I haven't. I know what I'd have to learn, and I'd want a staff who's been here.", "own", "admitting it"),
                new(s.Wanted("above") is { } above ? $"Nobody had until they did. {above.Why}" : "Nobody had until they did. Look at what I did with less.",
                    "record", "pointing at what you did with less"),
                new("I'd want an experienced assistant beside me.", "ask", "asking for an experienced assistant", "assistant"),
            ]);
        if (s.Known == 0 && !s.KnowsCountry)
            return (who, s.KnowsRegion
                    ? $"You know this part of the world, but not {s.Country}. What do you know about our football?"
                    : $"Nobody here has heard of you, and you have never worked anywhere near {s.Country}. What do you know about our football?",
            [
                new("Not enough yet. I'd learn it fast, and I'd listen to the people who know it.", "own", "being honest about it"),
                new(s.Nation ? "I've watched your players, and I know what your side is missing." : "I've watched your league, and I know what wins in it.",
                    "plan", s.Nation ? "your plan for the side" : "your plan for the league"),
                new("Football is football, wherever it is played.", "deflect", "brushing it aside"),
            ]);
        // a country's job is taken alongside a club, not instead of it
        if (s.YourClub is { } yours && s.Nation)
            return (who, $"You would keep your job at {yours}. How do you do both?",
            [
                new("It will be hard at times, and I won't pretend otherwise. When the squad meets, it has all of me.", "own", "being honest about doing both"),
                new("Between the windows I watch our players every week anyway. The club work is how I know who is in form.", "plan", "your plan for doing both"),
                new("I'd want a full-time assistant here who keeps the work going between camps.", "ask", "asking for a full-time assistant", "assistant"),
            ]);
        if (s.YourClub is { } club)
            return s.Form < 0
                ? (who, $"Things aren't going well at {club}: {Lower(s.FormRead)}. Are you running from it?",
                [
                    new("It hasn't worked there, and I know why. I'd not make the same mistakes here.", "own", "owning how it is going"),
                    new($"No. {s.Club} is a job I'd want whatever the table said.", "long", "wanting this job for itself"),
                    new($"I've had nothing to work with at {club}. Give me a proper squad and you'll see.", "blame", "blaming your club"),
                ])
                : (who, $"You are doing well at {club}: {Lower(s.FormRead)}. Why would you leave?",
                [
                    new("I've taken them as far as I can. Here I can go further.", "own", "being straight about it"),
                    new("Because I want to build something bigger, and I want to do it here.", "long", "wanting to build here"),
                    new("Because you can win now, and they can't.", "now", "wanting to win now"),
                ]);
        return (who, s.WeeksOut is > 8 ? $"You've been out of work for {s.WeeksOut} weeks. What have you done with them?"
                                     : "You're out of work. What have you done since your last job?",
        [
            new("Watched a lot of football and thought hard about what went wrong.", "own", "being honest about it"),
            new(s.Need == ClubNeeds.Survival ? "Got ready to start the day you call. You don't need a manager who needs a week."
                                             : "Prepared for a job exactly like this one.", "plan", "your preparation"),
            new("Look at what I did before. That hasn't changed.", "record", "pointing at your record"),
        ]);
    }

    // ---- the third question: why you and not the man ahead of you ----

    internal static (string, string, InterviewAnswer[]) RivalQuestion(string who, InterviewScene s)
    {
        var rival = s.Rival;
        var asked = rival == null ? "Why you, and not somebody else?"
                  : $"Why you, and not {AsNamed(rival.Name)}? {rival.Line}.";
        var tags = rival?.Tags ?? [];
        var sackedYou = s.Labels.Any(l => l.Key.StartsWith("sacked-", StringComparison.Ordinal));
        InterviewAnswer against =
            tags.Contains("Sacked") && !sackedYou ? new("He was let go for a reason. Nobody has let me go.", "record", "pointing at his sacking", "rival")
            : tags.Contains("Brings through youth") ? new($"He has never had a first team{(s.Nation ? " at this level" : "")}. I have.", "record", "his lack of experience", "rival")
            : tags.Contains("Knows the club") || tags.Contains("Knows the players")
                ? new("He knows the dressing room as it is. I'd change it, and that's what you need.", "now", "promising change", "rival")
            : tags.Contains("Has had the job before") || tags.Contains("International manager")
                ? new("He had his chance with this team. It's time for something new.", "long", "a fresh start", "rival")
            : new("Because of what I have already done. Look at my record.", "record", "pointing at your record");
        var answers = new List<InterviewAnswer> { against };
        if (against.Kind != "now")
            answers.Add(new(s.Nation ? "Because I'll win you matches from the first camp." : "Because I'll win you matches from the first week. You don't have a season to wait.",
                "now", "winning at once"));
        if (against.Kind != "long")
            answers.Add(new(s.Nation ? "Because I'll still be here at the next tournament but one, and the side will be better for it."
                                     : "Because I'll still be here in three years, and the club will be better for it.",
                "long", "staying and building"));
        if (answers.Count < 3)
            answers.Add(new("Because of what I have already done. Look at my record.", "record", "pointing at your record"));
        return (who, asked, answers.Take(3).ToArray());
    }

    // ---- reading the interview ----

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
    /// wants and what it knows of you that day, and why. A question left unanswered is a manager
    /// who did not turn up.
    /// </summary>
    internal (int Points, List<string> Said) InterviewLanded(long offerId, InterviewScene s)
    {
        var rows = _conn.Rows<(long N, string Who, string Answers, long? Answer)>(
            "SELECT n, who, answers, answer FROM career_interview WHERE offer_id = @offerId ORDER BY n", new { offerId });
        var total = 0;
        var said = new List<string>();
        foreach (var (n, who, json, answer) in rows)
        {
            if (answer is not { } a)
            {
                total -= 2;
                said.Add($"{who} noticed you left a question unanswered.");
                continue;
            }
            var given = (JsonSerializer.Deserialize<List<InterviewAnswer>>(json) ?? [])[(int)a];
            var (points, because) = Judge(given, s);
            total += points;
            said.Add(Reaction(who, given.Gist, points, because, offerId + n));
        }
        return (Math.Clamp(total, -6, 6), said);
    }

    /// <summary>
    /// One answer against the board's situation: what it is worth to them, and the reason in their
    /// terms. The worth is a matter of what the club needs and what it knows of you; the reason says
    /// which of those it was.
    /// </summary>
    internal static (int Points, string Because) Judge(InterviewAnswer given, InterviewScene s)
    {
        var need = s.Need;
        var fallen = s.TableSays && s.Safety < 0;
        switch (given.Kind)
        {
            case "now":
                if (need == ClubNeeds.Survival)
                    return (2, s.TableSays && s.GamesLeft is > 0 and <= 20 ? $"{Games(s.GamesLeft)} is no time to settle in" : "a side tipped to go down has no season to wait");
                if (need == ClubNeeds.Promotion)
                    return (2, s.UpGap > 0 ? $"{Points(s.UpGap)} off the places is a gap you close by winning now" : "a squad built to go up should be winning now");
                if (need == ClubNeeds.Honours)
                    return (2, s.TableSays && s.Row!.Position == 1 ? "a side top of the league can't afford a bad month" : "a club like this is judged every week");
                if (need == ClubNeeds.Build) return (-1, "they want a club that grows, not a quick fix");
                return (0, s.Nation ? "a country is judged at tournaments, not in its next friendly" : "it isn't what keeps them awake");
            case "long":
                if (need is ClubNeeds.Build or ClubNeeds.Steady)
                    return (2, need == ClubNeeds.Build ? "growing is the whole point of the job" : "they want a manager who stays");
                if (need == ClubNeeds.Survival)
                    return (-1, fallen ? $"there is no long run for a side {Points(-s.Safety)} from safety" : "there may be no long run in this division");
                if (need == ClubNeeds.Honours)
                    return (-1, "they want trophies this season, not in three");
                return (0, s.Nation ? "a country thinks one tournament at a time" : "nice to hear, but it isn't what they asked");
            case "ask":
                if (need is ClubNeeds.Build or ClubNeeds.Steady)
                    return (1, "a board planning ahead likes to know what you need");
                if (need == ClubNeeds.Survival)
                    return (-2, given.Topic == "signings" && s.Window == null ? "the window is shut and the fight is now"
                              : given.Topic == "signings" ? "they wanted to hear what you'd do with the players they have"
                              : "a club in trouble wants answers, not conditions");
                if (need == ClubNeeds.Honours)
                    return (-2, "a club this size expects you to win with what is there");
                if (given.Topic == "assistant")
                    return (0, s.Nation ? "staff are easy to find; whether you can lead is the question" : "it is a fair ask, but it settles nothing");
                return (0, "they will think about it");
            case "own":
                if (need is ClubNeeds.Build or ClubNeeds.Steady or ClubNeeds.Country)
                    return (2, need == ClubNeeds.Country ? "a country wants a manager it can trust" : "a club that is building wants someone straight with it");
                return (1, "honesty never hurts, though it is not what they need most");
            case "plan":
            {
                var shown = KnownLabel(s);
                return s.Fits ? (2, shown != null ? $"you have done it before: {Lower(shown.Title)}" : "you have done exactly this before")
                              : (1, "it sounded thought through, but you haven't done it anywhere yet");
            }
            case "record":
            {
                var bad = s.Bad.FirstOrDefault();
                if (given.Topic == "rival" && s.Rival != null)
                    return s.Known >= 2 || s.Fits ? (2, $"next to {AsNamed(s.Rival.Name)} you have the better story")
                         : bad != null ? (-1, $"you are in no place to point at others: they have read about {Lower(bad.Title)}")
                         : (0, $"they weren't sure you are much more than {AsNamed(s.Rival.Name)}");
                if (s.Known >= 3) return (2, $"everybody in {s.Country} knows what you have done");
                if (s.Fits) return (2, KnownLabel(s) is { } k ? $"{Lower(k.Title)} is just what they need" : "what you have done is what they need");
                if (bad != null) return (-1, $"they have read about {Lower(bad.Title)} as well");
                return (0, $"little of it is known in {s.Country}");
            }
            case "deflect":
                return s.Known >= 3 ? (1, "your name lets you get away with it")
                     : (-1, $"nobody in {s.Country} knows you well enough to let it pass");
            case "blame":
                return (-2, "boards talk to each other, and nobody hires a manager who blames the last one");
            default:
                return (0, "it said little either way");
        }
    }

    /// <summary>The thing you are known for that this board wants, if any.</summary>
    static ManagerLabel? KnownLabel(InterviewScene s)
    {
        var wanted = WantedLabels(s.Need);
        return s.Labels.Where(l => wanted.ContainsKey(l.Key)).OrderByDescending(l => wanted[l.Key]).FirstOrDefault();
    }

    /// <summary>
    /// A reaction in words: who, how it landed, what it was about, and why. The verb changes from
    /// one interview to the next so three answers do not read as one form filled in three times;
    /// it never changes how the answer counted.
    /// </summary>
    static string Reaction(string who, string gist, int points, string because, long seed)
    {
        string[] verbs = points >= 2 ? ["liked", "warmed to", "was taken with"]
                       : points < 0 ? ["did not like", "was cold on", "frowned at"]
                       : points == 1 ? ["did not mind", "accepted", "nodded at"]
                       : ["was not moved by", "let pass", "made nothing of"];
        var verb = verbs[(int)((ulong)seed * 0x9E3779B97F4A7C15UL >> 33) % verbs.Length];
        return $"{who} {verb} {gist}: {because}.";
    }

    /// <summary>The interview so far, for the shortlist: only what has been answered counts yet.</summary>
    internal int InterviewSoFar(long? offerId, InterviewScene s)
    {
        if (offerId is not { } id) return 0;
        var answered = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_interview WHERE offer_id = @id AND answer IS NOT NULL", new { id });
        if (answered == 0) return 0;
        var (points, _) = InterviewLanded(id, s);
        var unanswered = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_interview WHERE offer_id = @id AND answer IS NULL", new { id });
        return points + 2 * (int)unanswered;
    }
}
