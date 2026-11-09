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
    /// Runs work against another database file, opened to read and left exactly as it is. The
    /// career app reads the world template this way while a save is the open database, so the
    /// new-career screen shows the world the career will actually be cut from. A file that cannot
    /// be read that way — it is not there, or it is older than the queries expect — falls back to
    /// the open database, which is what used to be read in every case.
    /// </summary>
    public async Task<T> RunOn<T>(string path, Func<WorldDb, T> work)
    {
        if (!File.Exists(path) || Same(path, Db.Path)) return await Run(work);
        await _other.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                using var db = WorldDb.OpenToRead(path);
                return work(db);
            });
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            return await Run(work);
        }
        finally { _other.Release(); }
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

    public void Dispose() => Db.Dispose();
}
