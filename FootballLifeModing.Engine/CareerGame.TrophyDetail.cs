using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// One season of one competition under you, opened from the Trophies screen: every match you
// played in it, the record they add up to, the players who scored them and, for a league, where
// everyone finished. Your club's matches are fixtures, whatever they belong to: a league's by its
// competition and season, a cup's through its ties (cup_tie_id), a continental competition's
// through its matches (cont_match_id). A national team's tournament matches are not fixtures,
// so those are read from the competition's own matches, without scorers.
public sealed partial class CareerGame
{
    /// <param name="reference">An honour's Ref: "league:id:season", "cup:id:season" or "cont:id:edition:body".</param>
    public SeasonDetailView SeasonDetail(string reference, long club)
    {
        Require();
        var parts = reference.Split(':');
        if (parts.Length < 3 || !long.TryParse(parts[2], out var season)) throw new ArgumentException("that is not a season of a competition");
        var kind = parts[0];
        var id = parts[1];

        List<MatchRow> rows;
        string competition;
        IReadOnlyList<StandingRow>? table = null;
        switch (kind)
        {
            case "league":
            {
                var compId = long.Parse(id, CultureInfo.InvariantCulture);
                competition = _conn.ExecuteScalar<string>("SELECT name FROM competition WHERE id = @compId", new { compId }) ?? "League";
                rows = _conn.Rows<MatchRow>("""
                    SELECT id AS FixtureId, date AS Date, 'Matchday ' || round AS Stage, home_club_id AS Home, away_club_id AS Away,
                           home_goals AS HomeGoals, away_goals AS AwayGoals, pens_home AS PensHome, pens_away AS PensAway
                    FROM fixture WHERE competition_id = @compId AND season = @season AND cup IS NULL
                      AND (home_club_id = @club OR away_club_id = @club) ORDER BY date, id
                    """, new { compId, season, club }).ToList();
                table = Table(compId, season: (int)season);
                break;
            }
            case "cup":
            {
                var cup = AllCups().FirstOrDefault(w => w.Cup.Id == id)?.Cup;
                competition = cup?.Name ?? id;
                rows = _conn.Rows<MatchRow>("""
                    SELECT f.id AS FixtureId, f.date AS Date, coalesce(f.cup_round, t.round) AS Stage, f.home_club_id AS Home, f.away_club_id AS Away,
                           f.home_goals AS HomeGoals, f.away_goals AS AwayGoals, f.pens_home AS PensHome, f.pens_away AS PensAway, f.leg AS Leg
                    FROM fixture f JOIN career_cup_tie t ON t.id = f.cup_tie_id
                    WHERE t.season = @season AND t.cup = @id AND (f.home_club_id = @club OR f.away_club_id = @club) ORDER BY f.date, f.id
                    """, new { season, id, club }).ToList();
                foreach (var r in rows)
                {
                    var round = cup?.Rounds.FirstOrDefault(x => x.Id == r.Stage);
                    r.Stage = (round?.Name ?? r.Stage) + (round is { Legs: 2 } && r.Leg is { } leg ? leg == 1 ? ", first leg" : ", second leg" : "");
                }
                break;
            }
            case "cont":
            {
                var bodyId = parts.Length > 3 ? parts[3] : null;
                var def = Bodies().Where(b => bodyId == null || b.Id == bodyId).SelectMany(b => b.Competitions).FirstOrDefault(c => c.Id == id);
                competition = def?.Name ?? id;
                rows = _conn.Rows<MatchRow>("""
                    SELECT f.id AS FixtureId, f.date AS Date, m.stage AS Stage, f.home_club_id AS Home, f.away_club_id AS Away,
                           f.home_goals AS HomeGoals, f.away_goals AS AwayGoals, f.pens_home AS PensHome, f.pens_away AS PensAway, m.leg AS Leg
                    FROM fixture f JOIN career_cont_match m ON m.id = f.cont_match_id
                    WHERE m.edition = @season AND m.competition = @id AND (f.home_club_id = @club OR f.away_club_id = @club) ORDER BY f.date, f.id
                    """, new { season, id, club }).ToList();
                // a national team's matches are not fixtures: the competition's own rows, then
                if (rows.Count == 0)
                    rows = _conn.Rows<MatchRow>("""
                        SELECT NULL AS FixtureId, date AS Date, stage AS Stage, home_club_id AS Home, away_club_id AS Away,
                               coalesce(home_goals, 0) + coalesce(extra_home_goals, 0) AS HomeGoals,
                               coalesce(away_goals, 0) + coalesce(extra_away_goals, 0) AS AwayGoals,
                               pens_home AS PensHome, pens_away AS PensAway, leg AS Leg, home_goals IS NULL AS Unplayed
                        FROM career_cont_match WHERE edition = @season AND competition = @id
                          AND (home_club_id = @club OR away_club_id = @club) ORDER BY date, id
                        """, new { season, id, club }).ToList();
                foreach (var r in rows)
                {
                    var stage = def?.Stages.FirstOrDefault(x => x.Id == r.Stage);
                    r.Stage = (stage?.Name ?? r.Stage) + (r.Leg is 2 ? ", second leg" : "");
                }
                break;
            }
            default:
                throw new ArgumentException("that is not a season of a competition");
        }

        var names = rows.SelectMany(r => new[] { r.Home, r.Away }).Distinct().ToDictionary(c => c, ClubName);
        var played = rows.Where(r => r.HomeGoals != null && !r.Unplayed).ToList();
        var matches = rows.Select(r =>
        {
            var yoursHome = r.Home == club;
            string? outcome = null;
            if (r.HomeGoals is { } hg && r.AwayGoals is { } ag && !r.Unplayed)
            {
                var (mine, theirs) = yoursHome ? (hg, ag) : (ag, hg);
                outcome = mine > theirs ? "W" : mine < theirs ? "L" : r.PensHome is { } ph && r.PensAway is { } pa
                    ? ((yoursHome ? ph > pa : pa > ph) ? "W" : "L") : "D";
            }
            return new SeasonMatchView(r.FixtureId, r.Date, r.Stage, r.Home, names[r.Home], r.Away, names[r.Away],
                r.Unplayed ? null : r.HomeGoals, r.Unplayed ? null : r.AwayGoals, r.PensHome, r.PensAway, outcome);
        }).ToList();

        int For(MatchRow r) => (int)(r.Home == club ? r.HomeGoals!.Value : r.AwayGoals!.Value);
        int Against(MatchRow r) => (int)(r.Home == club ? r.AwayGoals!.Value : r.HomeGoals!.Value);
        var done = matches.Where(m => m.Outcome != null).ToList();
        var record = new SeasonRecordView(done.Count, done.Count(m => m.Outcome == "W"), done.Count(m => m.Outcome == "D"),
            done.Count(m => m.Outcome == "L"), played.Sum(For), played.Sum(Against), played.Count(r => Against(r) == 0));

        // your players' part in it, from the matches that were fixtures
        var ids = rows.Where(r => r.FixtureId != null).Select(r => r.FixtureId!.Value).ToList();
        var players = ids.Count == 0 ? [] : _conn.Rows<SeasonPlayerView>("""
            SELECT m.player_id AS Id, p.name AS Name, count(*) AS Apps, sum(m.goals) AS Goals, sum(m.assists) AS Assists,
                   round(avg(m.rating), 2) AS Rating, sum(m.minute_off - m.minute_on) AS Minutes
            FROM player_match m JOIN player p ON p.id = m.player_id
            WHERE m.fixture_id IN @ids AND m.club_id = @club
            GROUP BY m.player_id ORDER BY sum(m.goals) DESC, sum(m.assists) DESC, count(*) DESC
            """, new { ids, club }).ToList();

        return new SeasonDetailView(competition, kind, ClubName(club), club, matches, record, players, table);
    }

    sealed class MatchRow
    {
        public long? FixtureId { get; set; }
        public string Date { get; set; } = "";
        public string Stage { get; set; } = "";
        public long Home { get; set; }
        public long Away { get; set; }
        public long? HomeGoals { get; set; }
        public long? AwayGoals { get; set; }
        public long? PensHome { get; set; }
        public long? PensAway { get; set; }
        public long? Leg { get; set; }
        public bool Unplayed { get; set; }
    }
}

/// <param name="Outcome">W, D or L for you; null while it is still to be played.</param>
public sealed record SeasonMatchView(long? FixtureId, string Date, string Stage, long HomeId, string Home, long AwayId, string Away,
                                     long? HomeGoals, long? AwayGoals, long? PensHome, long? PensAway, string? Outcome);

/// <param name="CleanSheets">Matches you conceded nothing in.</param>
public sealed record SeasonRecordView(int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst, int CleanSheets);

/// <summary>One of your players in that season of that competition.</summary>
public sealed class SeasonPlayerView
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long Apps { get; set; }
    public long Goals { get; set; }
    public long Assists { get; set; }
    public double? Rating { get; set; }
    public long Minutes { get; set; }
}

/// <param name="Table">The final table, for a league season; null for a cup.</param>
public sealed record SeasonDetailView(string Competition, string Kind, string Club, long ClubId, IReadOnlyList<SeasonMatchView> Matches,
                                      SeasonRecordView Record, IReadOnlyList<SeasonPlayerView> Players, IReadOnlyList<StandingRow>? Table);
