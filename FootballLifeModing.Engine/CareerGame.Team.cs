using Dapper;

namespace FootballLifeModing.Engine;

// Any club of the world, as the career can see it: who it is, where its league table has it,
// what its squad is worth and what it holds in the bank. Its players come from SquadList, its
// matches from Fixtures, as yours do; this is the club's own line above them.
public sealed partial class CareerGame
{
    /// <summary>A club of the world's header: null where there is no such club.</summary>
    public TeamView? Team(long clubId)
    {
        var c = Require();
        var row = _conn.Query<(string Name, long? NationId, string? Nation, long? CompetitionId, string? Competition)>("""
            SELECT cl.name, n.id, n.name, co.id, co.name FROM club cl
            LEFT JOIN nation n ON n.id = cl.nation_id LEFT JOIN competition co ON co.id = cl.competition_id
            WHERE cl.id = @clubId
            """, new { clubId }).FirstOrDefault();
        if (row.Name == null) return null;
        var squad = Squad(clubId, c.Date);
        var money = Finance(clubId);
        // where its league has it now; a league with nothing played yet has nobody placed
        StandingRow? standing = null;
        if (row.CompetitionId is { } league)
            standing = Table(league).FirstOrDefault(r => r.ClubId == clubId) is { Played: > 0 } placed ? placed : null;
        return new TeamView(clubId, row.Name, row.NationId, row.Nation, row.CompetitionId, row.Competition, standing,
            squad.Count, squad.Count == 0 ? 0 : Math.Round(squad.Average(p => p.Age), 1),
            money.SquadValue, money.WageBill, money.Balance, money.Stadium, clubId == MyClub(c), SeasonComplete(clubId));
    }

    /// <summary>
    /// Whether a club's season so far has every appearance in it. Your league's always has; any
    /// other club's only once all its matches this season were added to the players' seasons in
    /// full — eleven starters each — which a season begun before they were kept (schema 62) has not.
    /// Goals, assists and cards were always kept, so they are complete either way.
    /// </summary>
    internal bool SeasonComplete(long clubId)
    {
        if (FullyRecorded(clubId)) return true;
        var season = ClubSeason(clubId);
        var played = _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture f WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @clubId OR away_club_id = @clubId)
              AND {NotFriendly("f")}
            """, new { season, clubId });
        var starts = _conn.ExecuteScalar<long>("SELECT coalesce(sum(starts), 0) FROM player_season WHERE club_id = @clubId AND season = @season",
            new { clubId, season });
        return starts >= played * 11;
    }
}

/// <param name="Standing">Its line in its league's table, once the league has played.</param>
/// <param name="Yours">The club you manage, whose own screens say more.</param>
/// <param name="StatsComplete">Whether appearances, minutes and ratings this season count every match (SeasonComplete).</param>
public sealed record TeamView(long Id, string Name, long? NationId, string? Nation, long? CompetitionId, string? Competition,
                              StandingRow? Standing, int Players, double AverageAge, long SquadValue, long WageBill,
                              long Balance, int Stadium, bool Yours, bool StatsComplete = true);
