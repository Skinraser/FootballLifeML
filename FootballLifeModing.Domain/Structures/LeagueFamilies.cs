namespace FootballLifeModing.Domain.Structures;

// Which leagues of a country are one division played side by side, and what that division is
// called. A level with more than one league is not by itself a division: the United States has
// MLS and the USL Championship at level 1 and they are two leagues, while Italy's Serie C is one
// division played in three gironi (docs/league-structures.md).

public static class LeagueFamilies
{
    /// <summary>
    /// The leagues that are played side by side as one division, the one given among them. The
    /// country's file declares them (<see cref="LeagueGroup"/>); where it declares none, the
    /// leagues whose ids are the level's with a letter added are read as one, which is the rule a
    /// movement row's target is read by too (CareerGame.Movement, GroupsOf). A league that is a
    /// division of its own comes back alone.
    /// </summary>
    public static List<LeagueStructure> Of(CountryStructure country, LeagueStructure league)
    {
        var level = country.Leagues.Where(l => l.Level == league.Level).ToList();
        if (level.Count <= 1) return [league];
        if (country.Groups.FirstOrDefault(g => g.Leagues.Contains(league.Id)) is { } declared)
            return level.Where(l => declared.Leagues.Contains(l.Id)).ToList();
        return LevelStem(league.Id) is { } stem
            ? level.Where(l => LevelStem(l.Id) == stem).ToList()
            : [league];
    }

    /// <summary>
    /// A league's id without the letter that tells it from the others of its level: "arg-3a" is
    /// "arg-3". Null where the id does not end in letters after a digit, which is how "usa-1" and
    /// "usa-2" stay two leagues instead of becoming one division.
    /// </summary>
    public static string? LevelStem(string id)
    {
        var at = id.Length;
        while (at > 0 && char.IsLetter(id[at - 1])) at--;
        return at > 0 && at < id.Length && char.IsDigit(id[at - 1]) ? id[..at] : null;
    }

    /// <summary>Words that are only there to tell one division's groups apart.</summary>
    static readonly string[] GroupWords =
        ["group", "groups", "groupe", "grupo", "gruppo", "gruppe", "grupa", "girone", "zone", "zona", "conference"];

    /// <summary>
    /// What a division played side by side is called: the part of its leagues' names they share.
    /// "Serie C Girone A" and its two neighbours are the Serie C; "National League North" and
    /// "National League South" are the National League. Empty where they share nothing worth
    /// calling a name, which leaves a screen to use each league's own.
    /// </summary>
    public static string Name(IReadOnlyList<string> names)
    {
        if (names.Count == 0) return "";
        if (names.Count == 1) return names[0];
        var shared = names[0];
        foreach (var n in names)
        {
            var take = 0;
            while (take < shared.Length && take < n.Length && shared[take] == n[take]) take++;
            shared = shared[..take];
        }
        // a prefix that stops in the middle of a word goes back to the last whole one: "Group I"
        // is a prefix of "Group II", and the division is neither
        if (shared.Length > 0 && char.IsLetterOrDigit(shared[^1])
            && names.Any(n => n.Length > shared.Length && char.IsLetterOrDigit(n[shared.Length])))
            shared = shared[..(shared.LastIndexOf(' ') + 1)];
        shared = shared.TrimEnd();
        // "Serie C Girone" loses the word that only labels the groups; "Dutch Derde Divisie"
        // keeps its, because a division is what that league is called and not how it is split
        var lastSpace = shared.LastIndexOf(' ');
        if (lastSpace > 0 && GroupWords.Contains(shared[(lastSpace + 1)..].ToLowerInvariant()))
            shared = shared[..lastSpace];
        shared = shared.TrimEnd(' ', '-', '–', '—', '·', ',', ':');
        // one word shared by names of three or more is a coincidence and not a division's name:
        // "Argentine Torneo Federal A" and "Argentine Metropolitan B Zone" are both Argentine
        if (!shared.Contains(' ') && names.All(n => n.Count(ch => ch == ' ') >= 2)) return "";
        return shared;
    }
}
