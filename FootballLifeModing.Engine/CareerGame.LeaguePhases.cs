using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

/// <summary>
/// The parts of a league's season that each have a table of their own. Moldova's Super Liga plays
/// eight clubs in a regular phase and then six of them in a championship group; its Liga 1 splits
/// into two groups that take clubs from the division above and from the other group. One table
/// over all of that says nothing, so a screen reads them a phase at a time.
/// </summary>
public sealed partial class CareerGame
{
    /// <param name="CompetitionId">Which league of the family holds it: a division split into
    /// groups keeps each group as a competition of its own, and its parts belong to one or another.</param>
    /// <param name="Phase">What a fixture of this part carries; null for the regular phase.</param>
    /// <param name="Clubs">How many clubs play in it, which is the size its table should be.</param>
    public sealed record LeaguePhaseView(long CompetitionId, string? Phase, string Name, int Clubs, int Played, int Matches);

    /// <summary>
    /// The leagues that are really one division played side by side: the National League's North
    /// and South, Serie C's three gironi. Which they are is the country file's to say
    /// (<see cref="LeagueFamilies"/>), so two leagues that merely share a level — the United
    /// States' MLS and USL Championship are both level 1 — stay two leagues. A division of its
    /// own comes back on its own.
    /// </summary>
    internal List<WorldLeague> LeagueFamily(long competitionId)
    {
        var leagues = WorldLeagues();
        var one = leagues.FirstOrDefault(l => l.CompetitionId == competitionId);
        if (one == null) return [];
        var ids = LeagueFamilies.Of(one.Country, one.League).Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        return leagues
            .Where(l => l.CountryCode == one.CountryCode && ids.Contains(l.League.Id))
            .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// What a family of leagues is called together: "Serie C Girone A" and its two neighbours are
    /// the Serie C. Empty where their names share nothing worth calling one, which leaves the
    /// screen to use the league's own name.
    /// </summary>
    public string LeagueFamilyName(long competitionId)
    {
        var family = LeagueFamily(competitionId);
        return family.Count <= 1
            ? family.FirstOrDefault()?.Name ?? ""
            : LeagueFamilies.Name(family.Select(l => l.Name).ToList());
    }

    /// <summary>
    /// A league's phases in the order they are played, read from the fixtures themselves rather
    /// than from the file: what a season really divided into is what the matches say it did.
    /// A league that is one table comes back as one phase, and a screen can leave the picker out.
    /// </summary>
    /// <param name="of">The season to read, or the one being played when none is given.</param>
    public List<LeaguePhaseView> LeaguePhases(long competitionId, int? of = null)
    {
        var c = Current;
        if (c == null) return [];
        var season = of ?? (competitionId == c.CompetitionId ? YourSeason(c) : (int)c.Season);
        var family = LeagueFamily(competitionId);
        if (family.Count <= 1) return PhasesOf(competitionId, season, null).Concat(Elsewhere(competitionId, season)).ToList();

        // the groups of the first phase, then what they go on to: read the way it is played
        var shared = LeagueFamilyName(competitionId);
        var all = family.SelectMany(l => PhasesOf(l.CompetitionId, season, Short(l.Name, shared))).ToList();
        var mine = family.Select(l => l.CompetitionId).ToHashSet();
        return all.Where(p => p.Phase == null)
            .Concat(all.Where(p => p.Phase != null).DistinctBy(p => p.Name))
            .Concat(family.SelectMany(l => Elsewhere(l.CompetitionId, season)).Where(p => !mine.Contains(p.CompetitionId))
                .DistinctBy(p => p.Name))
            .ToList();
    }

    /// <summary>
    /// Groups of another league that this league's clubs play their second phase in. Moldova's
    /// Super Liga sends its last two into Liga 1's promotion group, so that group is part of the
    /// Super Liga's season as much as its own championship group, and its screen should say so.
    /// </summary>
    /// <summary>
    /// What <see cref="Elsewhere"/> and <see cref="PhasesOf"/> have already worked out this
    /// request. A division played in groups asks for the same league's phases once per group and
    /// once per group again for what those groups lead into, and each answer is a scan of the
    /// season's fixtures. The game lives for one request, so this empties itself.
    /// </summary>
    readonly Dictionary<(long Competition, int Season), List<LeaguePhaseView>> _elsewhere = [];
    readonly Dictionary<(long Competition, int Season, string? Group), List<LeaguePhaseView>> _phasesOf = [];

    List<LeaguePhaseView> Elsewhere(long competitionId, int season)
    {
        if (_elsewhere.TryGetValue((competitionId, season), out var held)) return held;
        return _elsewhere[(competitionId, season)] = ElsewhereUncached(competitionId, season);
    }

    List<LeaguePhaseView> ElsewhereUncached(long competitionId, int season)
    {
        // this league's clubs are the ones that started its season, not the
        // ones in it now: after the season's moves a relegated club is in the division below, and
        // the groups it played up there are no part of that division's season
        var groups = _conn.Rows<(long Competition, string Phase)>("""
            WITH own AS (
                SELECT * FROM fixture WHERE season = @season AND competition_id = @competitionId AND cup IS NULL),
            opening AS (
                -- the parts of its season that start it (Liga 1's two first-phase groups), not a
                -- later group that clubs of another division join
                SELECT coalesce(phase, '') AS phase FROM own GROUP BY coalesce(phase, '')
                HAVING min(date) <= date((SELECT min(date) FROM own), '+14 days')),
            mine AS (
                SELECT home_club_id AS club FROM own WHERE coalesce(phase, '') IN (SELECT phase FROM opening)
                UNION
                SELECT away_club_id FROM own WHERE coalesce(phase, '') IN (SELECT phase FROM opening))
            -- read from the clubs in, through fixture's (season, club) indexes: joining the other
            -- way round reads every fixture of the season, which is tens of thousands of them
            SELECT DISTINCT f.competition_id, f.phase FROM fixture f
            WHERE f.season = @season AND f.cup IS NULL AND f.phase IS NOT NULL AND f.competition_id <> @competitionId
              AND (f.home_club_id IN (SELECT club FROM mine) OR f.away_club_id IN (SELECT club FROM mine))
            """, new { season, competitionId });
        // named after the league that plays it, so it can't be taken for one of this league's own
        // groups: Liga 1 has a "Relegation Group" of its own besides the Super Liga's
        var names = WorldLeagues().GroupBy(l => l.CompetitionId).ToDictionary(g => g.Key, g => g.First().Name);
        return groups
            .SelectMany(g => PhasesOf(g.Competition, season, null).Where(p => p.Phase == g.Phase))
            .Select(p => names.TryGetValue(p.CompetitionId, out var league) ? p with { Name = $"{p.Name} · {league}" } : p)
            .ToList();
    }

    /// <summary>"Moldovan Liga 1 Group A" under the heading "Moldovan Liga 1" is just "Group A".</summary>
    static string Short(string name, string family) =>
        family.Length > 0 && name.StartsWith(family, StringComparison.OrdinalIgnoreCase) && name.Length > family.Length
            ? name[family.Length..].Trim()
            : name;

    /// <summary>
    /// A league whose tournaments are played in zones: each tournament, then each of its zones.
    /// Its matches between zones carry the tournament's name and its matches inside a zone the
    /// zone's (<see cref="TournamentZones"/>), so read straight off the fixtures the tournament
    /// would look like its interzonal rounds alone; a tournament counts every match it holds, and
    /// a zone every match of the clubs drawn into it.
    /// </summary>
    List<LeaguePhaseView> ZonedPhases(LeagueStructure league, List<string> zones, long competitionId, int season)
    {
        var fixtures = _conn.Rows<(string? Phase, string Date, long Home, long Away, long Played)>("""
            SELECT phase, date, home_club_id, away_club_id, CASE WHEN home_goals IS NULL THEN 0 ELSE 1 END
            FROM fixture WHERE season = @season AND competition_id = @competitionId AND cup IS NULL
            """, new { season, competitionId });
        var list = new List<(string First, List<LeaguePhaseView> Views)>();
        foreach (var t in league.Phases?.Tournaments ?? [])
        {
            var inIt = fixtures.Where(f => f.Phase != null && TournamentZones.Read(league, f.Phase)?.Tournament == t.Name).ToList();
            if (inIt.Count == 0) continue;
            var views = new List<LeaguePhaseView>
            {
                new(competitionId, t.Name, t.Name, inIt.SelectMany(f => new[] { f.Home, f.Away }).Distinct().Count(),
                    (int)inIt.Sum(f => f.Played), inIt.Count),
            };
            foreach (var z in zones)
            {
                var phase = TournamentZones.Phase(t.Name, z);
                var clubs = inIt.Where(f => f.Phase == phase).SelectMany(f => new[] { f.Home, f.Away }).ToHashSet();
                if (clubs.Count == 0) continue;
                var theirs = inIt.Where(f => clubs.Contains(f.Home) || clubs.Contains(f.Away)).ToList();
                views.Add(new LeaguePhaseView(competitionId, phase, phase, clubs.Count, (int)theirs.Sum(f => f.Played), theirs.Count));
            }
            list.Add((inIt.Min(f => f.Date)!, views));
        }
        return list.OrderBy(x => x.First, StringComparer.Ordinal).SelectMany(x => x.Views).ToList();
    }

    /// <param name="group">The league's own name, when it is one group of a division played in groups.</param>
    List<LeaguePhaseView> PhasesOf(long competitionId, int season, string? group)
    {
        if (_phasesOf.TryGetValue((competitionId, season, group), out var held)) return held;
        return _phasesOf[(competitionId, season, group)] = PhasesOfUncached(competitionId, season, group);
    }

    List<LeaguePhaseView> PhasesOfUncached(long competitionId, int season, string? group)
    {
        if (WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId) is { } zonedLeague
            && TournamentZones.Of(zonedLeague.League) is { Count: >= 2 } zones)
            return ZonedPhases(zonedLeague.League, zones, competitionId, season);
        var rows = _conn.Rows<(string? Phase, string First, long Matches, long Played)>("""
            SELECT f.phase, min(f.date), count(*), sum(CASE WHEN f.home_goals IS NULL THEN 0 ELSE 1 END)
            FROM fixture f WHERE f.season = @season AND f.competition_id = @competitionId AND f.cup IS NULL
            GROUP BY f.phase
            """, new { season, competitionId });
        if (rows.Count == 0) return [];

        var phases = new List<LeaguePhaseView>();
        foreach (var row in rows.OrderBy(r => r.First, StringComparer.Ordinal))
        {
            var clubs = (int)_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM (
                    SELECT home_club_id AS club FROM fixture
                    WHERE season = @season AND competition_id = @competitionId AND cup IS NULL
                      AND ((@phase IS NULL AND phase IS NULL) OR phase = @phase)
                    UNION
                    SELECT away_club_id FROM fixture
                    WHERE season = @season AND competition_id = @competitionId AND cup IS NULL
                      AND ((@phase IS NULL AND phase IS NULL) OR phase = @phase))
                """, new { season, competitionId, phase = row.Phase });
            // the regular phase has no name of its own in a fixture; in a division played in
            // groups it is the group's name, and otherwise it only needs one once there is
            // something after it to tell it apart from
            var name = row.Phase ?? group ?? (rows.Count > 1 ? "Regular phase" : "Table");
            phases.Add(new LeaguePhaseView(competitionId, row.Phase, name, clubs, (int)row.Played, (int)row.Matches));
        }
        return phases;
    }
}
