using FootballLifeModing.Domain.Structures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// The confederations and FIFA (docs/continental-competitions.md), one file each in the
/// structures folder's confederations subfolder. Like the countries, the UI edits a copy, has
/// it checked after every change, and saves it to the file.
/// </summary>
static class BodyEndpoints
{
    public static void MapBodies(RouteGroupBuilder api)
    {
        api.MapGet("/structures/bodies", (World w) =>
        {
            var all = Store(w).LoadAll().Select(f => f.Structure).ToList();
            return all.Select(b => new
            {
                id = b.Id, name = b.Name, kind = b.Kind, competitions = b.Competitions.Count,
                problems = BodyCheck.Problems(b, all).Count, verify = VerifyCount(b),
            });
        });

        api.MapGet("/structures/bodies/{id}", (World w, string id) => Body(w, id));

        // the UI sends its edited copy: the problems and each stage's incoming clubs, nothing is saved
        api.MapPost("/structures/bodies/{id}/check", (World w, string id, BodyStructure edited) =>
        {
            var all = Others(w, id).Append(edited).ToList();
            return new { problems = BodyCheck.Problems(edited, all), inputs = BodyCheck.Inputs(edited) };
        });

        api.MapPut("/structures/bodies/{id}", async (World w, string id, BodyStructure edited) =>
        {
            if (edited.Id != id) throw new ArgumentException("a confederation's id can't be changed: other files refer to it");
            var path = Store(w).LoadAll().Where(f => f.Structure.Id == id).Select(f => f.Path).FirstOrDefault()
                       ?? throw new KeyNotFoundException($"no confederation '{id}'");
            BodyStore.Save(path, edited);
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
            problems = BodyCheck.Problems(body, all),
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

    static IEnumerable<BodyStructure> Others(World w, string id) =>
        Store(w).LoadAll().Select(f => f.Structure).Where(b => b.Id != id);

    static BodyStore Store(World w) => new(Path.Combine(w.Structures.Dir, "confederations"));

    static int VerifyCount(BodyStructure b) =>
        b.Verify.Count + b.Rankings.Sum(r => r.Verify.Count)
        + b.Competitions.Sum(c => c.Verify.Count + c.Stages.Sum(s => s.Verify.Count));
}
