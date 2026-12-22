using System.Text.Json;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FootballLifeModing.Api;

/// <summary>Which app the API serves: the database or the career. Both work on the same database.</summary>
public enum ApiApp { Database, Career }

/// <param name="SnapshotsDir">Where snapshots go; <see cref="AppPaths.SnapshotsDir"/> when null.</param>
/// <param name="SavesDir">Where the saved careers live; <see cref="AppPaths.SavesDir"/> when null.</param>
/// <param name="WorldFeed">Where published worlds come from; the GitHub release when null.</param>
/// <param name="WorldUpdates">Whether this copy takes published worlds; <see cref="Api.WorldUpdates.EnabledHere"/> when null.</param>
/// <param name="BadgesDir">Where the crests are; <see cref="AppPaths.BadgesDir"/> when null.</param>
/// <param name="KitsDir">Where the extracted kit library is; <see cref="AppPaths.KitsDir"/> when null.</param>
public sealed record ApiOptions(string Database, string StructuresDir, string Url, string? UiDir, string? SnapshotsDir = null,
                                ApiApp App = ApiApp.Database, string? SavesDir = null, IWorldFeed? WorldFeed = null,
                                bool? WorldUpdates = null, string? BadgesDir = null, string? KitsDir = null);

/// <summary>
/// The local HTTP API the Angular UI talks to, plus the built UI itself. Every handler goes
/// through <see cref="World"/>; problems the user can fix come back as 400 with a sentence.
/// </summary>
public static class ApiHost
{
    /// <summary>
    /// Which database the career app opens: the save played most recently, or the world itself
    /// when there are no saves yet — there is nothing to play in that case, and the world is what
    /// the new-career page reads its countries and clubs from. A career found in the world is
    /// moved into a save of its own first, which happens once, for a career begun before saves
    /// existed (Api.SaveStore.MoveCareerOutOfTheWorld).
    /// </summary>
    static string SaveToOpen(SaveStore saves, string world)
    {
        if (saves.MoveCareerOutOfTheWorld() is { } moved) return moved;
        return saves.All().FirstOrDefault() is { } last ? saves.PathOf(last.File) : world;
    }

    public static WebApplication Build(ApiOptions options, PadEvents? pad = null, IAppUpdates? updates = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(options.Url);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        var saves = new SaveStore(options.SavesDir ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.Database))!, "saves"),
            options.Database);
        // a career is played in a save of its own, never in the world itself
        var open = options.App == ApiApp.Career ? SaveToOpen(saves, options.Database) : options.Database;
        builder.Services.AddSingleton(saves);
        builder.Services.AddSingleton(new World(open, options.StructuresDir, options.SnapshotsDir ?? AppPaths.SnapshotsDir)
        {
            Template = options.App == ApiApp.Career ? options.Database : null,
        });
        builder.Services.AddSingleton(pad ?? new PadEvents());
        builder.Services.AddSingleton(updates ?? new NoUpdates());
        // the world's own updates, on the devices that play it; on the machine that edits it, publishing
        builder.Services.AddSingleton(sp => new WorldUpdates(
            options.WorldFeed ?? new GithubWorldFeed(sp.GetRequiredService<IHttpClientFactory>().CreateClient(), GithubWorldFeed.DefaultRepository),
            options.Database, options.BadgesDir ?? AppPaths.BadgesDir, options.WorldUpdates ?? WorldUpdates.EnabledHere, options.KitsDir ?? AppPaths.KitsDir));
        builder.Services.AddHostedService(sp => sp.GetRequiredService<WorldUpdates>());
        builder.Services.AddSingleton<WorldPublishJob>();
        builder.Services.AddSingleton<ImportJob>();
        builder.Services.AddSingleton<BadgeStore>();
        builder.Services.AddSingleton<BadgeFetcher>();
        builder.Services.AddSingleton<BadgeJob>();
        builder.Services.AddHttpClient();
        if (options.App == ApiApp.Career)
        {
            builder.Services.AddSingleton<FootballLifeModing.GameLink.MatchRunner>();
            builder.Services.AddSingleton<ResultWatcher>();
            builder.Services.AddHostedService(sp => sp.GetRequiredService<ResultWatcher>());
        }
        // the Angular dev servers (ng serve) run on their own ports: the database's and the career's
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:4200", "http://localhost:4300").AllowAnyHeader().AllowAnyMethod()));

        var app = builder.Build();
        app.UseCors();
        app.Use(async (ctx, next) =>
        {
            try { await next(ctx); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or InvalidDataException
                                          or KeyNotFoundException or UnauthorizedAccessException or JsonException)
            {
                ctx.Response.StatusCode = 400;
                await ctx.Response.WriteAsJsonAsync(new { error = e.Message });
            }
        });

        if (options.UiDir != null)
        {
            var files = new PhysicalFileProvider(options.UiDir);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            // development builds keep the same file names (main.js), so the window must ask again
            // each time rather than keep an old UI from its cache
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = r => r.Context.Response.Headers.CacheControl =
                    r.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? "no-store" : "no-cache",
            });
        }

        var api = app.MapGroup("/api");
        if (options.App == ApiApp.Database)
        {
            MapDatabase(api);
            MapRecords(api);
            MapStructures(api);
            BodyEndpoints.MapBodies(api);
            AdditionsEndpoints.MapAdditions(api);
            KitEndpoints.MapKits(api);
        }
        else
        {
            CareerEndpoints.MapCareer(api);
            WorldCalendarEndpoints.MapWorldCalendar(api);
            GameLinkEndpoints.MapGameLink(api);
        }
        // both apps: the career draws the crests, and the database is where they are put right —
        // it is the app that knows a club by name and id, which is what a missing crest needs
        BadgeEndpoints.MapBadges(api);
        UpdateEndpoints.MapUpdates(api, options.App);
        MapPad(api);

        // Angular's routes (/players, /squad, …) all load index.html
        // the page itself is never cached: it names the files of the build it came from, and a
        // stale one asks for files that a later build has replaced
        if (options.UiDir != null)
            app.MapFallbackToFile("index.html", new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(options.UiDir),
                OnPrepareResponse = r => r.Context.Response.Headers.CacheControl = "no-store",
            });
        app.Lifetime.ApplicationStopped.Register(() => app.Services.GetRequiredService<World>().Dispose());
        return app;
    }

    // ---- the database: counts, import, snapshots, nation names, import issues ----

    static void MapDatabase(RouteGroupBuilder api)
    {
        api.MapGet("/database", async (World w) =>
        {
            var info = await w.Run(db => new
            {
                path = db.Path,
                counts = db.Counts(),
                imported = db.GetMeta("newlife_imported") is { } at ? $"NewLife {db.GetMeta("newlife_version")} imported {at}: {db.GetMeta("newlife_parts")}" : null,
                issueKinds = db.ImportIssueKinds().Select(k => new { kind = k.Kind, count = k.Count }),
            });
            return new { info.path, info.counts, info.imported, info.issueKinds, defaults = new { newLife = AppPaths.NewLifeInCheckout, nationsFile = AppPaths.NationsFile } };
        });

        api.MapGet("/issues", (World w, string kind) => w.Run(db => db.ImportIssues(kind)));

        api.MapPost("/import", (World w, ImportJob job, ImportRequest r) =>
        {
            if (string.IsNullOrWhiteSpace(r.Folder)) throw new ArgumentException("choose the NewLife folder first");
            var nations = r.NationsFile ?? AppPaths.NationsFile;
            if (!job.Start(w, r.Folder, string.IsNullOrWhiteSpace(r.CountryBin) ? null : r.CountryBin, File.Exists(nations) ? nations : null))
                throw new InvalidOperationException("an import is already running");
            return Results.Accepted();
        });
        api.MapGet("/import", (ImportJob job) => job.State());

        api.MapPost("/snapshot", async (World w) => new { file = await w.Run(db => db.Snapshot(w.SnapshotsDir, "manual")) });

        api.MapPost("/nations/apply", async (World w, NationsRequest r) =>
        {
            var file = r.File ?? AppPaths.NationsFile;
            if (!File.Exists(file)) throw new IOException($"{file} doesn't exist");
            var names = CountryNames.Load(file);
            return new { changed = await w.Run(db => CountryNames.Apply(db, names)) };
        });

        api.MapPost("/database/open", async (World w, OpenRequest r) =>
        {
            if (r.Create && File.Exists(r.Path)) throw new IOException("that file exists; open it instead of creating it");
            if (!r.Create && !File.Exists(r.Path)) throw new IOException($"{r.Path} doesn't exist");
            await w.Reopen(r.Path);
            return Results.Ok();
        });
    }

    // ---- lists and records of any entity ----

    static void MapRecords(RouteGroupBuilder api)
    {
        api.MapGet("/schemas", () => Schemas.All.Select(s => new
        {
            name = s.Name, title = s.Title,
            fields = s.Fields.Where(f => !f.Hidden).Select(f => new
            {
                column = f.Column, label = f.Label, group = f.Group, kind = f.Kind.ToString().ToLowerInvariant(),
                min = f.Min, max = f.Max, nullable = f.Nullable, readOnly = f.ReadOnly, choices = f.Choices, refEntity = f.RefEntity,
            }),
        }));

        api.MapGet("/nations", (World w, string? text) => w.Run(db => db.Nations(text)));
        api.MapGet("/competitions", async (World w, long? nationId, string? text) =>
        {
            var index = StructureStore.SourceIndex(w.Structures.LoadAll().Select(s => s.Structure));
            var rows = await w.Run(db => db.Competitions(nationId, text));
            return rows.Select(c => c with { StructureId = index.GetValueOrDefault(((int)c.NationGameId, c.SourceName)) })
                .Select(c => new { c.Id, c.Name, c.SourceName, c.NationId, c.Nation, c.Clubs, c.Players, c.MadeUp, c.StructureId, c.Problems });
        });
        // the whole league with its clubs and their players; this can't be undone, so the first
        // deletion since the database was opened takes a snapshot to go back to
        api.MapPost("/competitions/delete", async (World w, DeleteRequest r) =>
        {
            if (r.Ids.Count == 0) throw new ArgumentException("choose the leagues to delete first");
            var snapshot = w.DeletionSnapshot ??= await w.Run(db => db.Snapshot(w.SnapshotsDir, "before deleting leagues"));
            var (leagues, clubs, players) = await w.Run(db => db.DeleteCompetitions(r.Ids));
            return new { leagues, clubs, players, snapshot };
        });
        api.MapGet("/clubs", (World w, string? text, long? nationId, long? competitionId, int? limit) =>
            w.Run(db => db.Clubs(text, nationId, competitionId, limit ?? 2000)));
        api.MapGet("/players", (World w, string? text, long? nationId, long? clubId, int? position, bool? freeAgents, int? limit) =>
            w.Run(db => db.Players(text, nationId, clubId, position, freeAgents, limit ?? 1000).Select(p => new
            {
                p.Id, p.Name, p.BirthDate, p.Age, p.Position, p.Club, p.Nation, p.Level,
            }).ToList()));

        api.MapGet("/records/{entity}/{id:long}", async (World w, string entity, long id) =>
        {
            var schema = Schemas.ByName(entity);
            return await w.Run(db =>
            {
                var row = db.Row(schema, id);
                var names = schema.Fields.Where(f => f.Kind == FieldKind.Ref)
                    .ToDictionary(f => f.Column, f => db.NameOf(f.RefEntity!, row[f.Column] as long?));
                return new { id, entity, title = $"{schema.Title}: {row["name"]}", values = row, refNames = names };
            });
        });

        api.MapPut("/records/{entity}/{id:long}", async (World w, string entity, long id, Dictionary<string, JsonElement> changes) =>
        {
            var schema = Schemas.ByName(entity);
            var values = changes.ToDictionary(c => c.Key, c => FromJson(schema.Field(c.Key), c.Value));
            await w.Run(db => { db.Update(schema, id, values); return true; });
            return Results.Ok();
        });

        api.MapGet("/refs/{entity}", (World w, string entity, string? text) => w.Run(db => entity switch
        {
            "nation" => db.Nations(text).Select(n => new RefOption(n.Id, n.Name)).ToList(),
            "club" => db.Clubs(text, limit: 60).Select(c => new RefOption(c.Id, c.ToString())).ToList(),
            "competition" => db.Competitions(text: text).Take(60).Select(c => new RefOption(c.Id, c.ToString())).ToList(),
            _ => throw new ArgumentException($"no entity '{entity}'"),
        }));

        // reserve sides linked to the team above them by name, as logged edits
        api.MapPost("/clubs/link-reserves", (World w) => w.Run(db =>
        {
            var (linked, unmatched) = db.LinkReserveTeams();
            return new { linked, unmatched };
        }));

        api.MapGet("/changes", (World w) => w.Run(db => db.EditLog()));
        api.MapPost("/changes/{id:long}/undo", async (World w, long id) =>
        {
            await w.Run(db => { db.Undo(id); return true; });
            return Results.Ok();
        });
    }

    /// <summary>A JSON value as the database value of a field: string, long, or null.</summary>
    static object? FromJson(FieldDef f, JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.True => 1L,
        JsonValueKind.False => 0L,
        JsonValueKind.Number => v.GetInt64(),
        JsonValueKind.String when f.Kind is FieldKind.Text or FieldKind.Date => v.GetString(),
        JsonValueKind.String when long.TryParse(v.GetString(), out var n) => n,
        _ => throw new ArgumentException($"{f.Label}: '{v}' isn't a valid value"),
    };

    // ---- league structures ----

    static void MapStructures(RouteGroupBuilder api)
    {
        api.MapGet("/structures/catalog", () => new
        {
            tiebreakers = StructureCatalog.Tiebreakers,
            presets = StructureCatalog.TiebreakerPresets.Select(p => new { name = p.Name, keys = p.Keys }),
            playoffFormats = StructureCatalog.PlayoffFormats,
            phaseKinds = StructureCatalog.PhaseKinds,
            phaseCarries = StructureCatalog.PhaseCarries,
            phaseTables = StructureCatalog.PhaseTables,
            cupKinds = StructureCatalog.CupKinds,
            cupLevelRules = StructureCatalog.CupLevelRules,
            cupSelections = StructureCatalog.CupSelections,
            cupVenues = StructureCatalog.CupVenues,
            cupDraws = StructureCatalog.CupDraws,
        });

        api.MapGet("/structures", async (World w) =>
        {
            var nations = await w.Run(db => db.Nations());
            var leagues = (await w.Run(db => db.Competitions())).GroupBy(c => c.NationGameId).ToDictionary(g => g.Key, g => g.Count());
            var files = w.Structures.LoadAll().ToDictionary(f => f.Structure.Country);
            var rows = new List<object>();
            // a country with no clubs of its own still shows once it has a file: Liechtenstein's
            // clubs play in Switzerland, and its file is a cup of them
            foreach (var n in nations.Where(n => n.Clubs > 0 || files.ContainsKey((int)n.GameId)).OrderByDescending(n => n.Clubs))
            {
                int? problems = null;
                if (files.TryGetValue((int)n.GameId, out var f))
                {
                    var (counts, teams, parents) = await w.Run(db => (db.ClubsBySourceLeague((int)n.GameId), db.ClubTeams((int)n.GameId), db.ParentLinks()));
                    // as when the country is opened: the parallel-league groups follow the leagues
                    StructureRules.SyncGroups(f.Structure, StructureRules.Prefix(f.Structure));
                    problems = StructureCheck.Problems(f.Structure, counts, teams, parents).Count;
                }
                rows.Add(new
                {
                    gameId = n.GameId, name = n.Name, confederation = n.ConfederationName, clubs = n.Clubs,
                    leagues = leagues.GetValueOrDefault(n.GameId),
                    state = problems == null ? "not-started" : problems == 0 ? "complete" : "in-progress",
                    problems,
                });
            }
            return rows;
        });

        api.MapGet("/structures/{country:int}", (World w, int country) => Country(w, country, null));

        // the UI sends its edited copy: groups are brought in step and the problems listed, nothing is saved
        api.MapPost("/structures/{country:int}/check", (World w, int country, CountryStructure s) => Country(w, country, s));

        api.MapPut("/structures/{country:int}", async (World w, int country, CountryStructure s) =>
        {
            var path = PathOf(w, country) ?? throw new InvalidOperationException("this country has no structure file yet");
            StructureRules.SyncGroups(s, StructureRules.Prefix(s));
            StructureStore.Save(path, s);
            return await Country(w, country, null);
        });

        api.MapPost("/structures/{country:int}/start", async (World w, int country, StartRequest r) =>
        {
            if (PathOf(w, country) != null) throw new InvalidOperationException("this country already has a structure");
            var nation = (await w.Run(db => db.Nations())).FirstOrDefault(n => n.GameId == country) ?? throw new KeyNotFoundException($"no country {country}");
            var sources = await w.Run(db => db.SourceLeagues(country));
            var year = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
            var s = r.Draft
                ? StructureRules.Draft(country, nation.Name, sources, year)
                : new CountryStructure { Country = country, Name = nation.Name, Season = new SeasonDates { Starts = $"{year}-07-01", Ends = $"{year + 1}-06-30" } };
            Directory.CreateDirectory(w.Structures.Dir);
            StructureStore.Save(w.Structures.PathFor(s), s);
            return await Country(w, country, null);
        });
    }

    static string? PathOf(World w, int country) => w.Structures.LoadAll().Where(f => f.Structure.Country == country).Select(f => f.Path).FirstOrDefault();

    /// <summary>A country's structure (the edited copy, or the file's), its leagues in the data, and its problems.</summary>
    /// <summary>The confederations' files, for what a country's continental places refer to.</summary>
    static List<BodyStructure> Bodies(World w) =>
        new BodyStore(Path.Combine(w.Structures.Dir, "confederations")).LoadAllShared().Select(f => f.Structure).ToList();

    static async Task<object> Country(World w, int country, CountryStructure? edited)
    {
        var s = edited ?? w.Structures.LoadAll().Where(f => f.Structure.Country == country).Select(f => f.Structure).FirstOrDefault();
        var sources = await w.Run(db => db.SourceLeagues(country));
        var named = (await w.Run(db => db.SourceClubs(country))).ToLookup(c => c.Source);
        var (teams, parents) = await w.Run(db => (db.ClubTeams(country), db.ParentLinks()));
        var clubs = sources.ToDictionary(x => x.Source, x => x.Clubs);
        // the country's code: its continental places are checked, and listed, against it
        var code = (await w.Run(db => db.Nations())).FirstOrDefault(n => n.GameId == country)?.Code;
        if (s != null) StructureRules.SyncGroups(s, StructureRules.Prefix(s));
        return new
        {
            structure = s,
            file = PathOf(w, country),
            sources = sources.Select(x => new
            {
                name = x.Source, clubs = x.Clubs, strength = Math.Round(x.Strength, 1),
                // the clubs themselves, so a league's page can say who plays in it
                clubList = named[x.Source].Select(c => new { name = c.Name, strength = Math.Round(c.Strength, 1) }),
            }),
            problems = s == null ? [] : StructureCheck.Problems(s, clubs, teams, parents)
                .Concat(ContinentalCheck.AgainstBodies(s, Bodies(w), code)).ToList(),
            cupPreviews = s == null ? [] : s.Cups.Where(c => c.Kind == CupKinds.Knockout).ToDictionary(c => c.Id, c => CupRules.Preview(s, c)),
            // the places the confederations can give it, for its continental editor
            continental = ContinentalInfo.Of(code, Bodies(w)),
            // what each league's season will actually be played as, stage by stage: a cup has had
            // this all along, and a league in stages is the harder thing to picture
            leaguePreviews = s == null ? [] : s.Leagues.ToDictionary(l => l.Id, l => LeagueRules.Preview(s, l)),
            // and what its play-offs will play, round by round, with what becomes of each side
            playoffPreviews = s == null ? [] : s.Leagues.ToDictionary(l => l.Id, l => LeagueRules.Playoffs(s, l)),
            // the clubs a cup names one by one, and where the data has each: a name it lacks is skipped
            namedClubs = s == null ? [] : await NamedClubs(w, s),
        };
    }

    /// <summary>Each club a cup entry names, with the league the data has it in, or null where the data lacks it.</summary>
    static async Task<Dictionary<string, string?>> NamedClubs(World w, CountryStructure s)
    {
        var names = s.Cups.SelectMany(c => c.Entries).SelectMany(e => e.Clubs).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) return [];
        return await w.Run(db => names.ToDictionary(n => n, n =>
        {
            var hit = db.Clubs(n.Trim(), limit: 50).FirstOrDefault(c => string.Equals(c.Name.Trim(), n.Trim(), StringComparison.OrdinalIgnoreCase));
            return hit == null ? null : hit.League ?? hit.Nation;
        }));
    }

    // ---- the gamepad ----

    static void MapPad(RouteGroupBuilder api)
    {
        api.MapGet("/pad", (PadEvents pad) => new { status = pad.Status });
        // a press as if from the pad: for trying the UI without one, and for tests
        api.MapPost("/pad/press/{button}", (PadEvents pad, string button) =>
        {
            pad.Publish(button);
            return Results.Ok();
        });
        api.MapGet("/pad/events", async (HttpContext ctx, PadEvents pad) =>
        {
            ctx.Response.Headers.ContentType = "text/event-stream";
            ctx.Response.Headers.CacheControl = "no-cache";
            await ctx.Response.WriteAsync(": connected\n\n", ctx.RequestAborted);
            await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
            try
            {
                await foreach (var b in pad.Listen(ctx.RequestAborted))
                {
                    await ctx.Response.WriteAsync($"data: {b}\n\n", ctx.RequestAborted);
                    await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
                }
            }
            catch (OperationCanceledException) { }
        });
    }
}

public sealed record RefOption(long? Id, string Name);
public sealed record ImportRequest(string Folder, string? CountryBin, string? NationsFile);
public sealed record NationsRequest(string? File);
public sealed record OpenRequest(string Path, bool Create);
public sealed record StartRequest(bool Draft);
public sealed record DeleteRequest(List<long> Ids);
