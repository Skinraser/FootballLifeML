namespace FootballLifeModing.Api;

/// <summary>Where the app keeps its database, snapshots, structures and the built UI.</summary>
public static class AppPaths
{
    /// <summary>
    /// ~/Library/Application Support/FL26Database on macOS, %APPDATA%\FL26Database on Windows:
    /// the world both apps read. It was called FL26CareerMode once, which said the career when it
    /// meant the database, so a folder of that name left over from then is still used as it is.
    /// </summary>
    public static string DataDir { get; } = Named("FL26Database") is { } now && !Directory.Exists(now) && Directory.Exists(Named("FL26CareerMode"))
        ? Named("FL26CareerMode")
        : Named("FL26Database");

    static string Named(string folder) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folder);

    public static string DefaultDatabase => Path.Combine(DataDir, "world.fl26db");
    public static string SnapshotsDir => Path.Combine(DataDir, "snapshots");

    /// <summary>The saved careers, one database a save (Api.SaveStore).</summary>
    public static string SavesDir => Path.Combine(DataDir, "saves");

    /// <summary>The checkout this app runs from, if it runs from one (found by the .sln file).</summary>
    public static string? Checkout
    {
        get
        {
            for (var dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir))
                if (File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) return dir;
            return null;
        }
    }

    /// <summary>The league structure files: the checkout's data/structures (so edits land in the repo), else beside the database.</summary>
    public static string StructuresDir => Checkout is { } c ? Path.Combine(c, "data", "structures") : Path.Combine(DataDir, "structures");

    /// <summary>
    /// The crests and flags, one file per id, in the checkout's data/badges so they are part of
    /// the project (and can later be put into FL26); beside the database otherwise.
    /// </summary>
    public static string BadgesDir => Checkout is { } c ? Path.Combine(c, "data", "badges") : Path.Combine(DataDir, "badges");

    /// <summary>
    /// The game's kit library as copied out of Mod Studio's Megapack (Clubs → Extract kits): the checkout's data/kits, beside the
    /// database otherwise. The copy itself is in its _FL26Megapack folder, laid out League\Club like the game's.
    /// </summary>
    public static string KitsDir => Checkout is { } c ? Path.Combine(c, "data", "kits") : Path.Combine(DataDir, "kits");

    /// <summary>Country names, codes and confederations by FL26 id, beside the structures.</summary>
    public static string NationsFile => Path.Combine(Path.GetDirectoryName(StructuresDir)!, "nations.csv");

    /// <summary>The NewLife release in the checkout, offered as the default import folder.</summary>
    public static string? NewLifeInCheckout =>
        Checkout is { } c ? Directory.GetDirectories(c, "NewLife-*").Order().LastOrDefault() : null;

    /// <summary>
    /// An installed app has no checkout, so its structures, additions and country names live in the
    /// data folder. The first time it runs, they are copied there from the ones it was built with
    /// (the release puts them in "seed" next to the app); after that they are never overwritten,
    /// as they are the user's to edit. A copy run from a checkout uses the checkout's and needs none.
    /// </summary>
    public static void SeedDataDir()
    {
        var seed = Path.Combine(AppContext.BaseDirectory, "seed");
        if (Checkout != null || !Directory.Exists(seed)) return;
        Directory.CreateDirectory(DataDir);
        foreach (var dir in Directory.GetDirectories(seed))
        {
            var target = Path.Combine(DataDir, Path.GetFileName(dir));
            if (!Directory.Exists(target)) CopyDir(dir, target);
        }
        foreach (var file in Directory.GetFiles(seed))
        {
            var target = Path.Combine(DataDir, Path.GetFileName(file));
            if (!File.Exists(target)) File.Copy(file, target);
        }
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyDir(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    /// <summary>The database's built Angular app.</summary>
    public static string? DatabaseUiDir => UiDirOf("fl26-database");

    /// <summary>The career's built Angular app.</summary>
    public static string? CareerUiDir => UiDirOf("fl26-career");

    /// <summary>A built Angular app: wwwroot next to the app when published, else the checkout's build output.</summary>
    static string? UiDirOf(string project)
    {
        var published = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (File.Exists(Path.Combine(published, "index.html"))) return published;
        var built = Checkout is { } c ? Path.Combine(c, "FootballLifeModing.Ui", "dist", project, "browser") : null;
        return built != null && File.Exists(Path.Combine(built, "index.html")) ? built : null;
    }
}
