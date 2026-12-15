using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// A job is a contest, not a pass mark (docs/manager-market.md, docs/manager-standing.md).
//
// A board hires the best of the managers it could get. So every open job has a shortlist: you, if
// you applied, and the best three of the real men in its contest (CareerGame.Contest) — managers of
// the world out of work or doing better than their jobs a step below, each read the way you are —
// with the club's own assistant where fewer would come. The best of them is the bar; the longer
// the job stays open, the more the board settles, as it always did.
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
    /// The other names on a board's list, strongest first: the first three men of its contest
    /// (CareerGame.Contest), each a real manager with his own record, and the club's own assistant
    /// where fewer than three better men would come.
    /// </summary>
    internal List<Rival> RivalsFor(Row c, VacancyRow v, string need)
    {
        _rivals ??= [];
        var key = (v.ClubId, v.Opened, v.Reputation, need, c.Date.DayNumber);
        if (_rivals.TryGetValue(key, out var kept)) return kept;
        var size = (int)v.Reputation;
        var (nation, _, country) = NationOfClub(v.ClubId);
        var where = country.Length == 0 ? "there" : $"in {InSentenceCountry(country)}";
        var rivals = CandidatesFor(v with { Need = need }, c.Date, need).Take(3).Select(x =>
        {
            var line = x.Man.Status == "work" && x.Man.ClubId is { } at ? $"In charge of {ClubName(at)}"
                     : x.Man.Since is { } since ? $"Out of work since {OnDay(since).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}"
                     : "Out of work";
            var tags = x.Case.Labels.Select(l => l.Title).Take(3).ToList();
            return new Rival(x.Man.Name, line, tags, $"{FameWords[FameLevel(FameIn(x.Case.Fame, nation))]} {where}", x.Score,
                ClubId: x.Man.Status == "work" ? x.Man.ClubId : null);
        }).ToList();
        if (rivals.Count < 3)
            rivals.Add(v.Kind == "nation"
                ? new("The under-21 coach", "Knows the next generation", ["Brings through youth"], $"Known {where}", size - AssistantBelow)
                : new("Their assistant manager", "Knows the squad and the dressing room", ["Knows the club"], "Known at the club", size - AssistantBelow));
        return _rivals[key] = rivals.OrderByDescending(r => r.Score).ToList();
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
