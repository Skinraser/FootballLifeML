using FootballLifeModing.Domain.Structures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// The confederations and FIFA (docs/continental-competitions.md), one folder each in the
/// structures folder's confederations subfolder: body.json and a file per competition. Like the countries, the UI edits a copy, has
/// it checked after every change, and saves it to the file.
/// </summary>
static class BodyEndpoints
{
    public static void MapBodies(RouteGroupBuilder api)
    {
        api.MapGet("/structures/bodies", (World w) =>
        {
            var files = Store(w).LoadAll();
            var all = files.Select(f => f.Structure).ToList();
            return files.Select(f => new
            {
                id = f.Structure.Id, name = f.Structure.Name, kind = f.Structure.Kind, competitions = f.Structure.Competitions.Count,
                problems = Problems(f.Path, f.Structure, all).Count, verify = VerifyCount(f.Structure),
            });
        });

        api.MapGet("/structures/bodies/{id}", (World w, string id) => Body(w, id));

        // the UI sends its edited copy: the problems and each stage's incoming clubs, nothing is saved
        api.MapPost("/structures/bodies/{id}/check", (World w, string id, BodyStructure edited) =>
        {
            var all = Others(w, id).Append(edited).ToList();
            return new { problems = Problems(FolderOf(w, id), edited, all), inputs = BodyCheck.Inputs(edited) };
        });

        api.MapPut("/structures/bodies/{id}", async (World w, string id, BodyStructure edited) =>
        {
            if (edited.Id != id) throw new ArgumentException("a confederation's id can't be changed: other files refer to it");
            BodyStore.Save(FolderOf(w, id) ?? throw new KeyNotFoundException($"no confederation '{id}'"), edited);
            return await Body(w, id);
        });
    }

    /// <summary>A body as its file has it, its problems, its stages' incoming clubs, and what it can refer to.</summary>
    static async Task<object> Body(World w, string id)
    {
        // association names by code, for the ranking tables (the database may not have them all)
        var nations = (await w.Run(db => db.Nations())).Where(n => n.Code != null)
            .GroupBy(n => n.Code!).ToDictionary(g => g.Key, g => g.First().Name);
        var files = Store(w).LoadAll();
        var (path, body) = files.FirstOrDefault(f => f.Structure.Id == id);
        if (body == null) throw new KeyNotFoundException($"no confederation '{id}'");
        var others = files.Select(f => f.Structure).Where(b => b.Id != id).ToList();
        var all = others.Append(body).ToList();
        return new
        {
            structure = body,
            file = path,
            problems = Problems(path, body, all),
            inputs = BodyCheck.Inputs(body),
            nations,
            // other bodies' competitions and stages, for holders and flows that cross over ("uefa/ucl")
            references = new
            {
                competitions = others.SelectMany(b => b.Competitions.Select(c => new { id = $"{b.Id}/{c.Id}", name = $"{b.Name} · {c.Name}" })),
                stages = others.SelectMany(b => BodyCheck.AllStages(b).Select(x => new { id = $"{b.Id}/{x.Stage.Id}", name = $"{b.Name} · {x.Competition.Short} {x.Stage.Name}" })),
            },
            catalog = new
            {
                stageKinds = BodyCatalog.StageKinds, draws = BodyCatalog.Draws, drawRules = BodyCatalog.DrawRules,
                rankingMethods = BodyCatalog.RankingMethods, competitionKinds = BodyCatalog.CompetitionKinds,
                tiebreakers = StructureCatalog.Tiebreakers,
            },
        };
    }

    /// <summary>
    /// The check's problems, and the competition files in the body's folder that its body.json
    /// does not list: those are never loaded, so whatever they say would silently not be played.
    /// </summary>
    static List<BodyProblem> Problems(string? folder, BodyStructure body, IReadOnlyList<BodyStructure> all) =>
        BodyCheck.Problems(body, all)
            .Concat((folder == null ? [] : BodyStore.Unlisted(folder, body)).Select(f =>
                new BodyProblem(null, null, $"{f} is in the folder but body.json does not list it, so it is not loaded")))
            .ToList();

    static string? FolderOf(World w, string id) =>
        Store(w).LoadAll().Where(f => f.Structure.Id == id).Select(f => f.Path).FirstOrDefault();

    static IEnumerable<BodyStructure> Others(World w, string id) =>
        Store(w).LoadAll().Select(f => f.Structure).Where(b => b.Id != id);

    static BodyStore Store(World w) => new(Path.Combine(w.Structures.Dir, "confederations"));

    static int VerifyCount(BodyStructure b) =>
        b.Verify.Count + b.Rankings.Sum(r => r.Verify.Count)
        + b.Competitions.Sum(c => c.Verify.Count + c.Stages.Sum(s => s.Verify.Count));
}
