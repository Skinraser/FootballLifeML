using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using Microsoft.Extensions.Hosting;

namespace FootballLifeModing.Api;

/// <summary>Where published worlds come from: world.json and the files it names.</summary>
public interface IWorldFeed
{
    /// <summary>The manifest, or null when nothing has been published yet.</summary>
    Task<WorldManifest?> Manifest(CancellationToken ct);
    Task Download(string file, string to, Action<long> received, CancellationToken ct);
}

/// <summary>The "world" release of the GitHub repository (the same one the app updates from).</summary>
public sealed class GithubWorldFeed(HttpClient http, string repository) : IWorldFeed
{
    public const string Tag = "world";
    public static string DefaultRepository => Environment.GetEnvironmentVariable("FL26_UPDATE_REPO") ?? "https://github.com/Skinraser/FootballLifeML";

    string Url(string file) => $"{repository.TrimEnd('/')}/releases/download/{Tag}/{file}";

    public async Task<WorldManifest?> Manifest(CancellationToken ct)
    {
        using var answer = await http.GetAsync(Url(WorldPackage.ManifestFile), ct);
        if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        answer.EnsureSuccessStatusCode();
        return await answer.Content.ReadFromJsonAsync<WorldManifest>(WorldPackage.Json, ct);
    }

    public async Task Download(string file, string to, Action<long> received, CancellationToken ct)
    {
        using var answer = await http.GetAsync(Url(file), HttpCompletionOption.ResponseHeadersRead, ct);
        answer.EnsureSuccessStatusCode();
        await using var from = await answer.Content.ReadAsStreamAsync(ct);
        await using var into = File.Create(to);
        var buffer = new byte[1 << 16];
        long total = 0;
        int n;
        while ((n = await from.ReadAsync(buffer, ct)) > 0)
        {
            await into.WriteAsync(buffer.AsMemory(0, n), ct);
            received(total += n);
        }
    }
}

/// <summary>A folder holding world.json and its files: for the tests, or a shared folder.</summary>
public sealed class FolderWorldFeed(string dir) : IWorldFeed
{
    public Task<WorldManifest?> Manifest(CancellationToken ct) => Task.FromResult(WorldPackage.ReadManifest(Path.Combine(dir, WorldPackage.ManifestFile)));

    public Task Download(string file, string to, Action<long> received, CancellationToken ct)
    {
        File.Copy(Path.Combine(dir, file), to, overwrite: true);
        received(new FileInfo(to).Length);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Where the world's update stands on this device.
/// </summary>
/// <param name="Enabled">Whether this copy takes published worlds: an installed app does; one run from a checkout — where the world is edited and published — doesn't.</param>
/// <param name="Installed">The version of the world it has, if it came from a published one.</param>
/// <param name="State">none, checking, downloading, ready (downloaded, installed at the next start), needs-app (made by a newer app) or error.</param>
/// <param name="LocalEdits">Edits made on this device since its world was published, which a new world replaces (they stay in a
/// snapshot); null when its world wasn't published (imported here, or copied by hand), so nothing tells its edits from the publisher's.</param>
public sealed record WorldUpdateStatus(bool Enabled, string? Installed, string State, string? Version = null, string? Notes = null,
                                       int Progress = 0, long Size = 0, int? LocalEdits = null, string? Error = null);

/// <summary>
/// The world keeping itself up to date on a device (docs/world-updates.md). Like the app: it
/// looks a few seconds after the app opens and every few hours, downloads a newer world in the
/// background, and the popup offers to restart into it. The download waits in
/// <see cref="PendingDir"/> and is put in place as the app starts (<see cref="InstallPending"/>),
/// before anything opens the database — on whichever start comes first, so Later is never never.
/// </summary>
public sealed class WorldUpdates : BackgroundService
{
    static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(8);
    static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    readonly IWorldFeed _feed;
    readonly string _worldPath;
    readonly string? _badgesDir;
    readonly string? _kitsDir;
    readonly SemaphoreSlim _checking = new(1, 1);

    public WorldUpdateStatus Status { get; private set; }

    /// <param name="enabled">False on the machine that publishes: it is where the world comes from.</param>
    public WorldUpdates(IWorldFeed feed, string worldPath, string? badgesDir, bool enabled, string? kitsDir = null)
    {
        _feed = feed;
        _worldPath = worldPath;
        _badgesDir = badgesDir;
        _kitsDir = kitsDir;
        Status = new WorldUpdateStatus(enabled, InstalledVersion(worldPath), "none");
        if (enabled && WorldPackage.ReadManifest(Path.Combine(PendingDir(worldPath), WorldPackage.ManifestFile)) is { } waiting)
            Status = Ready(waiting, LastInstallError(worldPath));
    }

    /// <summary>
    /// An installed app takes the published worlds; a copy run from a checkout doesn't, unless
    /// FL26_WORLD_UPDATES=1 says so. FL26_WORLD_UPDATES=0 turns them off anywhere.
    /// </summary>
    public static bool EnabledHere => Environment.GetEnvironmentVariable("FL26_WORLD_UPDATES") switch
    {
        "1" => true,
        "0" => false,
        _ => AppPaths.Checkout == null,
    };

    /// <summary>Where a downloaded world waits to be installed: beside the world, as "world-update".</summary>
    public static string PendingDir(string worldPath) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(worldPath))!, "world-update");
    static string ErrorFile(string worldPath) => Path.Combine(PendingDir(worldPath), "install-error.txt");
    static string? LastInstallError(string worldPath) => File.Exists(ErrorFile(worldPath)) ? File.ReadAllText(ErrorFile(worldPath)) : null;

    /// <summary>
    /// Run as the app starts, before the database is opened: installs a downloaded world if there
    /// is one. A failure (the other app has the world open) leaves it waiting and is shown in the popup.
    /// </summary>
    public static string? InstallPending(string worldPath, string dataRoot, string? badgesDir, string snapshotsDir, string? kitsDir = null)
    {
        var pending = PendingDir(worldPath);
        if (!File.Exists(Path.Combine(pending, WorldPackage.ManifestFile)) || !EnabledHere) return null;
        try
        {
            var version = WorldPackage.Install(pending, worldPath, dataRoot, badgesDir, snapshotsDir, kitsDir);
            Console.WriteLine($"Installed world {version}");
            return version;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            File.WriteAllText(ErrorFile(worldPath), e.Message);
            Console.Error.WriteLine($"The new world wasn't installed: {e.Message}");
            return null;
        }
    }

    /// <summary>The published version a world file is, from its meta; null for one never published (imported here, or copied by hand).</summary>
    public static string? InstalledVersion(string worldPath)
    {
        if (!File.Exists(worldPath)) return null;
        try
        {
            using var db = WorldDb.OpenToRead(worldPath);
            return db.GetMeta("world_version");
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            return null;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!Status.Enabled) return;
        try
        {
            await Task.Delay(FirstLook, stop);
            while (!stop.IsCancellationRequested)
            {
                await Check(stop);
                await Task.Delay(Every, stop);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task Check(CancellationToken ct = default)
    {
        if (!Status.Enabled || Status.State is "ready") return;
        if (!await _checking.WaitAsync(0, ct)) return;
        try
        {
            Status = Status with { State = "checking", Error = null };
            var m = await _feed.Manifest(ct);
            if (m == null || m.Version == Status.Installed || string.CompareOrdinal(m.Version, Status.Installed ?? "") < 0)
            {
                Status = Status with { State = "none" };
                return;
            }
            if (m.Schema > WorldDb.SchemaVersion)
            {
                Status = Status with { State = "needs-app", Version = m.Version, Notes = m.Notes };
                return;
            }

            // downloaded beside the waiting folder and moved in whole, so a half-done download is never installed
            var pending = PendingDir(_worldPath);
            var incoming = pending + ".part";
            if (Directory.Exists(incoming)) Directory.Delete(incoming, true);
            Directory.CreateDirectory(incoming);
            var badges = m.Badges is { } b && _badgesDir != null && ReadBadgesHash() != b.ContentHash ? b : null;
            var kits = m.Kits is { Count: > 0 } k && _kitsDir != null && ReadKitsHash() != k[0].ContentHash ? k : null;
            var wanted = new List<WorldAsset> { m.World };
            if (badges != null) wanted.Add(badges);
            if (kits != null) wanted.AddRange(kits);
            var size = wanted.Sum(a => a.Size);
            Status = Status with { State = "downloading", Version = m.Version, Notes = m.Notes, Size = size, Progress = 0 };
            long done = 0;
            foreach (var asset in wanted)
            {
                var to = Path.Combine(incoming, asset.File);
                var before = done;
                await _feed.Download(asset.File, to, n => Status = Status with { Progress = (int)(100 * (before + n) / Math.Max(1, size)) }, ct);
                if (WorldPackage.Sha256(to) != asset.Sha256) throw new InvalidDataException($"{asset.File} didn't download whole; it is tried again later");
                done += asset.Size;
            }
            // the crests and kits the device already has are not downloaded, and not installed either
            File.WriteAllText(Path.Combine(incoming, WorldPackage.ManifestFile),
                JsonSerializer.Serialize(m with { Badges = badges, Kits = kits }, WorldPackage.Json));
            if (Directory.Exists(pending)) Directory.Delete(pending, true);
            Directory.Move(incoming, pending);
            Status = Ready(m, null);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            // no network, nothing published yet, a release half uploaded: tried again at the next look
            Status = Status with { State = "error", Error = e.Message };
        }
        finally
        {
            _checking.Release();
        }
    }

    WorldUpdateStatus Ready(WorldManifest m, string? error) =>
        Status with { State = "ready", Version = m.Version, Notes = m.Notes, Progress = 100, LocalEdits = LocalEdits(), Error = error };

    string? ReadBadgesHash() =>
        _badgesDir != null && File.Exists(WorldPackage.BadgesHashFile(_badgesDir)) ? File.ReadAllText(WorldPackage.BadgesHashFile(_badgesDir)) : null;

    string? ReadKitsHash() =>
        _kitsDir != null && File.Exists(WorldPackage.KitsHashFile(_kitsDir)) ? File.ReadAllText(WorldPackage.KitsHashFile(_kitsDir)) : null;

    /// <summary>The edits made on this device since its world was published, which a new world replaces.</summary>
    int? LocalEdits()
    {
        if (!File.Exists(_worldPath)) return 0;
        try
        {
            using var db = WorldDb.OpenToRead(_worldPath);
            if (db.GetMeta("world_published_at") is not { } since) return null;
            return db.Connection.ExecuteScalar<int>("SELECT count(*) FROM edit_log WHERE at > @since", new { since });
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            return null;
        }
    }
}
