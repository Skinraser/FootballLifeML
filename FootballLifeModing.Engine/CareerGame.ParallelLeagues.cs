using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Leagues played side by side at one level, which are not leagues a club belongs to but halves of
// one competition, dealt again every season. Moldova's Liga 1 is twelve clubs in two groups of
// six: a club does not stay in Group A because it was in Group A, and a club that came down from
// the Super Liga is simply one of the twelve. Without this the groups drift apart in size — the
// clubs that cross between them are moved once and never dealt back — until one of them empties.
//
// The country's structure file says which leagues make up such a level (a group with keep_sizes),
// and the sizes it deals to are the ones the leagues themselves declare.

public sealed partial class CareerGame
{
    /// <summary>
    /// Deals the clubs of each of a country's parallel levels into its leagues again, best spread
    /// evenly, for the season about to be laid out. <paramref name="season"/> is the season that
    /// has just ended, which is where last season's finishing order is read from.
    /// </summary>
    internal void RedealParallelLeagues(int country, int season)
    {
        var leagues = WorldLeagues().Where(l => l.CountryCode == country).ToList();
        if (leagues.Count == 0) return;
        var structure = leagues[0].Country;
        var byId = leagues.ToDictionary(l => l.League.Id);

        foreach (var group in structure.Groups.Where(g => g.KeepSizes && g.Leagues.Count > 1))
        {
            var members = group.Leagues.Select(id => byId.GetValueOrDefault(id)).OfType<WorldLeague>().ToList();
            if (members.Count < 2) continue;
            // a level split by region is not dealt again: a club plays in its region's league
            // because of where it is from, and no season changes that
            if (members.Any(m => m.League.Region is { Length: > 0 })) continue;
            var competitions = members.Select(m => m.CompetitionId).ToList();
            var pool = _conn.Rows<long>(
                "SELECT id FROM club WHERE competition_id IN @competitions", new { competitions }).ToList();
            if (pool.Count < members.Count) continue;

            var order = LastSeasonOrder(pool, season);
            // 1st and 4th to one group, 2nd and 3rd to the other, and so on: two groups of even
            // strength, which is what seeding a draw is for
            var sizes = members.Select(m => m.League.Clubs).ToList();
            var room = sizes.Sum() == pool.Count ? sizes : Even(pool.Count, members.Count);
            var deal = Snake(order, room);
            var rows = new List<object>();
            for (var i = 0; i < members.Count; i++)
                rows.AddRange(deal[i].Select(club => new { club, competition = members[i].CompetitionId }));
            if (rows.Count == 0) continue;
            using var tx = _conn.BeginTransaction();
            _conn.Execute("UPDATE club SET competition_id = @competition WHERE id = @club", rows, tx);
            tx.Commit();
        }
    }

    /// <summary>
    /// The clubs in the order they finished last season. A level's clubs are usually ranked
    /// together by one table — Moldova's second phase ranks the whole of Liga 1 — so the table
    /// holding most of them sets the order, and whoever it leaves out follows, each by where its
    /// own league put it. A club with no season behind it comes last.
    /// </summary>
    List<long> LastSeasonOrder(List<long> pool, int season)
    {
        var inPool = pool.ToHashSet();
        var finals = _conn.Rows<(long Competition, long Club, long Position)>("""
            SELECT competition_id, club_id, position FROM career_league_final WHERE season = @season
            """, new { season }).Where(r => inPool.Contains(r.Club)).ToList();
        var widest = finals.GroupBy(r => r.Competition).OrderByDescending(g => g.Count()).FirstOrDefault();
        var order = widest?.OrderBy(r => r.Position).Select(r => r.Club).ToList() ?? [];
        var placed = order.ToHashSet();
        order.AddRange(finals.Where(r => !placed.Contains(r.Club))
            .GroupBy(r => r.Club).Select(g => (Club: g.Key, Position: g.Min(r => r.Position)))
            .OrderBy(x => x.Position).ThenBy(x => x.Club).Select(x => x.Club));
        placed = order.ToHashSet();
        order.AddRange(pool.Where(c => !placed.Contains(c)).OrderBy(c => c));
        return order;
    }

    /// <summary>Sizes for a pool that the leagues' own declared sizes do not add up to.</summary>
    static List<int> Even(int clubs, int leagues) =>
        Enumerable.Range(0, leagues).Select(i => clubs / leagues + (i < clubs % leagues ? 1 : 0)).ToList();

    /// <summary>
    /// Deals a ranked list across groups there and back again — 1, 2, 2, 1, 1, 2 — so no group
    /// takes every strong club. A group that is full is passed over.
    /// </summary>
    static List<List<long>> Snake(List<long> order, List<int> room)
    {
        var groups = room.Select(_ => new List<long>()).ToList();
        var at = 0;
        var forward = true;
        foreach (var club in order)
        {
            // the pass that finds a group with room: without it a full group would swallow a turn
            for (var tried = 0; tried <= groups.Count; tried++)
            {
                if (groups[at].Count < room[at]) break;
                Step();
                if (tried == groups.Count) return groups;   // nowhere left to put anyone
            }
            groups[at].Add(club);
            Step();
        }
        return groups;

        void Step()
        {
            if (forward && at == groups.Count - 1) forward = false;
            else if (!forward && at == 0) forward = true;
            else at += forward ? 1 : -1;
        }
    }
}
