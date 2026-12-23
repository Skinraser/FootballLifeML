using Dapper;
using FootballLifeModing.Core.Pes;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.GameLink;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace FootballLifeModing.Api;

/// <summary>The career's link to FL26: install the slot clubs, export your match, and take results in.</summary>
static class GameLinkEndpoints
{
    public static void MapGameLink(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/career/gamelink");

        g.MapGet("", (World w, ResultWatcher watcher, MatchRunner runner) => w.Read(db => Status(db, watcher, runner)));

        g.MapPost("/install", async (World w, InstallRequest r) =>
        {
            if (string.IsNullOrWhiteSpace(r.GameDir)) throw new ArgumentException("give the FL26 folder (the one with SiderAddons)");
            if (string.IsNullOrWhiteSpace(r.TablesDir)) throw new ArgumentException("give the folder with the game's unpacked tables (Team.bin, Player.bin, PlayerAssignment.bin)");
            try
            {
                var report = await w.Run(db => SlotInstaller.Install(db, r.GameDir.Trim(), r.TablesDir.Trim()));
                return new { log = report.Log, warnings = report.Warnings };
            }
            catch (BuildException e) { throw new InvalidOperationException(e.Message); }
        });

        g.MapPost("/install-runner", async (World w, MatchRunner runner, RunnerInstallRequest r) =>
        {
            if (string.IsNullOrWhiteSpace(r.GameDir)) throw new ArgumentException("give the game folder (the one with SiderAddons)");
            runner.EnsureIdle();
            var report = await w.Run(db => RunnerInstaller.Install(db, r.GameDir.Trim(), r.RunnerDir, r.Script));
            return new { log = report.Log, warnings = report.Warnings };
        });

        g.MapPost("/forget", (World w) => w.Run(db => { GameLinkConfig.Forget(db); return true; }));

        // an export while a match is on would change which players its result stands for
        g.MapPost("/export/{fixtureId:long}", (World w, MatchRunner runner, BadgeStore badges, long fixtureId) => w.Run(db =>
        {
            runner.EnsureIdle();
            return Exporter(db, badges, w).Export(fixtureId);
        }));

        // exports the match and has the runner play it; the result comes in like any other
        g.MapPost("/play/{fixtureId:long}", (World w, MatchRunner runner, BadgeStore badges, long fixtureId, long? mark) => w.Run(db =>
        {
            runner.EnsureIdle();
            var config = GameLinkConfig.Load(db) ?? throw new InvalidOperationException("the game link isn't installed yet");
            if (config.Runner == null) throw new InvalidOperationException("the link isn't set up for the match runner");
            var report = Exporter(db, badges, w).Export(fixtureId, mark);
            runner.Start(config, fixtureId);
            return report;
        }));

        // who of the other side can be given tight marking when you play: their outfield starters
        g.MapGet("/marks/{fixtureId:long}", (World w, long fixtureId) => w.Run(db =>
        {
            var plan = new CareerGame(db, w.PlayingDir).FromGeneral(w.Structures.Dir).FromWorld(w.Template).MatchSquads(fixtureId);
            return RunnerSquad.Markable(plan.UserIsHome ? plan.Away : plan.Home)
                .Select(x => new { playerId = x.Player.PlayerId, name = x.Player.Name, position = x.Player.Position, level = x.Player.Level })
                .OrderByDescending(x => x.level).ToList();
        }));

        g.MapPost("/import", async (World w, ResultWatcher watcher) => await watcher.Scan(force: true));
    }

    static MatchExporter Exporter(WorldDb db, BadgeStore badges, World w) =>
        new(db, // by id and name: an id can come to mean another club in an edited world, and that club's crest must not be put on this one
        crestOf: (club, name) =>
        {
            if (badges.HasFor("clubs", club, name)) return badges.FileOf("clubs", club);
            // a national team is a row of the club table and plays under its country's flag
            var nation = db.Connection.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @club AND kind = @kind",
                new { club, kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation });
            return nation is { } id && badges.Has("nations", id) ? badges.FileOf("nations", id) : null;
        },
            // the career as the rest of the app reads it, with the structures its cups come from (a cup's name and kind)
            gameFor: d => new CareerGame(d, w.PlayingDir).FromGeneral(w.Structures.Dir).FromWorld(w.Template));

    static object Status(WorldDb db, ResultWatcher watcher, MatchRunner runner)
    {
        var config = GameLinkConfig.Load(db);
        var last = db.GetMeta("game_link_last_export")?.Split('|');
        var waiting = config != null && Directory.Exists(config.ResultsDir) ? Directory.GetFiles(config.ResultsDir, "*.json").Select(Path.GetFileName).ToList() : [];
        var exported = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM game_link_player");
        return new
        {
            installed = config != null,
            config = config == null ? null : new
            {
                config.GameDir, config.SiderDir, config.TablesDir, config.ExchangeDir, config.ResultsDir, config.HomeTeam, config.AwayTeam,
                slotSize = config.HomePlayers.Count, config.InstalledAt, runnerDir = config.Runner?.RunnerDir,
            },
            play = runner.Current(),
            lastExport = last is [var fixture, var at] ? new { fixtureId = long.Parse(fixture), at, players = exported } : null,
            waiting,
            recent = watcher.Recent,
        };
    }
}

/// <summary>
/// Looks in the results folder every few seconds and imports what the Sider module wrote. A file
/// that couldn't be imported is tried again only when it changes, or when asked (Import now).
/// </summary>
public sealed class ResultWatcher(World world) : BackgroundService
{
    readonly Dictionary<string, DateTime> _failed = [];
    readonly List<ResultImporter.Outcome> _recent = [];
    readonly Lock _lock = new();

    public IReadOnlyList<ResultImporter.Outcome> Recent { get { lock (_lock) return _recent.ToList(); } }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try { await Scan(force: false); }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException) { }
        }
    }

    public async Task<List<ResultImporter.Outcome>> Scan(bool force)
    {
        var outcomes = await world.Run(db =>
        {
            var config = GameLinkConfig.Load(db);
            if (config == null || new Engine.CareerGame(db).Info() is not { Started: true } || !Directory.Exists(config.ResultsDir)) return [];
            var importer = new ResultImporter(db, d => new CareerGame(d, world.PlayingDir).FromGeneral(world.Structures.Dir).FromWorld(world.Template));
            var done = new List<ResultImporter.Outcome>();
            foreach (var path in Directory.GetFiles(config.ResultsDir, "*.json").OrderBy(File.GetLastWriteTimeUtc))
            {
                var stamp = File.GetLastWriteTimeUtc(path);
                lock (_lock)
                    if (!force && _failed.TryGetValue(path, out var seen) && seen == stamp) continue;
                var outcome = importer.Import(path);
                lock (_lock)
                {
                    if (outcome.Imported) _failed.Remove(path);
                    else _failed[path] = stamp;
                }
                done.Add(outcome);
            }
            return done;
        });
        lock (_lock)
        {
            _recent.InsertRange(0, outcomes);
            if (_recent.Count > 20) _recent.RemoveRange(20, _recent.Count - 20);
        }
        return outcomes;
    }
}

public sealed record InstallRequest(string GameDir, string TablesDir);
public sealed record RunnerInstallRequest(string GameDir, string? RunnerDir, string? Script);
