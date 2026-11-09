namespace FootballLifeModing.Domain.Schema;

/// <summary>
/// Abilities for a real player whose ratings aren't published anywhere: shaped by his position
/// (a centre-back's best abilities are defending and heading, a winger's speed and dribbling)
/// and set so his level (<see cref="PlayerLevel"/>) comes out at the given target, usually his
/// league's average. The noise is seeded by the player, so the same player always gets the same
/// numbers. Players made this way are marked ratings_estimated.
/// </summary>
public static class PlayerEstimate
{
    // offsets for the 20 outfield abilities, in Schemas.Abilities order:
    // OffAw BallCtl Drib Tight LowP Lofted Fin Head PlaceK Curl Speed Accel KickP Jump Phys Bal Stam DefAw BallWin Aggr
    static readonly Dictionary<string, int[]> Profiles = new()
    {
        ["CB"] = [-15, -6, -12, -8, -2, 0, -18, 6, -10, -10, -2, -4, 0, 6, 8, -4, 2, 10, 10, 6],
        ["LB"] = [-8, 0, 0, -2, 2, 2, -14, -4, -6, 0, 6, 6, -2, -2, 0, 2, 8, 5, 5, 2],
        ["RB"] = [-8, 0, 0, -2, 2, 2, -14, -4, -6, 0, 6, 6, -2, -2, 0, 2, 8, 5, 5, 2],
        ["DMF"] = [-8, 2, -4, 2, 6, 4, -10, 0, -4, -2, -4, -4, 2, 0, 6, 0, 6, 6, 8, 6],
        ["CMF"] = [0, 5, 2, 5, 8, 6, -4, -4, 0, 2, -2, 0, 2, -4, 0, 2, 8, 0, 2, 0],
        ["LMF"] = [2, 4, 6, 4, 4, 6, -4, -8, 0, 6, 8, 8, 0, -6, -4, 4, 6, -8, -8, -4],
        ["RMF"] = [2, 4, 6, 4, 4, 6, -4, -8, 0, 6, 8, 8, 0, -6, -4, 4, 6, -8, -8, -4],
        ["AMF"] = [6, 8, 8, 8, 8, 4, 2, -8, 2, 6, 2, 4, 2, -8, -6, 6, 0, -12, -12, -6],
        ["LWF"] = [6, 6, 10, 6, 0, 0, 2, -8, -2, 4, 10, 10, 0, -6, -6, 6, 2, -15, -15, -6],
        ["RWF"] = [6, 6, 10, 6, 0, 0, 2, -8, -2, 4, 10, 10, 0, -6, -6, 6, 2, -15, -15, -6],
        ["SS"] = [8, 6, 6, 6, 2, -2, 6, -4, 0, 2, 6, 6, 4, -4, -2, 4, 0, -15, -15, -4],
        ["CF"] = [10, 2, 0, 2, -6, -8, 10, 6, -4, -4, 4, 4, 8, 4, 6, -2, -2, -18, -18, 0],
    };

    /// <summary>The level an unrated club's players get when its league has no rated players to go by.</summary>
    public static int DefaultLevel(int level) => level switch { 1 => 70, 2 => 64, 3 => 60, 4 => 57, _ => 54 };

    /// <summary>Ability values by column (Schemas.ColumnOf of each ability) for a player of this position and target level.</summary>
    public static Dictionary<string, long> Abilities(string position, int level, int age, string seed)
    {
        var rng = new Random(StableHash(seed));
        // young players haven't reached their level yet; old ones have slipped a little
        var target = level + (age < 21 ? -4 : age > 33 ? -2 : 0);
        var result = new Dictionary<string, long>();
        var outfield = Schemas.OutfieldAbilities.Select(Schemas.ColumnOf).ToArray();
        var gk = Schemas.Abilities.Skip(20).Select(Schemas.ColumnOf).ToArray();

        if (position == "GK")
        {
            foreach (var c in outfield) result[c] = Clamp(target - 22 + rng.Next(-4, 5));
            // a keeper's level is his goalkeeping mean less PlayerLevel.KeeperOffset
            foreach (var c in gk) result[c] = Clamp(target + PlayerLevel.KeeperOffset + rng.Next(-3, 4));
            return result;
        }

        var offsets = Profiles.GetValueOrDefault(position) ?? Profiles["CMF"];
        // the level is the mean of the ten best: centre the ten biggest offsets on the target
        var shift = offsets.OrderDescending().Take(PlayerLevel.BestOutfield).Average();
        for (var i = 0; i < outfield.Length; i++)
            result[outfield[i]] = Clamp((int)Math.Round(target + offsets[i] - shift) + rng.Next(-3, 4));
        foreach (var c in gk) result[c] = Clamp(40 + rng.Next(0, 4));
        return result;
    }

    /// <summary>A typical build for the position when the source gives none.</summary>
    public static (int Height, int Weight) Build(string position, int? height) =>
        height is { } h ? (h, Math.Clamp(h - 105, 55, 100)) : position switch
        {
            "GK" => (189, 83),
            "CB" => (186, 80),
            "CF" => (182, 77),
            _ => (178, 73),
        };

    static long Clamp(int v) => Math.Clamp(v, 40, 99);

    /// <summary>The same number for the same text in every run (string.GetHashCode isn't).</summary>
    static int StableHash(string s)
    {
        unchecked
        {
            var h = 2166136261;
            foreach (var ch in s) h = (h ^ ch) * 16777619;
            return (int)h;
        }
    }
}
