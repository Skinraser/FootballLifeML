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
}

/// <summary>An app that doesn't update itself: one run from a checkout.</summary>
public sealed class NoUpdates : IAppUpdates
{
    public UpdateStatus Status { get; } = new(AppVersion.Current, false, "none");
    public Task Check() => Task.CompletedTask;
    public void ApplyAndRestart() => throw new InvalidOperationException("this copy of the app wasn't installed, so it can't update itself");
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
    public static void MapUpdates(RouteGroupBuilder api)
    {
        api.MapGet("/update", (IAppUpdates u) => u.Status);

        api.MapPost("/update/check", async (IAppUpdates u) =>
        {
            await u.Check();
            return u.Status;
        });

        api.MapPost("/update/apply", async (IAppUpdates u, World w) =>
        {
            if (u.Status.State != "ready") throw new InvalidOperationException("there is no downloaded update to install");
            // whatever the database is in the middle of — a day of the world, a save — is finished
            // first: the app is about to close under it
            await w.Run(_ => 0, changesWorld: false);
            u.ApplyAndRestart();
            return Results.Accepted();
        });
    }
}
