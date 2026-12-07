using System.Diagnostics;
using System.Text.Json;

namespace FootballLifeModing.GameLink;

/// <summary>
/// Plays an exported match: starts play_career_match.ps1, which drives the game and writes the
/// result file the <see cref="ResultImporter"/> takes. One match at a time. The script isn't
/// stopped when the app closes: its result waits in the results folder.
/// </summary>
public sealed class MatchRunner
{
    const int OutputKept = 20;

    /// <param name="Stage">The runner's own step (to_team_selection … waiting_match, collecting, done, failed), once it has written one.</param>
    /// <param name="ExitCode">The script's, once it has ended: 0 when the result was delivered.</param>
    public sealed record State(bool Running, long? FixtureId, string? Stage, string? Message, int? ExitCode, string? StartedAt, List<string> Output);

    readonly Lock _lock = new();
    readonly List<string> _output = [];
    Process? _process;
    string? _statusFile, _startedAt;
    long? _fixtureId;
    int? _exitCode;

    public bool Running { get { lock (_lock) return _process != null; } }

    public void EnsureIdle()
    {
        if (Running) throw new InvalidOperationException("a match is being played: wait for it to finish");
    }

    /// <summary>Starts the match last exported to <see cref="GameLinkConfig.SquadFile"/>.</summary>
    public void Start(GameLinkConfig config, long fixtureId)
    {
        var runner = config.Runner ?? throw new InvalidOperationException("the link isn't set up for the match runner");
        if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("the match runner works on Windows only");
        if (!File.Exists(runner.Script)) throw new InvalidOperationException($"{runner.Script} doesn't exist: set the link up again");
        if (!File.Exists(config.SquadFile)) throw new InvalidOperationException("export the match first");

        var info = new ProcessStartInfo("powershell")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", runner.Script, "-Squad", config.SquadFile, "-RunnerDir", runner.RunnerDir,
                     "-GameDir", config.GameDir })
            info.ArgumentList.Add(a);

        lock (_lock)
        {
            if (_process != null) throw new InvalidOperationException("a match is being played: wait for it to finish");
            // an earlier run's progress must not read as this one's
            File.Delete(config.RunStatusFile);
            _output.Clear();
            _exitCode = null;
            var process = new Process { StartInfo = info };
            process.OutputDataReceived += (_, e) => Keep(e.Data);
            process.ErrorDataReceived += (_, e) => Keep(e.Data);
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _process = process;
            _fixtureId = fixtureId;
            _statusFile = config.RunStatusFile;
            _startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _ = Finished(process);
        }
    }

    async Task Finished(Process process)
    {
        // waits for the last of the output too
        await process.WaitForExitAsync();
        lock (_lock)
        {
            _exitCode = process.ExitCode;
            _process = null;
        }
        process.Dispose();
    }

    void Keep(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_lock)
        {
            _output.Add(line);
            if (_output.Count > OutputKept) _output.RemoveAt(0);
        }
    }

    public State Current()
    {
        lock (_lock)
        {
            var (stage, message) = ReadStatus(_statusFile);
            return new State(_process != null, _fixtureId, stage, message, _exitCode, _startedAt, [.. _output]);
        }
    }

    static (string? Stage, string? Message) ReadStatus(string? file)
    {
        if (file == null || !File.Exists(file)) return (null, null);
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            string? Text(string name) => json.RootElement.TryGetProperty(name, out var v) ? v.GetString() : null;
            return (Text("state"), Text("message"));
        }
        // the script is replacing the file as it is read: the next look gets it
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return (null, null); }
    }
}
