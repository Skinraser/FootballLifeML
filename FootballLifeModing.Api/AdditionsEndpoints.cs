using FootballLifeModing.Import;
using FootballLifeModing.Import.Additions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// Clubs and players found on the web (docs/additions.md), one file per country in the data
/// folder's additions subfolder, beside the structures. The UI lists them with their status and
/// accepts or rejects them; accepting takes a snapshot first.
/// </summary>
static class AdditionsEndpoints
{
    public static void MapAdditions(RouteGroupBuilder api)
    {
        api.MapGet("/additions", async (World w) =>
        {
            var rows = new List<object>();
            foreach (var (path, file, error) in LoadAll(w))
            {
                if (file == null)
                {
                    rows.Add(new { file = Path.GetFileName(path), error });
                    continue;
                }
                // players accepted before a group-only position was spread across the squad get one now
                await w.Run(db => AdditionsImporter.Respread(db, file));
                var plan = await w.Run(db => AdditionsImporter.Plan(db, file, Names(w)));
                rows.Add(new
                {
                    file = Path.GetFileName(path), country = file.Country, name = file.Name, researched = file.Researched,
                    leagues = plan.Leagues.Count, notes = file.Notes.Count,
                    leagueProblems = plan.Leagues.Count(l => l.Problem != null),
                    clubs = Counts(plan.Clubs.Select(c => c.Status)),
                    players = Counts(plan.Players.Select(p => p.Status)),
                });
            }
            return rows;
        });

        api.MapGet("/additions/{country:int}", async (World w, int country) =>
        {
            var file = Find(w, country);
            return await w.Run(db => AdditionsImporter.Plan(db, file, Names(w)));
        });

        api.MapPost("/additions/{country:int}/apply", async (World w, int country, KeysRequest r) =>
        {
            var file = Find(w, country);
            var snapshot = await w.Run(db => db.Snapshot(w.SnapshotsDir, $"before adding to {file.Name}"));
            var (clubs, players, moved) = await w.Run(db => AdditionsImporter.Apply(db, file, r.Keys, Names(w)));
            return new { clubs, players, moved, snapshot, plan = await w.Run(db => AdditionsImporter.Plan(db, file, Names(w))) };
        });

        // every estimated player again from the rated players around him (EstimatedRatings)
        api.MapPost("/additions/rerate", async (World w) =>
        {
            var snapshot = await w.Run(db => db.Snapshot(w.SnapshotsDir, "before re-rating estimated players"));
            return new { changed = await w.Run(db => EstimatedRatings.Rerate(db)), snapshot };
        });

        api.MapPost("/additions/{country:int}/reject", async (World w, int country, KeysRequest r) =>
        {
            var file = Find(w, country);
            var count = await w.Run(db => AdditionsImporter.Reject(db, country, r.Keys));
            return new { count, plan = await w.Run(db => AdditionsImporter.Plan(db, file, Names(w))) };
        });

        api.MapPost("/additions/{country:int}/unreject", async (World w, int country, KeysRequest r) =>
        {
            var file = Find(w, country);
            var count = await w.Run(db => AdditionsImporter.Unreject(db, country, r.Keys));
            return new { count, plan = await w.Run(db => AdditionsImporter.Plan(db, file, Names(w))) };
        });
    }

    static Dictionary<string, int> Counts(IEnumerable<string> statuses) =>
        statuses.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>data/additions beside data/structures.</summary>
    public static string Dir(World w) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(w.Structures.Dir))!, "additions");

    /// <summary>data/nations.csv beside the additions: a nation the database lacks is created with its first added player.</summary>
    static List<NationName>? Names(World w)
    {
        var path = Path.Combine(Path.GetDirectoryName(Dir(w))!, "nations.csv");
        return File.Exists(path) ? CountryNames.Load(path) : null;
    }

    /// <summary>Every file, or why it can't be read (research may still be writing it).</summary>
    static IEnumerable<(string Path, AdditionsFile? File, string? Error)> LoadAll(World w)
    {
        var dir = Dir(w);
        if (!Directory.Exists(dir)) yield break;
        foreach (var path in Directory.GetFiles(dir, "*.json").Order())
        {
            AdditionsFile? file = null;
            string? error = null;
            try { file = AdditionsFile.Load(path); }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException) { error = e.Message; }
            yield return (path, file, error);
        }
    }

    static AdditionsFile Find(World w, int country) =>
        LoadAll(w).Select(f => f.File).FirstOrDefault(f => f?.Country == country)
        ?? throw new KeyNotFoundException($"no additions file for country {country}");
}

public sealed record KeysRequest(List<string> Keys);
