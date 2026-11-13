using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// The men in the other dugouts. Every club of the world has a manager with a style of his own
/// (<see cref="ManagerStyle"/>): it decides the shape he plays, the instructions he plays it with,
/// and what he looks for in a player. Nothing of him is stored — a career's seed and a club's id
/// say who he is — so four hundred clubs cost four hundred numbers and no rows.
/// </summary>
public sealed partial class CareerGame
{
    readonly Dictionary<long, ManagerStyle> _styles = [];

    /// <summary>Forgets who the managers are, for when the career they belong to ends or begins.</summary>
    void ForgetManagers() => _styles.Clear();

    /// <summary>
    /// How this club's manager goes about it. Yours is your own business, so your club answers
    /// with the way you have set the side up rather than with a style of its own.
    /// </summary>
    public ManagerStyle StyleOf(long clubId)
    {
        if (_styles.TryGetValue(clubId, out var held)) return held;
        return _styles[clubId] = ManagerStyles.Of((int)(Current?.Seed ?? 0), clubId);
    }

    /// <summary>
    /// A club's manager as a screen shows him, or nothing at all for your own club: there the side
    /// is set up the way you set it up, and the dugout is yours.
    /// </summary>
    public DugoutView? ManagerOf(long clubId)
    {
        if (Current is { } c && MyClub(c) == clubId) return null;
        var style = StyleOf(clubId);
        return new DugoutView(style.Name, style.How, style.Formation, Of(style.Plan).Describe());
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
