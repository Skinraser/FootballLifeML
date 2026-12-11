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
public sealed record WorldManifest(string Version, int Schema, string PublishedAt, string? Notes, WorldAsset World, WorldAsset? Badges);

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

    public static string NewVersion(DateTime now) => now.ToString("yyyy.MM.dd.HHmm", CultureInfo.InvariantCulture);
    public static string EditLogTime(DateTime now) => now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>
    /// Packs the world into <paramref name="outDir"/>: its zip, the crests' zip when they differ
    /// from <paramref name="previous"/>'s, and world.json. The world has already been copied
    /// (<paramref name="databaseCopy"/>, a VACUUM INTO of the live one, stamped with the version).
    /// </summary>
    /// <param name="dataRoot">The folder holding structures, additions and nations.csv.</param>
    public static WorldManifest Pack(string databaseCopy, string dataRoot, string? badgesDir, string outDir, string version,
                                     string publishedAt, string? notes, WorldManifest? previous)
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

        var manifest = new WorldManifest(version, WorldDb.SchemaVersion, publishedAt, notes, Asset(worldZip), badges);
        File.WriteAllText(Path.Combine(outDir, ManifestFile), JsonSerializer.Serialize(manifest, Json));
        return manifest;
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
            hash.AppendData(File.ReadAllBytes(file.Full));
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
    /// <returns>The version installed.</returns>
    public static string Install(string pendingDir, string worldPath, string dataRoot, string? badgesDir, string snapshotsDir)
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

        Directory.Delete(pendingDir, true);
        return manifest.Version;
    }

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
