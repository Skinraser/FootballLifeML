using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FootballLifeModing.Domain.Model;

/// <summary>A club's team as the reserve rule sees it: which team is directly above it (null for a first team).</summary>
public sealed record ClubTeam(long Id, string Name, long? ParentId);

/// <summary>A lower team that breaks the reserve rule, and why.</summary>
public sealed record ReserveBreach(long LowerId, string Message)
{
    public override string ToString() => Message;
}

/// <summary>
/// A club's reserve sides ("-2", "B", "II", U23, "Jong …") are linked to the team directly above
/// them (club.parent_club_id), so Rodina-3 → Rodina-2 → Rodina. The rule: a lower team never
/// plays at the same level as a team above it, or higher. Promotion that would break it doesn't
/// happen, and an upper team relegated onto its lower team's level pushes the lower team down.
/// </summary>
public static partial class ReserveTeams
{
    // ---- who may play where (docs/b-team-plan.md, part 2): one rule for every country ----

    /// <summary>A man younger than this on the season's 1 January moves freely between a club's sides and may be picked for any of them.</summary>
    public const int AgeLimit = 23;

    /// <summary>The most men at or over <see cref="AgeLimit"/> a lower side may field in one match.</summary>
    public const int OverAgeMen = 3;

    /// <summary>A man who started for a side above, or played more than this many minutes for it, sits out the lower side's match of the same round.</summary>
    public const int SameRoundMinutes = 45;

    /// <summary>How many days back "the same round" reaches: a weekend, Friday to Sunday.</summary>
    public const int SameRoundDays = 2;

    /// <summary>
    /// The day the age rule is read on: the 1 January inside the season a day belongs to (a
    /// July-to-June season's January is the next one; a day from January to June is in it already).
    /// </summary>
    public static DateOnly AgeDay(DateOnly day) => new(day.Month >= 7 ? day.Year + 1 : day.Year, 1, 1);

    /// <summary>Whether a man of this age on <see cref="AgeDay"/> is under the limit.</summary>
    public static bool UnderLimit(int ageOnAgeDay) => ageOnAgeDay < AgeLimit;

    /// <summary>Whether a match line keeps a man out of a lower side's match in the same round: he started, or played more than 45 minutes.</summary>
    public static bool SitsOut(bool started, int minutes) => started || minutes > SameRoundMinutes;

    /// <summary>
    /// The names the team directly above a reserve side might have, most likely first:
    /// "Rodina-3 Moscow" → "Rodina-2 Moscow", "Rodina Moscow"; "Sheriff Tiraspol 2" → "Sheriff Tiraspol";
    /// "Jong Almere City FC" → "Almere City FC". Empty for a name that doesn't look like a reserve side.
    /// </summary>
    public static List<string> ParentNames(string name)
    {
        var result = new List<string>();
        void Add(string s)
        {
            s = Spaces().Replace(s, " ").Trim();
            if (s.Length > 0 && s != name && !result.Contains(s)) result.Add(s);
        }

        // "Spartak-2 Moscow", "Orenburg-2", "Rodina-3 Moscow", "Chayka-M"
        var hyphen = HyphenTeam().Match(name);
        if (hyphen.Success)
        {
            if (int.TryParse(hyphen.Groups[1].Value, out var n) && n > 2) Add(name.Remove(hyphen.Index, hyphen.Length).Insert(hyphen.Index, $"-{n - 1}"));
            Add(name.Remove(hyphen.Index, hyphen.Length));
        }
        // "Sheriff Tiraspol 2", "Bayern München II", "Barcelona B", "Ajax U21", "Werder Bremen Amateure"
        var suffix = SuffixTeam().Match(name);
        if (suffix.Success)
        {
            if (suffix.Groups[1].Value is "3" or "III") Add(name[..suffix.Index] + (suffix.Groups[1].Value == "3" ? " 2" : " II"));
            Add(name[..suffix.Index]);
        }
        // "Jong Ajax"
        if (name.StartsWith("Jong ", StringComparison.Ordinal)) Add(name[5..]);
        return result;
    }

    /// <summary>A name compared loosely: no accents, case, punctuation or "FC"-like club prefixes.</summary>
    public static string Key(string name)
    {
        var plain = new StringBuilder();
        foreach (var ch in name.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                plain.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        return string.Join(' ', plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !ClubWords.Contains(w)));
    }

    static readonly HashSet<string> ClubWords = ["fc", "cf", "fk", "sc", "ac", "afc", "pfc", "cd", "sk", "nk", "ks", "cs", "csf", "fcm", "sv", "club"];

    /// <summary>How far down a team is: 0 for a first team, 1 for its reserve side, 2 for the side below that.</summary>
    public static int Depth(long id, IReadOnlyDictionary<long, long?> parentOf)
    {
        var depth = 0;
        for (var at = parentOf.GetValueOrDefault(id); at is { } p && depth < 10; at = parentOf.GetValueOrDefault(p)) depth++;
        return depth;
    }

    /// <summary>The club's first team: the top of the chain of upper teams.</summary>
    public static long Root(long id, IReadOnlyDictionary<long, long?> parentOf)
    {
        var at = id;
        for (var i = 0; i < 10 && parentOf.GetValueOrDefault(at) is { } p; i++) at = p;
        return at;
    }

    /// <summary>Whether making <paramref name="parentId"/> the team above <paramref name="id"/> would close a loop.</summary>
    public static bool MakesLoop(long id, long? parentId, IReadOnlyDictionary<long, long?> parentOf)
    {
        for (var at = parentId; at is { } p; at = parentOf.GetValueOrDefault(p))
            if (p == id) return true;
        return false;
    }

    /// <summary>
    /// Teams of one club that break the rule, given each team's level (1 = top): a lower team at
    /// the same level as a team above it, or higher. <paramref name="parentOf"/> holds every
    /// club's link, so a chain through a team that isn't in <paramref name="teams"/> still counts.
    /// </summary>
    public static List<ReserveBreach> Breaches(IReadOnlyCollection<(ClubTeam Team, int Level)> teams, IReadOnlyDictionary<long, long?> parentOf)
    {
        var result = new List<ReserveBreach>();
        foreach (var family in teams.GroupBy(t => Root(t.Team.Id, parentOf)).Where(g => g.Count() > 1))
        {
            var ordered = family.OrderBy(t => Depth(t.Team.Id, parentOf)).ToList();
            for (var i = 0; i < ordered.Count; i++)
                for (var j = i + 1; j < ordered.Count; j++)
                {
                    var (upper, lower) = (ordered[i], ordered[j]);
                    if (Depth(lower.Team.Id, parentOf) == Depth(upper.Team.Id, parentOf)) continue;
                    if (lower.Level == upper.Level) result.Add(new(lower.Team.Id, $"{lower.Team.Name} plays at the same level as {upper.Team.Name}, a team above it of the same club"));
                    else if (lower.Level < upper.Level) result.Add(new(lower.Team.Id, $"{lower.Team.Name} plays above {upper.Team.Name}, a team above it of the same club"));
                }
        }
        return result;
    }

    /// <summary>
    /// Next season's levels with the rule applied: going from the top team down, each lower team
    /// ends at least one level below every team above it. That blocks a promotion into an upper
    /// team's level and sends a lower team down when its upper team is relegated onto it.
    /// Returns only the teams whose level changed. (Who takes a blocked promotion place is the
    /// season's business, not this.)
    /// </summary>
    public static Dictionary<long, int> Settle(IReadOnlyDictionary<long, int> levels, IReadOnlyDictionary<long, long?> parentOf, int lowestLevel)
    {
        var settled = new Dictionary<long, int>(levels);
        var changed = new Dictionary<long, int>();
        foreach (var id in levels.Keys.OrderBy(id => Depth(id, parentOf)))
        {
            var floor = 0;
            for (var at = parentOf.GetValueOrDefault(id); at is { } p; at = parentOf.GetValueOrDefault(p))
                if (settled.TryGetValue(p, out var upperLevel)) floor = Math.Max(floor, upperLevel + 1);
            if (settled[id] >= floor) continue;
            settled[id] = Math.Min(floor, lowestLevel + 1);
            changed[id] = settled[id];
        }
        return changed;
    }

    [GeneratedRegex(@"-(\d|M)(?=\b|$)")]
    private static partial Regex HyphenTeam();

    [GeneratedRegex(@"\s+(2|3|II|III|B|U19|U20|U21|U23|Res\.?|Reserves|Amateure)$")]
    private static partial Regex SuffixTeam();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
