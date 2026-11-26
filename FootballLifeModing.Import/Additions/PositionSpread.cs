namespace FootballLifeModing.Import.Additions;

/// <summary>
/// A researched squad often knows only a player's group: Concacaf's rosters and most small
/// leagues' sources say defender, midfielder or forward. Such a player is written "DF", "MF" or
/// "FW", and when his club comes into the database he is given a real position. The squad's
/// players are spread so it has a normal shape: the positions a club needs and its known
/// players don't cover are filled first, a left-footed player goes left and a tall one central.
/// Each also gets the positions next to his in his group, so he can be played there too. A player
/// nothing is known about ("?") is spread last, over whatever the squad still lacks, a goalkeeper
/// included when it has fewer than two.
/// The result depends only on the squad, so the same squad always gets the same positions.
/// </summary>
public static class PositionSpread
{
    public static readonly string[] Groups = ["DF", "MF", "FW"];
    /// <summary>An outfield player whose position nothing says.</summary>
    public const string Unknown = "?";
    public static bool IsGroup(string position) => Groups.Contains(position) || position == Unknown;

    /// <summary>How many of each position a squad of about 25 is built for, by group.</summary>
    static readonly Dictionary<string, (string Position, int Target)[]> Shape = new()
    {
        ["DF"] = [("CB", 4), ("LB", 2), ("RB", 2)],
        ["MF"] = [("CMF", 3), ("DMF", 2), ("AMF", 2), ("LMF", 1), ("RMF", 1)],
        ["FW"] = [("CF", 3), ("LWF", 2), ("RWF", 2)],
    };

    /// <summary>The group a detailed position counts in (a second striker counts as a forward).</summary>
    static string? GroupOf(string position) => position switch
    {
        "CB" or "LB" or "RB" => "DF",
        "DMF" or "CMF" or "AMF" or "LMF" or "RMF" => "MF",
        "LWF" or "RWF" or "SS" or "CF" => "FW",
        _ => null,
    };

    /// <summary>The positions next to one, which a player spread to it can also play.</summary>
    public static readonly Dictionary<string, string[]> Near = new()
    {
        ["CB"] = ["DMF"], ["LB"] = ["CB", "LMF"], ["RB"] = ["CB", "RMF"],
        ["DMF"] = ["CB", "CMF"], ["CMF"] = ["DMF", "AMF"], ["AMF"] = ["CMF", "SS"],
        ["LMF"] = ["LWF", "LB"], ["RMF"] = ["RWF", "RB"],
        ["LWF"] = ["LMF", "CF"], ["RWF"] = ["RMF", "CF"], ["CF"] = ["SS"],
    };

    public sealed record Player(string Position, int? Height, string? Foot, string Name);

    /// <summary>
    /// The positions for the squad's group-only players, by their index in <paramref name="squad"/>:
    /// the main one and the ones next to it. Players with a real position are counted, not moved.
    /// </summary>
    public static Dictionary<int, (string Main, string[] Others)> Spread(IReadOnlyList<Player> squad)
    {
        var count = new Dictionary<string, int>();
        foreach (var p in squad)
            if (!IsGroup(p.Position)) count[p.Position == "SS" ? "CF" : p.Position] = count.GetValueOrDefault(p.Position == "SS" ? "CF" : p.Position) + 1;

        var result = new Dictionary<int, (string, string[])>();
        foreach (var group in Groups.Append(Unknown))
        {
            // nothing known: anything the squad lacks, two goalkeepers first among it
            var shape = group != Unknown ? Shape[group]
                : [("GK", 2), .. Shape.Values.SelectMany(x => x)];
            // the players something is known about choose first; the rest in an order that
            // depends on their names alone
            var open = squad.Select((p, i) => (P: p, I: i)).Where(x => x.P.Position == group)
                .OrderByDescending(x => (x.P.Foot is "Left" or "Right" ? 2 : 0) + (x.P.Height != null ? 1 : 0))
                .ThenBy(x => Stable(x.P.Name)).ThenBy(x => x.I)
                .ToList();
            foreach (var (p, i) in open)
            {
                var best = shape
                    .Select((s, order) => (s.Position, Score: (s.Target - count.GetValueOrDefault(s.Position)) / (double)s.Target
                                                              + Fit(p, s.Position), order))
                    .OrderByDescending(x => x.Score).ThenBy(x => x.order).First().Position;
                count[best] = count.GetValueOrDefault(best) + 1;
                result[i] = (best, Near.GetValueOrDefault(best, []));
            }
        }
        return result;
    }

    /// <summary>How well what is known of a player suits a position: a foot for its side, a height for the centre.</summary>
    static double Fit(Player p, string position)
    {
        var side = position.StartsWith('L') ? "Left" : position.StartsWith('R') ? "Right" : null;
        var fit = 0.0;
        if (side != null && p.Foot is "Left" or "Right") fit += p.Foot == side ? 0.6 : -0.6;
        if (p.Height is { } h)
        {
            var central = position is "CB" or "CF";
            if (h >= 184) fit += central ? 0.4 : -0.2;
            else if (h <= 172) fit += central ? -0.4 : 0.2;
        }
        return fit;
    }

    /// <summary>A number from a name that is the same on every run (string.GetHashCode isn't).</summary>
    static uint Stable(string s)
    {
        var h = 2166136261u;
        foreach (var c in s) h = (h ^ c) * 16777619u;
        return h;
    }

    /// <summary>The group a stored position belongs to, for counting a club's players.</summary>
    public static string? Group(string position) => GroupOf(position);
}
