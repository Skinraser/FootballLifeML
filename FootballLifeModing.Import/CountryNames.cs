using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using Dapper;

namespace FootballLifeModing.Import;

/// <summary>A country's name, FIFA code and confederation (an index of <see cref="Schemas.Confederations"/>).</summary>
public sealed record NationName(int GameId, string Name, string? Code, int Confederation);

/// <summary>
/// Names for FL26 Country.bin ids. A few are known without any file (Mod Studio's
/// tools/realcal.py FLAG table); the rest come from data/nations.csv, which you check and edit,
/// or from the game's own Country.bin.
/// </summary>
public static class CountryNames
{
    public const string Origin = "nations file";

    public static Dictionary<int, string> Known() => new()
    {
        [191] = "Albania", [194] = "Austria", [197] = "Belgium", [198] = "Bosnia and Herzegovina", [199] = "Bulgaria",
        [200] = "Croatia", [201] = "Cyprus", [202] = "Czechia", [204] = "England", [210] = "Germany", [211] = "Greece",
        [212] = "Hungary", [215] = "Italy", [221] = "North Macedonia", [224] = "Netherlands", [226] = "Norway",
        [227] = "Poland", [228] = "Portugal", [229] = "Romania", [234] = "Slovakia", [235] = "Slovenia",
        [236] = "Spain", [237] = "Sweden", [238] = "Switzerland", [239] = "Ukraine", [303] = "Serbia",
        [304] = "Montenegro",
    };

    /// <summary>The rows of a nations file (fl26_id,name,code,confederation,…) that have a name.</summary>
    public static List<NationName> Load(string csv)
    {
        using var s = File.OpenRead(csv);
        return Csv.Read(s)
            .Where(r => r.GetValueOrDefault("name", "").Trim().Length > 0)
            .Select(r => new NationName(
                int.Parse(r["fl26_id"]),
                r["name"].Trim(),
                r.GetValueOrDefault("code") is { Length: > 0 } code ? code.Trim() : null,
                Math.Max(0, Array.IndexOf(Schemas.Confederations, r.GetValueOrDefault("confederation", "").Trim()))))
            .ToList();
    }

    /// <summary>
    /// Writes names, codes and confederations onto the nations of a database, as logged edits
    /// (so each can be undone in Changes). Returns how many nations changed.
    /// </summary>
    public static int Apply(WorldDb db, IEnumerable<NationName> names)
    {
        var ids = db.Connection.Query<(long Id, long GameId)>("SELECT id, game_id FROM nation").ToDictionary(n => n.GameId, n => n.Id);
        var changed = 0;
        foreach (var n in names)
        {
            if (!ids.TryGetValue(n.GameId, out var id)) continue;
            var before = db.Row(Schemas.Nation, id);
            var changes = new Dictionary<string, object?> { ["name"] = n.Name, ["code"] = n.Code, ["confederation"] = (long)n.Confederation };
            if (changes.All(c => Equals(before[c.Key], c.Value))) continue;
            db.Update(Schemas.Nation, id, changes, Origin);
            db.Connection.Execute("DELETE FROM import_issue WHERE kind = 'nation_unnamed' AND entity_id = @id", new { id });
            changed++;
        }
        return changed;
    }
}
