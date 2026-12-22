using FootballLifeModing.GameLink;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// The kits of the clubs (docs/kits.md): which folder of the game's kit library (the Megapack of Mod Studio) each club wears.
/// The choice is the club's kit_folder in the world, edited like any field; this fills it in for every club the library has a
/// folder of that name for. "Extract" copies the library into the world data (AppPaths.KitsDir), where assigning reads it when the game
/// is not on the machine.
/// </summary>
static class KitEndpoints
{
    public static void MapKits(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kits");

        // what the library holds, so the page can say where it is looking before anything is written
        g.MapGet("/library", (string? library) =>
        {
            var dir = Resolve(library);
            return dir == null ? Results.NotFound(new { error = "the kit library wasn't found: give the game's folder" })
                               : Results.Ok(new { library = dir, folders = KitLibrary.Scan(dir).Count, copy = WorldCopy, copyFolders = KitLibrary.Scan(WorldCopy).Count });
        });

        // the game's library copied into the world data (data/kits, not committed), so kits can be assigned without the game
        g.MapPost("/extract", async (string? library) =>
        {
            var dir = KitLibrary.Find(library);
            if (dir == null) return Results.NotFound(new { error = "the game's kit library wasn't found: give the game's folder" });
            try { return Results.Ok(await Task.Run(() => KitLibrary.Extract(dir, WorldCopy))); }
            catch (InvalidOperationException e) { return Results.BadRequest(new { error = e.Message }); }
        });

        // library: the game's folder, when it is not where the app expects (FL26_GAME_DIR, or C:\Games\SP Football Life 2027)
        g.MapPost("/assign", async (World w, string? library, bool? overwrite) =>
        {
            var dir = Resolve(library);
            if (dir == null) return Results.NotFound(new { error = "the kit library wasn't found: give the game's folder, or extract the kits first" });
            return Results.Ok(await w.Run(db => KitLibrary.Assign(db, dir, overwrite ?? false)));
        });
    }

    /// <summary>The world data's copy of the library.</summary>
    static string WorldCopy => Path.Combine(AppPaths.KitsDir, KitLibrary.PackName);

    /// <summary>The game's library when it is on this machine, else the world data's copy of it.</summary>
    static string? Resolve(string? library) =>
        KitLibrary.Find(library) ?? (KitLibrary.Scan(WorldCopy).Count > 0 ? WorldCopy : null);
}
