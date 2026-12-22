using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Api;

/// <summary>
/// world.json, the published world's manifest: which version it is, the schema it was made with,
/// and its files. A device takes a version only if its app can open that schema.
/// </summary>
/// <param name="Version">yyyy.MM.dd.HHmm, when it was published: later versions sort after earlier ones.</param>
/// <param name="PublishedAt">The publishing machine's local time, in edit_log's format, so a device can count the edits made on it since.</param>
/// <param name="World">The database, the structures, the additions and nations.csv, in one zip.</param>
/// <param name="Badges">The crests, in their own zip, uploaded again only when they changed.</param>
/// <param name="Kits">The game's kit library as extracted into the world data (docs/kits.md), in zips of about <see cref="WorldPackage.KitPartBytes"/> each (a release file must stay under 2 GB, and the library is more than that), all carrying the whole library's content hash; uploaded again only when it changed. Worlds published before kits have none.</param>
public sealed record WorldManifest(string Version, int Schema, string PublishedAt, string? Notes, WorldAsset World, WorldAsset? Badges, IReadOnlyList<WorldAsset>? Kits = null);

/// <param name="ContentHash">For the crests: a hash of the files themselves, which says whether they changed without zipping them again.</param>
public sealed record WorldAsset(string File, string Sha256, long Size, string? ContentHash = null);

/// <summary>
/// The world as one package, from the machine where it is edited to the devices that play it
/// (docs/world-updates.md): packing it, and installing a downloaded one in place of the world a
/// device has.
/// </summary>
public static class WorldPackage
{
    public const string ManifestFile = "world.json";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>What goes with the database: the folders and file beside the structures, in the data root.</summary>
    static readonly string[] Folders = ["structures", "additions"];
    const string NationsFile = "nations.csv";
    const string Database = "world.fl26db";

    /// <summary>GitHub refuses a release file of 2 GiB or more; a kit zip past this is left out of the world rather than failing the publish.</summary>
    public const long MaxAssetBytes = 2000L * 1024 * 1024;

    /// <summary>How much kit library goes into one zip: it is cut into parts of about this size, at kit-folder boundaries.</summary>
    public const long KitPartBytes = 1024L * 1024 * 1024;

    public static string NewVersion(DateTime now) => now.ToString("yyyy.MM.dd.HHmm", CultureInfo.InvariantCulture);
    public static string EditLogTime(DateTime now) => now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>
    /// Packs the world into <paramref name="outDir"/>: its zip, the crests' zip when they differ
    /// from <paramref name="previous"/>'s, and world.json. The world has already been copied
    /// (<paramref name="databaseCopy"/>, a VACUUM INTO of the live one, stamped with the version).
    /// </summary>
    /// <param name="dataRoot">The folder holding structures, additions and nations.csv.</param>
    /// <param name="kitsDir">The extracted kit library (AppPaths.KitsDir); its zips are made only when the files changed.</param>
    /// <param name="kitPartBytes">The size of a kit zip before the next one is started (the files themselves, before zipping).</param>
    /// <param name="log">Told when something is left out.</param>
    public static WorldManifest Pack(string databaseCopy, string dataRoot, string? badgesDir, string outDir, string version,
                                     string publishedAt, string? notes, WorldManifest? previous, string? kitsDir = null, Action<string>? log = null, long kitPartBytes = KitPartBytes)
    {
        Directory.CreateDirectory(outDir);
        var worldZip = Path.Combine(outDir, $"world-{version}.zip");
        using (var zip = ZipFile.Open(worldZip, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(databaseCopy, Database, CompressionLevel.Optimal);
            foreach (var folder in Folders)
            {
                var dir = Path.Combine(dataRoot, folder);
                if (Directory.Exists(dir)) AddDir(zip, dir, folder);
            }
            var nations = Path.Combine(dataRoot, NationsFile);
            if (File.Exists(nations)) zip.CreateEntryFromFile(nations, NationsFile, CompressionLevel.Optimal);
        }

        WorldAsset? badges = null;
        if (badgesDir != null && Directory.Exists(badgesDir))
        {
            var hash = ContentHash(badgesDir);
            if (previous?.Badges is { } old && old.ContentHash == hash) badges = old;
            else
            {
                var badgesZip = Path.Combine(outDir, $"badges-{hash[..12]}.zip");
                using (var zip = ZipFile.Open(badgesZip, ZipArchiveMode.Create))
                    AddDir(zip, badgesDir, "", CompressionLevel.Fastest);   // PNGs: zipping them harder gains nothing
                badges = Asset(badgesZip) with { ContentHash = hash };
            }
        }

        IReadOnlyList<WorldAsset>? kits = null;
        if (kitsDir != null && Directory.Exists(kitsDir) && Directory.EnumerateFiles(kitsDir, "*", SearchOption.AllDirectories).Any(f => !Path.GetFileName(f).StartsWith('.')))
        {
            var hash = ContentHash(kitsDir);
            if (previous?.Kits is { Count: > 0 } old && old.All(part => part.ContentHash == hash)) kits = old;
            else kits = PackKits(kitsDir, outDir, hash, kitPartBytes, log);
        }
        var manifest = new WorldManifest(version, WorldDb.SchemaVersion, publishedAt, notes, Asset(worldZip), badges, kits);
        File.WriteAllText(Path.Combine(outDir, ManifestFile), JsonSerializer.Serialize(manifest, Json));
        return manifest;
    }

    /// <summary>
    /// The kit library as zips of about <paramref name="partBytes"/> each, cut between kit folders (a folder is the pack, league and club:
    /// its pictures stay together), every part carrying the whole library's <paramref name="hash"/>. Null, with a note, when a part
    /// is still too big for one release file.
    /// </summary>
    static List<WorldAsset>? PackKits(string kitsDir, string outDir, string hash, long partBytes, Action<string>? log)
    {
        var groups = Directory.EnumerateFiles(kitsDir, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Name: Path.GetRelativePath(kitsDir, f).Replace('\\', '/')))
            .Where(f => !Path.GetFileName(f.Name).StartsWith('.'))
            .GroupBy(f => string.Join('/', f.Name.Split('/').Take(3)))      // pack/league/club
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        var parts = new List<List<(string Full, string Name)>> { new() };
        long inPart = 0;
        foreach (var group in groups)
        {
            var size = group.Sum(f => new FileInfo(f.Full).Length);
            if (inPart > 0 && inPart + size > partBytes) { parts.Add([]); inPart = 0; }
            parts[^1].AddRange(group.OrderBy(f => f.Name, StringComparer.Ordinal));
            inPart += size;
        }

        var made = new List<WorldAsset>();
        for (var i = 0; i < parts.Count; i++)
        {
            var zipFile = Path.Combine(outDir, $"kits-{hash[..12]}-{i + 1}.zip");
            using (var zip = ZipFile.Open(zipFile, ZipArchiveMode.Create))
                foreach (var file in parts[i]) zip.CreateEntryFromFile(file.Full, file.Name, CompressionLevel.Fastest);   // the pictures are compressed already
            var asset = Asset(zipFile) with { ContentHash = hash };
            if (asset.Size >= MaxAssetBytes)
            {
                foreach (var f in made.Select(a => a.File).Append(asset.File)) File.Delete(Path.Combine(outDir, f));
                log?.Invoke($"Kit zip {i + 1} is {asset.Size / 1024 / 1024:N0} MB, over GitHub's 2 GB limit for one file: the kit library is left out of this world.");
                return null;
            }
            made.Add(asset);
        }
        return made;
    }

    /// <summary>Copies the live world into <paramref name="file"/>, a file on its own with no log beside it.</summary>
    public static void CopyDatabase(WorldDb db, string file)
    {
        if (File.Exists(file)) File.Delete(file);
        db.Connection.Execute("VACUUM INTO @file", new { file });
        using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        copy.Open();
        copy.Execute("PRAGMA journal_mode=DELETE");
    }

    static void AddDir(ZipArchive zip, string dir, string prefix, CompressionLevel level = CompressionLevel.Optimal)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var name = Path.GetRelativePath(dir, file).Replace('\\', '/');
            if (Path.GetFileName(name).StartsWith('.')) continue;   // .DS_Store and the like
            zip.CreateEntryFromFile(file, prefix == "" ? name : $"{prefix}/{name}", level);
        }
    }

    static WorldAsset Asset(string file) => new(Path.GetFileName(file), Sha256(file), new FileInfo(file).Length);

    public static string Sha256(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }

    /// <summary>A hash of a folder's files, names and bytes, the same on any machine.</summary>
    public static string ContentHash(string dir)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                     .Select(f => (Full: f, Name: Path.GetRelativePath(dir, f).Replace('\\', '/')))
                     .Where(f => !Path.GetFileName(f.Name).StartsWith('.'))
                     .OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file.Name + "\n"));
            using var stream = File.OpenRead(file.Full);     // streamed: a kit library is far too big to read file after file into memory
            var buffer = new byte[81920];
            for (int n; (n = stream.Read(buffer, 0, buffer.Length)) > 0;) hash.AppendData(buffer, 0, n);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // ---- on a device: putting a downloaded world in place ----

    /// <summary>
    /// Installs a downloaded world (<see cref="WorldUpdates.PendingDir"/>: world.json and its
    /// zips, checked): the world the device has is kept as a snapshot, then the database, the
    /// structures, additions and nations.csv are replaced, and the crests updated. Nothing is
    /// replaced if the database is open in another app: IOException, and the download stays
    /// waiting for the next start.
    /// </summary>
    /// <param name="dataRoot">Where the device keeps structures, additions and nations.csv.</param>
    /// <param name="kitsDir">Where the device keeps the kit library copy (AppPaths.KitsDir).</param>
    /// <returns>The version installed.</returns>
    public static string Install(string pendingDir, string worldPath, string dataRoot, string? badgesDir, string snapshotsDir, string? kitsDir = null)
    {
        var manifest = ReadManifest(Path.Combine(pendingDir, ManifestFile))
                       ?? throw new InvalidDataException("the downloaded world has no world.json");
        if (manifest.Schema > WorldDb.SchemaVersion)
            throw new InvalidOperationException($"world {manifest.Version} needs a newer app (schema {manifest.Schema}); update the app first");

        var staging = Path.Combine(pendingDir, "staging");
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        ZipFile.ExtractToDirectory(Path.Combine(pendingDir, manifest.World.File), staging);
        if (!File.Exists(Path.Combine(staging, Database))) throw new InvalidDataException($"{manifest.World.File} has no {Database}");

        if (File.Exists(worldPath))
        {
            EnsureNotOpen(worldPath);
            using (var old = WorldDb.OpenToRead(worldPath)) old.Snapshot(snapshotsDir, $"before world {manifest.Version}");
            foreach (var log in new[] { worldPath + "-wal", worldPath + "-shm" })
                if (File.Exists(log)) File.Delete(log);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(worldPath))!);
        File.Move(Path.Combine(staging, Database), worldPath, overwrite: true);

        Directory.CreateDirectory(dataRoot);
        foreach (var folder in Folders)
        {
            var from = Path.Combine(staging, folder);
            if (!Directory.Exists(from)) continue;
            var to = Path.Combine(dataRoot, folder);
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.Move(from, to);
        }
        if (File.Exists(Path.Combine(staging, NationsFile)))
            File.Move(Path.Combine(staging, NationsFile), Path.Combine(dataRoot, NationsFile), overwrite: true);

        // the crests: written over the device's own, which keeps any it fetched that the world hasn't got
        if (badgesDir != null && manifest.Badges is { } b && File.Exists(Path.Combine(pendingDir, b.File)))
        {
            Directory.CreateDirectory(badgesDir);
            ZipFile.ExtractToDirectory(Path.Combine(pendingDir, b.File), badgesDir, overwriteFiles: true);
            File.WriteAllText(BadgesHashFile(badgesDir), b.ContentHash);
        }

        // the kit library: written over the device's own copy, which keeps any folder it extracted that the world hasn't got
        if (kitsDir != null && manifest.Kits is { Count: > 0 } kitParts && kitParts.All(part => File.Exists(Path.Combine(pendingDir, part.File))))
        {
            Directory.CreateDirectory(kitsDir);
            foreach (var part in kitParts) ZipFile.ExtractToDirectory(Path.Combine(pendingDir, part.File), kitsDir, overwriteFiles: true);
            File.WriteAllText(KitsHashFile(kitsDir), kitParts[0].ContentHash);   // only once every part is in
        }

        Directory.Delete(pendingDir, true);
        return manifest.Version;
    }

    /// <summary>Which kit library a device has from the world, so the same one isn't downloaded again.</summary>
    public static string KitsHashFile(string kitsDir) => Path.Combine(kitsDir, ".world-kits");

    /// <summary>Which crests a device has from the world, so the same ones aren't downloaded again.</summary>
    public static string BadgesHashFile(string badgesDir) => Path.Combine(badgesDir, ".world-badges");

    /// <summary>Throws IOException when another app has the database open (Windows locks it; elsewhere this finds nothing).</summary>
    static void EnsureNotOpen(string file)
    {
        try
        {
            using var _ = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new IOException("the world is open in the other FL26 app: close it, then open this one again to install the new world");
        }
    }

    public static WorldManifest? ReadManifest(string file) =>
        File.Exists(file) ? JsonSerializer.Deserialize<WorldManifest>(File.ReadAllText(file), Json) : null;
}
