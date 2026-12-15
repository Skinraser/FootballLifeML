using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How a club makes up its mind about a manager: the case for you, laid against the managers it
// could get otherwise.
//
// Nothing here is a roll, and there is no reputation number in it. Your case is the job's size
// moved by what a board can read about you — whether anybody in its country has heard of you,
// what you are known for against what it wants, how your side is doing against what its squad
// promised, what you have won, how big a leap this job is from anything you have held, and whether
// you are out of work or were lately shown the door. The bar is the best of the other names on
// its shortlist (CareerGame.Shortlist). It comes down as the job stays open, because a club still
// looking in its last week takes a chance it would not take on the first day. Clear it and they
// offer you the job; fall short and they do not, and the same situation always gets the same answer.
//
// Each board also has a taste of its own, a few points either way that nobody tells you: fixed
// for that club in that career, like a player's temperament, not drawn again on the day. It is
// why the Jobs screen is your assistant's read of a job rather than the club's verdict — right
// almost always, and wrong only about a call that was close anyway.
public sealed partial class CareerGame
{
    /// <summary>The most a board's own taste moves its view of you, either way.</summary>
    const int Taste = 3;

    /// <summary>Days a club will not read another application from you after turning you down.</summary>
    const int ReapplyDays = 21;

    /// <summary>
    /// How far above the job an honour was won in it still counts in full, and over how many more
    /// points it fades to nothing: a Georgian title is a title to a Georgian club, a little to a
    /// Bundesliga one and nothing to Boca (docs/reputation.md).
    /// </summary>
    const int HonoursGrace = 10, HonoursSpan = 25;

    /// <summary>How far past the step you are measured from a job is free, and what each point past it costs.</summary>
    const int FreeStep = 15;
    const double StepCost = 0.75;
    const int MostStepCost = 20;

    /// <summary>How much an honour earned at a job of size <paramref name="earned"/> says to a job of <paramref name="size"/>.</summary>
    internal static double WorthAt(int earned, int size) =>
        earned <= 0 ? 1 : Math.Clamp(1 - (size - earned - HonoursGrace) / (double)HonoursSpan, 0, 1);

    /// <summary>What a step up from the size you are read at to a job this size costs you, as a negative number of points.</summary>
    internal static int StepPenalty(int leap) =>
        leap > FreeStep ? -Math.Min(MostStepCost, (int)Math.Round((leap - FreeStep + 1) * StepCost)) : 0;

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
    /// <param name="Trophies">The size of the job each trophy of the last three seasons was won in.</param>
    /// <param name="Against">How your last season went against what its board asked, -3 to 3.</param>
    /// <param name="StepFrom">
    /// The size a board reads you at when it asks how big a step its job would be (<see cref="StatureOf"/>):
    /// the biggest job you have held, somewhat below it until you have lasted a season there. A board
    /// knows a manager can be in a job bigger than his name — one move that came off is not yet a
    /// career at that level.
    /// </param>
    internal sealed record ManagerCase(int Form, string FormRead, IReadOnlyList<int> Trophies, int Against, string RecordRead,
                                       int Biggest, int StepFrom, int Availability, string AvailabilityRead, ManagerHistory History,
                                       Fame Fame, IReadOnlyList<ManagerLabel> Labels, int Crowd = 0, string? CrowdRead = null);

    /// <summary>A club's view of you for one job.</summary>
    /// <param name="Score">Your case for this job, on the job-size scale, without the board's own taste.</param>
    /// <param name="Bar">The best of the other names on its list, on the day it would decide.</param>
    /// <param name="Need">What the club wants from its next manager (<see cref="ClubNeeds"/>).</param>
    /// <param name="Rivals">The other names on its list, strongest first (CareerGame.Shortlist).</param>
    internal sealed record JobCase(int Score, int Bar, int Taste, IReadOnlyList<JobFactor> Factors, string Need,
                                   IReadOnlyList<Rival> Rivals)
    {
        /// <summary>The best rival's case, before the board's settling.</summary>
        public int Best => Rivals.Count > 0 ? Rivals[0].Score : Bar;
        public bool Clears => Score + Taste >= Bar;
        public int Margin => Score - Bar;
    }

    /// <summary>What you bring, read today.</summary>
    internal ManagerCase CaseFor(Row c)
    {
        var day = c.Date;
        var (form, formRead) = FormCase(c);
        var (trophies, against, recordRead) = RecordCase(c);
        var biggest = _conn.Rows<(long Club, string Kind)>("SELECT club_id, kind FROM career_job")
            .Select(j => StandingOf(j.Club, j.Kind)).DefaultIfEmpty(0).Max();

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
        var stepFrom = StatureOf(PastOfYou(), day);
        var (crowd, crowdRead) = CrowdCase(c);
        return new ManagerCase(form, formRead, trophies, against, recordRead, biggest, stepFrom, availability, availabilityRead,
            HistoryFor(c), FameOf(c), LabelsOf(c), crowd, crowdRead);
    }

    /// <summary>
    /// What the supporters at your club make of you — or, out of work, the ones at the club you
    /// left in the last two years — as far as a club hiring hears of it (Fans.Heard). Only the
    /// ends of the scale travel: a crowd that is merely patient is not news anywhere else.
    /// </summary>
    (int Points, string? Read) CrowdCase(Row c)
    {
        if (MyClub(c) is { } club) return Fans.Heard(Reckoned(club), ClubName(club), left: false);
        var last = _conn.Rows<(long Club, double? Confidence)>("""
            SELECT j.club_id, f.confidence FROM career_job j LEFT JOIN career_fans f ON f.club_id = j.club_id
            WHERE j.kind = 'club' AND j.ended IS NOT NULL AND j.ended >= @from ORDER BY j.ended DESC LIMIT 1
            """, new { from = Iso(c.Date.AddDays(-730)) }).FirstOrDefault();
        return last.Confidence is { } was ? Fans.Heard(was, ClubName(last.Club), left: true) : (0, null);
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

    /// <summary>What you have won in the last three seasons, and how your last season went against what was asked.</summary>
    (IReadOnlyList<int> Trophies, int Against, string Read) RecordCase(Row c)
    {
        var from = c.SeasonYear - 2;
        var titles = _conn.Rows<long>(
            "SELECT club_id FROM career_season WHERE position = 1 AND left_on IS NULL AND season >= @from", new { from });
        var cups = _conn.Rows<long>("""
            SELECT w.club_id FROM career_cup_won w WHERE w.season >= @from
              AND w.club_id IN (SELECT club_id FROM career_job WHERE kind = 'club')
            """, new { from });
        var sizes = titles.Concat(cups).Select(ReputationOf).ToList();
        // the last season seen through, against what its board asked
        var last = SeasonsWithAsks(c.Date).LastOrDefault(s => s.Left == null && s.Target != null);
        var against = last is { Target: { } t } ? Math.Clamp((int)(t - last.Position), -3, 3) : 0;
        var trophies = sizes.Count;
        var won = trophies == 0 ? "No trophies in the last three seasons"
                : trophies == 1 ? "A trophy in the last three seasons" : $"{trophies} trophies in the last three seasons";
        var lately = last == null ? "and no full season behind you yet"
                   : against >= 2 ? "and your last season went well beyond what was asked"
                   : against >= 0 ? "and your last season did what was asked"
                   : "and your last season fell short of what was asked";
        return (sizes, against, $"{won}, {lately}");
    }

    /// <summary>
    /// Your record as a club of this size reads it: three points a trophy, each worth what the
    /// football it was won in is worth to them, and your last season against its ask.
    /// </summary>
    static (int Points, string Read) RecordAt(ManagerCase m, int size)
    {
        var worth = m.Trophies.Sum(t => WorthAt(t, size));
        var points = (int)Math.Round(Math.Min(6, worth * 3)) + m.Against;
        var smaller = m.Trophies.Count > 0 && worth < m.Trophies.Count * 0.5;
        return (Math.Clamp(points, -4, 10), smaller ? $"{m.RecordRead}; won in a smaller football than theirs" : m.RecordRead);
    }

    /// <summary>The bar a club sets on a day: the best of the other names, coming down as its month runs out.</summary>
    internal static int BarOn(VacancyRow v, int best, DateOnly day) => best + Urgency(v, day);

    /// <summary>A board's own taste in you: fixed for that club in this career, never told to you.</summary>
    int TasteOf(Row c, long club) => Seeded.Rng(c.Seed, 36, club).Next(-Taste, Taste + 1);

    /// <summary>
    /// How a club sees you for its job, judged on <paramref name="decides"/>. Each factor counts as
    /// much as the club's need says (CareerGame.ClubNeed). Whether its country knows you is weighed
    /// against how big the job is: a club at the foot of a small league hires a man it has barely
    /// heard of, one of the biggest in the world does not.
    /// </summary>
    internal JobCase Weigh(Row c, ManagerCase m, VacancyRow v, DateOnly decides)
    {
        var need = v.Need ?? NeedOf(c, v);
        var (total, factors) = ScoreCase(m, v, need, MetYourSides(v.ClubId));
        // what the club cares about most comes first, in the order above among equals
        var ordered = factors.Select((x, i) => (x, i)).OrderByDescending(t => t.x.W).ThenBy(t => t.i)
            .Select(t => t.x.F with { Weight = WeightWord(t.x.W) }).ToList();
        var rivals = RivalsFor(c, v, need);
        var size = (int)v.Reputation;
        var best = rivals.Count > 0 ? rivals[0].Score : size;
        return new JobCase(total, BarOn(v, best, decides), TasteOf(c, v.ClubId), ordered, need, rivals);
    }

    /// <summary>
    /// Any manager's case for a job on the job-size scale, factor by factor: yours, or one of the
    /// world's (CareerGame.Contest). <paramref name="met"/> is how often the club has played his sides.
    /// </summary>
    internal (int Total, List<(JobFactor F, double W)> Factors) ScoreCase(ManagerCase m, VacancyRow v, string need, int met)
    {
        var w = NeedTable[need];
        var size = (int)v.Reputation;
        // a leap far past what you are read at is a risk a board prices in, and the further the dearer
        var leap = size - m.StepFrom;
        var level = StepPenalty(leap);
        var name = NameFactor(m.Fame, v, size, met);
        var known = KnownFor(need, m.Labels, size);
        var record = RecordAt(m, size);
        var factors = new List<(JobFactor F, double W)>
        {
            (new("Your name", name.Read, Tone(name.Points, 2)), w.Reputation),
            (new("Known for", known.Read, known.Tone), w.Own),
            (new("Form", m.FormRead, Tone(m.Form, 2)), w.Form),
            (new("Record", record.Read, Tone(record.Points, 2)), w.Record),
            (new("Experience", level < 0
                    ? size <= m.Biggest ? "You have a job this size, but your name has not caught up with it yet"
                      : "A big step up from anything you have managed"
                    : size > m.Biggest ? "A step up from anything you have managed, but not too far"
                    : "You have managed at this level before", level < 0 ? "bad" : size > m.Biggest ? "even" : "good"), w.Experience),
            (new("Availability", m.AvailabilityRead, Tone(m.Availability, 1)), w.Availability),
        };
        var total = size + w.Reputation * name.Points + w.Own * known.Points + w.Form * m.Form + w.Record * record.Points
                  + w.Experience * level + w.Availability * m.Availability;
        if (v.Kind == "club")
        {
            // a club in a lower division looks harder for somebody who knows its football
            var lower = (WorldLeagues().FirstOrDefault(l => l.CompetitionId == v.CompetitionId)?.League.Level ?? 1) > 1;
            var local = LocalFactor(m.History, v.ClubId);
            var lw = lower ? 1.0 : 0.5;
            factors.Add((new("Local knowledge", local.Read, Tone(local.Points, 1)), lw));
            total += lw * local.Points;
            // and what the crowd you have, or the one you left, made of you (docs/fans.md): a few
            // points either way, and nothing at all from a crowd that was merely patient
            if (m.CrowdRead is { } crowd)
            {
                factors.Add((new("The supporters", crowd, Tone(m.Crowd, 1)), 1.0));
                total += m.Crowd;
            }
        }
        return ((int)Math.Round(total), factors);
    }

    /// <summary>
    /// Whether the job's country knows you well enough for a job this size: a small club needs only to
    /// have heard of you, the biggest want a name the whole country knows.
    /// </summary>
    (int Points, string Read) NameFactor(Fame fame, VacancyRow v, int size, int met)
    {
        var (nation, _, country) = NationOfClub(v.ClubId);
        // a club that has played your sides has watched you work itself, whatever its country has heard
        var points = FameIn(fame, nation) + Math.Min(2.0, 0.6 * met);
        // a small club needs only to have heard of you; one of the biggest wants a name its whole country knows
        var needed = 0.4 + 9 * Math.Pow(size / 100.0, 3);
        var score = (int)Math.Round(Math.Clamp((points - needed) * 2.5, -12, 6));
        var level = FameLevel(points);
        var own = FameLevel(fame.Country.GetValueOrDefault(nation));
        var where = country.Length == 0 ? "there" : $"in {InSentenceCountry(country)}";
        var how = level == 0 ? $"Nobody {where} has heard of you"
                : own == 0 ? $"{FameWords[level]} {where}, " + (
                    fame.World >= Math.Max(NearFame(fame, nation, Nation(nation).Confederation), TravelFame(fame)) ? "from the trophies the whole world saw"
                    : NearFame(fame, nation, Nation(nation).Confederation) >= TravelFame(fame) ? "from what you did nearby"
                    : $"from what reached them of your work in {InSentenceCountry(Nation(fame.Country.MaxBy(x => x.Value * TravelShare(FootballOf(fame, x.Key))).Key).Name)}")
                : $"{FameWords[level]} {where}" + (FameWhy(fame.Facts.GetValueOrDefault(nation), country) is { Length: > 0 } why
                    ? $" ({why.TrimEnd('.').ToLowerInvariant()})" : "");
        if (met > 0) how += met == 1 ? ", and they have played your side once" : $", and they have played your sides {Counted(met)} times";
        var against = score >= 2 ? ": more than a club this size looks for"
                    : score <= -2 ? ": less than a club this size looks for" : ": about what a club this size looks for";
        return (score, how + against);
    }

    Dictionary<long, int>? _metYourSides;

    /// <summary>How many times a club has played a side of yours while it was yours.</summary>
    internal int MetYourSides(long club)
    {
        if (_metYourSides == null)
        {
            _metYourSides = [];
            foreach (var (mine, from, to) in _conn.Rows<(long Club, string Started, string? Ended)>(
                         "SELECT club_id, started, ended FROM career_job WHERE kind = 'club'"))
            foreach (var other in _conn.Rows<long>($"""
                         SELECT CASE WHEN home_club_id = @mine THEN away_club_id ELSE home_club_id END FROM fixture f
                         WHERE (home_club_id = @mine OR away_club_id = @mine) AND home_goals IS NOT NULL AND {NotFriendly("f")}
                           AND international_id IS NULL AND date > @from AND (@to IS NULL OR date <= @to)
                         """, new { mine, from, to }))
                _metYourSides[other] = _metYourSides.GetValueOrDefault(other) + 1;
        }
        return _metYourSides.GetValueOrDefault(club);
    }

    /// <summary>"the Netherlands", "Georgia": a country's name as it sits inside a sentence.</summary>
    internal static string InSentenceCountry(string country) => country switch
    {
        "Netherlands" or "United States" or "Czech Republic" or "United Arab Emirates" or "Philippines" or "Faroe Islands"
            or "Gambia" or "Republic of Ireland" or "Dominican Republic" or "Central African Republic" or "Comoros"
            or "Maldives" or "Bahamas" or "Cayman Islands" => "the " + country,
        _ => country,
    };

    /// <summary>The labels a club with a need looks for, and how much each counts.</summary>
    internal static Dictionary<string, int> WantedLabels(string need) => need switch
    {
        ClubNeeds.Survival => new() { ["survival"] = 4, ["stays"] = 1 },
        ClubNeeds.Promotion => new() { ["promotion"] = 4, ["title"] = 2, ["above"] = 2 },
        ClubNeeds.Honours => new() { ["title"] = 4, ["cups"] = 2, ["continental"] = 3 },
        ClubNeeds.Build => new() { ["above"] = 4, ["stays"] = 2, ["promotion"] = 1 },
        ClubNeeds.Country => new() { ["international"] = 3, ["title"] = 2, ["cups"] = 1 },
        _ => new() { ["stays"] = 3, ["above"] = 2, ["title"] = 1 },
    };

    /// <summary>
    /// What you are known for, against what the club wants: the labels it looks for, each worth what
    /// the football it was earned in is worth to a club of <paramref name="size"/>, and the ones it
    /// holds against you, which count wherever they happened.
    /// </summary>
    /// <returns>The points, the read, and its tone: never "good" on labels earned only in a smaller football.</returns>
    internal static (int Points, string Read, string Tone) KnownFor(string need, IReadOnlyList<ManagerLabel> labels, int size)
    {
        var wanted = WantedLabels(need);
        var patient = need is ClubNeeds.Build or ClubNeeds.Steady;
        var points = 0.0;
        var good = new List<string>();
        var small = new List<string>();
        var bad = new List<string>();
        foreach (var l in labels)
        {
            if (wanted.TryGetValue(l.Key, out var p))
            {
                var worth = WorthAt(l.Size, size);
                points += p * worth;
                (worth >= 0.5 ? good : small).Add(l.Title.ToLowerInvariant());
            }
            else if (l.Tone == "bad")
            {
                points -= l.Key switch
                {
                    "walked" or "moves" => patient ? 3 : 1,
                    "short" => 3,
                    _ => 4,
                };
                bad.Add(l.Title.ToLowerInvariant());
            }
        }
        var what = NeedWords(need).Title.ToLowerInvariant();
        var read = good.Count > 0 && bad.Count > 0 ? $"Known for what they want ({string.Join(", ", good)}), but also {string.Join(", ", bad)}"
                 : good.Count > 0 ? $"Known for what they want: {string.Join(", ", good)}"
                 : small.Count > 0 && bad.Count > 0 ? $"Known for what they want ({string.Join(", ", small)}) only in a smaller football than theirs, and held against you: {string.Join(", ", bad)}"
                 : small.Count > 0 ? $"Known for what they want ({string.Join(", ", small)}), but in a smaller football than theirs"
                 : bad.Count > 0 ? $"Nothing they want you known for, and held against you: {string.Join(", ", bad)}"
                 : $"Not known for what they want ({what})";
        if (good.Count > 0 && small.Count > 0) read += $" (and {string.Join(", ", small)}, but in a smaller football)";
        var total = Math.Clamp((int)Math.Round(points), -8, 8);
        var tone = Tone(total, 1);
        return (total, read, tone == "good" && good.Count == 0 ? "even" : tone);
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
                if (BarOn(v, j.Best, d.AddDays(DecideDays)) <= j.Score)
                    return ("close", $"A close call against you today. Apply on {d.ToString("d MMMM", CultureInfo.InvariantCulture)} or later, "
                                     + "when they are running out of time, and it leans your way — or win your next few games.", d);
            return ("close", "A close call against you: a run of wins would tip it.", null);
        }
        return ("no", margin >= -10
            ? "Not yet: they can find somebody better. A strong run, a trophy or a bigger job first would change that."
            : "Not yet: you are well short of what they want.", null);
    }
}
