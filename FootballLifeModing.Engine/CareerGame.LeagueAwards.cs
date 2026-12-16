using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The awards beyond the season's own (docs/news-and-stories-plan.md, item 10): the team of the week
// of your league, the players of the month of the leagues you would have heard of, and each of those
// leagues' manager of the season. There is no manager of the month: a month is too short to say
// anything a manager did.
public sealed partial class CareerGame
{
    public const string ManagerOfTheSeasonAward = "Manager of the season";
    const string TeamOfTheWeek = "Team of the week: ";
    const string MonthPrefix = "Player of the month: ";

    /// <summary>
    /// How strong a top division's clubs are on average, as a standing (0–100), for it to be a
    /// league you would have heard of. Measured on a real save: 72 takes in 22 of them, from the
    /// Premier League down to Greece's and Norway's; 62 for the league's best club took in 200.
    /// </summary>
    const int HeardOf = 72;

    (DateOnly Day, List<WorldLeague> Leagues)? _awardLeagues;

    /// <summary>
    /// The leagues with awards beyond your own: the top division of every country whose clubs stand
    /// <see cref="HeardOf"/> or more on average, and the top division of the country you manage in.
    /// Your own league is among them when it is one of those.
    /// </summary>
    internal List<WorldLeague> AwardLeagues()
    {
        var c = Current;
        if (c == null) return [];
        if (_awardLeagues is { } known && known.Day == c.Date) return known.Leagues;
        var leagues = WorldLeagues();
        var strength = _conn.Rows<(long Competition, double Strength)>("""
            SELECT c.competition_id, avg(s.strength) FROM club c JOIN career_strength s ON s.club_id = c.id
            WHERE c.competition_id IS NOT NULL GROUP BY c.competition_id
            """).ToDictionary(r => r.Competition, r => r.Strength);
        var home = leagues.FirstOrDefault(l => l.CompetitionId == c.CompetitionId)?.CountryCode;
        var list = leagues.Where(l => l.League.Level == 1
                                      && (l.CountryCode == home || Standing(strength.GetValueOrDefault(l.CompetitionId)) >= HeardOf))
            .DistinctBy(l => l.CompetitionId).OrderByDescending(l => strength.GetValueOrDefault(l.CompetitionId)).ToList();
        _awardLeagues = (c.Date, list);
        return list;
    }

    /// <summary>Whether a league has awards: yours always, and the ones you would have heard of.</summary>
    public List<long> AwardCompetitions()
    {
        var c = Current;
        var ids = AwardLeagues().Select(l => l.CompetitionId).ToList();
        if (c != null && !ids.Contains(c.CompetitionId)) ids.Add(c.CompetitionId);
        // and a league you managed in before, whose awards are still kept
        ids.AddRange(_conn.Rows<long>("SELECT DISTINCT competition_id FROM career_award WHERE competition_id IS NOT NULL").Where(id => !ids.Contains(id)));
        return ids;
    }

    // ---- the team of the week ----

    /// <summary>
    /// Each round of your league once every match of it has been played: the best of each line of a
    /// 4-3-3 by his match rating, of the men who played an hour. Told the day the round ends; rounds
    /// that ended before the career reached them (a league already under way) are only kept.
    /// </summary>
    void TeamsOfTheWeek(DateOnly day)
    {
        var c = Current;
        if (c == null) return;
        var rounds = _conn.Rows<(long Season, long Round, string Last)>("""
            SELECT season, round, max(date) FROM fixture
            WHERE competition_id = @competition AND season IN @seasons AND cup IS NULL
            GROUP BY season, round HAVING count(*) = count(home_goals) AND max(date) <= @day
            """, new { competition = c.CompetitionId, seasons = MySeasons(c), day = Iso(day) });
        if (rounds.Count == 0) return;
        var done = _conn.Rows<(long Season, string Award)>("""
            SELECT DISTINCT season, award FROM career_award WHERE competition_id = @competition AND award LIKE 'Team of the week: %'
            """, new { competition = c.CompetitionId }).ToHashSet();
        var mine = MyClub(c);
        foreach (var r in rounds.OrderBy(r => r.Season).ThenBy(r => r.Round))
        {
            var award = $"{TeamOfTheWeek}{r.Round}";
            if (done.Contains((r.Season, award))) continue;
            var men = _conn.Rows<(long Player, long Club, long Position, double Rating, long Goals, long Assists)>("""
                SELECT m.player_id, m.club_id, m.position, m.rating, m.goals, m.assists
                FROM player_match m JOIN fixture f ON f.id = m.fixture_id
                WHERE f.competition_id = @competition AND f.season = @season AND f.round = @round AND f.cup IS NULL
                  AND m.minute_off - m.minute_on >= 60 AND m.rating IS NOT NULL AND m.player_id > 0
                """, new { competition = c.CompetitionId, season = r.Season, round = r.Round });
            var team = TeamShape.SelectMany(shape => men.Where(m => LineOf((int)m.Position) == shape.Line)
                    .OrderByDescending(m => m.Rating).ThenByDescending(m => m.Goals + m.Assists).DistinctBy(m => m.Player).Take(shape.Count))
                .DistinctBy(m => m.Player).ToList();
            if (team.Count == 0) continue;
            foreach (var m in team)
                Award((int)r.Season, award, m.Player, m.Club,
                    $"{Positions.Names[m.Position]} {m.Rating.ToString("0.00", CultureInfo.InvariantCulture)}", c.CompetitionId);
            var last = DateOnly.ParseExact(r.Last, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (last < day.AddDays(-3)) continue;
            var yours = team.Count(m => m.Club == mine);
            var label = LeagueSeasonLabel(c.CompetitionId, (int)r.Season);
            Send(day, "award", $"Team of the week: round {r.Round}",
                $"The league's team of round {r.Round}: {string.Join(", ", team.Select(m => PlayerName(m.Player)))}."
                + (yours == 0 ? " None of yours." : yours == 1 ? " One of yours is in it." : $" {yours} of yours are in it."),
                read: yours == 0,
                data: new
                {
                    card = "awards", season = label, title = $"Team of the week · round {r.Round}", yours, items = Array.Empty<object>(),
                    team = team.Select(m => new
                    {
                        player = CardPlayerOf(m.Player, day), club = CardClubOf(m.Club), line = LineOf((int)m.Position),
                        position = Positions.Names[m.Position], rating = Math.Round(m.Rating, 2),
                    }).ToList(),
                });
        }
    }

    /// <summary>How many places your men took in your league's teams of the week of a month.</summary>
    (int Places, List<(string Name, int Times)> Who) WeekPlaces(DateOnly from, DateOnly to)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return (0, []);
        // a round belongs to the month its last match was played in
        var rows = _conn.Rows<(string Name, long Times)>("""
            SELECT p.name, count(*) FROM career_award a JOIN player p ON p.id = a.player_id
            WHERE a.competition_id = @competition AND a.club_id = @mine AND a.award LIKE 'Team of the week: %'
              AND (SELECT max(f.date) FROM fixture f WHERE f.competition_id = a.competition_id AND f.season = a.season AND f.cup IS NULL
                   AND f.round = CAST(substr(a.award, 19) AS INTEGER)) >= @from
              AND (SELECT max(f.date) FROM fixture f WHERE f.competition_id = a.competition_id AND f.season = a.season AND f.cup IS NULL
                   AND f.round = CAST(substr(a.award, 19) AS INTEGER)) < @to
            GROUP BY a.player_id ORDER BY count(*) DESC, p.name
            """, new { competition = c.CompetitionId, mine, from = Iso(from), to = Iso(to) });
        return ((int)rows.Sum(r => r.Times), rows.Select(r => (r.Name, (int)r.Times)).ToList());
    }

    // ---- the players of the month beyond your league ----

    sealed record MonthLine(long PlayerId, long Season, long ClubId, long Apps, long Goals, long Assists, double RatingSum, long Rated, long Competition);
    internal sealed record MonthAbroad(long Competition, string League, string? Country, long Season, long PlayerId, long ClubId,
                                       double Rating, int Apps, int Goals, int Assists);

    /// <summary>
    /// The 1st of a month: each league you would have heard of, other than yours, names the best-rated
    /// man of the month before who played most of his club's league matches in it — the rule your own
    /// league uses. Those leagues keep no rating for most appearances, so the month is read as the
    /// players' season totals now less what they were on the 1st before (career_month_mark); a league
    /// seen for the first time has nothing to take away and names nobody until the month after.
    /// </summary>
    internal List<MonthAbroad> PlayersOfTheMonthAbroad(DateOnly d)
    {
        var c = Require();
        var leagues = AwardLeagues().Where(l => l.CompetitionId != c.CompetitionId).ToList();
        if (leagues.Count == 0) return [];
        var month = d.AddMonths(-1);
        var comps = leagues.Select(l => l.CompetitionId).ToList();
        var now = _conn.Rows<MonthLine>("""
            SELECT ps.player_id AS PlayerId, ps.season AS Season, ps.club_id AS ClubId, ps.apps AS Apps, ps.goals AS Goals, ps.assists AS Assists,
                   ps.rating_sum AS RatingSum, ps.rated AS Rated, cl.competition_id AS Competition
            FROM player_season ps JOIN club cl ON cl.id = ps.club_id
            WHERE cl.competition_id IN @comps AND ps.season >= @oldest AND ps.player_id > 0
            """, new { comps, oldest = d.Year - 2 });
        var before = _conn.Rows<MonthLine>("""
            SELECT player_id AS PlayerId, season AS Season, club_id AS ClubId, apps AS Apps, goals AS Goals, assists AS Assists,
                   rating_sum AS RatingSum, rated AS Rated, 0 AS Competition FROM career_month_mark
            """).ToDictionary(m => (m.PlayerId, m.Season, m.ClubId));
        var marked = before.Count == 0 ? [] : now.Where(n => before.ContainsKey((n.PlayerId, n.Season, n.ClubId)))
            .Select(n => n.Competition).ToHashSet();
        // each league's matches a club played in the month
        var played = _conn.Rows<(long Competition, long Club, long Matches)>("""
            SELECT competition_id, club, count(*) FROM (
                SELECT competition_id, home_club_id AS club FROM fixture
                WHERE competition_id IN @comps AND cup IS NULL AND date >= @from AND date < @to AND home_goals IS NOT NULL
                UNION ALL
                SELECT competition_id, away_club_id FROM fixture
                WHERE competition_id IN @comps AND cup IS NULL AND date >= @from AND date < @to AND home_goals IS NOT NULL)
            GROUP BY competition_id, club
            """, new { comps, from = Iso(month), to = Iso(d) });
        var result = new List<MonthAbroad>();
        foreach (var league in leagues)
        {
            if (!marked.Contains(league.CompetitionId)) continue;
            var clubs = played.Where(p => p.Competition == league.CompetitionId).ToList();
            var members = Math.Max(1, _conn.ExecuteScalar<long>("SELECT count(*) FROM club WHERE competition_id = @id", new { id = league.CompetitionId }));
            var perClub = clubs.Sum(p => p.Matches) / (double)members;
            if (perClub < 1) continue;
            var least = Math.Max(1, (int)Math.Floor(perClub * 0.75));
            var best = now.Where(n => n.Competition == league.CompetitionId)
                .Select(n =>
                {
                    var b = before.GetValueOrDefault((n.PlayerId, n.Season, n.ClubId));
                    return (Line: n, Rated: n.Rated - (b?.Rated ?? 0), Sum: n.RatingSum - (b?.RatingSum ?? 0),
                            Apps: n.Apps - (b?.Apps ?? 0), Goals: n.Goals - (b?.Goals ?? 0), Assists: n.Assists - (b?.Assists ?? 0));
                })
                .Where(x => x.Rated >= least)
                .OrderByDescending(x => x.Sum / x.Rated).ThenByDescending(x => x.Goals + x.Assists).FirstOrDefault();
            if (best.Line == null) continue;
            var country = _conn.ExecuteScalar<string?>("SELECT name FROM nation WHERE id = @id", new { id = league.NationId });
            var name = _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @id", new { id = league.CompetitionId }) ?? league.Name;
            result.Add(new MonthAbroad(league.CompetitionId, name, country, best.Line.Season, best.Line.PlayerId, best.Line.ClubId,
                best.Sum / best.Rated, (int)best.Apps, (int)best.Goals, (int)best.Assists));
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("DELETE FROM career_month_mark", transaction: tx);
        _conn.Execute("""
            INSERT INTO career_month_mark (player_id, season, club_id, apps, goals, assists, rating_sum, rated)
            VALUES (@PlayerId, @Season, @ClubId, @Apps, @Goals, @Assists, @RatingSum, @Rated)
            """, now, tx);
        tx.Commit();
        var monthName = month.ToString("MMMM", CultureInfo.InvariantCulture);
        foreach (var m in result)
            Award((int)m.Season, $"{MonthPrefix}{monthName}", m.PlayerId, m.ClubId, MonthValue(m.Rating, m.Apps, m.Goals, m.Assists), m.Competition);
        return result;
    }

    /// <summary>A player of the month as the award keeps it: his rating, then the month's appearances, goals and assists.</summary>
    static string MonthValue(double rating, long apps, long goals, long assists) =>
        $"{rating.ToString("0.00", CultureInfo.InvariantCulture)} {apps} {goals} {assists}";

    // ---- the manager of the season ----

    public sealed record ManagerAwardView(string Season, int Year, long CompetitionId, int Place, long ClubId, string Club,
                                          long? ManagerId, bool Yours, string Name, double Score, int Expected, int Finished, string Why);

    /// <summary>
    /// A league you would have heard of, or yours, at the end of its season: its manager of the
    /// season and the two others of the shortlist, judged on where each club was expected to finish
    /// against where it did and what it won (<see cref="SeasonManagers"/>). Expected is the rank of
    /// the clubs' strength as the career stored it at the start of its year (career_league_final).
    /// </summary>
    void JudgeSeasonManagers(long competition, int season)
    {
        var c = Current;
        if (c == null) return;
        if (competition != c.CompetitionId && AwardLeagues().All(l => l.CompetitionId != competition)) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_manager_award WHERE season = @season AND competition_id = @competition",
                new { season, competition }) > 0) return;
        var rows = _conn.Rows<(long Club, long Position, long? Expected)>("""
            SELECT club_id, position, expected FROM career_league_final WHERE season = @season AND competition_id = @competition ORDER BY position
            """, new { season, competition });
        if (rows.Count < 4) return;
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition);
        var marks = league == null ? [] : TablePlaces(league.League.Id, season);
        var cups = _conn.Rows<long>("""
            SELECT t.winner_club_id FROM career_cup_tie t
            WHERE t.season = @season AND t.winner_club_id IS NOT NULL
              AND t.round_no = (SELECT max(round_no) FROM career_cup_tie o WHERE o.season = t.season AND o.cup = t.cup)
              AND (SELECT count(*) FROM career_cup_tie o WHERE o.season = t.season AND o.cup = t.cup AND o.round_no = t.round_no) = 1
            """, new { season }).ToList();
        var continental = _conn.Rows<long>("SELECT club_id FROM career_cont_won WHERE edition = @season", new { season }).ToList();
        var clubs = rows.Count;
        var seasons = rows.Select(r =>
        {
            var expected = (int)(r.Expected is > 0 ? r.Expected.Value : r.Position);
            var (band, word) = BandAt((int)r.Position);
            var (expectedBand, _) = BandAt(expected);
            var relegated = marks.Any(m => m.Position == r.Position && m.Kind == PlaceKinds.Relegation);
            return new SeasonManagers.Season(r.Club, clubs, expected, (int)r.Position, expectedBand, band, relegated,
                cups.Count(x => x == r.Club), continental.Count(x => x == r.Club), word);
        }).ToList();
        var shortlist = SeasonManagers.Shortlist(seasons);
        if (shortlist.Count == 0) return;
        var mine = c.CompetitionId == competition ? MyClub(c) : null;
        var place = 0;
        foreach (var j in shortlist)
        {
            place++;
            var yours = j.Club.ClubId == mine;
            var man = yours ? default : _conn.Rows<(long Id, string Name)>(
                "SELECT id, name FROM career_manager WHERE club_id = @club AND status = 'work' ORDER BY since DESC LIMIT 1",
                new { club = j.Club.ClubId }).FirstOrDefault();
            _conn.Execute("""
                INSERT OR REPLACE INTO career_manager_award (season, competition_id, award, place, club_id, manager_id, yours, name, score, expected, finished, why)
                VALUES (@season, @competition, @award, @place, @club, @manager, @yours, @name, @score, @expected, @finished, @why)
                """, new
            {
                season, competition, award = ManagerOfTheSeasonAward, place, club = j.Club.ClubId, manager = man.Name == null ? (long?)null : man.Id,
                yours = yours ? 1 : 0, name = yours ? c.ManagerName : man.Name ?? "Their manager", score = Math.Round(j.Score, 2),
                expected = j.Club.Expected, finished = j.Club.Finished, why = j.Case,
            });
        }
        return;

        // the band a place of the final table is in, and what the band above the middle is called here
        (SeasonManagers.Band, string) BandAt(int position)
        {
            var at = marks.Where(m => m.Position == position).ToList();
            if (position == 1) return (SeasonManagers.Band.Title, "");
            if (at.Any(m => m.Kind == PlaceKinds.Relegation || (m.Kind == PlaceKinds.Playoff && m.Way == PlayoffWays.Down)))
                return (SeasonManagers.Band.Drop, "");
            if (at.Any(m => m.Kind == PlaceKinds.Promotion)) return (SeasonManagers.Band.Up, "promoted");
            if (at.Any(m => m.Kind == PlaceKinds.Playoff && m.Way == PlayoffWays.Up)) return (SeasonManagers.Band.Up, "into the play-offs");
            if (at.FirstOrDefault(m => m.Kind is not (PlaceKinds.Promotion or PlaceKinds.Playoff or PlaceKinds.Relegation or PlaceKinds.Group))
                is { } abroad)
                return (SeasonManagers.Band.Up, $"into the {abroad.Competition}");
            return (SeasonManagers.Band.Middle, "");
        }
    }

    /// <summary>A league's managers of the season, newest first, each season's shortlist in its order.</summary>
    public List<ManagerAwardView> ManagerAwards(long? competitionId = null)
    {
        var competition = competitionId ?? Current?.CompetitionId;
        if (competition == null) return [];
        return _conn.Rows<(long Season, long Place, long Club, string ClubName, long? Manager, long Yours, string Name, double Score,
                           long Expected, long Finished, string Why)>("""
                SELECT a.season, a.place, a.club_id, cl.name, a.manager_id, a.yours, a.name, a.score, a.expected, a.finished, a.why
                FROM career_manager_award a JOIN club cl ON cl.id = a.club_id
                WHERE a.competition_id = @competition AND a.award = @award ORDER BY a.season DESC, a.place
                """, new { competition, award = ManagerOfTheSeasonAward })
            .Select(r => new ManagerAwardView(LeagueSeasonLabel(competition.Value, (int)r.Season), (int)r.Season, competition.Value,
                (int)r.Place, r.Club, r.ClubName, r.Manager, r.Yours == 1, r.Name, r.Score, (int)r.Expected, (int)r.Finished, r.Why))
            .ToList();
    }
}
