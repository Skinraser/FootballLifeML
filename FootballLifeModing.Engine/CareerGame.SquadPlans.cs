using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Who each club still needs (docs/contracts.md, part 1): the reading its renewals and its transfer
// list are made from. Sim/SquadPlan.cs is the rule; this reads a club's squad and its players'
// potential out of the career and hands them to it.
public sealed partial class CareerGame
{
    /// <summary>
    /// Every senior player of a club and what it makes of him today: starter, cover, prospect or
    /// surplus, in the shape its manager plays.
    /// </summary>
    internal Dictionary<long, SquadRole> PlanOf(long clubId, DateOnly d)
    {
        var squad = Squad(clubId, d);
        if (squad.Count == 0) return [];
        // a man's ceiling as the career keeps it — it moves as he grows or stalls — and, for one
        // the career has not grown yet, the one he would be given (EnsurePeople)
        var kept = _conn.Rows<(long Id, long Potential)>(
                "SELECT g.player_id, g.potential FROM player_growth g JOIN player p ON p.id = g.player_id WHERE p.club_id = @clubId",
                new { clubId })
            .ToDictionary(x => x.Id, x => (int)x.Potential);
        return SquadPlan.Of(Formations.ByName(ShapeOf(clubId)), squad, p =>
            kept.TryGetValue(p.Id, out var potential) ? potential : PotentialOf(p.Id, p.Level, p.Age, clubId));
    }
}
