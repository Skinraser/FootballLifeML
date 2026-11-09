using System.Text.Json;

namespace FootballLifeModing.Domain.Structures;

/// <summary>The country structure files of one folder (data/structures).</summary>
public sealed class StructureStore(string dir)
{
    public string Dir { get; } = dir;

    public List<(string Path, CountryStructure Structure)> LoadAll()
    {
        if (!Directory.Exists(Dir)) return [];
        return Directory.GetFiles(Dir, "*.json").Order()
            .Where(p => !NotACountry.Contains(Path.GetFileName(p)))
            .Select(p => (p, Load(p)))
            .ToList();
    }

    /// <summary>
    /// The same, parsed once and shared until a file in the folder changes (StructureCache). It is
    /// what every screen that only reads the world should use: a request builds its own game and
    /// would otherwise parse the whole world's structures again. The structures handed back are
    /// shared, so nothing may change them — anything editing one loads it with <see cref="Load"/>
    /// or <see cref="LoadAll"/>.
    /// </summary>
    public List<(string Path, CountryStructure Structure)> LoadAllShared() =>
        StructureCache.Of(Dir, "countries", LoadAll);

    /// <summary>Files of the same folder that describe the world rather than one country.</summary>
    static readonly HashSet<string> NotACountry = new(StringComparer.OrdinalIgnoreCase) { "calendar.json" };

    public static CountryStructure Load(string path) =>
        JsonSerializer.Deserialize<CountryStructure>(File.ReadAllText(path), StructureFormats.Json)
        ?? throw new InvalidDataException($"{path} is empty");

    /// <summary>Writes the file through a temporary copy, so a failed write never leaves half a file.</summary>
    public static void Save(string path, CountryStructure structure)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(structure, StructureFormats.Json) + "\n");
        File.Move(tmp, path, true);
    }

    public string PathFor(CountryStructure structure)
    {
        var slug = new string(structure.Name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return Path.Combine(Dir, (slug.Length > 0 ? slug : $"country-{structure.Country}") + ".json");
    }

    /// <summary>The structure league that takes the clubs of a source league name in a country, if any.</summary>
    public static Dictionary<(int Country, string Source), string> SourceIndex(IEnumerable<CountryStructure> structures)
    {
        var index = new Dictionary<(int, string), string>();
        foreach (var s in structures)
        foreach (var l in s.Leagues)
        foreach (var src in l.Source)
            index[(s.Country, src)] = l.Id;
        return index;
    }
}
