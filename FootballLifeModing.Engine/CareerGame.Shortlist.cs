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
// Applying brings an interview (CareerGame.Interview).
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

    /// <summary>A day's shortlists, one per job: a club whose job opens again the same day, at another size or need, draws a new one.</summary>
    Dictionary<(long Club, string Opened, double Size, string Need, int Day), List<Rival>>? _rivals;

    /// <summary>
    /// The three other names a board would put on its list, strongest first. Read off the country's
    /// football today: its clubs, their tables, and the managers who have changed this year.
    /// </summary>
    internal List<Rival> RivalsFor(Row c, VacancyRow v, string need)
    {
        _rivals ??= [];
        var key = (v.ClubId, v.Opened, v.Reputation, need, c.Date.DayNumber);
        if (_rivals.TryGetValue(key, out var kept)) return kept;
        var size = (int)v.Reputation;
        var (nation, _, country) = NationOfClub(v.ClubId);
        var rivals = new List<Rival>();
        // the other names pay for a step up as you do (CareerGame.JobCase.StepPenalty)
        int Leap(int from) => -StepPenalty(size - from);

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
}
