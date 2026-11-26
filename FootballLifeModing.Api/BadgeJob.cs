using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;

namespace FootballLifeModing.Api;

/// <summary>How a run of the whole world is going, as the UI polls it.</summary>
public sealed record BadgeProgress(bool Running, string? Error, int Leagues, int LeaguesDone, int Clubs, int Found, int Missing,
                                   string? Doing, IReadOnlyList<string> Log, Dictionary<string, int> Have);

/// <summary>
/// Fetching every crest in the database, league by league, in the background. It can be stopped
/// and started again: anything already in data/badges is left alone, so a second run only picks
/// up what is missing (and whatever new aliases you have written).
/// </summary>
public sealed class BadgeJob(BadgeStore store, BadgeFetcher fetcher)
{
    readonly Lock _lock = new();
    readonly List<string> _log = [];
    CancellationTokenSource? _cancel;

    bool _running;
    string? _error;
    string? _doing;
    int _leagues, _done, _clubs, _found, _missing;

    public BadgeProgress State()
    {
        lock (_lock)
            return new BadgeProgress(_running, _error, _leagues, _done, _clubs, _found, _missing, _doing, _log.ToArray(), store.Counts());
    }

    public void Stop() => _cancel?.Cancel();

    /// <param name="onlyMissing">
    /// Only the clubs and leagues that have no picture yet, and only from the lists (the logo
    /// catalogue and Transfermarkt), leaving Wikipedia out. A league with nothing missing is
    /// passed over without a single request, so a run takes minutes instead of hours.
    /// </param>
    public bool Start(World world, bool onlyMissing = false)
    {
        lock (_lock)
        {
            if (_running) return false;
            _running = true;
            _error = null;
            _doing = "reading the database";
            _leagues = _done = _clubs = _found = _missing = 0;
            _log.Clear();
        }
        store.Reload();
        fetcher.StartingAgain();
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Run(world, onlyMissing, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Say("stopped");
            }
            catch (Exception e) when (e is IOException or HttpRequestException or InvalidOperationException)
            {
                lock (_lock) _error = e.Message;
            }
            finally
            {
                lock (_lock)
                {
                    _running = false;
                    _doing = null;
                }
            }
        }, token);
        return true;
    }

    async Task Run(World world, bool onlyMissing, CancellationToken token)
    {
        var world2 = await world.Run(Read);
        var cups = BadgeEndpoints.Cups(world);
        var stale = store.Prune(Names(world2, cups));
        if (stale > 0) Say($"{stale} pictures were for clubs this database no longer has; they have gone");
        lock (_lock)
        {
            _leagues = world2.Sum(n => n.Leagues.Count);
            _clubs = world2.Sum(n => n.Leagues.Sum(l => l.Clubs.Count));
        }
        Say($"{_clubs} clubs in {_leagues} leagues across {world2.Count} countries");

        // flags first: they are one small download each and every screen shows them
        Set("country flags");
        var flags = await fetcher.Nations(world2.Select(n => new BadgeTarget("nations", n.Id, n.Name)).ToList(), token);
        Say($"flags: {flags.Found} new, {flags.Already} already here, {flags.Missing} not found");

        // then the cups, which belong to the structure files rather than to any league
        if (cups.Count > 0)
        {
            Set("cup badges");
            var found = 0;
            var missing = 0;
            foreach (var (country, targets) in cups)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var report = await fetcher.Logos(country, targets, token, null, !onlyMissing);
                    found += report.Found;
                    missing += report.Missing;
                }
                catch (Exception e) when (e is HttpRequestException or IOException
                                          || e is OperationCanceledException && !token.IsCancellationRequested)
                {
                    Say($"{country}'s cups: left for next time ({e.Message})");
                }
            }
            Say($"cups: {found} new, {missing} without a badge");
        }

        foreach (var nation in world2)
        {
            foreach (var league in nation.Leagues)
            {
                token.ThrowIfCancellationRequested();
                var targets = league.Clubs.Select(c => new BadgeTarget("clubs", c.Id, c.Name))
                    .Prepend(new BadgeTarget("competitions", league.Id, league.Name)).ToList();
                if (onlyMissing)
                {
                    targets = targets.Where(t => !store.HasFor(t.Kind, t.Id, t.Name)).ToList();
                    if (targets.Count == 0)
                    {
                        lock (_lock) _done++;
                        continue;
                    }
                }
                Set($"{nation.Name} · {league.Name}");
                BadgeReport report;
                try
                {
                    report = await fetcher.Logos(nation.Name, targets, token, new Progress<string>(Say), !onlyMissing);
                }
                // one league's bad luck — a request that timed out, a site that wouldn't answer —
                // is not the end of the run; the next run picks its clubs up again
                catch (Exception e) when (e is HttpRequestException or IOException
                                          || e is OperationCanceledException && !token.IsCancellationRequested)
                {
                    Say($"{league.Name}: left for next time ({e.Message})");
                    lock (_lock) _done++;
                    continue;
                }
                lock (_lock)
                {
                    _found += report.Found;
                    _missing += report.Missing;
                    _done++;
                }
                if (report.Found > 0 || report.Missing > 0)
                    Say($"{league.Name}: {report.Found} found, {report.Already} already here, {report.Missing} without a crest");
            }
        }
        Set(null);
        Say($"done: {_found} new pictures, {_missing} still without one (data/badges/unmatched.json)");
        if (fetcher.WikipediaGaveUp)
            Say("Wikipedia turned us away this time, so only football-logos.cc was used; run it again later for the rest");
    }

    /// <summary>What each id stands for now, for <see cref="BadgeStore.Prune"/>.</summary>
    static Func<string, long, string?> Names(List<NationWork> world, List<(string Country, List<BadgeTarget> Targets)> cups)
    {
        var names = new Dictionary<(string, long), string>();
        foreach (var (_, targets) in cups)
            foreach (var t in targets)
                names[(t.Kind, t.Id)] = t.Name;
        foreach (var n in world)
        {
            names[("nations", n.Id)] = n.Name;
            foreach (var l in n.Leagues)
            {
                names[("competitions", l.Id)] = l.Name;
                foreach (var c in l.Clubs) names[("clubs", c.Id)] = c.Name;
            }
        }
        return (kind, id) => names.GetValueOrDefault((kind, id));
    }

    sealed record NationWork(long Id, string Name, List<LeagueWork> Leagues);
    sealed record LeagueWork(long Id, string Name, List<(long Id, string Name)> Clubs);

    /// <summary>
    /// The whole world read in one go, so the database isn't held open for the hours a full run
    /// can take. Clubs with no league are left out; nothing would show their crest.
    /// </summary>
    static List<NationWork> Read(WorldDb db)
    {
        var rows = db.Connection.Rows<(long NationId, string Nation, long LeagueId, string League, long? ClubId, string? Club)>("""
            SELECT n.id, n.name, co.id, co.name, cl.id, cl.name
            FROM nation n JOIN competition co ON co.nation_id = n.id LEFT JOIN club cl ON cl.competition_id = co.id
            ORDER BY n.name, co.name, cl.name
            """);
        return rows.GroupBy(r => (r.NationId, r.Nation))
            .Select(n => new NationWork(n.Key.NationId, n.Key.Nation,
                n.GroupBy(r => (r.LeagueId, r.League))
                    .Select(l => new LeagueWork(l.Key.LeagueId, l.Key.League,
                        l.Where(r => r.ClubId != null).Select(r => (r.ClubId!.Value, r.Club!)).ToList()))
                    .ToList()))
            .ToList()
            // and the countries with no league in the data that still field a national team: they
            // need a flag as much as anybody, and none of their own pictures is stale
            .Concat(db.Connection.Rows<(long Id, string Name)>("""
                    SELECT n.id, n.name FROM nation n
                    WHERE NOT EXISTS (SELECT 1 FROM competition c WHERE c.nation_id = n.id)
                      AND EXISTS (SELECT 1 FROM club t WHERE t.nation_id = n.id AND t.kind = @kind)
                    """, new { kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation })
                .Select(n => new NationWork(n.Id, n.Name, [])))
            .ToList();
    }

    void Set(string? doing)
    {
        lock (_lock) _doing = doing;
    }

    void Say(string message)
    {
        lock (_lock)
        {
            _log.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");
            if (_log.Count > 300) _log.RemoveRange(300, _log.Count - 300);
        }
    }
}
