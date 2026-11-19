namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// The structure files of a folder, parsed once and kept for as long as nothing on disk changes.
///
/// Why: the API builds a fresh <c>CareerGame</c> for every request, so every per-game cache starts
/// empty and the world's structures — a hundred and thirty files — were read and parsed again on
/// each one. A screen asks for several things at once, so the cost landed several times over on
/// each screen, and screens took seconds to appear.
///
/// What is handed back are the <em>same</em> objects every caller gets, so whoever reads them must
/// not change them. The structure editor keeps using the uncached <c>LoadAll</c> for that reason:
/// it loads a structure, changes it, and writes it back.
/// </summary>
static class StructureCache
{
    /// <summary>What a folder looked like when it was read: enough to notice any edit to it.</summary>
    readonly record struct Stamp(int Files, long Newest, long Bytes);

    static readonly Lock Gate = new();
    static readonly Dictionary<(string Dir, string Kind), (Stamp Stamp, object Value)> Cached = new();

    /// <summary>
    /// The value for this folder, read with <paramref name="read"/> the first time and whenever
    /// a file in the folder has been added, removed, touched or changed since.
    /// </summary>
    public static List<T> Of<T>(string dir, string kind, Func<List<T>> read)
    {
        if (!Directory.Exists(dir)) return read();
        var now = StampOf(dir);
        var key = (Path.GetFullPath(dir), kind);
        lock (Gate)
        {
            if (Cached.TryGetValue(key, out var held) && held.Stamp == now && held.Value is List<T> list) return list;
        }
        // read outside the lock: parsing is the slow part, and two threads doing it once between
        // them is not worth holding every other reader up for
        var fresh = read();
        lock (Gate) Cached[key] = (now, fresh);
        return fresh;
    }

    /// <summary>
    /// Every file under the folder, sub-folders included: a confederation is a folder of files
    /// (BodyStore), so an edit to one of its competitions has to be noticed as well.
    /// </summary>
    static Stamp StampOf(string dir)
    {
        var files = new DirectoryInfo(dir).GetFiles("*.json", SearchOption.AllDirectories);
        long newest = 0, bytes = 0;
        foreach (var f in files)
        {
            var ticks = f.LastWriteTimeUtc.Ticks;
            if (ticks > newest) newest = ticks;
            bytes += f.Length;
        }
        return new Stamp(files.Length, newest, bytes);
    }
}
