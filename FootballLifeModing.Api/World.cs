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

    /// <summary>
    /// The world template careers are cut from, when the open database is a save: its updates
    /// reach the career at each season's end (CareerGame.WorldSync). Null in the database app.
    /// </summary>
    public string? Template { get; init; }

    readonly object _folderLock = new();

    /// <summary>
    /// The structure files the open career plays from: a folder of its own beside its save,
    /// made from the general folder the first time the save is played, and refreshed from it one
    /// competition at a time when that competition is not being played (CareerGame.StructureRefresh).
    /// In the database app, and in a career played in the world itself, the general folder.
    /// </summary>
    public string PlayingDir
    {
        get
        {
            if (Template == null || Same(Db.Path, Template)) return Structures.Dir;
            var dir = SaveStore.StructuresOf(Db.Path);
            lock (_folderLock)
                if (!Directory.Exists(dir) && Directory.Exists(Structures.Dir))
                {
                    var making = dir + ".making";
                    if (Directory.Exists(making)) Directory.Delete(making, true);
                    Engine.CareerGame.CopyFolder(Structures.Dir, making);
                    Directory.Move(making, dir);
                }
            return dir;
        }
    }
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

    /// <param name="changesWorld">
    /// False for a write nothing in <see cref="Cached{T}"/> is made from — a message marked read —
    /// so it doesn't throw away the world's answers for nothing.
    /// </param>
    public async Task<T> Run<T>(Func<WorldDb, T> work, bool changesWorld = true)
    {
        await _gate.WaitAsync();
        try { return await Task.Run(() => work(Db)); }
        finally
        {
            // after the work, not before: an answer read while it was going on may hold half of it
            if (changesWorld) Interlocked.Increment(ref _generation);
            _gate.Release();
        }
    }

    // ---- reading alongside the writer ----
    //
    // Everything used to go through Run, one at a time, so a screen asking for six things got them
    // one after another, and a day of the world being played — five seconds on a window Monday,
    // nine at the season's turn — froze every screen until it was over. The database keeps a
    // write-ahead log, which lets readers in while somebody writes, so a request that only reads
    // goes through a read-only connection of its own instead and does not wait for the writer.
    //
    // What it reads is the database as it is that moment. The day loop is not one transaction, so
    // a screen opened half way through a day sees the half that is done; the screen is drawn again
    // when the day is over (CareerState.changed), so that is shown only for a moment.

    /// <summary>How many requests may read at once: each holds a connection with its own page cache.</summary>
    const int Readers = 3;
    readonly SemaphoreSlim _readSlots = new(Readers, Readers);
    readonly System.Collections.Concurrent.ConcurrentBag<WorldDb> _readers = [];

    /// <summary>
    /// Runs work that only reads, beside whatever the writer is doing. Work that turns out to write
    /// after all — a getter that fills something in the first time it is asked — cannot on a
    /// read-only connection: SQLite refuses its first write, so nothing of it is kept, and it is run
    /// again through <see cref="Run{T}"/>, as everything used to be.
    /// </summary>
    public async Task<T> Read<T>(Func<WorldDb, T> work)
    {
        await _readSlots.WaitAsync();
        try
        {
            var reader = Reader();
            try { return await Task.Run(() => work(reader)); }
            catch (SqliteException e) when (e.SqliteErrorCode == 8 /* SQLITE_READONLY */)
            {
                Console.Error.WriteLine($"[read] wrote, so run on the writer: {Where(e)}");
            }
            finally { _readers.Add(reader); }
        }
        finally { _readSlots.Release(); }
        return await Run(work);
    }

    /// <summary>A reader on the open database: a pooled one, or a new one.</summary>
    WorldDb Reader()
    {
        var path = Db.Path;
        while (_readers.TryTake(out var r))
        {
            if (Same(r.Path, path)) return r;
            r.Dispose();
        }
        return WorldDb.OpenToRead(path);
    }

    /// <summary>The engine's line that wrote, so a getter that writes can be found and put right.</summary>
    static string Where(Exception e)
    {
        // the line that wrote, and the call the request made that led to it
        var engine = (e.StackTrace ?? "").Split('\n').Select(l => l.Trim())
            .Where(l => l.Contains("FootballLifeModing.Engine")).Select(l => l.Split(" in ")[0]).ToList();
        return engine.Count == 0 ? e.Message : engine.Count == 1 ? engine[0] : $"{engine[0]}, from {engine[^1]}";
    }

    /// <summary>
    /// Waits for every reader to finish and closes them all, for while the open database is swapped
    /// or moved: Windows will not move a file somebody still has open.
    /// </summary>
    async Task CloseReaders()
    {
        for (var i = 0; i < Readers; i++) await _readSlots.WaitAsync();
        try { while (_readers.TryTake(out var r)) r.Dispose(); }
        finally { _readSlots.Release(Readers); }
    }

    // ---- answers worth keeping ----

    long _generation;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Generation, object? Value)> _cache = new();

    /// <summary>
    /// An answer kept until the database next changes. The world's screens — the calendar of every
    /// competition, the overview, the rankings, the transfer market by league — read the whole
    /// world for each visit, and nothing they show moves until the career does. Any write through
    /// <see cref="Run{T}"/> forgets them, so nothing kept here is older than the database.
    /// </summary>
    public async Task<T> Cached<T>(string key, Func<Task<T>> make)
    {
        var generation = Interlocked.Read(ref _generation);
        if (_cache.TryGetValue(key, out var held) && held.Generation == generation) return (T)held.Value!;
        var value = await make();
        // kept only if nothing was written while it was being made
        if (Interlocked.Read(ref _generation) == generation)
        {
            // the old ones are no use to anyone; and a search typed letter by letter is many keys
            foreach (var old in _cache.Where(c => c.Value.Generation != generation || _cache.Count > 64)) _cache.TryRemove(old.Key, out _);
            _cache[key] = (generation, value);
        }
        return value;
    }

    /// <summary>Closes the current database and opens another one (creating it if new).</summary>
    public async Task Reopen(string path)
    {
        await _gate.WaitAsync();
        try
        {
            await CloseReaders();
            Db.Dispose();
            Db = await Task.Run(() => WorldDb.Open(path));
            DeletionSnapshot = null;
        }
        finally
        {
            Interlocked.Increment(ref _generation);
            _gate.Release();
        }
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
            await CloseReaders();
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
        finally
        {
            Interlocked.Increment(ref _generation);
            _gate.Release();
        }
    }

    public void Dispose()
    {
        while (_readers.TryTake(out var r)) r.Dispose();
        Db.Dispose();
        if (_copyPath != null) TryDelete(_copyPath);
    }
}
