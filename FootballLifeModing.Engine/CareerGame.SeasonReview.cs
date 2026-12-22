using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A season of yours, looked back on (docs/history.md): the place and the board's word on it, the
// cups, who scored and who played, who made his debut, the runs and the records. Nothing is kept for
// it: it is read from the season row the career already writes (career_season) and the matches of
// the season, so a review is the same whether it is opened the night the season ends or five years
// later from the trophy cabinet — and it is not lost with the inbox when you change jobs.
public sealed partial class CareerGame
{
    /// <summary>A player as the review names him: what for, and the figure.</summary>
    public sealed record ReviewPlayer(string Award, long PlayerId, string Name, string Value, string? Detail = null);

    /// <summary>A competition of the season beside the league, and how far you went in it.</summary>
    public sealed record ReviewCompetition(string Competition, string Result, bool Won);

    /// <summary>A match the review picks out.</summary>
    public sealed record ReviewMatch(long FixtureId, string Date, string Opponent, int For, int Against, bool Home);

    /// <summary>A man who played his first match for the club this season.</summary>
    public sealed record ReviewDebut(long PlayerId, string Name, int Age, int Apps, int Goals);

    /// <param name="Verdict">What the board was told when the league ended (career_season.summary).</param>
    /// <param name="Runs">The season's longest runs worth a line: "Unbeaten in 14".</param>
    /// <param name="Records">The club's records since the career began that were set this season.</param>
    public sealed record SeasonReviewView(int Season, string Label, long ClubId, string Club, string League, int Position, int Teams,
                                          int Points, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst, string? Verdict,
                                          string? Move, bool Finished, IReadOnlyList<ReviewCompetition> Competitions,
                                          IReadOnlyList<ReviewPlayer> Players, IReadOnlyList<ReviewDebut> Debuts,
                                          IReadOnlyList<string> Runs, ReviewMatch? BestWin, ReviewMatch? WorstDefeat,
                                          int? AverageCrowd, int? HighestCrowd, IReadOnlyList<ClubRecordView> Records,
                                          IReadOnlyList<StoryView>? Stories = null, IReadOnlyList<StoryView>? SeasonEnd = null,
                                          ManagerAwardView? ManagerOfTheSeason = null, ReviewBoard? Board = null,
                                          ReviewFigures? Figures = null);

    /// <summary>The first and last day of a season of a league: July to June, or the calendar year where its country plays one.</summary>
    (DateOnly From, DateOnly To) SeasonSpan(long competitionId, int season) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId) is { } league && WorldCalendar.CalendarYear(league.Country)
            ? (new DateOnly(season, 1, 1), new DateOnly(season, 12, 31))
            : (SeasonCalendar.Start(season), SeasonCalendar.End(season));

    /// <summary>A season of yours, reviewed; null when the career has no season row for it.</summary>
    public SeasonReviewView? SeasonReview(int season, long? club = null)
    {
        var c = Require();
        var id = club ?? c.ClubId;
        var row = _conn.Rows<(long Competition, string League, long Position, long Points, string? Summary, string? Left, long Confidence)>("""
            SELECT s.competition_id, co.name, s.position, s.points, s.summary, s.left_on, s.board_confidence
            FROM career_season s JOIN competition co ON co.id = s.competition_id
            WHERE s.season = @season AND s.club_id = @id
            """, new { season, id }).FirstOrDefault();
        if (row.League == null) return null;
        var (from, to) = SeasonSpan(row.Competition, season);
        var (fromIso, toIso) = (Iso(from), Iso(row.Left is { } left && string.CompareOrdinal(left, Iso(to)) < 0 ? DateOnly.Parse(left) : to));
        var label = from.Month == 1 ? $"{season}" : SeasonCalendar.Label(season);

        var results = ClubResults(id, toIso, fromIso);
        var league = _conn.Rows<(long Fixture, long Competition, string? Cup)>(
            "SELECT id, coalesce(competition_id, 0), cup FROM fixture WHERE id IN @ids", new { ids = results.Select(r => r.Fixture).ToList() })
            .ToDictionary(f => f.Fixture);
        var inLeague = results.Where(r => league.TryGetValue(r.Fixture, out var f) && f.Cup == null && f.Competition == row.Competition).ToList();
        var teams = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM (SELECT home_club_id FROM fixture WHERE season = @season AND competition_id = @comp AND cup IS NULL
                                  UNION SELECT away_club_id FROM fixture WHERE season = @season AND competition_id = @comp AND cup IS NULL)
            """, new { season, comp = row.Competition });
        var move = _conn.Rows<(long Up, string? To)>("""
            SELECT m.up, co.name FROM career_division_move m LEFT JOIN competition co ON co.id = m.to_id
            WHERE m.season = @season AND m.club_id = @id
            """, new { season, id }).Select(m => (m.Up != 0 ? "Promoted" : "Relegated") + (m.To != null ? $" to {m.To}" : "")).FirstOrDefault();

        // ---- the cups and the continent, from the club's own ties in the season ----
        var competitions = new List<ReviewCompetition>();
        foreach (var g in results.Where(r => league.TryGetValue(r.Fixture, out var f) && f.Cup != null)
                     .GroupBy(r => league[r.Fixture].Cup!))
        {
            var last = g.Last();
            var (name, stage) = CardCompetitionOf(last.Fixture);
            var won = _conn.ExecuteScalar<long>("""
                SELECT EXISTS (SELECT 1 FROM career_cup_won WHERE cup = @cup AND club_id = @id AND season = @season)
                    OR EXISTS (SELECT 1 FROM career_cont_won WHERE competition = @cup AND club_id = @id AND edition IN (@season, @next))
                """, new { cup = g.Key, id, season, next = season + 1 }) != 0;
            var stillIn = !won && _conn.ExecuteScalar<long>("""
                SELECT EXISTS (SELECT 1 FROM fixture WHERE cup = @cup AND home_goals IS NULL AND (home_club_id = @id OR away_club_id = @id))
                """, new { cup = g.Key, id }) != 0;
            var round = (stage ?? "").Replace(", first leg", "").Replace(", second leg", "");
            competitions.Add(new ReviewCompetition(name, won ? "Winners" : stillIn ? $"In the {round.ToLowerInvariant()}"
                : round.Length > 0 ? $"Out in the {round.ToLowerInvariant()}" : "Out", won));
        }

        // ---- the players, over every competitive match of the club's in the season ----
        var lines = _conn.Rows<(long Player, string Name, string Birth, long Apps, long Starts, long Minutes, long Goals, long Assists, double Rating)>($"""
            SELECT m.player_id, p.name, p.birth_date, count(*), sum(m.started), sum(m.minute_off - m.minute_on), sum(m.goals), sum(m.assists),
                   coalesce(avg(m.rating), 0)
            FROM player_match m JOIN player p ON p.id = m.player_id
            WHERE m.club_id = @id AND m.fixture_id IN @ids
            GROUP BY m.player_id
            """, new { id, ids = results.Select(r => r.Fixture).ToList() });
        var players = new List<ReviewPlayer>();
        void Best(string award, IEnumerable<(long Player, string Name, string Birth, long Apps, long Starts, long Minutes, long Goals, long Assists, double Rating)> pool,
                  Func<(long Player, string Name, string Birth, long Apps, long Starts, long Minutes, long Goals, long Assists, double Rating), double> by,
                  Func<(long Player, string Name, string Birth, long Apps, long Starts, long Minutes, long Goals, long Assists, double Rating), string> value)
        {
            var top = pool.Where(p => by(p) > 0).OrderByDescending(by).ThenByDescending(p => p.Minutes).FirstOrDefault();
            if (top.Name != null) players.Add(new ReviewPlayer(award, top.Player, top.Name, value(top), $"{top.Apps} apps"));
        }
        var enough = Math.Max(5, results.Count / 3);
        Best("Top scorer", lines, p => p.Goals, p => $"{p.Goals} goals");
        Best("Most assists", lines, p => p.Assists, p => $"{p.Assists} assists");
        Best("Most appearances", lines, p => p.Apps, p => $"{p.Apps}");
        Best("Best rating", lines.Where(p => p.Apps >= enough), p => p.Rating, p => p.Rating.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        var signed = _conn.Rows<long>("""
            SELECT DISTINCT player_id FROM transfer WHERE to_club_id = @id AND date >= @signedFrom AND date <= @to
            """, new { id, signedFrom = Iso(from.AddDays(-60)), to = toIso }).ToHashSet();
        Best("Signing of the season", lines.Where(p => signed.Contains(p.Player) && p.Apps >= 5), p => p.Rating,
            p => p.Rating.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        Best("Young player", lines.Where(p => PlayerItem.AgeAt(p.Birth, from) <= 21), p => p.Minutes, p => $"{p.Minutes}′");

        // ---- who played his first match for the club this season ----
        var began = CareerBegan();
        var firstSeason = _conn.Rows<(long Player, long First)>("""
            SELECT player_id, min(season) FROM player_season WHERE club_id = @id AND player_id IN @ids GROUP BY player_id
            """, new { id, ids = lines.Select(l => l.Player).ToList() }).ToDictionary(x => x.Player, x => x.First);
        var debuts = lines.Where(l => firstSeason.GetValueOrDefault(l.Player) == season && NewToClub(l.Player, id, began))
            .OrderByDescending(l => l.Apps)
            .Select(l => new ReviewDebut(l.Player, l.Name, PlayerItem.AgeAt(l.Birth, from), (int)l.Apps, (int)l.Goals)).ToList();

        // ---- the runs and the matches ----
        var scores = Scores(results);
        var runs = new[] { RunKind.Unbeaten, RunKind.Winning, RunKind.Winless, RunKind.Losing }
            .Select(k => (Kind: k, Length: History.Longest(scores, k).Length))
            .Where(r => r.Length >= History.ReportFrom(r.Kind))
            .Select(r => "Longest: " + History.Line(r.Kind, r.Length).ToLowerInvariant()).ToList();
        ReviewMatch? Pick(IEnumerable<ClubResult> pool) => pool.FirstOrDefault() is { Fixture: > 0 } m
            ? new ReviewMatch(m.Fixture, m.Date, ClubName(m.Opponent), m.For, m.Against, m.Home) : null;
        var bestWin = Pick(results.Where(r => r.For > r.Against).OrderByDescending(r => r.For - r.Against).ThenByDescending(r => r.For));
        var worst = Pick(results.Where(r => r.For < r.Against).OrderByDescending(r => r.Against - r.For).ThenByDescending(r => r.Against));

        var crowds = _conn.Rows<long>("SELECT crowd FROM career_attendance WHERE fixture_id IN @ids",
            new { ids = results.Where(r => r.Home).Select(r => r.Fixture).ToList() });

        // ---- the club's records that fell this season ----
        var records = Records(id, ClubResults(id), null)
            .Where(r => r.Date != null && (r.Date == label || (string.CompareOrdinal(r.Date, fromIso) >= 0 && string.CompareOrdinal(r.Date, toIso) <= 0)))
            .ToList();

        var table = ReviewTable(row.Competition, season, id);
        var w = inLeague.Count(r => r.For > r.Against);
        var d = inLeague.Count(r => r.For == r.Against);
        var stories = SeasonStories(season).Where(x => x.Yours || x.Kind is StoryKinds.FinalDay or StoryKinds.Escape or StoryKinds.Race).ToList();
        return new SeasonReviewView(season, label, id, ClubName(id), row.League, (int)row.Position, teams, (int)row.Points,
            w, d, inLeague.Count - w - d, inLeague.Sum(r => r.For), inLeague.Sum(r => r.Against), row.Summary, move,
            row.Summary != null, competitions, players, debuts, runs, bestWin, worst,
            crowds.Count > 0 ? (int)crowds.Average() : null, crowds.Count > 0 ? (int)crowds.Max() : null, records,
            // the season's stories, and the ones it ended on (CareerGame.Stories)
            stories.Where(x => x.Kind is not (StoryKinds.FinalDay or StoryKinds.Escape or StoryKinds.Retiring)).Take(6).ToList(),
            stories.Where(x => x.Kind is StoryKinds.FinalDay or StoryKinds.Escape or StoryKinds.Retiring).Take(6).ToList(),
            ManagerAwards(row.Competition).FirstOrDefault(m => m.Year == season && m.Place == 1),
            // the board's page and the league's (CareerGame.SeasonReviewParts)
            // the board's page; the league's is read on its own (SeasonReviewLeague)
            ReviewBoardOf(season, id, table, row.Confidence), FiguresOf(results, lines.Count));
    }
}
