using System.Text.Json;
using SharpCompress.Archives.Zip;

namespace FootballLifeModing.Import;

/// <summary>
/// One part of a NewLife release (a continent, or the free agents): clubs.csv, players.csv and
/// newlife.json, either unpacked in a folder or inside the part's zip. The zips use LZMA, which
/// .NET's own ZipArchive can't read, so they go through SharpCompress.
/// </summary>
public sealed class NewLifePart
{
    public required string Name { get; init; }
    public required string Origin { get; init; }
    public string? Version { get; init; }
    readonly Func<string, Stream> _open;

    NewLifePart(Func<string, Stream> open) => _open = open;

    public Stream Open(string file) => _open(file);

    public static NewLifePart FromFolder(string dir) => Describe(new NewLifePart(f => File.OpenRead(Path.Combine(dir, f)))
    {
        Name = Path.GetFileName(dir), Origin = dir,
    });

    public static NewLifePart FromZip(string zip) => Describe(new NewLifePart(f =>
    {
        // the archive is read whole into memory per file: the biggest file (free agents) is 70 MB
        using var archive = ZipArchive.OpenArchive(zip);
        var entry = archive.Entries.FirstOrDefault(e => e.Key == f) ?? throw new FileNotFoundException($"{f} is not in {zip}");
        var ms = new MemoryStream();
        using (var s = entry.OpenEntryStream()) s.CopyTo(ms);
        ms.Position = 0;
        return ms;
    })
    {
        Name = Path.GetFileNameWithoutExtension(zip), Origin = zip,
    });

    static NewLifePart Describe(NewLifePart p)
    {
        try
        {
            using var s = p.Open("newlife.json");
            using var doc = JsonDocument.Parse(s);
            var root = doc.RootElement;
            var name = root.TryGetProperty("part", out var part) && part.TryGetProperty("name", out var n) ? n.GetString() : null;
            var version = root.TryGetProperty("version", out var v) ? v.GetString() : null;
            return new NewLifePart(p._open) { Name = name ?? p.Name, Origin = p.Origin, Version = version };
        }
        catch (FileNotFoundException)
        {
            return p;
        }
    }

    /// <summary>
    /// The parts under a folder: the folder itself if it is a part, else its sub-folders that are
    /// parts, plus the zips whose part isn't already there unpacked.
    /// </summary>
    public static List<NewLifePart> Find(string path)
    {
        if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return [FromZip(path)];
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"{path} doesn't exist");
        if (IsPart(path)) return [FromFolder(path)];

        var parts = Directory.GetDirectories(path).Where(IsPart).Order().Select(FromFolder).ToList();
        var unpacked = parts.Select(p => Path.GetFileName(p.Origin)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        parts.AddRange(Directory.GetFiles(path, "*.zip").Order()
            .Where(z => !unpacked.Contains(Path.GetFileNameWithoutExtension(z)))
            .Select(FromZip));
        if (parts.Count == 0) throw new InvalidDataException($"no NewLife parts (clubs.csv + players.csv, or their zips) in {path}");
        return parts;
    }

    static bool IsPart(string dir) => File.Exists(Path.Combine(dir, "clubs.csv")) && File.Exists(Path.Combine(dir, "players.csv"));
}
