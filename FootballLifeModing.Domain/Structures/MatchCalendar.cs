using System.Text.Json;

namespace FootballLifeModing.Domain.Structures;

// The FIFA International Match Calendar: the dates the world's players belong to their countries
// rather than their clubs (data/structures/calendar.json, docs/national-teams.md). Club football
// stops for a window, so the leagues, the cups and the European nights are all laid out around
// these days — the same way cup rounds are kept off the days the leagues play.
//
// A final tournament is a different thing: it falls in its own confederation's close season, and
// blocking it worldwide would be wrong, so the tournaments are carried here as data and keep
// nobody off the pitch yet.

public sealed class MatchCalendar
{
    public string Reference { get; set; } = "";
    /// <summary>The international windows, in order. Club football is not played on these days.</summary>
    public List<MatchWindow> Windows { get; set; } = [];
    /// <summary>The final tournaments the calendar reserves room for, each in one confederation.</summary>
    public List<MatchTournament> Tournaments { get; set; } = [];
    public List<string> Verify { get; set; } = [];

    /// <summary>Every day of every window, as ISO dates, for the schedulers to keep clear.</summary>
    public HashSet<string> ClosedDays()
    {
        var days = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in Windows)
        {
            if (!DateOnly.TryParse(w.From, out var from) || !DateOnly.TryParse(w.To, out var to) || to < from) continue;
            for (var d = from; d <= to; d = d.AddDays(1)) days.Add(d.ToString("yyyy-MM-dd"));
        }
        return days;
    }

    /// <summary>How far either side of a day to look for one the players are not away on.</summary>
    const int Search = 28;

    /// <summary>
    /// A match day the players are there for. A day outside an international window is left
    /// exactly as it is; one inside goes to the nearest day outside it, keeping its own day of the
    /// week where it can, so a weekend final stays a weekend final. A day with nowhere to go comes
    /// back unchanged — better played on the wrong day than not played at all.
    /// </summary>
    /// <remarks>
    /// One day at a time, and on purpose: a caller that knows a two-legged tie as a pair moves the
    /// pair itself, which is the only place the other leg can be kept clear of.
    /// </remarks>
    public static DateOnly NotInAWindow(DateOnly day, IReadOnlySet<string>? closed)
    {
        if (closed == null || !Shut(day)) return day;
        // the same day of the week first, a week either way at a time
        for (var weeks = 1; weeks * 7 <= Search; weeks++)
            foreach (var d in new[] { day.AddDays(weeks * 7), day.AddDays(-weeks * 7) })
                if (!Shut(d)) return d;
        for (var step = 1; step <= Search; step++)
            foreach (var d in new[] { day.AddDays(step), day.AddDays(-step) })
                if (!Shut(d)) return d;
        return day;

        bool Shut(DateOnly d) => closed.Contains(d.ToString("yyyy-MM-dd"));
    }

    public static MatchCalendar Load(string path) =>
        JsonSerializer.Deserialize<MatchCalendar>(File.ReadAllText(path), StructureFormats.Json)
        ?? throw new InvalidDataException($"{path} is empty");

    /// <summary>The calendar of a structures folder, or an empty one where the folder has no file.</summary>
    public static MatchCalendar In(string? structuresDir)
    {
        if (structuresDir == null) return new MatchCalendar();
        var path = Path.Combine(structuresDir, "calendar.json");
        return File.Exists(path) ? Load(path) : new MatchCalendar();
    }
}

/// <summary>One international window: the days it runs over and how many matches a team may play.</summary>
public sealed class MatchWindow
{
    public string Id { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public int Matches { get; set; }
    public string? Note { get; set; }
}

public sealed class MatchTournament
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The body it belongs to ("uefa", "caf", …), or null for a FIFA competition.</summary>
    public string? Confederation { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string? Verify { get; set; }
}
