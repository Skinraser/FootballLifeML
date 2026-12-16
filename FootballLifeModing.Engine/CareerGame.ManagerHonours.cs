using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// A manager's awards on his profile (docs/awards.md): every Manager of the season he won in a
/// league, and Manager of the year once the night has named him. Yours are the rows kept as yours;
/// another man's are found by his id.
/// </summary>
public partial class CareerGame
{
    /// <param name="Season">The season's label, "2031/32".</param>
    /// <param name="Year">The season's first year, for matching a row of the record.</param>
    /// <param name="Why">The case in words, as it was made when he won it.</param>
    public sealed record ManagerHonourView(int Year, string Season, string Award, string? Club, string? League, string? Why);

    /// <summary>Your awards, newest first.</summary>
    public List<ManagerHonourView> YourManagerHonours() => ManagerHonours(null);

    /// <summary>A manager's awards, newest first: yours when <paramref name="managerId"/> is null.</summary>
    internal List<ManagerHonourView> ManagerHonours(long? managerId)
    {
        var c = Current;
        if (c == null) return [];
        var who = managerId == null ? "yours = 1" : "manager_id = @managerId";
        var season = _conn.Rows<(long Season, long Club, long Competition, string? Why)>($"""
            SELECT season, club_id, competition_id, why FROM career_manager_award
            WHERE award = @award AND place = 1 AND {who}
            """, new { award = ManagerOfTheSeasonAward, managerId });
        var year = _conn.Rows<(long Season, long? Club, string? Why)>($"""
            SELECT season, club_id, why FROM career_world_award WHERE award = @award AND place = 1 AND {who}
            """, new { award = ManagerAward, managerId })
            // named on the night, not before: a shortlist is not an award
            .Where(r => c.Date >= new DateOnly((int)r.Season + 1, BallonDor.Night.Month, BallonDor.Night.Day));
        return season.Select(r => new ManagerHonourView((int)r.Season, SeasonCalendar.Label((int)r.Season), ManagerOfTheSeasonAward,
                    ClubName(r.Club), _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @id", new { id = r.Competition }), r.Why))
            .Concat(year.Select(r => new ManagerHonourView((int)r.Season, SeasonCalendar.Label((int)r.Season), ManagerAward,
                    r.Club is { } k ? ClubName(k) : null, null, r.Why)))
            .OrderByDescending(h => h.Year).ThenBy(h => h.League == null ? 0 : 1).ToList();
    }
}
