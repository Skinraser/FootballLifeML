using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;

namespace FootballLifeModing.GameLink;

/// <summary>One kit folder of the library: SiderAddons\content\kits\_FL26Megapack\{League}\{Club}, with the four kits (g1, p1, p2, p3) in it.</summary>
public sealed record KitFolder(string League, string Club)
{
    /// <summary>The reference kept in the database (club.kit_folder) and sent to the runner: "League\Club".</summary>
    public string Ref => $"{League}\\{Club}";
}

/// <param name="Library">The folder that was read.</param>
/// <param name="Folders">How many kit folders it holds.</param>
/// <param name="Clubs">How many clubs were looked at.</param>
/// <param name="Assigned">Clubs given a kit by this run.</param>
/// <param name="Kept">Clubs that already had a kit in the library and were left as they were.</param>
/// <param name="Ambiguous">Clubs with several equally good folders; none was chosen, so set one by hand.</param>
/// <param name="Unmatched">Clubs the library has no folder for.</param>
public sealed record KitReport(string Library, int Folders, int Clubs, int Assigned, int Kept, int Ambiguous, int Unmatched,
                               List<string> AmbiguousSample, List<string> UnmatchedSample);

/// <param name="From">The game's library that was read.</param>
/// <param name="To">The world data's copy of it.</param>
/// <param name="Folders">Complete kit folders in the library.</param>
/// <param name="FilesCopied">Files written (new or changed since the last extraction).</param>
/// <param name="FilesUnchanged">Files already in the copy, same size and not older than the original.</param>
/// <param name="BytesCopied">Size of the files written.</param>
public sealed record KitCopyReport(string From, string To, int Folders, int FilesCopied, int FilesUnchanged, long BytesCopied);

/// <summary>
/// The kit library of the game (the "Megapack" of Mod Studio, served by the kit server) and which of its folders each club of the
/// world wears. The choice lives in the world (club.kit_folder), so the database app is where it is made and put right, and a
/// match takes it from there (RunnerSquad sends it, the runner's launch_game.ps1 writes it into the kit map).
/// </summary>
public static class KitLibrary
{
    public const string PackName = "_FL26Megapack";

    /// <summary>Where the game is when nothing says otherwise.</summary>
    const string DefaultGameDir = @"C:\Games\SP Football Life 2027";

    /// <summary>The Megapack folder inside a game folder.</summary>
    public static string LibraryOf(string gameDir) => Path.Combine(gameDir, "SiderAddons", "content", "kits", PackName);

    /// <summary>The library to read: the folder asked for (the game's folder or the library itself), the game link's, the FL26_GAME_DIR one, the default.</summary>
    public static string? Find(string? asked, string? linkedGameDir = null)
    {
        foreach (var candidate in new[] { asked, linkedGameDir, Environment.GetEnvironmentVariable("FL26_GAME_DIR"), DefaultGameDir })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            if (Directory.Exists(Path.Combine(candidate, "SiderAddons"))) return LibraryOf(candidate);
            if (Directory.Exists(candidate) && Path.GetFileName(candidate.TrimEnd('\\', '/')) == PackName) return candidate;
        }
        return null;
    }

    /// <summary>Every complete kit folder (one with its home kit's config) of a library.</summary>
    public static List<KitFolder> Scan(string library) =>
        Directory.Exists(library)
            ? Directory.EnumerateDirectories(library)
                .SelectMany(league => Directory.EnumerateDirectories(league)
                    .Where(club => File.Exists(Path.Combine(club, "p1", "config.txt")))
                    .Select(club => new KitFolder(Path.GetFileName(league), Path.GetFileName(club))))
                .OrderBy(k => k.League, StringComparer.OrdinalIgnoreCase).ThenBy(k => k.Club, StringComparer.OrdinalIgnoreCase).ToList()
            : [];


    /// <summary>
    /// Copies every complete kit folder of the game's library (all of its files: config.txt and the .ftex pictures of g1, p1, p2, p3)
    /// into <paramref name="destination"/>, which then has the same League\Club layout and can be read like the library itself
    /// (<see cref="Find"/>, <see cref="Scan"/>, <see cref="Assign"/>), so kits can be assigned on a machine that has no game.
    /// A second run copies only what is new or changed; nothing is ever deleted from the destination.
    /// </summary>
    public static KitCopyReport Extract(string library, string destination)
    {
        var from = Path.GetFullPath(library).TrimEnd('\\', '/');
        var to = Path.GetFullPath(destination).TrimEnd('\\', '/');
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("the kit library and its copy are the same folder");
        int folders = 0, copied = 0, unchanged = 0;
        long bytes = 0;
        foreach (var kit in Scan(from))
        {
            folders++;
            var source = Path.Combine(from, kit.League, kit.Club);
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, kit.League, kit.Club, Path.GetRelativePath(source, file));
                var info = new FileInfo(file);
                if (File.Exists(target))
                {
                    var have = new FileInfo(target);
                    if (have.Length == info.Length && have.LastWriteTimeUtc >= info.LastWriteTimeUtc) { unchanged++; continue; }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
                File.SetLastWriteTimeUtc(target, info.LastWriteTimeUtc);
                copied++;
                bytes += info.Length;
            }
        }
        return new KitCopyReport(from, to, folders, copied, unchanged, bytes);
    }

    // ---- names ----

    static readonly Regex Filler = new(@"\b(fc|fk|nc|sc|cf|afc|ac|sk|cd|ca|kks|ks)\b", RegexOptions.Compiled);

    /// <summary>A name as the library's folders and the world's clubs can be compared: no accents, lower case, no "FC" and its like.</summary>
    public static string Plain(string name)
    {
        var folded = new StringBuilder();
        foreach (var ch in name.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            folded.Append(ch switch { 'ø' => "o", 'đ' => "d", 'ł' => "l", 'ß' => "ss", 'æ' => "ae", 'œ' => "oe", 'ı' => "i", _ => ch.ToString() });
        }
        return Regex.Replace(Filler.Replace(folded.ToString(), " "), @"\s+", " ").Trim();
    }

    /// <summary>Only the letters and digits of <see cref="Plain"/>, "ts" written as "c" (Epitsentr / Epicentr).</summary>
    public static string Letters(string name) => Regex.Replace(Plain(name).Replace("ts", "c"), "[^a-z0-9]", "");

    static IEnumerable<string> Words(string text) =>
        Regex.Split(Plain(text), "[^a-z0-9]+").Where(w => w.Length >= 3);

    /// <summary>How well a library league ("Ukrainian Premier League") fits where a club plays: the words they share, compared by their first five letters.</summary>
    static int LeagueFit(string folderLeague, params string?[] places)
    {
        var words = places.Where(p => p != null).SelectMany(p => Words(p!)).Select(w => w[..Math.Min(5, w.Length)]).ToHashSet();
        return Words(folderLeague).Count(w => words.Contains(w[..Math.Min(5, w.Length)]));
    }

    /// <summary>
    /// The folder a club should wear, best match first: its exact name, the same without accents and "FC", the same in letters
    /// only, and last the club's name starting with the folder's. With several equally good folders the league decides; with
    /// none to decide, nothing is chosen (<paramref name="ambiguous"/>). The weakest match is only trusted inside a league that fits.
    /// </summary>
    public static KitFolder? Choose(string club, string? league, string? nation, IReadOnlyList<KitFolder> folders, out bool ambiguous)
    {
        ambiguous = false;
        var plain = Plain(club);
        var letters = Letters(club);
        var tiers = new Func<KitFolder, bool>[]
        {
            f => string.Equals(f.Club, club, StringComparison.OrdinalIgnoreCase),
            f => Plain(f.Club) == plain,
            f => Letters(f.Club) == letters,
            f => Letters(f.Club) is { Length: >= 5 } k && letters.StartsWith(k, StringComparison.Ordinal) && LeagueFit(f.League, league, nation) > 0,
        };
        foreach (var tier in tiers)
        {
            var hits = folders.Where(tier).ToList();
            if (hits.Count == 0) continue;
            if (hits.Count == 1) return hits[0];
            var scored = hits.Select(h => (Folder: h, Fit: LeagueFit(h.League, league, nation))).OrderByDescending(h => h.Fit).ToList();
            if (scored[0].Fit > scored[1].Fit) return scored[0].Folder;
            ambiguous = true;
            return null;
        }
        return null;
    }

    // words that say what sort of club it is, not which: left out when two names are compared
    static readonly HashSet<string> Generic = new("nk hnk gnk fk ik bk sk sc cd cf fc ac as ss us sv tsv vfl vfb tsg ud sd rc rcd ca afc kks ks if sf ff kf kv ksv rsc fsv spvgg club futbol football fotbal klub kulubu spor sport sportif asociacion deportivo deportiva de da do del la el the".Split(' '));

    /// <summary>The distinctive words of a club's name, accents and club-type words taken off.</summary>
    static List<string> Core(string name) => Regex.Split(Plain(name), "[^a-z0-9]+").Where(w => w.Length > 0 && !Generic.Contains(w)).ToList();

    static bool SameWord(string a, string b) =>
        a == b || (Math.Min(a.Length, b.Length) >= 5 && Math.Abs(a.Length - b.Length) <= 3 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)));

    /// <summary>3: the same words; 2: all the words of the shorter name are in the longer (and say something); 0: no.</summary>
    static int Likeness(List<string> a, List<string> b)
    {
        var (small, big) = a.Count <= b.Count ? (a, b) : (b, a);
        if (!small.All(s => big.Any(x => SameWord(s, x)))) return 0;
        if (a.Count == b.Count && b.All(s => a.Any(x => SameWord(s, x)))) return 3;
        return small.Count >= 2 || small[0].Length >= 5 ? 2 : 0;
    }

    /// <summary>
    /// Gives every club that has no kit (or whose folder is gone from the library) the library's folder of that name. A kit chosen by
    /// hand and still in the library is left alone unless <paramref name="overwrite"/>. Each change is in the change log, so it can be undone.
    /// </summary>
    public static KitReport Assign(WorldDb db, string library, bool overwrite = false)
    {
        var folders = Scan(library);
        var have = folders.Select(f => f.Ref).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var clubs = db.Connection.Query<(long Id, string Name, string? League, string? Nation, string? Kit)>("""
            SELECT c.id, c.name, co.name, n.name, c.kit_folder
            FROM club c LEFT JOIN competition co ON co.id = c.competition_id LEFT JOIN nation n ON n.id = c.nation_id
            WHERE c.kind = 0 ORDER BY c.name
            """).ToList();
        int assigned = 0, kept = 0;
        var chosenFor = new Dictionary<long, KitFolder>();
        var tied = new HashSet<long>();
        var pending = new List<(long Id, string Name, string? League, string? Nation, string? Kit)>();
        foreach (var club in clubs)
        {
            if (!overwrite && club.Kit != null && have.Contains(club.Kit)) { kept++; continue; }
            var chosen = Choose(club.Name, club.League, club.Nation, folders, out var tie);
            if (chosen != null) chosenFor[club.Id] = chosen;
            else { pending.Add(club); if (tie) tied.Add(club.Id); }
        }

        // Pass 2: the world's names are often shorter than the library's ("Aalesund" / "Aalesunds FK", "Bjelovar" / "NK Bjelovar").
        // A library league belongs to the country of the clubs already matched into it; a club is then compared, by the distinctive
        // words of the names, with the unused folders of its own country's leagues and of leagues not yet placed.
        var byId = clubs.ToDictionary(c => c.Id);
        var taken = new HashSet<string>(clubs.Where(c => !chosenFor.ContainsKey(c.Id) && c.Kit != null && have.Contains(c.Kit) && !overwrite).Select(c => c.Kit!)
            .Concat(chosenFor.Values.Select(f => f.Ref)), StringComparer.OrdinalIgnoreCase);
        var coreOf = folders.ToDictionary(f => f.Ref, f => Core(f.Club), StringComparer.OrdinalIgnoreCase);
        for (var round = 0; round < 4 && pending.Count > 0; round++)
        {
            var leagueNation = folders.GroupBy(f => f.League).ToDictionary(g => g.Key, g =>
                clubs.Where(c => c.Nation != null && (chosenFor.TryGetValue(c.Id, out var f) ? f.Ref : (c.Kit != null && !overwrite ? c.Kit : null)) is { } r && g.Any(x => x.Ref == r))
                    .GroupBy(c => c.Nation!).OrderByDescending(n => n.Count()).Select(n => n.Key).FirstOrDefault());
            var free = folders.Where(f => !taken.Contains(f.Ref)).ToList();
            // club -> its single best folder at the best level of likeness (3 the same words, 2 one name inside the other)
            var wants = new List<(long Club, KitFolder Folder, int Level)>();
            foreach (var club in pending)
            {
                var core = Core(club.Name);
                if (core.Count == 0) continue;
                var level = 0;
                var best = new List<KitFolder>();
                foreach (var f in free)
                {
                    if (leagueNation.GetValueOrDefault(f.League) is { } nation && nation != club.Nation) continue;
                    var l = Likeness(core, coreOf[f.Ref]);
                    if (l == 0 || l < level) continue;
                    if (l > level) { level = l; best.Clear(); }
                    best.Add(f);
                }
                if (best.Count > 1)
                {
                    var fit = best.Select(f => (Folder: f, Fit: LeagueFit(f.League, club.League, club.Nation))).OrderByDescending(x => x.Fit).ToList();
                    if (fit[0].Fit > fit[1].Fit) best = [fit[0].Folder];
                }
                if (best.Count == 1) wants.Add((club.Id, best[0], level));
                else if (best.Count > 1) tied.Add(club.Id);
            }
            // a folder two clubs want goes to neither, and the better likeness goes first so a club's own name wins over a partial one
            var progress = false;
            foreach (var w in wants.GroupBy(x => x.Folder.Ref).Where(g => g.Count() == 1).Select(g => g.Single()).OrderByDescending(x => x.Level))
            {
                if (taken.Contains(w.Folder.Ref)) continue;
                chosenFor[w.Club] = w.Folder; taken.Add(w.Folder.Ref); tied.Remove(w.Club); progress = true;
            }
            foreach (var w in wants.GroupBy(x => x.Folder.Ref).Where(g => g.Count() > 1).SelectMany(g => g)) tied.Add(w.Club);
            pending = pending.Where(c => !chosenFor.ContainsKey(c.Id)).ToList();
            if (!progress) break;
        }

        int ambiguous = 0, unmatched = 0;
        List<string> ambiguousSample = [], unmatchedSample = [];
        using var tx = db.Connection.BeginTransaction();
        foreach (var club in clubs)
        {
            if (!chosenFor.TryGetValue(club.Id, out var chosen))
            {
                if (!overwrite && club.Kit != null && have.Contains(club.Kit)) continue;
                var label = $"{club.Name} ({club.League ?? club.Nation})";
                if (tied.Contains(club.Id)) { ambiguous++; if (ambiguousSample.Count < 40) ambiguousSample.Add(label); }
                else { unmatched++; if (unmatchedSample.Count < 40) unmatchedSample.Add(label); }
                continue;
            }
            if (chosen.Ref == club.Kit) { kept++; continue; }
            db.Update(Schemas.Club, club.Id, new Dictionary<string, object?> { ["kit_folder"] = chosen.Ref }, "kits", tx);
            assigned++;
        }
        tx.Commit();
        return new KitReport(library, folders.Count, clubs.Count, assigned, kept, ambiguous, unmatched, ambiguousSample, unmatchedSample);
    }
}
