using FootballLifeModing.Data;

namespace FootballLifeModing.GameLink;

/// <param name="Script">play_career_match.ps1 (tools/game-bridge in this checkout).</param>
/// <param name="RunnerDir">The folder run_match.ps1 runs from.</param>
public sealed record RunnerSetup(string Script, string RunnerDir);

/// <summary>
/// Sets the link up for the match runner, which writes the squads into the running game's two test
/// clubs. Nothing in the game's files changes: the app only needs the folder its results go to.
/// </summary>
public static class RunnerInstaller
{
    public const string DefaultRunnerDir = @"C:\Games\spfl26\FL26CE";
    public const string ScriptName = "play_career_match.ps1";

    // run_match.ps1's two clubs (the first two of "App Test League", built 2026-12-02; before that App Test Clubs 01 and 02,
    // team ids 71581 and 71582) and the player ids it writes the squads into
    // (the world's fl26playerids.json: "App Test League/0" is 186775-186804 and "/1" 186805-186834; the builder numbers the clubs' players backwards)
    const uint HomeTeam = 71583, AwayTeam = 71584, HomeFirstPlayer = 186775, AwayFirstPlayer = 186805;

    public sealed record Report(GameLinkConfig Config, List<string> Log, List<string> Warnings);

    public static Report Install(WorldDb db, string gameDir, string? runnerDir = null, string? script = null)
    {
        var siderDir = Path.Combine(gameDir, "SiderAddons");
        if (!Directory.Exists(siderDir)) throw new InvalidOperationException($"{gameDir} has no SiderAddons folder");
        runnerDir = string.IsNullOrWhiteSpace(runnerDir) ? DefaultRunnerDir : runnerDir.Trim();
        if (!File.Exists(Path.Combine(runnerDir, "run_match.ps1"))) throw new InvalidOperationException($"{runnerDir} has no run_match.ps1");
        script = string.IsNullOrWhiteSpace(script) ? FindScript() : script.Trim();
        if (script == null || !File.Exists(script)) throw new InvalidOperationException($"{ScriptName} wasn't found: give its path (tools\\game-bridge\\FL26CE in the app's checkout)");

        static List<uint> Slots(uint first) => Enumerable.Range(0, RunnerSquad.SideSize).Select(i => first + (uint)i).ToList();
        var config = new GameLinkConfig(gameDir, siderDir, "", HomeTeam, AwayTeam, Slots(HomeFirstPlayer), Slots(AwayFirstPlayer),
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), new RunnerSetup(Path.GetFullPath(script), runnerDir));
        Directory.CreateDirectory(config.ImportedDir);
        config.Save(db);
        return new Report(config,
            [$"Matches are played by {config.Runner!.Script} with {runnerDir}", $"Results come back to {config.ResultsDir}", "No game files were changed"],
            ["Abilities go into the game's slots as the career has them (typical for the position where it has none), and your eleven play in the game's own 3-5-2",
             "The competition's match length, extra time and penalties aren't set in the game"]);
    }

    /// <summary>The checkout's script, looked for upwards from where the app runs.</summary>
    static string? FindScript()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "tools", "game-bridge", "FL26CE", ScriptName);
            if (File.Exists(path)) return path;
        }
        return null;
    }
}
