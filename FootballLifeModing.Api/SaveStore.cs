using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Api;

/// <summary>
/// The saved careers. A save is a database of its own: a copy of the world taken when the career
/// began, with that career's own fixtures, results and history in it. The world file itself stays
/// a clean template that the database app owns and no career ever writes to, so careers cannot
/// tread on each other and a broken one can be deleted without touching anything else.
/// </summary>
/// <param name="Club">The club being managed, for the list; null in a save whose career has ended.</param>
public sealed record SaveInfo(string File, string Name, string? Manager, string? Club, int? Season, string? Date,
                              string Played, long Megabytes, bool Open);

public sealed class SaveStore(string savesDir, string worldPath)
{
    public string Dir { get; } = savesDir;
    public string World { get; } = worldPath;

    /// <summary>Every save, the one played most recently first.</summary>
    public List<SaveInfo> All(string? openPath = null)
    {
        if (!Directory.Exists(Dir)) return [];
        return Directory.GetFiles(Dir, "*.fl26db")
            .Select(p => Read(p, openPath))
            .OrderByDescending(s => s.Played, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// One save's details, read without migrating it: the list must not change a save just by
    /// showing it, and an old save is only brought up to date when it is opened to be played.
    /// </summary>
    static SaveInfo Read(string path, string? openPath)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var played = File.GetLastWriteTimeUtc(path).ToString("O", CultureInfo.InvariantCulture);
        var size = new FileInfo(path).Length / (1024 * 1024);
        var open = openPath != null && string.Equals(Path.GetFullPath(openPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        try
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false,
            }.ToString());
            conn.Open();
            var row = conn.Query<(string Manager, string Club, long Season, string Date)>("""
                SELECT c.manager_name, cl.name, c.season, c.game_date
                FROM career c JOIN club cl ON cl.id = c.club_id WHERE c.id = 1
                """).FirstOrDefault();
            return row.Manager == null
                ? new SaveInfo(Path.GetFileName(path), name, null, null, null, null, played, size, open)
                : new SaveInfo(Path.GetFileName(path), name, row.Manager, row.Club, (int)row.Season, row.Date, played, size, open);
        }
        catch (SqliteException)
        {
            // a save being written, or one from a newer version: it is still listed, as itself
            return new SaveInfo(Path.GetFileName(path), name, null, null, null, null, played, size, open);
        }
    }

    public string PathOf(string file) => Path.Combine(Dir, Path.GetFileName(file));

    /// <summary>The folder of structure files a save's career plays from (World.PlayingDir), beside it.</summary>
    public static string StructuresOf(string savePath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(savePath))!, Path.GetFileNameWithoutExtension(savePath) + ".structures");

    /// <summary>
    /// A new save: the world copied under a name of your choosing. The copy is made with SQLite's
    /// own VACUUM INTO, so it is consistent even while the world is open, and compact.
    /// </summary>
    public string Create(string name)
    {
        var file = Slug(name);
        if (file.Length == 0) throw new ArgumentException("give the save a name");
        Directory.CreateDirectory(Dir);
        var path = Path.Combine(Dir, file + ".fl26db");
        if (File.Exists(path)) throw new ArgumentException($"there is already a save called \"{file}\"");
        if (!File.Exists(World)) throw new InvalidOperationException("there is no world database to start a career in");
        // a folder left by a save of the same name that is gone would be taken for this one's
        if (Directory.Exists(StructuresOf(path))) Directory.Delete(StructuresOf(path), true);
        CopyTo(World, path);
        return path;
    }

    /// <summary>Copies a database through SQLite, which takes a consistent copy of one in use.</summary>
    public static void CopyTo(string from, string to)
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = from, Pooling = false }.ToString());
        conn.Open();
        conn.Execute("VACUUM INTO @to", new { to });
    }

    public void Delete(string file)
    {
        var path = PathOf(file);
        if (!File.Exists(path)) throw new ArgumentException("no such save");
        File.Delete(path);
        foreach (var side in new[] { path + "-wal", path + "-shm" }) if (File.Exists(side)) File.Delete(side);
        if (Directory.Exists(StructuresOf(path))) Directory.Delete(StructuresOf(path), true);
    }

    public string Rename(string file, string name)
    {
        var slug = Slug(name);
        if (slug.Length == 0) throw new ArgumentException("give the save a name");
        var from = PathOf(file);
        if (!File.Exists(from)) throw new ArgumentException("no such save");
        var to = Path.Combine(Dir, slug + ".fl26db");
        if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && File.Exists(to))
            throw new ArgumentException($"there is already a save called \"{slug}\"");
        File.Move(from, to, false);
        // and whatever SQLite keeps beside it. A save is only whole with its write-ahead log:
        // moving the file alone once left a season's worth of it under the old name, and the
        // renamed save opened with no career in it
        foreach (var side in new[] { "-wal", "-shm" })
            if (File.Exists(from + side)) File.Move(from + side, to + side, true);
        // and the structure files its career plays from
        if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && Directory.Exists(StructuresOf(from)))
        {
            if (Directory.Exists(StructuresOf(to))) Directory.Delete(StructuresOf(to), true);
            Directory.Move(StructuresOf(from), StructuresOf(to));
        }
        return to;
    }

    /// <summary>
    /// A name that can be a file: letters, digits, spaces and dashes. Anything else becomes a
    /// space rather than disappearing, so "Sheriff/2026" is "Sheriff 2026" and not "Sheriff2026".
    /// </summary>
    public static string Slug(string name)
    {
        var chars = name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '\'' ? c : ' ').ToArray();
        var clean = string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > 60 ? clean[..60].TrimEnd() : clean;
    }

    // ---- the career that was kept in the world itself ----

    /// <summary>
    /// Moves a career out of the world database and into a save of its own, which is where every
    /// career lives now. Careers were kept in the world file before there could be more than one
    /// of them; this runs once, the first time a career app opens such a database, so nobody
    /// loses the season they were in the middle of. Returns the save it made, or null if there
    /// was nothing to move.
    /// </summary>
    public string? MoveCareerOutOfTheWorld()
    {
        if (!File.Exists(World)) return null;
        string? club;
        using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = World, Pooling = false }.ToString()))
        {
            conn.Open();
            if (conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career'") == 0) return null;
            club = conn.ExecuteScalar<string?>("""
                SELECT cl.name FROM career c JOIN club cl ON cl.id = c.club_id WHERE c.id = 1
                """);
        }
        if (club == null) return null;

        Directory.CreateDirectory(Dir);
        var name = Slug(club);
        var path = Path.Combine(Dir, name + ".fl26db");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(Dir, $"{name} {n}.fl26db");
        CopyTo(World, path);

        // the world keeps the world and gives up the career
        using var world = WorldDb.Open(World);
        new Engine.CareerGame(world).End();
        return path;
    }
}
