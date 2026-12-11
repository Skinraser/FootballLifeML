using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// Where the app's own update stands.
/// </summary>
/// <param name="Current">The version running now.</param>
/// <param name="Installed">Whether this copy was installed by the installer and so can update itself; a copy run from Rider can't.</param>
/// <param name="State">none, checking, downloading, ready (downloaded, waiting for a restart) or error.</param>
/// <param name="Version">The version found, from checking on.</param>
/// <param name="Notes">What changed in it, as markdown: the commits since the version before.</param>
/// <param name="Progress">The download, 0–100.</param>
/// <param name="Error">Why the last check or download failed.</param>
public sealed record UpdateStatus(string Current, bool Installed, string State, string? Version = null, string? Notes = null,
                                  int Progress = 0, string? Error = null);

/// <summary>
/// The app updating itself. The desktop shell gives the real one (Velopack, from the GitHub
/// releases); everything else — the tests, a browser on --no-window — gets <see cref="NoUpdates"/>.
/// </summary>
public interface IAppUpdates
{
    UpdateStatus Status { get; }

    /// <summary>Looks for a newer version now, and downloads it if there is one.</summary>
    Task Check();

    /// <summary>Installs the downloaded version and starts it again: the app closes.</summary>
    void ApplyAndRestart();

    /// <summary>Closes the app and starts it again as it is: a downloaded world is installed as it starts.</summary>
    void Restart();
}

/// <summary>An app that doesn't update itself: one run from a checkout.</summary>
public sealed class NoUpdates : IAppUpdates
{
    public UpdateStatus Status { get; } = new(AppVersion.Current, false, "none");
    public Task Check() => Task.CompletedTask;
    public void ApplyAndRestart() => throw new InvalidOperationException("this copy of the app wasn't installed, so it can't update itself");
    public void Restart() => throw new InvalidOperationException("close the app and open it again to install the new world");
}

public static class AppVersion
{
    /// <summary>The version the app was built as (Directory.Build.props, or the release's tag), without the commit after the +.</summary>
    public static string Current { get; } =
        (typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];
}

public static class UpdateEndpoints
{
    public static void MapUpdates(RouteGroupBuilder api, ApiApp app)
    {
        api.MapGet("/update", (IAppUpdates u) => u.Status);
        api.MapGet("/world-update", (WorldUpdates w) => w.Status);
        api.MapPost("/world-update/check", async (WorldUpdates w) =>
        {
            await w.Check();
            return w.Status;
        });

        api.MapPost("/update/check", async (IAppUpdates u) =>
        {
            await u.Check();
            return u.Status;
        });

        // the app's update and the world's, whichever are downloaded: a new app restarts into
        // itself and installs the world as it starts; a world alone restarts the app as it is
        api.MapPost("/update/apply", async (IAppUpdates u, WorldUpdates world, World w) =>
        {
            var appReady = u.Status.State == "ready";
            if (!appReady && world.Status.State != "ready") throw new InvalidOperationException("there is no downloaded update to install");
            // whatever the database is in the middle of — a day of the world, a save — is finished
            // first: the app is about to close under it
            await w.Run(_ => 0, changesWorld: false);
            if (appReady) u.ApplyAndRestart();
            else u.Restart();
            return Results.Accepted();
        });

        if (app != ApiApp.Database) return;
        api.MapPost("/world/publish", (WorldPublishJob job, World w, PublishRequest r) =>
        {
            if (r.Token != null) WorldPublishJob.SaveToken(r.Token);
            if (!job.Start(w, r.Notes)) throw new InvalidOperationException("the world is already being published");
            return Results.Accepted();
        });
        api.MapGet("/world/publish", (WorldPublishJob job) => job.State());
    }

    public sealed record PublishRequest(string? Notes, string? Token = null);
}
