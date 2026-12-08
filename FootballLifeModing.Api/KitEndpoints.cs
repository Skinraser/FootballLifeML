using FootballLifeModing.GameLink;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// The kits of the clubs (docs/kits.md): which folder of the game's kit library (the Megapack of Mod Studio) each club wears.
/// The choice is the club's kit_folder in the world, edited like any field; this fills it in for every club the library has a
/// folder of that name for.
/// </summary>
static class KitEndpoints
{
    public static void MapKits(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kits");

        // what the library holds, so the page can say where it is looking before anything is written
        g.MapGet("/library", (string? library) =>
        {
            var dir = KitLibrary.Find(library);
            return dir == null ? Results.NotFound(new { error = "the kit library wasn't found: give the game's folder" })
                               : Results.Ok(new { library = dir, folders = KitLibrary.Scan(dir).Count });
        });

        // library: the game's folder, when it is not where the app expects (FL26_GAME_DIR, or C:\Games\SP Football Life 2027)
        g.MapPost("/assign", async (World w, string? library, bool? overwrite) =>
        {
            var dir = KitLibrary.Find(library);
            if (dir == null) return Results.NotFound(new { error = "the kit library wasn't found: give the game's folder" });
            return Results.Ok(await w.Run(db => KitLibrary.Assign(db, dir, overwrite ?? false)));
        });
    }
}
