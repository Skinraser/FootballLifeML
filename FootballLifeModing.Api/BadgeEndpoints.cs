using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// The crests and flags: reading one out of data/badges, and asking for the ones a league needs
/// to be downloaded. The UI draws a crest from the club's initials when there isn't a picture,
/// so nothing here has to succeed for the career to work.
/// </summary>
static class BadgeEndpoints
{
    public static void MapBadges(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/badges");

        g.MapGet("/{kind}/{id:long}", async (World w, BadgeStore store, string kind, long id) =>
        {
            if (!BadgeStore.Kinds.Contains(kind)) return Results.NotFound();
            var file = store.FileOf(kind, id);
            // most of the world's lower divisions have no logo anywhere, so a league without one
            // wears its country's flag rather than a pair of initials
            if (!File.Exists(file) && await FlagOf(w, store, kind, id) is { } flag) file = flag;
            // the picture never changes under its id, so the browser can keep it
            return File.Exists(file)
                ? Results.File(file, "image/png", enableRangeProcessing: false, lastModified: File.GetLastWriteTimeUtc(file))
                : Results.NotFound();
        });

        // which ids have a picture, so a list can be drawn without asking for each one
        g.MapGet("/have/{kind}", (BadgeStore store, string kind) =>
            BadgeStore.Kinds.Contains(kind) && Directory.Exists(Path.Combine(store.Dir, kind))
                ? Directory.EnumerateFiles(Path.Combine(store.Dir, kind), "*.png")
                    .Select(f => long.TryParse(Path.GetFileNameWithoutExtension(f), out var id) ? id : -1).Where(id => id > 0).ToList()
                : []);

        // the database is read first and let go of, so a long download doesn't hold up the rest of the app
        g.MapPost("/nations", async (World w, BadgeFetcher f, CancellationToken token) =>
        {
            var nations = await w.Run(db => db.Connection.Rows<(long Id, string Name)>(
                    """
                    SELECT n.id, n.name FROM nation n
                    WHERE EXISTS (SELECT 1 FROM competition c WHERE c.nation_id = n.id)
                       -- a country with no league in the data still plays under its flag
                       OR EXISTS (SELECT 1 FROM club t WHERE t.nation_id = n.id AND t.kind = @kind)
                    ORDER BY n.name
                    """, new { kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation })
                .Select(n => new BadgeTarget("nations", n.Id, n.Name)).ToList());
            return await f.Nations(nations, token);
        });

        // the cups of the structure files, which have no competition of their own to be fetched with
        g.MapPost("/cups", async (World w, BadgeFetcher f, BadgeStore store, string? country, CancellationToken token) =>
        {
            store.Reload();
            var found = 0;
            var already = 0;
            var missing = new List<string>();
            foreach (var structure in Cups(w, country))
            {
                var report = await f.Logos(structure.Country, structure.Targets, token);
                found += report.Found;
                already += report.Already;
                missing.AddRange(report.NotFound);
            }
            return new BadgeReport(found, missing.Count, already, missing);
        });

        g.MapPost("/competitions/{id:long}", async (World w, BadgeFetcher f, BadgeStore store, long id, CancellationToken token) =>
        {
            // aliases.json is read again here, so a name you have just corrected takes effect
            store.Reload();
            var work = await w.Run(db =>
            {
                var comp = db.Connection.Rows<(long Id, string Name, string Nation)>(
                    "SELECT c.id, c.name, n.name FROM competition c JOIN nation n ON n.id = c.nation_id WHERE c.id = @id", new { id })
                    .FirstOrDefault();
                if (comp.Name == null) return null;
                var targets = db.Connection.Rows<(long Id, string Name)>(
                        "SELECT id, name FROM club WHERE competition_id = @id ORDER BY name", new { id })
                    .Select(c => new BadgeTarget("clubs", c.Id, c.Name))
                    .Prepend(new BadgeTarget("competitions", comp.Id, comp.Name)).ToList();
                return new { comp.Nation, Targets = targets };
            });
            return work == null ? Results.NotFound() : Results.Ok(await f.Logos(work.Nation, work.Targets, token));
        });

        // every league in the database, in the background; it can be stopped and started again
        g.MapGet("/all", (BadgeJob job) => job.State());
        g.MapPost("/all", (World w, BadgeJob job, bool? missing) => job.Start(w, missing ?? false)
            ? Results.Ok(job.State())
            : Results.Conflict(new { error = "a run is already going" }));
        g.MapDelete("/all", (BadgeJob job) => { job.Stop(); return job.State(); });

        // a picture put there by hand, for the clubs no source in the world has a crest for. The
        // fetcher gives up on a few thousand of them — a Nigerian third-tier side has no logo
        // anywhere — and until now the only way to fill one in was to copy a file into the
        // repository yourself and know which number to call it.
        g.MapPost("/{kind}/{id:long}", async (World w, BadgeStore store, string kind, long id, HttpRequest request) =>
        {
            if (!BadgeStore.Kinds.Contains(kind)) return Results.NotFound();
            if (!request.HasFormContentType || await request.ReadFormAsync() is not { Files.Count: > 0 } form)
                return Results.BadRequest(new { error = "send the picture as a file" });
            var upload = form.Files[0];
            if (upload.Length > MostBytes)
                return Results.BadRequest(new { error = $"a crest should be under {MostBytes / 1024}KB; this one is {upload.Length / 1024}KB" });
            using var read = upload.OpenReadStream();
            var image = new byte[upload.Length];
            await read.ReadExactlyAsync(image);
            // the store is PNGs by name and the browser is told so when it reads one back, so a
            // JPEG saved under a .png would be a lie that works until something else opens it
            if (!IsPng(image)) return Results.BadRequest(new { error = "a crest has to be a PNG; SVG and JPEG are not kept" });
            // under the name the database has for it now, so a later Prune can still tell whether
            // the id has come to mean another club since (BadgeStore.Prune)
            var name = await NameOf(w, store, kind, id) ?? upload.FileName;
            store.Save(new BadgeEntry(kind, id, name, null, upload.FileName, ByHand, null,
                DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), image);
            return Results.Ok(new { kind, id, name, bytes = image.Length });
        }).DisableAntiforgery();

        // and taking one away again: a wrong crest is worse than none, because the initials at
        // least never claim to be somebody else
        g.MapDelete("/{kind}/{id:long}", (BadgeStore store, string kind, long id) =>
        {
            if (!BadgeStore.Kinds.Contains(kind)) return Results.NotFound();
            // asking to remove a crest that was never there is not a mistake worth an error: the
            // club looked the same before and after, which is all the person asking wanted
            return Results.Ok(new { kind, id, removed = store.Forget(kind, id) });
        });

        g.MapGet("/where", (BadgeStore store) => new
        {
            store.Dir, index = store.IndexFile, aliases = store.AliasesFile, unmatched = store.UnmatchedFile,
            have = store.Counts(), count = store.Index.Count,
        });
    }

    /// <summary>The most a crest may weigh. A club badge is a few kilobytes; a megabyte is a photograph.</summary>
    const int MostBytes = 1024 * 1024;

    /// <summary>What the index calls a picture somebody put there themselves rather than downloaded.</summary>
    internal const string ByHand = "by hand";

    /// <summary>The eight bytes every PNG begins with.</summary>
    static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    internal static bool IsPng(ReadOnlySpan<byte> image) => image.Length > PngHeader.Length && image[..PngHeader.Length].SequenceEqual(PngHeader);

    /// <summary>
    /// What this id is called, so the picture is filed under the name the database has now. A cup
    /// has no row of its own — it belongs to a structure file — so it is looked for among the
    /// cups of the world, and anything already in the index keeps the name it had.
    /// </summary>
    static async Task<string?> NameOf(World w, BadgeStore store, string kind, long id)
    {
        if (kind == CupBadge.Kind)
            return Cups(w).SelectMany(c => c.Targets).FirstOrDefault(t => t.Id == id)?.Name
                   ?? store.Index.GetValueOrDefault(BadgeStore.Key(kind, id))?.Name;
        var table = kind switch { "nations" => "nation", "competitions" => "competition", _ => "club" };
        return await w.Run(db => db.Connection.ExecuteScalar<string?>($"SELECT name FROM {table} WHERE id = @id", new { id }));
    }

    /// <summary>
    /// Every country's cups as badge targets, in the country's own name so the catalogue is
    /// looked in the right place. A super cup is a cup here: it is a trophy with a badge.
    /// </summary>
    internal static List<(string Country, List<BadgeTarget> Targets)> Cups(World w, string? country = null)
    {
        var countries = w.Structures.LoadAllShared().Select(f => f.Structure)
            .Select(s => (Country: s.Name, Targets: s.Cups
                .Select(c => new BadgeTarget(CupBadge.Kind, CupBadge.IdOf(c.Id), c.Name)).ToList()));
        // the confederations' own competitions — the Champions League and its like — are badges
        // of the same sort; no country holds them, so they are looked for across the catalogue
        var bodies = new BodyStore(Path.Combine(w.Structures.Dir, "confederations")).LoadAllShared().Select(f => f.Structure)
            .Select(b => (Country: b.Name, Targets: b.Competitions
                .Select(c => new BadgeTarget(CupBadge.Kind, CupBadge.IdOf(c.Id), c.Name)).ToList()));
        return countries.Concat(bodies)
            .Where(x => x.Targets.Count > 0 && (country is null or "" || string.Equals(x.Country, country, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>Which nation a league belongs to, remembered so a missing logo costs one query.</summary>
    static readonly Dictionary<long, long?> Nations = [];

    /// <summary>The same for the cups, which have no row in the database to ask.</summary>
    static readonly SemaphoreSlim OneReader = new(1, 1);
    static Dictionary<long, long?>? _cupNations;

    /// <summary>
    /// The flag of the country a competition is played in, if that flag has been downloaded.
    /// Most of the world's lower divisions and smaller cups have no logo anywhere, and a country's
    /// flag says more about one than two letters of its name do. A competition no country holds —
    /// the Champions League and its like — has none, and keeps its initials.
    /// </summary>
    static async Task<string?> FlagOf(World w, BadgeStore store, string kind, long id)
    {
        var nation = kind switch
        {
            "competitions" => await LeagueNation(w, id),
            CupBadge.Kind => await CupNation(w, id),
            // a national team is a row of the club table: it plays under its country's flag
            "clubs" => await TeamNation(w, id),
            _ => null,
        };
        if (nation is not { } nationId) return null;
        var flag = store.FileOf("nations", nationId);
        return File.Exists(flag) ? flag : null;
    }

    /// <summary>
    /// The national teams of the save that is open, by their club id. They are made when a career
    /// starts, so their ids are the save's own: the map is read again for another save, and when an
    /// id it has never seen turns up (a career started since).
    /// </summary>
    static (string Path, Dictionary<long, long> Teams)? _teams;

    /// <summary>The country a national team plays for; null for a club.</summary>
    static async Task<long?> TeamNation(World w, long club)
    {
        var path = w.Db.Path;
        lock (Nations)
            if (_teams is { } t && t.Path == path && (t.Teams.Count > 0 && club <= t.Teams.Keys.Max()))
                return t.Teams.TryGetValue(club, out var n) ? n : null;
        var teams = await w.Read(db => db.Connection.Rows<(long Id, long Nation)>(
                "SELECT id, nation_id FROM club WHERE kind = @kind AND nation_id IS NOT NULL",
                new { kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation })
            .ToDictionary(r => r.Id, r => r.Nation));
        lock (Nations) _teams = (path, teams);
        return teams.TryGetValue(club, out var nation) ? nation : null;
    }

    static async Task<long?> LeagueNation(World w, long competition)
    {
        bool known;
        long? nation;
        lock (Nations) known = Nations.TryGetValue(competition, out nation);
        if (known) return nation;
        nation = await w.Read(db => db.Connection.Rows<long?>(
            "SELECT nation_id FROM competition WHERE id = @id", new { id = competition }).FirstOrDefault());
        lock (Nations) Nations[competition] = nation;
        return nation;
    }

    /// <summary>
    /// Every cup's country, read from the structure files once: a cup is named there, not in the
    /// database, so there is nothing to look one up by. A confederation's competitions are in the
    /// same list under the body's name, which matches no country, and so get no flag.
    /// </summary>
    static async Task<long?> CupNation(World w, long badge)
    {
        if (_cupNations is { } known) return known.GetValueOrDefault(badge);
        await OneReader.WaitAsync();
        try
        {
            if (_cupNations == null)
            {
                var nations = await w.Read(db => db.Connection.Rows<(long Id, string Name)>("SELECT id, name FROM nation")
                    .GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase));
                var map = new Dictionary<long, long?>();
                foreach (var (country, targets) in Cups(w))
                {
                    var nation = nations.TryGetValue(country, out var found) ? found : (long?)null;
                    foreach (var target in targets) map[target.Id] = nation;
                }
                _cupNations = map;
            }
        }
        finally
        {
            OneReader.Release();
        }
        return _cupNations.GetValueOrDefault(badge);
    }
}
