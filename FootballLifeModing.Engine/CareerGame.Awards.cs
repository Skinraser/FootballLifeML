using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The league's awards: player of the month, and at the season's end player and young player of
// the season, the top scorer and the team of the season. All from the players' match ratings.
public sealed partial class CareerGame
{
    public const string PlayerOfTheSeason = "Player of the season", YoungPlayer = "Young player of the season",
        GoldenBoot = "Top scorer", TeamOfTheSeason = "Team of the season";

    static readonly (string Line, int[] Positions, int Count)[] TeamShape =
    [
        ("GK", [Positions.GK], 1),
        ("DEF", [Positions.CB, Positions.LB, Positions.RB], 4),
        ("MID", [Positions.DMF, Positions.CMF, Positions.LMF, Positions.RMF, Positions.AMF], 3),
        ("FWD", [Positions.LWF, Positions.RWF, Positions.SS, Positions.CF], 3),
    ];

    void Award(int season, string award, long playerId, long? clubId, string? value) => _conn.Execute("""
        INSERT OR REPLACE INTO career_award (season, award, player_id, club_id, value) VALUES (@season, @award, @playerId, @clubId, @value)
        """, new { season, award, playerId, clubId, value });

    /// <summary>The 1st of a month: the best-rated player of the month before, who played most of his club's matches in it.</summary>
    void PlayerOfTheMonth(DateOnly d)
    {
        var c = Require();
        var month = d.AddMonths(-1);
        var range = new { from = Iso(month), to = Iso(d), competition = c.CompetitionId };
        var perClub = _conn.ExecuteScalar<double>("""
            SELECT coalesce(2.0 * count(*) / nullif((SELECT count(*) FROM career_club), 0), 0) FROM fixture
            WHERE date >= @from AND date < @to AND competition_id = @competition AND home_goals IS NOT NULL
            """, range);
        if (perClub < 1) return;
        var best = _conn.Rows<(long Player, string Name, long Club, string ClubName, double Rating)>("""
            SELECT m.player_id, p.name, m.club_id, cl.name, avg(m.rating) AS r FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            JOIN player p ON p.id = m.player_id JOIN club cl ON cl.id = m.club_id
            WHERE f.date >= @from AND f.date < @to AND f.competition_id = @competition GROUP BY m.player_id, m.club_id
            HAVING count(*) >= @least ORDER BY r DESC LIMIT 1
            """, new { range.from, range.to, range.competition, least = Math.Max(1, (int)Math.Floor(perClub * 0.75)) }).FirstOrDefault();
        if (best.Name == null) return;
        var name = month.ToString("MMMM", CultureInfo.InvariantCulture);
        Award(YourSeason(c, d), $"Player of the month: {name}", best.Player, best.Club, best.Rating.ToString("0.00", CultureInfo.InvariantCulture));
        Send(d, "award", $"Player of the month: {best.Name}",
            $"{best.Name} ({best.ClubName}) is the league's player of the month for {name}, with an average rating of {best.Rating:0.00}.", "player", best.Player);
    }

    /// <summary>The season's awards, for players who played at least half their club's matches.</summary>
    void SeasonAwards(Row c)
    {
        var leaders = Leaders(limit: 100_000);
        if (leaders.Count == 0) return;
        // a league's players, which is still more ids than one statement can bind
        var births = leaders.Select(l => l.PlayerId).Distinct().Chunk(2000)
            .SelectMany(ids => _conn.Rows<(long Id, string Birth, long Position)>(
                "SELECT id, birth_date, registered_position FROM player WHERE id IN @ids", new { ids }))
            .ToDictionary(x => x.Id);
        var matches = Table().ToDictionary(r => r.ClubId, r => r.Played);
        var regulars = leaders.Where(l => l.Rating != null && l.Apps * 2 >= matches.GetValueOrDefault(l.ClubId, 38)).ToList();
        var season = YourSeason(c);
        var lines = new List<string>();

        if (regulars.MaxBy(l => l.Rating) is { } best)
        {
            Award(season, PlayerOfTheSeason, best.PlayerId, best.ClubId, $"{best.Rating:0.00}");
            lines.Add($"Player of the season: {best.Player} ({best.Club}), {best.Rating:0.00}.");
        }
        var young = regulars.Where(l => births.TryGetValue(l.PlayerId, out var b) && PlayerItem.AgeAt(b.Birth, SeasonCalendar.Start(season)) <= 21).MaxBy(l => l.Rating);
        if (young != null)
        {
            Award(season, YoungPlayer, young.PlayerId, young.ClubId, $"{young.Rating:0.00}");
            lines.Add($"Young player of the season: {young.Player} ({young.Club}).");
        }
        if (leaders.MaxBy(l => l.Goals) is { Goals: > 0 } boot)
        {
            Award(season, GoldenBoot, boot.PlayerId, boot.ClubId, $"{boot.Goals}");
            lines.Add($"Top scorer: {boot.Player} ({boot.Club}) with {boot.Goals} goals.");
        }
        // a player who changed clubs mid-season has a line at each, but has only one place in the team
        var team = TeamShape.SelectMany(shape => regulars
                .Where(l => births.TryGetValue(l.PlayerId, out var b) && shape.Positions.Contains((int)b.Position))
                .OrderByDescending(l => l.Rating).DistinctBy(l => l.PlayerId).Take(shape.Count))
            .ToList();
        foreach (var p in team) Award(season, TeamOfTheSeason, p.PlayerId, p.ClubId, p.Position);
        if (team.Count > 0) lines.Add($"Team of the season: {string.Join(", ", team.Select(t => t.Player))}.");
        Send(c.Date, "award", $"The {SeasonCalendar.Label(season)} awards", string.Join(" ", lines), importance: Importance.Stop);
    }

    sealed record AwardRow(long Season, string Award, long PlayerId, string Player, string? Club, string? Value);

    public List<AwardView> Awards() => _conn.Rows<AwardRow>("""
        SELECT a.season AS Season, a.award AS Award, a.player_id AS PlayerId, p.name AS Player, cl.name AS Club, a.value AS Value
        FROM career_award a JOIN player p ON p.id = a.player_id LEFT JOIN club cl ON cl.id = a.club_id
        ORDER BY a.season DESC, a.award LIKE 'Player of the month%', a.award, a.value DESC
        """).Select(a => new AwardView(SeasonCalendar.Label((int)a.Season), a.Award, a.PlayerId, a.Player, a.Club, a.Value)).ToList();
}
