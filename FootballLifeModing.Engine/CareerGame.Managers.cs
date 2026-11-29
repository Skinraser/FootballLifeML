using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// The men in the other dugouts. Every club of the world has a manager with a style of his own
/// (<see cref="ManagerStyle"/>): it decides the shape he plays, the instructions he plays it with,
/// and what he looks for in a player. A club gets the manager its squad suits (<see cref="AssignStyles"/>),
/// kept in <c>career_style</c>; a club without one falls back to a draw from the career's seed.
/// </summary>
public sealed partial class CareerGame
{
    readonly Dictionary<long, ManagerStyle> _styles = [];
    Dictionary<long, string>? _assigned;

    /// <summary>Forgets who the managers are, for when the career they belong to ends or begins.</summary>
    void ForgetManagers()
    {
        _styles.Clear();
        _assigned = null;
        _shapes = null;
    }

    /// <summary>
    /// How this club's manager goes about it. Yours is your own business, so your club answers
    /// with the way you have set the side up rather than with a style of its own.
    /// </summary>
    public ManagerStyle StyleOf(long clubId)
    {
        if (_styles.TryGetValue(clubId, out var held)) return held;
        _assigned ??= Current == null ? [] : _conn.Rows<(long Club, string Style)>("SELECT club_id, style FROM career_style")
            .ToDictionary(r => r.Club, r => r.Style);
        return _styles[clubId] = _assigned.TryGetValue(clubId, out var name) && ManagerStyles.All.FirstOrDefault(s => s.Name == name) is { } style
            ? style
            : ManagerStyles.Of((int)(Current?.Seed ?? 0), clubId);
    }

    /// <summary>
    /// How much a manager's eye counts when a club's style is chosen, in level points per point of
    /// the abilities he looks for (see <see cref="StyleFits"/>).
    /// </summary>
    const double StyleEye = 0.15;

    /// <summary>How much of a style's taste in age counts when a club's style is chosen.</summary>
    const double StyleAge = 0.4;

    /// <summary>
    /// How far apart two styles can be, in level points, and still be a toss-up: the board does not
    /// work it out to the decimal, and two clubs with much the same squad should not all end up
    /// with the same man.
    /// </summary>
    const double StyleChance = 0.6;

    /// <summary>
    /// Gives every club of the world the manager its squad suits: the style whose shape its best
    /// players fit, whose eye sees what they are good at, and whose taste in age matches theirs,
    /// with a little chance between two that suit it about as well. Run when a career begins, and
    /// once on a save from before there were styles to keep. Your own club is set up by you.
    /// </summary>
    void AssignStyles(DateOnly day)
    {
        var c = Require();
        var squads = Players("p.club_id IS NOT NULL", new { }, day).GroupBy(p => p.ClubId)
            .Where(g => g.Count() >= 11).ToList();
        // how each squad fits each style, and how the squads of its own league fit it on average: a
        // club is given the style it suits better than its rivals do. Held against the whole world
        // instead, every top-flight side passes better than most and they all got the same man
        var fits = squads.ToDictionary(g => g.Key, g => StyleFits(g.Select(p => p with { Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList()));
        var league = _conn.Rows<(long Club, long? Competition)>("SELECT id, competition_id FROM club")
            .ToDictionary(r => r.Club, r => r.Competition ?? 0);
        var means = fits.GroupBy(f => league.GetValueOrDefault(f.Key))
            .ToDictionary(g => g.Key, g => Enumerable.Range(0, ManagerStyles.All.Count).Select(i => g.Average(f => f.Value[i])).ToArray());
        var rows = fits.Select(f =>
        {
            var mean = means[league.GetValueOrDefault(f.Key)];
            return new
            {
                club = f.Key,
                style = ManagerStyles.All[Enumerable.Range(0, ManagerStyles.All.Count)
                    .MaxBy(i => f.Value[i] - mean[i] + StyleChance * Seeded.Rng((int)c.Seed, 13, f.Key * 16 + i).NextDouble())].Name,
            };
        }).ToList();
        using var tx = _conn.BeginTransaction();
        _conn.Execute("DELETE FROM career_style", transaction: tx);
        _conn.Execute("INSERT INTO career_style (club_id, style) VALUES (@club, @style)", rows, tx);
        tx.Commit();
        _styles.Clear();
        _assigned = null;
        _shapes = null;
    }

    /// <summary>
    /// How well a squad suits each style (in <see cref="ManagerStyles.All"/>'s order), in level
    /// points: the strength of its best XI in the style's shape, what that XI has of the abilities
    /// the style looks for, and how its age sits with the age the style leans towards.
    /// </summary>
    internal static double[] StyleFits(IReadOnlyList<SquadPlayer> squad) =>
        ManagerStyles.All.Select(style =>
        {
            var xi = Selection.BestEleven(Formations.ByName(style.Formation), squad);
            var men = xi.Filled.Select(x => x.Player).ToList();
            var eye = men.Where(p => p.Abilities != null).Select(p =>
                    style.Looks.Sum(l => l.Of(p.Abilities!) * l.Weight) / style.Looks.Sum(l => l.Weight))
                .DefaultIfEmpty(0).Average();
            // his taste in age counts for less here than it does when he buys: a club picks a
            // manager for how its side plays, and an XI a year younger than most is not a reason
            var age = men.Count == 0 ? 0 : men.Average(p => Math.Clamp((p.Age - 27) / 7.0, -1, 1)) * style.AgeTilt * StyleAge;
            return xi.Strength + StyleEye * eye + age;
        }).ToArray();

    /// <summary>
    /// A club's manager as a screen shows him, or nothing at all for your own club: there the side
    /// is set up the way you set it up, and the dugout is yours.
    /// </summary>
    public DugoutView? ManagerOf(long clubId)
    {
        // and nothing for the country you manage either: its dugout is yours too
        if (Current is { } c && (MyClub(c) == clubId || c.NationClubId == clubId)) return null;
        var style = StyleOf(clubId);
        return new DugoutView(style.Name, style.How, ShapeOf(clubId), Of(style.Plan).Describe());
    }

    /// <summary>
    /// How short of his shape a club is, position by position: what the manager would go shopping
    /// for. A side set up with five at the back wants five defenders; the same squad under a
    /// manager who plays 4-4-2 is a defender over and a midfielder short.
    /// </summary>
    /// <param name="squad">The club's first-team players.</param>
    public Dictionary<int, int> Needs(long clubId, IReadOnlyList<SquadPlayer> squad)
    {
        var have = squad.GroupBy(p => p.Position).ToDictionary(g => g.Key, g => g.Count());
        var needs = new Dictionary<int, int>();
        foreach (var (position, wanted) in StyleOf(clubId).Wants)
        {
            // two deep in every place he plays, a keeper apart: a shape is eleven players and a
            // season is fifty matches
            var want = position == Positions.GK ? wanted + 1 : wanted * 2;
            var short_ = want - have.GetValueOrDefault(position);
            if (short_ > 0) needs[position] = short_;
        }
        return needs;
    }
}
