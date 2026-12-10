using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// What the world screen's lists are made of: a line a league — how many clubs it has, who leads
/// it today, and how much of it your scouting knows — and the world's clubs in the order of how
/// strong they are this season.
/// </summary>
public sealed partial class CareerGame
{
    /// <param name="Scouted">0–100: what your staff know of the players in that league, on average.</param>
    /// <param name="LeaderPoints">The leader's points from the matches played so far.</param>
    /// <param name="Round">The furthest round of the league that has a result; 0 before it starts.</param>
    /// <param name="Rounds">How many rounds its season has, as its fixtures list them.</param>
    /// <param name="Strength">The mean of its clubs' strengths this season, as the world season keeps them; 0 when none is kept.</param>
    public sealed record LeagueFacts(long CompetitionId, int Clubs, long LeaderId, string Leader, int Played, int Scouted,
                                     int LeaderPoints = 0, int Round = 0, int Rounds = 0, int Strength = 0);

    /// <param name="Strength">The club's strength this season, as the world season keeps it.</param>
    public sealed record ClubRank(int Rank, long ClubId, string Club, long NationId, string Country, int Strength, bool Yours);

    public sealed record WorldOverview(IReadOnlyList<LeagueFacts> Leagues, IReadOnlyList<ClubRank> Ranking, ClubRank? You);

    /// <summary>Every league of the database, with what the world screen says about it.</summary>
    public WorldOverview Overview(int top = 8)
    {
        var career = Current;
        var season = career?.SeasonYear ?? SeasonCalendar.Start(DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1).Year;

        var clubs = _conn.Rows<(long Competition, long Id, string Name, long Nation)>("""
            SELECT competition_id, id, name, COALESCE(nation_id, 0) FROM club WHERE competition_id IS NOT NULL
            """).ToList();
        var byCompetition = clubs.GroupBy(c => c.Competition).ToDictionary(g => g.Key, g => g.ToList());

        // the leader is read from the matches already played, so it is the table's top without
        // building every league's table
        var points = new Dictionary<(long Competition, long Club), (int Points, int Goals)>();
        foreach (var f in _conn.Rows<(long Competition, long Home, long Away, long HomeGoals, long AwayGoals)>("""
            SELECT competition_id, home_club_id, away_club_id, home_goals, away_goals FROM fixture
            WHERE season = @season AND competition_id IS NOT NULL AND cup IS NULL AND home_goals IS NOT NULL
            """, new { season }))
        {
            var home = (f.Competition, f.Home);
            var away = (f.Competition, f.Away);
            var hp = f.HomeGoals > f.AwayGoals ? 3 : f.HomeGoals == f.AwayGoals ? 1 : 0;
            var ap = f.AwayGoals > f.HomeGoals ? 3 : f.HomeGoals == f.AwayGoals ? 1 : 0;
            points[home] = (points.GetValueOrDefault(home).Points + hp,
                points.GetValueOrDefault(home).Goals + (int)(f.HomeGoals - f.AwayGoals));
            points[away] = (points.GetValueOrDefault(away).Points + ap,
                points.GetValueOrDefault(away).Goals + (int)(f.AwayGoals - f.HomeGoals));
        }

        var scouted = Scouted();

        // how far each league's season has got: the furthest round with a result, out of the rounds it has
        var rounds = _conn.Rows<(long Competition, long Played, long All)>("""
            SELECT competition_id, COALESCE(MAX(CASE WHEN home_goals IS NOT NULL THEN round END), 0), MAX(round)
            FROM fixture WHERE season = @season AND competition_id IS NOT NULL AND cup IS NULL
            GROUP BY competition_id
            """, new { season }).ToDictionary(r => r.Competition, r => ((int)r.Played, (int)r.All));

        // how strong each league is: its clubs' strengths this season, on average
        var strength = _conn.Rows<(long Club, double Strength)>(
                "SELECT club_id, strength FROM career_strength WHERE season = @season", new { season })
            .ToDictionary(r => r.Club, r => r.Strength);

        var leagues = byCompetition.Select(g =>
        {
            var table = g.Value
                .Select(c => (c.Id, c.Name, Row: points.GetValueOrDefault((g.Key, c.Id))))
                .OrderByDescending(c => c.Row.Points).ThenByDescending(c => c.Row.Goals)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var played = points.Keys.Count(k => k.Competition == g.Key);
            var leader = table.FirstOrDefault();
            var kept = g.Value.Where(c => strength.ContainsKey(c.Id)).Select(c => strength[c.Id]).ToList();
            var (round, all) = rounds.GetValueOrDefault(g.Key);
            return new LeagueFacts(g.Key, g.Value.Count, played == 0 ? 0 : leader.Id, played == 0 ? "" : leader.Name,
                played, scouted.GetValueOrDefault(g.Key), played == 0 ? 0 : leader.Row.Points, round, all,
                kept.Count == 0 ? 0 : (int)Math.Round(kept.Average()));
        }).ToList();

        // how strong each club of the world is: the world season keeps a number a club, and a
        // season it has not written yet is worked out from the squad as a match would
        var nations = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM nation").ToDictionary(n => n.Id, n => n.Name);
        var names = clubs.ToDictionary(c => c.Id, c => (c.Name, c.Nation));
        var mine = career == null ? 0 : career.ClubId;
        var ranked = _conn.Rows<(long Club, double Strength)>(
                "SELECT club_id, strength FROM career_strength WHERE season = @season", new { season })
            .Where(r => names.ContainsKey(r.Club))
            .OrderByDescending(r => r.Strength)
            .Select((r, i) => new ClubRank(i + 1, r.Club, names[r.Club].Name, names[r.Club].Nation,
                nations.GetValueOrDefault(names[r.Club].Nation, ""), (int)Math.Round(r.Strength), r.Club == mine))
            .ToList();

        return new WorldOverview(leagues, ranked.Take(top).ToList(), ranked.FirstOrDefault(r => r.Yours));
    }

    /// <summary>What your scouting knows of each league, 0–100, as an average over its players.</summary>
    Dictionary<long, int> Scouted()
    {
        var (home, nation, continent) = WhereYouWork();
        var mine = Current is { } c ? MyClub(c) : null;
        var watched = Watched();
        var totals = new Dictionary<long, (long Sum, int Count)>();
        foreach (var p in _conn.Rows<(long Id, long Club, long Competition, long Nation, long Continent, long Level)>("""
            SELECT p.id, COALESCE(p.club_id, 0), COALESCE(cl.competition_id, 0), COALESCE(p.nation_id, 0),
                   COALESCE(n.confederation, 0), p.level
            FROM player p JOIN club cl ON cl.id = p.club_id
            LEFT JOIN nation n ON n.id = p.nation_id
            WHERE cl.competition_id IS NOT NULL
            """))
        {
            var known = p.Club == mine ? Scouting.Yours
                : Math.Max(Math.Max(
                    p.Competition == home ? Scouting.OwnLeague
                    : p.Nation == nation ? Scouting.OwnCountry
                    : p.Continent == continent ? Scouting.OwnContinent
                    : Scouting.Abroad, Scouting.Fame((int)p.Level)), watched.GetValueOrDefault(p.Id));
            var had = totals.GetValueOrDefault(p.Competition);
            totals[p.Competition] = (had.Sum + known, had.Count + 1);
        }
        return totals.ToDictionary(t => t.Key, t => t.Value.Count == 0 ? 0 : (int)Math.Round((double)t.Value.Sum / t.Value.Count));
    }
}
