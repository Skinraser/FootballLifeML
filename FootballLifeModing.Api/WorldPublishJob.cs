using System.Diagnostics;
using System.Text;
using Dapper;

namespace FootballLifeModing.Api;

/// <summary>
/// Publishing the world from the machine where it is edited (docs/world-updates.md): the
/// database is stamped with a version and copied, packed with the structures, additions,
/// nations.csv and — when they changed — the crests, and uploaded to the repository's "world"
/// release with the GitHub CLI. The devices find it there within a few hours, or as soon as an
/// app opens.
///
/// gh writes as the account of a token, not necessarily the one gh is signed in to: a Mac can
/// hold several GitHub accounts, and only one of them may write to the repository. The token is,
/// in order: FL26_PUBLISH_TOKEN; the one pasted in the Publish panel (kept in the user's own
/// folder, never in the checkout); gh's own account named like the repository's owner; gh's
/// active account. Before anything is uploaded the account is checked for write access.
/// </summary>
public sealed class WorldPublishJob(IHttpClientFactory http)
{
    readonly object _lock = new();
    readonly List<string> _log = [];
    Task? _running;
    string? _error;
    string? _published;

    public object State()
    {
        lock (_lock)
            return new { running = _running is { IsCompleted: false }, log = _log.ToList(), error = _error, version = _published, tokenSaved = File.Exists(TokenFile) };
    }

    /// <summary>The pasted token, in the user's own folder: outside the checkout, readable by them alone.</summary>
    static string TokenFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "fl26", "publish-token");

    /// <summary>Keeps a pasted token for later publishes; an empty one forgets it.</summary>
    public static void SaveToken(string token)
    {
        token = token.Trim();
        if (token.Length == 0)
        {
            File.Delete(TokenFile);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, token);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(TokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    void Log(string line)
    {
        lock (_lock) _log.Add(line);
    }

    public bool Start(World world, string? notes)
    {
        lock (_lock)
        {
            if (_running is { IsCompleted: false }) return false;
            _log.Clear();
            _error = null;
            _published = null;
            _running = Task.Run(async () =>
            {
                try
                {
                    var version = await Publish(world, notes);
                    lock (_lock) _published = version;
                }
                catch (Exception e)
                {
                    lock (_lock) _error = e.Message;
                }
            });
            return true;
        }
    }

    async Task<string> Publish(World world, string? notes)
    {
        var repo = GithubWorldFeed.DefaultRepository;
        var found = FindGh() ?? throw new InvalidOperationException("the GitHub CLI (gh) isn't installed: brew install gh");
        var slug = new Uri(repo).AbsolutePath.Trim('/');
        var gh = new GhCli(found, await Token(found, slug.Split('/')[0]));

        var account = (await gh.Try("api", "user", "--jq", ".login"))?.Trim()
            ?? throw new InvalidOperationException("no GitHub account to publish with: paste a token of the repository's account in the Publish panel");
        var push = (await gh.Try("api", $"repos/{slug}", "--jq", ".permissions.push"))?.Trim();
        if (push != "true")
            throw new InvalidOperationException($"the GitHub account {account} can't write to {slug}: paste a token of an account that can (the Publish panel keeps it)");
        Log($"Publishing as {account}.");

        Log("Reading what is published now…");
        WorldManifest? previous = null;
        try { previous = await new GithubWorldFeed(http.CreateClient(), repo).Manifest(CancellationToken.None); }
        catch (HttpRequestException) { }

        var now = DateTime.Now;
        var version = WorldPackage.NewVersion(now);
        var publishedAt = WorldPackage.EditLogTime(now);
        var outDir = Path.Combine(AppPaths.DataDir, "world-publish", version);
        var copy = Path.Combine(outDir, "world.fl26db");
        Directory.CreateDirectory(outDir);

        Log($"Copying the world as {version}…");
        var summary = await world.Run(db =>
        {
            var since = previous?.PublishedAt;
            var edits = db.Connection.Query<(string Entity, long N)>("""
                SELECT entity, count(*) FROM edit_log WHERE @since IS NULL OR at > @since GROUP BY entity ORDER BY count(*) DESC
                """, new { since }).ToList();
            // stamped in the world itself, so a device knows which version it has and which edits are its own
            db.SetMeta("world_version", version);
            db.SetMeta("world_published_at", publishedAt);
            WorldPackage.CopyDatabase(db, copy);
            return edits;
        });

        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(notes)) text.AppendLine(notes.Trim()).AppendLine();
        text.Append(summary.Count == 0
            ? "No edits in the database since the last world."
            : $"{summary.Sum(e => e.N):N0} edits since the last world: " + string.Join(", ", summary.Select(e => $"{e.Entity} {e.N:N0}")) + ".");

        Log("Packing…");
        var dataRoot = Path.GetDirectoryName(Path.GetFullPath(world.Structures.Dir))!;
        var manifest = WorldPackage.Pack(copy, dataRoot, AppPaths.BadgesDir, outDir, version, publishedAt, text.ToString(), previous, AppPaths.KitsDir, Log);
        File.Delete(copy);
        Log($"World {Mb(manifest.World.Size)}" + (manifest.Badges is { } b
            ? b.File == previous?.Badges?.File ? ", crests unchanged" : $", crests {Mb(b.Size)}"
            : ", no crests")
            + (manifest.Kits is { Count: > 0 } kitZips
                ? kitZips[0].File == previous?.Kits?.FirstOrDefault()?.File ? ", kits unchanged" : $", kits {Mb(kitZips.Sum(z => z.Size))} in {kitZips.Count} files"
                : ", no kits"));

        if (await gh.Try("release", "view", GithubWorldFeed.Tag, "-R", repo, "--json", "name") == null)
        {
            Log("Making the world release…");
            await gh.Run("release", "create", GithubWorldFeed.Tag, "-R", repo, "--title", "World", "--latest=false",
                "--notes", "The published world: the apps download world.json and the files it names. Published from the database app.");
        }

        Log("Uploading…");
        var files = new List<string> { Path.Combine(outDir, manifest.World.File) };
        if (manifest.Badges is { } badges && File.Exists(Path.Combine(outDir, badges.File))) files.Add(Path.Combine(outDir, badges.File));
        foreach (var kitFile in manifest.Kits ?? []) if (File.Exists(Path.Combine(outDir, kitFile.File))) files.Add(Path.Combine(outDir, kitFile.File));
        // the manifest last: a device reading it finds every file it names already there
        await gh.Run(["release", "upload", GithubWorldFeed.Tag, "-R", repo, "--clobber", .. files]);
        await gh.Run("release", "upload", GithubWorldFeed.Tag, "-R", repo, "--clobber", Path.Combine(outDir, WorldPackage.ManifestFile));
        await gh.Run("release", "edit", GithubWorldFeed.Tag, "-R", repo, "--notes", $"World {version}\n\n{text}");

        // the files of older worlds go, but the one before stays: a device half way through downloading it can finish
        var keep = new HashSet<string> { WorldPackage.ManifestFile, manifest.World.File };
        if (manifest.Badges != null) keep.Add(manifest.Badges.File);
        foreach (var kitFile in manifest.Kits ?? []) keep.Add(kitFile.File);
        if (previous != null) keep.Add(previous.World.File);
        var assets = await gh.Run("release", "view", GithubWorldFeed.Tag, "-R", repo, "--json", "assets", "-q", ".assets[].name") ?? "";
        foreach (var old in assets.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(a => !keep.Contains(a)))
            await gh.Try("release", "delete-asset", GithubWorldFeed.Tag, old, "-R", repo, "-y");

        Directory.Delete(outDir, true);
        Log($"Published world {version}.");
        return version;
    }

    static string Mb(long bytes) => $"{bytes / 1024.0 / 1024.0:0.0} MB";

    /// <summary>gh, wherever it is: an app started from Rider or the Dock doesn't have the shell's PATH.</summary>
    static string? FindGh()
    {
        var name = OperatingSystem.IsWindows() ? "gh.exe" : "gh";
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Concat(["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", @"C:\Program Files\GitHub CLI"]);
        return dirs.Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
    }

    /// <summary>The token gh writes with, or null for gh's active account.</summary>
    static async Task<string?> Token(string gh, string owner)
    {
        if (Environment.GetEnvironmentVariable("FL26_PUBLISH_TOKEN") is { Length: > 0 } env) return env.Trim();
        if (File.Exists(TokenFile) && File.ReadAllText(TokenFile).Trim() is { Length: > 0 } saved) return saved;
        // an account of gh's named like the owner, without switching gh's active one
        var own = (await new GhCli(gh, null).Try("auth", "token", "-h", "github.com", "-u", owner))?.Trim();
        return string.IsNullOrEmpty(own) ? null : own;
    }

    /// <summary>gh, writing as the given token (or its active account when there is none).</summary>
    sealed class GhCli(string gh, string? token)
    {
        /// <summary>Runs gh; its output. A failure is the publish's error.</summary>
        public Task<string?> Run(params string[] args) => Exec(args, allowFail: false);

        /// <summary>Runs gh; its output, or null when it failed.</summary>
        public Task<string?> Try(params string[] args) => Exec(args, allowFail: true);

        async Task<string?> Exec(string[] args, bool allowFail)
        {
            var start = new ProcessStartInfo(gh) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in args) start.ArgumentList.Add(a);
            if (token != null) start.Environment["GH_TOKEN"] = token;
            using var p = Process.Start(start) ?? throw new InvalidOperationException("gh didn't start");
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            if (p.ExitCode == 0) return await output;
            if (allowFail) return null;
            throw new InvalidOperationException($"gh {string.Join(' ', args.Take(2))} failed: {(await error).Trim()}");
        }
    }
}
