using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// The shape the other clubs play, and how they change it (docs/managers.md). A manager starts in
/// his style's own formation. When it is not working — six league matches in it, and well short
/// of what his squad should be taking from them — he tries the shape his players fit best. He
/// keeps his instructions: a counter-attacking manager is still one in a 4-2-3-1.
/// </summary>
public sealed partial class CareerGame
{
    /// <summary>How many league matches a shape gets before it is judged.</summary>
    internal const int ShapeTrial = 6;

    /// <summary>
    /// How far under what his squad should take, in points a game over the trial, before a manager
    /// changes it. Six matches are a small sample — a side that should take 1.5 a game takes under
    /// 0.8 about one run in eight by chance alone — so it has to be a clear shortfall.
    /// </summary>
    internal const double ShapeShortfall = 0.7;

    Dictionary<long, string>? _shapes;

    /// <summary>The formation a club plays now: the one its manager changed to, or his style's own.</summary>
    internal string ShapeOf(long clubId)
    {
        _shapes ??= _conn.Rows<(long Club, string Formation)>("SELECT club_id, formation FROM career_shape")
            .ToDictionary(r => r.Club, r => r.Formation);
        return _shapes.TryGetValue(clubId, out var shape) ? shape : StyleOf(clubId).Formation;
    }

    /// <summary>The formation a club plays now, for the screens and the tests.</summary>
    public string ShapeOfClub(long clubId) => ShapeOf(clubId);

    /// <summary>
    /// What a club at this place in its league's order of strength takes a game over a season:
    /// about 2.2 at the top and 0.9 at the bottom, which is what the strongest and weakest squads
    /// of a real league take.
    /// </summary>
    internal static double ExpectedPointsPerGame(int rank, int clubs) =>
        clubs <= 1 ? 1.4 : 2.2 - 1.3 * (rank - 1) / (clubs - 1);

    /// <summary>
    /// Every computer-run club's last league matches in the shape it plays, held against what its
    /// squad should take. Run weekly. A club well short of it changes shape.
    /// </summary>
    internal void ReviewShapes(DateOnly d, long season)
    {
        var c = Require();
        var yours = MyClub(c);
        var since = _conn.Rows<(long Club, string Since)>("SELECT club_id, since FROM career_shape")
            .ToDictionary(r => r.Club, r => r.Since);
        // the league matches of the season, newest first, each from both sides
        var results = _conn.Rows<(long Club, long Competition, string Date, long For, long Against)>("""
            SELECT home_club_id, competition_id, date, home_goals, away_goals FROM fixture
            WHERE season = @season AND home_goals IS NOT NULL AND cup IS NULL AND cont_match_id IS NULL AND competition_id IS NOT NULL
            UNION ALL
            SELECT away_club_id, competition_id, date, away_goals, home_goals FROM fixture
            WHERE season = @season AND home_goals IS NOT NULL AND cup IS NULL AND cont_match_id IS NULL AND competition_id IS NOT NULL
            ORDER BY 3 DESC
            """, new { season });
        var due = new List<(long Club, long Competition)>();
        foreach (var club in results.GroupBy(r => r.Club))
        {
            if (club.Key == yours) continue;
            var from = since.GetValueOrDefault(club.Key);
            var trial = club.Where(r => from == null || string.CompareOrdinal(r.Date, from) > 0).Take(ShapeTrial).ToList();
            if (trial.Count < ShapeTrial) continue;
            due.Add((club.Key, trial[0].Competition));
        }
        RefitAfterSignings(d, yours);
        if (due.Count == 0) return;
        var ranks = _conn.Rows<(long Club, long Competition, long Rank, long Clubs)>("""
            SELECT c.id, c.competition_id,
                   rank() OVER (PARTITION BY c.competition_id ORDER BY coalesce(s.strength, 0) DESC),
                   count(*) OVER (PARTITION BY c.competition_id)
            FROM club c LEFT JOIN career_strength s ON s.club_id = c.id WHERE c.competition_id IS NOT NULL
            """).ToDictionary(r => r.Club);
        var lookup = results.ToLookup(r => r.Club);
        foreach (var (club, competition) in due)
        {
            if (!ranks.TryGetValue(club, out var standing) || standing.Competition != competition) continue;
            var from = since.GetValueOrDefault(club);
            var trial = lookup[club].Where(r => from == null || string.CompareOrdinal(r.Date, from) > 0).Take(ShapeTrial).ToList();
            var taken = trial.Average(r => r.For > r.Against ? 3.0 : r.For == r.Against ? 1.0 : 0.0);
            if (taken >= ExpectedPointsPerGame((int)standing.Rank, (int)standing.Clubs) - ShapeShortfall) continue;
            ChangeShape(club, d);
        }
    }

    /// <summary>
    /// How much better, in level points across the XI, another shape has to fit a squad that has
    /// just been bought into before its manager changes to it: one man who would otherwise play
    /// somewhere he cannot, or a few somewhere he only can (SquadPlayer.Penalty).
    /// </summary>
    internal const double ShapeRefit = 0.35;

    /// <summary>
    /// The clubs that signed somebody this week look at their squad again. A club that bought two
    /// wingers for a side with no wide forwards in its shape now has a squad that fits a front
    /// three better, and its manager plays one. The fit is read off the squad as it would be
    /// fresh, so a tired week does not move it.
    /// </summary>
    void RefitAfterSignings(DateOnly d, long? yours)
    {
        var buyers = _conn.Rows<long>("SELECT DISTINCT to_club_id FROM transfer WHERE to_club_id IS NOT NULL AND date > @from AND date <= @to",
            new { from = Iso(d.AddDays(-7)), to = Iso(d) });
        foreach (var club in buyers)
        {
            if (club == yours) continue;
            var squad = Fresh(Squad(club, d));
            if (squad.Count < 11) continue;
            var now = ShapeOf(club);
            var fits = Formations.All.Select(f => (f.Name, Strength: Selection.BestEleven(f, squad).Strength)).ToList();
            var best = fits.MaxBy(x => x.Strength);
            if (best.Name == now || best.Strength - fits.First(x => x.Name == now).Strength < ShapeRefit) continue;
            SetShape(club, best.Name, d);
        }
    }

    /// <summary>A squad as its manager judges it for a shape: every man fit, in ordinary form and settled.</summary>
    static List<SquadPlayer> Fresh(IEnumerable<SquadPlayer> squad) =>
        squad.Where(p => p.Available).Select(p => p with { Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList();

    /// <summary>
    /// Tries another shape: the one his players fit best, of the ones he is not already playing.
    /// The trial starts again from today, so the new shape gets its six matches too.
    /// </summary>
    void ChangeShape(long club, DateOnly d)
    {
        var now = ShapeOf(club);
        var squad = Fresh(Squad(club, d));
        if (squad.Count < 11) return;
        var next = Formations.All.Where(f => f.Name != now)
            .Select(f => (f.Name, Strength: Selection.BestEleven(f, squad).Strength))
            .OrderByDescending(x => x.Strength).First().Name;
        SetShape(club, next, d);
    }

    void SetShape(long club, string next, DateOnly d)
    {
        ShapeOf(club);
        _conn.Execute("""
            INSERT INTO career_shape (club_id, formation, since) VALUES (@club, @next, @day)
            ON CONFLICT(club_id) DO UPDATE SET formation = excluded.formation, since = excluded.since
            """, new { club, next, day = Iso(d) });
        (_shapes ??= [])[club] = next;
    }
}
