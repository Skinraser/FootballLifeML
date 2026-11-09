using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// A club's reserve side cannot play in the same league as the club itself: Zimbru-2 cannot be in
// the Super Liga while Zimbru is, and the Liga 1 place that would send it there goes to the next
// club instead. The database says which clubs are somebody's reserves (club.parent_club_id), so
// nothing here depends on reading "2" or "B" off the end of a name.

public sealed partial class CareerGame
{
    Dictionary<long, long>? _parents;

    /// <summary>Each club that is another's reserve side, and the club it belongs to.</summary>
    Dictionary<long, long> Parents() => _parents ??= _conn
        .Rows<(long Id, long Parent)>("SELECT id, parent_club_id FROM club WHERE parent_club_id IS NOT NULL AND parent_club_id <> 0")
        .ToDictionary(x => x.Id, x => x.Parent);

    /// <summary>
    /// Whether a club may take a place in a league: not if the club it is the reserve side of
    /// plays there, and not if one of its own reserve sides does.
    /// </summary>
    internal bool MayJoin(long club, long competition)
    {
        var parents = Parents();
        var family = new List<long>();
        if (parents.TryGetValue(club, out var parent)) family.Add(parent);
        family.AddRange(parents.Where(p => p.Value == club).Select(p => p.Key));
        if (family.Count == 0) return true;
        return _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM club WHERE competition_id = @competition AND id IN @family",
            new { competition, family }) == 0;
    }
}
