using System.Text.Json;
using System.Text.Json.Nodes;

namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// The confederations and FIFA of one folder (data/structures/confederations), a folder each:
/// <c>uefa/body.json</c> holds the body itself and the order of its competitions, and every
/// competition has a file of its own named by its id (<c>uefa/ucl.json</c>), so a reference such
/// as <c>uefa/ucl</c> reads as the path of the file it means (docs/continental-places.md §6).
/// Loaded, a body is one <see cref="BodyStructure"/> as before; only the files are split.
/// </summary>
public sealed class BodyStore(string dir)
{
    /// <summary>The file in a body's folder that holds the body itself.</summary>
    public const string BodyFile = "body.json";

    public string Dir { get; } = dir;

    /// <summary>Every body of the folder, each with the path of its own folder.</summary>
    public List<(string Path, BodyStructure Structure)> LoadAll()
    {
        if (!Directory.Exists(Dir)) return [];
        return Directory.GetDirectories(Dir).Order()
            .Where(d => File.Exists(Path.Combine(d, BodyFile)))
            .Select(d => (d, Load(d)))
            .ToList();
    }

    /// <summary>
    /// The same, parsed once and shared until a file in the folder changes (StructureCache). The
    /// bodies handed back are shared, so a reader must not change them.
    /// </summary>
    public List<(string Path, BodyStructure Structure)> LoadAllShared() =>
        StructureCache.Of(Dir, "bodies", LoadAll);

    /// <summary>A body from its folder: body.json, then each competition it lists, in that order.</summary>
    public static BodyStructure Load(string folder)
    {
        var bodyPath = Path.Combine(folder, BodyFile);
        var node = JsonNode.Parse(File.ReadAllText(bodyPath), documentOptions: Reading) as JsonObject
                   ?? throw new InvalidDataException($"{bodyPath} is not an object");
        var ids = (node["competitions"] as JsonArray ?? []).Select(x => x?.GetValue<string>() ?? "").ToList();
        node.Remove("competitions");
        var body = node.Deserialize<BodyStructure>(StructureFormats.Json)
                   ?? throw new InvalidDataException($"{bodyPath} is empty");
        foreach (var id in ids)
        {
            var path = Path.Combine(folder, id + ".json");
            if (!File.Exists(path)) throw new InvalidDataException($"{bodyPath} lists '{id}', but there is no {id}.json beside it");
            body.Competitions.Add(JsonSerializer.Deserialize<CompetitionDef>(File.ReadAllText(path), StructureFormats.Json)
                                  ?? throw new InvalidDataException($"{path} is empty"));
        }
        return body;
    }

    /// <summary>
    /// Competition files in a body's folder that its body.json does not list: they are not loaded,
    /// so whatever they say is not played. The check reports them rather than leaving them silent.
    /// </summary>
    public static List<string> Unlisted(string folder, BodyStructure body)
    {
        if (!Directory.Exists(folder)) return [];
        var listed = body.Competitions.Select(c => c.Id + ".json").Append(BodyFile).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Directory.GetFiles(folder, "*.json").Select(Path.GetFileName).OfType<string>()
            .Where(f => !listed.Contains(f)).Order().ToList();
    }

    /// <summary>
    /// Writes a body into its folder: body.json and a file per competition. Only the files whose
    /// content changed are written, each through a temporary copy so a failed write never leaves
    /// half a file, and the files of competitions the body no longer has are removed.
    /// </summary>
    public static void Save(string folder, BodyStructure structure)
    {
        var ids = structure.Competitions.Select(c => c.Id).ToList();
        foreach (var id in ids)
        {
            if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains('.')
                || string.Equals(id + ".json", BodyFile, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"'{id}' can't be a competition id: it names the competition's file");
        }
        if (ids.GroupBy(i => i, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new ArgumentException($"two competitions are called '{twice.Key}'");

        Directory.CreateDirectory(folder);
        // the competitions the folder had before this save: only their files are ours to remove,
        // so a file someone put there by hand is left for the check to report
        var before = ListedIn(folder);
        var node = JsonSerializer.SerializeToNode(structure, StructureFormats.Json)!.AsObject();
        node["competitions"] = new JsonArray(ids.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());
        Write(Path.Combine(folder, BodyFile), node.ToJsonString(StructureFormats.Json));
        foreach (var c in structure.Competitions)
            Write(Path.Combine(folder, c.Id + ".json"), JsonSerializer.Serialize(c, StructureFormats.Json));
        foreach (var gone in before.Except(ids, StringComparer.OrdinalIgnoreCase))
            File.Delete(Path.Combine(folder, gone + ".json"));
    }

    /// <summary>The competition ids a folder's body.json lists; none when there is no body.json yet.</summary>
    static List<string> ListedIn(string folder)
    {
        var path = Path.Combine(folder, BodyFile);
        if (!File.Exists(path)) return [];
        var node = JsonNode.Parse(File.ReadAllText(path), documentOptions: Reading);
        return (node?["competitions"] as JsonArray ?? []).Select(x => x?.GetValue<string>() ?? "")
            .Where(i => i.Length > 0).ToList();
    }

    /// <summary>The same leniency the structure files are read with everywhere (comments, trailing commas).</summary>
    static readonly JsonDocumentOptions Reading = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    static void Write(string path, string json)
    {
        var text = json + "\n";
        if (File.Exists(path) && File.ReadAllText(path) == text) return;
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, true);
    }
}
