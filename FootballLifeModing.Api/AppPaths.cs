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

    /// <summary>Country names, codes and confederations by FL26 id, beside the structures.</summary>
    public static string NationsFile => Path.Combine(Path.GetDirectoryName(StructuresDir)!, "nations.csv");

    /// <summary>The NewLife release in the checkout, offered as the default import folder.</summary>
    public static string? NewLifeInCheckout =>
        Checkout is { } c ? Directory.GetDirectories(c, "NewLife-*").Order().LastOrDefault() : null;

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
