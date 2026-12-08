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
        int assigned = 0, kept = 0, ambiguous = 0, unmatched = 0;
        List<string> ambiguousSample = [], unmatchedSample = [];
        using var tx = db.Connection.BeginTransaction();
        foreach (var club in clubs)
        {
            if (!overwrite && club.Kit != null && have.Contains(club.Kit)) { kept++; continue; }
            var chosen = Choose(club.Name, club.League, club.Nation, folders, out var tie);
            if (chosen == null)
            {
                if (tie) { ambiguous++; if (ambiguousSample.Count < 40) ambiguousSample.Add($"{club.Name} ({club.League ?? club.Nation})"); }
                else { unmatched++; if (unmatchedSample.Count < 40) unmatchedSample.Add($"{club.Name} ({club.League ?? club.Nation})"); }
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
