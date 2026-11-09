using System.Text.Json;

namespace FootballLifeModing.Domain.Structures;

/// <summary>The confederation and FIFA files of one folder (data/structures/confederations).</summary>
public sealed class BodyStore(string dir)
{
    public string Dir { get; } = dir;

    public List<(string Path, BodyStructure Structure)> LoadAll()
    {
        if (!Directory.Exists(Dir)) return [];
        return Directory.GetFiles(Dir, "*.json").Order()
            .Select(p => (p, Load(p)))
            .ToList();
    }

    /// <summary>
    /// The same, parsed once and shared until a file in the folder changes (StructureCache). The
    /// bodies handed back are shared, so a reader must not change them.
    /// </summary>
    public List<(string Path, BodyStructure Structure)> LoadAllShared() =>
        StructureCache.Of(Dir, "bodies", LoadAll);

    public static BodyStructure Load(string path) =>
        JsonSerializer.Deserialize<BodyStructure>(File.ReadAllText(path), StructureFormats.Json)
        ?? throw new InvalidDataException($"{path} is empty");

    /// <summary>Writes the file through a temporary copy, so a failed write never leaves half a file.</summary>
    public static void Save(string path, BodyStructure structure)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(structure, StructureFormats.Json) + "\n");
        File.Move(tmp, path, true);
    }
}
