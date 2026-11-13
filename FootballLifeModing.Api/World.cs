using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Api;

/// <summary>
/// The open database and the structure files, shared by every request. SQLite connections
/// aren't thread-safe and requests arrive in parallel, so every database call goes through
/// <see cref="Run{T}"/>, one at a time.
/// </summary>
public sealed class World : IDisposable
{
    readonly SemaphoreSlim _gate = new(1, 1);

    public World(string dbPath, string structuresDir, string snapshotsDir)
    {
        Db = WorldDb.Open(dbPath);
        Structures = new StructureStore(structuresDir);
        SnapshotsDir = snapshotsDir;
    }

    public WorldDb Db { get; private set; }
    public StructureStore Structures { get; }
    public string SnapshotsDir { get; }

    /// <summary>
    /// The snapshot taken before the first deletion since this database was opened. Later
    /// deletions reuse it rather than copying the whole database again each time.
    /// </summary>
    public string? DeletionSnapshot { get; set; }

    readonly SemaphoreSlim _other = new(1, 1);

    /// <summary>
    /// Runs work against another database file, left exactly as it is. The career app reads the
    /// world template this way while a save is the open database, so the new-career screen shows
    /// the world the career will actually be cut from — its starting line-ups, never the open
    /// save's, which has had seasons of promotion and relegation played into it.
    ///
    /// The world is only ever brought up to date by the database app, which owns it, so it can be
    /// older than the queries here. It is then read through a copy brought up to date instead
    /// (<see cref="Readable"/>). There is no falling back to the open database: that is how the
    /// club lists of a new career used to come from the last save played, two seasons on.
    /// </summary>
    public async Task<T> RunOn<T>(string path, Func<WorldDb, T> work)
    {
        if (Same(path, Db.Path)) return await Run(work);
        if (!File.Exists(path)) throw new InvalidOperationException($"there is no world database at {path} to start a career from");
        await _other.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                using var db = WorldDb.OpenToRead(Readable(path));
                return work(db);
            });
        }
        finally { _other.Release(); }
    }

    string? _copyOf;
    string? _copyPath;
    DateTime _copyStamp;

    /// <summary>
    /// The file to read the world from: the world itself when its schema is the one the code
    /// expects, and otherwise a copy of it migrated to that schema — made once, and again only
    /// when the world file changes. The world file is never written.
    /// </summary>
    string Readable(string path)
    {
        int version;
        using (var probe = WorldDb.OpenToRead(path))
            version = int.Parse(probe.GetMeta("schema_version") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
        if (version >= WorldDb.SchemaVersion) return path;

        var stamp = File.GetLastWriteTimeUtc(path);
        if (_copyPath != null && File.Exists(_copyPath) && Same(_copyOf!, path) && _copyStamp == stamp) return _copyPath;
        var copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"fl26-world-{Guid.NewGuid():N}.fl26db");
        SaveStore.CopyTo(path, copy);
        using (WorldDb.Open(copy)) { }  // migrates the copy to today's schema
        if (_copyPath != null) TryDelete(_copyPath);
        (_copyOf, _copyPath, _copyStamp) = (path, copy, stamp);
        return copy;
    }

    static void TryDelete(string file)
    {
        foreach (var f in new[] { file, file + "-wal", file + "-shm" })
            try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { }
    }

    static bool Same(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    public async Task<T> Run<T>(Func<WorldDb, T> work)
    {
        await _gate.WaitAsync();
        try { return await Task.Run(() => work(Db)); }
        finally { _gate.Release(); }
    }

    /// <summary>Closes the current database and opens another one (creating it if new).</summary>
    public async Task Reopen(string path)
    {
        await _gate.WaitAsync();
        try
        {
            Db.Dispose();
            Db = await Task.Run(() => WorldDb.Open(path));
            DeletionSnapshot = null;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Renames the open database: it is closed first, so SQLite folds its log back in and lets go
    /// of the files, then moved, then opened again under its new name. Moving a database SQLite
    /// still has open leaves the log behind and the renamed file without what was in it.
    /// </summary>
    public async Task<string> RenameOpen(Func<string> move)
    {
        await _gate.WaitAsync();
        try
        {
            Db.Dispose();
            string to;
            try { to = move(); }
            catch
            {
                Db = await Task.Run(() => WorldDb.Open(Db.Path));
                throw;
            }
            Db = await Task.Run(() => WorldDb.Open(to));
            DeletionSnapshot = null;
            return to;
        }
        finally { _gate.Release(); }
    }

    public void Dispose()
    {
        Db.Dispose();
        if (_copyPath != null) TryDelete(_copyPath);
    }
}
