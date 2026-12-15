using FootballLifeModing.Api;
using Velopack;
using Velopack.Sources;

namespace FootballLifeModing.Shell;

/// <summary>
/// The app keeping itself up to date from the GitHub releases (Velopack). An installed copy looks
/// a few seconds after it opens and every few hours after that; a newer version is downloaded in
/// the background, and the UI then asks whether to restart into it. One not installed when you
/// close the app is installed as it closes, so "Later" never means "never".
///
/// A copy run from Rider or a checkout isn't installed and does nothing here.
///
/// Settings, both optional: FL26_UPDATE_REPO (another repository to update from) and
/// FL26_UPDATE_TOKEN (a read-only token, for a private one).
/// </summary>
public sealed class AppUpdater : IAppUpdates, IDisposable
{
    static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(5);
    static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    readonly UpdateManager? _manager;
    readonly Action _quit;
    readonly SemaphoreSlim _checking = new(1, 1);
    readonly CancellationTokenSource _stop = new();
    UpdateInfo? _ready;
    bool _applying;

    public UpdateStatus Status { get; private set; }

    /// <param name="quit">Closes the app (the window), so the installer can replace its files.</param>
    public AppUpdater(Action quit)
    {
        _quit = quit;
        try
        {
            var source = new GithubSource(GithubWorldFeed.DefaultRepository,
                Environment.GetEnvironmentVariable("FL26_UPDATE_TOKEN"), prerelease: false);
            var manager = new UpdateManager(source);
            if (manager.IsInstalled) _manager = manager;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Updates are off: {e.Message}");
        }
        Status = new UpdateStatus(_manager?.CurrentVersion?.ToString() ?? AppVersion.Current, _manager != null, "none");
        if (_manager != null) _ = Loop();
    }

    async Task Loop()
    {
        try
        {
            await Task.Delay(FirstLook, _stop.Token);
            while (!_stop.IsCancellationRequested)
            {
                await Check();
                await Task.Delay(Every, _stop.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task Check()
    {
        if (_manager == null || _ready != null) return;
        if (!await _checking.WaitAsync(0)) return;   // one already under way
        try
        {
            Status = Status with { State = "checking", Error = null };
            var found = await _manager.CheckForUpdatesAsync();
            if (found == null)
            {
                Status = Status with { State = "none" };
                return;
            }
            var target = found.TargetFullRelease;
            Status = Status with { State = "downloading", Version = target.Version.ToString(), Notes = target.NotesMarkdown, Progress = 0 };
            await _manager.DownloadUpdatesAsync(found, p => Status = Status with { Progress = p }, _stop.Token);
            _ready = found;
            Status = Status with { State = "ready", Progress = 100 };
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            // no network, GitHub down, a release half uploaded: it is tried again at the next look
            Status = Status with { State = "error", Error = e.Message };
        }
        finally
        {
            _checking.Release();
        }
    }

    public void ApplyAndRestart()
    {
        if (_manager == null || _ready == null) throw new InvalidOperationException("there is no downloaded update to install");
        _applying = true;
        // Update.exe waits for this process to end, swaps the files and starts the new version
        _manager.WaitExitThenApplyUpdates(_ready.TargetFullRelease, silent: false, restart: true);
        _quit();
    }

    /// <summary>
    /// Starts this app again as it is, once this one has closed (--after-pid): how a downloaded
    /// world is installed, as the app starts, without a new version of the app.
    /// </summary>
    public void Restart()
    {
        var path = Environment.ProcessPath ?? throw new InvalidOperationException("can't tell how this app was started: close it and open it again");
        var start = new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = false };
        // run as `dotnet FL26Career.dll` (from Rider): the dll is the first argument
        if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        foreach (var a in DesktopShell.WithoutAfterPid(Environment.GetCommandLineArgs().Skip(1))) start.ArgumentList.Add(a);
        start.ArgumentList.Add(DesktopShell.AfterPid);
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        System.Diagnostics.Process.Start(start);
        _applying = true;
        _quit();
    }

    /// <summary>The app is closing: a downloaded version not installed yet is installed now, without starting it.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        if (_manager != null && _ready != null && !_applying)
        {
            try { _manager.WaitExitThenApplyUpdates(_ready.TargetFullRelease, silent: true, restart: false); }
            catch (Exception e) { Console.Error.WriteLine($"The update wasn't installed: {e.Message}"); }
        }
    }
}
