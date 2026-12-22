using FootballLifeModing.Api;
using Microsoft.Extensions.Hosting;
using Photino.NET;

namespace FootballLifeModing.Shell;

/// <param name="Title">The window's title.</param>
/// <param name="App">Which API and UI it runs.</param>
/// <param name="DefaultUrl">Where the API listens unless FL26_API_URL says otherwise.</param>
/// <param name="UiDir">The built Angular app, if it's built.</param>
/// <param name="UiProject">The Angular project, for the "not built" page.</param>
/// <param name="DevServer">Its `npm run` script for live reload, for the "not built" page.</param>
public sealed record ShellOptions(string Title, ApiApp App, string DefaultUrl, string? UiDir, string UiProject, string DevServer);

/// <summary>
/// What the database app and the career app share: the local API (with the built Angular UI) in the
/// background, and a native window showing it, with the gamepad. Settings, all optional:
///   FL26_DB       the database file (default AppPaths.DefaultDatabase)
///   FL26_API_URL  where the API listens
///   FL26_UI_URL   what the window shows instead of the built UI, e.g. http://localhost:4200
///                 while `npm start` serves the Angular app with live reload
///   --no-window   run only the API and UI, for a browser
/// </summary>
public static class DesktopShell
{
    /// <summary>
    /// Waits for the address to answer, so the window is never pointed at a server that is not up
    /// yet. It gives up after a few seconds and loads anyway: a window showing an error is better
    /// than no window, and the usual reason for not answering is that something else holds the port.
    /// </summary>
    static void WaitUntilAnswering(string url)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var until = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < until)
        {
            try
            {
                using var answer = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                if (answer.IsSuccessStatusCode) return;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                // not listening yet
            }
            Thread.Sleep(100);
        }
    }

    public static void Run(ShellOptions o, string[] args)
    {
        // (each app's Main has called VelopackApp.Build().Run() before this: see AppUpdater)
        WaitForThePreviousRun(args);
        args = WithoutAfterPid(args).ToArray();
        AppPaths.SeedDataDir();

        var apiUrl = Environment.GetEnvironmentVariable("FL26_API_URL") ?? o.DefaultUrl;
        var uiUrl = Environment.GetEnvironmentVariable("FL26_UI_URL");
        var pad = new PadEvents();
        var db = Environment.GetEnvironmentVariable("FL26_DB") ?? AppPaths.DefaultDatabase;
        // a world downloaded earlier goes in now, before anything has the database open
        WorldUpdates.InstallPending(db, Path.GetDirectoryName(Path.GetFullPath(AppPaths.StructuresDir))!, AppPaths.BadgesDir, AppPaths.SnapshotsDir, AppPaths.KitsDir);
        // the updater closes the app to put a new version in place: the window when there is one, else the server
        PhotinoWindow? shownWindow = null;
        var created = false;
        Microsoft.AspNetCore.Builder.WebApplication? host = null;
        using var updates = new AppUpdater(() =>
        {
            if (shownWindow != null && created) shownWindow.Invoke(shownWindow.Close);
            else host?.Lifetime.StopApplication();
        });
        var api = host = ApiHost.Build(new ApiOptions(db, AppPaths.StructuresDir, apiUrl, o.UiDir, App: o.App), pad, updates);
        api.Start();

        if (args.Contains("--no-window"))
        {
            Console.WriteLine($"API and UI on {apiUrl}");
            api.WaitForShutdown();
            return;
        }

        var window = new PhotinoWindow()
            .SetTitle(o.Title)
            .SetUseOsDefaultSize(false)
            .SetSize(OpenWidth, OpenHeight)
            .Center()
#if DEBUG
            .SetDevToolsEnabled(true)
#endif
            ;
        // The window gets one go at the address: a web view that asks before the server is
        // listening shows nothing at all and never asks again. So the server is waited for first.
        var shown = uiUrl ?? apiUrl;
        if (uiUrl != null || o.UiDir != null)
        {
            WaitUntilAnswering(shown);
            // The web view keeps its own cache for the address it is given, and it survives the
            // app being closed. A page cached while the UI was half-built is then shown again at
            // every start, for ever, however healthy the server is. A different address each time
            // has no such history, and the UI ignores the query string.
            window.Load(new Uri($"{shown.TrimEnd('/')}/?start={DateTime.UtcNow.Ticks}"));
        }
        else window.LoadRawString(NotBuilt(o));

        // The pad polls on a timer from the first 100 ms, and Photino only has a native window once WaitForClose starts its
        // message loop: an Invoke before that is an access violation. So the pad is ignored until the window says it exists.
        shownWindow = window;
        window.RegisterWindowCreatedHandler((_, _) =>
        {
            FitToScreen(window);
            created = true;
        });
        using (new GamepadService(pad, action => { if (created) window.Invoke(action); }))
            window.WaitForClose();
        api.StopAsync().GetAwaiter().GetResult();
    }

    /// <summary>
    /// The size the window opens at, in the UI's own pixels: what the screens are laid out for.
    /// </summary>
    const int OpenWidth = 1440, OpenHeight = 900;

    /// <summary>
    /// Fits the window to the screen it opened on. A fixed size ran off a smaller screen (a laptop
    /// at 1366×768, or a Mac whose 900-point screen loses the menu bar and the dock), and on
    /// Windows a scaled display got a window too small for the UI, because Windows sizes are
    /// device pixels. So the size is worked out against the screen's work area, at its scale, and
    /// a screen that can't hold it gets the window maximised instead.
    /// </summary>
    static void FitToScreen(PhotinoWindow window)
    {
        try
        {
            var monitors = window.Monitors;
            if (monitors.Count == 0) return;
            var at = window.Location;
            var size = window.Size;
            var centre = new System.Drawing.Point(at.X + size.Width / 2, at.Y + size.Height / 2);
            var screen = monitors.FirstOrDefault(m => m.MonitorArea.Contains(centre), monitors[0]);
            var work = screen.WorkArea;
            if (work.Width <= 0 || work.Height <= 0) return;

            // macOS and Linux size windows in points already; Windows in device pixels
            var scale = OperatingSystem.IsWindows() && screen.Scale > 0 ? screen.Scale : 1.0;
            var width = (int)Math.Round(OpenWidth * scale);
            var height = (int)Math.Round(OpenHeight * scale);

            // room for the window's own frame and a little ground round it
            if (width > work.Width * 0.95 || height > work.Height * 0.95)
            {
                window.Maximized = true;
                return;
            }
            window.Size = new System.Drawing.Size(width, height);
            window.Centered = true;
        }
        catch (Exception e)
        {
            // a window at the old size is better than no window
            Console.Error.WriteLine($"Could not fit the window to the screen: {e.Message}");
        }
    }

    /// <summary>The argument a restart passes: the process to wait for, which still has the port and the database.</summary>
    public const string AfterPid = "--after-pid";

    public static IEnumerable<string> WithoutAfterPid(IEnumerable<string> args)
    {
        var skip = false;
        foreach (var a in args)
        {
            if (skip) { skip = false; continue; }
            if (a == AfterPid) { skip = true; continue; }
            yield return a;
        }
    }

    static void WaitForThePreviousRun(string[] args)
    {
        var at = Array.IndexOf(args, AfterPid);
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out var pid)) return;
        try
        {
            using var previous = System.Diagnostics.Process.GetProcessById(pid);
            previous.WaitForExit(TimeSpan.FromSeconds(60));
        }
        catch (ArgumentException) { }   // already gone
    }

    static string NotBuilt(ShellOptions o) => $"""
        <html><body style="background:#0e1116;color:#e6edf3;font:16px -apple-system,Segoe UI,sans-serif;padding:40px">
        <h2>The UI isn't built yet</h2>
        <p>In FootballLifeModing.Ui run <code>npm install</code> and <code>npx ng build {o.UiProject}</code>, then start the app again.
        Or run <code>npm run {o.DevServer}</code> and set FL26_UI_URL to the address it prints, for live reload.</p>
        </body></html>
        """;
}
