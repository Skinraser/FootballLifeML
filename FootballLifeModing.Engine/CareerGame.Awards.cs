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
        GoldenBoot = "Top scorer", TopAssists = "Top assists", TeamOfTheSeason = "Team of the season";

    /// <summary>The team of the season's lines, a 4-3-3: how many of each it takes.</summary>
    static readonly (string Line, int Count)[] TeamShape = [("GK", 1), ("DEF", 4), ("MID", 3), ("FWD", 3)];

    /// <summary>The general position a match position belongs to.</summary>
    static string LineOf(int position) => position switch
    {
        Positions.GK => "GK",
        Positions.CB or Positions.LB or Positions.RB => "DEF",
        Positions.DMF or Positions.CMF or Positions.LMF or Positions.RMF or Positions.AMF => "MID",
        _ => "FWD",
    };

    void Award(int season, string award, long playerId, long? clubId, string? value, long competitionId) => _conn.Execute("""
        INSERT OR REPLACE INTO career_award (season, award, player_id, club_id, value, competition_id)
        VALUES (@season, @award, @playerId, @clubId, @value, @competitionId)
        """, new { season, award, playerId, clubId, value, competitionId });

    /// <summary>
    /// The 1st of a month: the best-rated player of the month before in your league, who played most
    /// of his club's matches in it; then the same for every league you would have heard of
    /// (CareerGame.LeagueAwards), all told in one message with your men's places in the month's
    /// teams of the week.
    /// </summary>
    void PlayerOfTheMonth(DateOnly d)
    {
        var c = Require();
        var month = d.AddMonths(-1);
        var name = month.ToString("MMMM", CultureInfo.InvariantCulture);
        var yours = YourPlayerOfTheMonth(c, d, month, name);
        var world = PlayersOfTheMonthAbroad(d);
        var week = WeekPlaces(month, d);
        if (yours == null && world.Count == 0) return;
        var body = new List<string>();
        if (yours is { } y)
            body.Add($"{y.Name} ({y.ClubName}) is the league's player of the month for {name}, with an average rating of {Rated(y.Rating)}.");
        if (week.Places > 0)
            body.Add($"Your men took {week.Places} {(week.Places == 1 ? "place" : "places")} in the month's teams of the week.");
        // the leagues come strongest first; the text names the first few and the card has them all
        if (world.Count > 0)
            body.Add("Around the world: " + string.Join("; ", world.Take(3).Select(w => $"{PlayerName(w.PlayerId)} in the {w.League}"))
                     + (world.Count > 3 ? $", and {world.Count - 3} more leagues." : "."));
        Send(d, "award", yours is { } who ? $"Player of the month: {who.Name}" : $"The month's awards: {name}", string.Join(" ", body),
            yours != null ? "player" : null, yours?.Player,
            data: new
            {
                card = "award", award = "Player of the month", period = name,
                player = yours is { } a ? CardPlayerOf(a.Player, d) : null, club = yours is { } b ? CardClubOf(b.Club) : null,
                rating = Math.Round(yours?.Rating ?? 0, 2), apps = yours?.Apps ?? 0, goals = yours?.Goals ?? 0, assists = yours?.Assists ?? 0,
                weekPlaces = week.Places, weekWho = week.Who.Select(w => new { name = w.Name, times = w.Times }).ToList(),
                world = world.Select(w => new
                {
                    competitionId = w.Competition, league = w.League, country = w.Country, player = CardPlayerOf(w.PlayerId, d),
                    club = CardClubOf(w.ClubId), rating = Math.Round(w.Rating, 2), apps = w.Apps, goals = w.Goals, assists = w.Assists,
                }).ToList(),
            });
    }

    sealed record MonthBest(long Player, string Name, long Club, string ClubName, double Rating, long Apps, long Goals, long Assists);

    /// <summary>Your league's player of the month, kept; null when the month had too few matches to name one.</summary>
    MonthBest? YourPlayerOfTheMonth(Row c, DateOnly d, DateOnly month, string name)
    {
        var range = new { from = Iso(month), to = Iso(d), competition = c.CompetitionId };
        // named already: the 1st of July can be gone through twice, once to turn the year and once
        // as the day it is (CareerGame.Days)
        if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_award WHERE season = @season AND award = @award AND competition_id = @competition
                """, new { season = YourSeason(c, month), award = $"Player of the month: {name}", range.competition }) > 0) return null;
        // how many league matches each club played in the month: the league's own clubs, the
        // ones on its fixture list this season. career_club holds every club in the world, which
        // made this a fraction of a match, and nobody was ever player of the month
        var perClub = _conn.ExecuteScalar<double>("""
            SELECT coalesce(2.0 * count(*) / nullif((
                SELECT count(*) FROM (SELECT home_club_id FROM fixture WHERE competition_id = @competition AND season = @season
                                      UNION SELECT away_club_id FROM fixture WHERE competition_id = @competition AND season = @season)), 0), 0)
            FROM fixture
            WHERE date >= @from AND date < @to AND competition_id = @competition AND home_goals IS NOT NULL
            """, new { range.from, range.to, range.competition, season = YourSeason(c, month) });
        if (perClub < 1) return null;
        var best = _conn.Rows<(long Player, string Name, long Club, string ClubName, double Rating)>("""
            SELECT m.player_id, p.name, m.club_id, cl.name, avg(m.rating) AS r FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            JOIN player p ON p.id = m.player_id JOIN club cl ON cl.id = m.club_id
            WHERE f.date >= @from AND f.date < @to AND f.competition_id = @competition GROUP BY m.player_id, m.club_id
            HAVING count(*) >= @least ORDER BY r DESC LIMIT 1
            """, new { range.from, range.to, range.competition, least = Math.Max(1, (int)Math.Floor(perClub * 0.75)) }).FirstOrDefault();
        if (best.Name == null) return null;
        var line = _conn.Rows<(long Apps, long Goals, long Assists)>("""
            SELECT count(*), coalesce(sum(m.goals), 0), coalesce(sum(m.assists), 0) FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            WHERE m.player_id = @player AND f.date >= @from AND f.date < @to AND f.competition_id = @competition
            """, new { player = best.Player, range.from, range.to, range.competition }).First();
        Award(YourSeason(c, month), $"Player of the month: {name}", best.Player, best.Club, MonthValue(best.Rating, line.Apps, line.Goals, line.Assists),
            c.CompetitionId);
        return new MonthBest(best.Player, best.Name, best.Club, best.ClubName, best.Rating, line.Apps, line.Goals, line.Assists);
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
        var items = new List<object>();
        object Item(string award, LeaderRow p, string value) =>
            new { award, player = CardPlayerOf(p.PlayerId, c.Date), club = CardClubOf(p.ClubId), value };

        // the season's best and best young player are judged on the same whole season as the team,
        // and by how far each stands out from the others of his own line: an attacker's goals would
        // otherwise always beat a defender's clean sheets
        var scored = SeasonScores(season, regulars, matches);
        var standout = Standouts(scored);
        if (standout.FirstOrDefault() is { } best)
        {
            Award(season, PlayerOfTheSeason, best.Player.PlayerId, best.Player.ClubId, Rated(best.Player.Rating), c.CompetitionId);
            lines.Add($"Player of the season: {best.Player.Player} ({best.Player.Club}), {Rated(best.Player.Rating)}.");
            items.Add(Item(PlayerOfTheSeason, best.Player, $"{Rated(best.Player.Rating)} average"));
        }
        var young = standout.FirstOrDefault(x => births.TryGetValue(x.Player.PlayerId, out var b)
                                                 && PlayerItem.AgeAt(b.Birth, SeasonCalendar.Start(season)) <= 21);
        if (young != null)
        {
            Award(season, YoungPlayer, young.Player.PlayerId, young.Player.ClubId, Rated(young.Player.Rating), c.CompetitionId);
            lines.Add($"Young player of the season: {young.Player.Player} ({young.Player.Club}).");
            items.Add(Item(YoungPlayer, young.Player, $"{Rated(young.Player.Rating)} average"));
        }
        if (leaders.MaxBy(l => l.Goals) is { Goals: > 0 } boot)
        {
            Award(season, GoldenBoot, boot.PlayerId, boot.ClubId, $"{boot.Goals}", c.CompetitionId);
            lines.Add($"Top scorer: {boot.Player} ({boot.Club}) with {boot.Goals} goals.");
            items.Add(Item(GoldenBoot, boot, $"{boot.Goals} goals"));
        }
        // the one who made the most of them: the scorer's award has its other half
        if (leaders.MaxBy(l => l.Assists) is { Assists: > 0 } maker)
        {
            Award(season, TopAssists, maker.PlayerId, maker.ClubId, $"{maker.Assists}", c.CompetitionId);
            lines.Add($"Most assists: {maker.Player} ({maker.Club}) with {maker.Assists}.");
            items.Add(Item(TopAssists, maker, $"{maker.Assists} assists"));
        }
        var team = TeamOfTheSeasonPicks(scored);
        foreach (var p in team) Award(season, TeamOfTheSeason, p.Player.PlayerId, p.Player.ClubId, p.Position, c.CompetitionId);
        if (team.Count > 0) lines.Add($"Team of the season: {string.Join(", ", team.Select(t => t.Player.Player))}.");
        // the manager of the season was judged when the league's table was written (CareerGame.LeagueAwards)
        if (ManagerAwards(c.CompetitionId).FirstOrDefault(m => m.Year == season && m.Place == 1) is { } boss)
        {
            lines.Add($"Manager of the season: {(boss.Yours ? "you" : boss.Name)} ({boss.Club}). {boss.Why}");
            items.Add(new { award = ManagerOfTheSeasonAward, player = new { id = 0, name = boss.Yours ? "You" : boss.Name }, club = CardClubOf(boss.ClubId),
                            value = $"{SeasonManagers.Ordinal(boss.Finished)}, expected {SeasonManagers.Ordinal(boss.Expected)}" });
        }
        Send(c.Date, "award", $"The {SeasonCalendar.Label(season)} awards", string.Join(" ", lines), importance: Importance.Stop,
            data: new
            {
                card = "awards", season = SeasonCalendar.Label(season), items,
                team = team.Select(p => new { player = CardPlayerOf(p.Player.PlayerId, c.Date), club = CardClubOf(p.Player.ClubId), line = p.Line, position = p.Position }).ToList(),
            });
    }

    sealed record PlayedAt(long PlayerId, long ClubId, long Position, long Minutes);
    sealed record Defended(long PlayerId, long ClubId, long CleanSheets, long Full, long Conceded);
    internal sealed record TeamPick(LeaderRow Player, string Line, string Position, double Score);

    /// <summary>
    /// The team of the season: the best goalkeeper, four defenders, three midfielders and three
    /// attackers of the league's regulars, by the line each played most of his minutes in — not
    /// by his registered position, and not by his rating alone. The whole season counts:
    /// <list type="bullet">
    /// <item>his match ratings, and how much of his club's season he played;</item>
    /// <item>goals and assists for every ninety minutes, weighted by the line — a defender's goal
    /// counts for less than a forward's needs to, but it counts;</item>
    /// <item>for a goalkeeper and a defender, the clean sheets he kept and the goals let in while
    /// he played (of the matches he played an hour of);</item>
    /// <item>his cards against him, and where his club finished for him.</item>
    /// </list>
    /// </summary>
    internal List<TeamPick> TeamOfTheSeasonPicks(int season, List<LeaderRow> regulars, IReadOnlyDictionary<long, int> matches) =>
        TeamOfTheSeasonPicks(SeasonScores(season, regulars, matches));

    static List<TeamPick> TeamOfTheSeasonPicks(List<TeamPick> candidates) =>
        // a player who changed clubs mid-season has a line at each, but has only one place in the team
        TeamShape.SelectMany(shape => candidates.Where(x => x.Line == shape.Line)
                .OrderByDescending(x => x.Score).DistinctBy(x => x.Player.PlayerId).Take(shape.Count))
            .ToList();

    /// <summary>
    /// Every regular, best first by how far his season stands above the others of his line (its
    /// spread, as a z-score), so the best defender of a league can be its player of the season.
    /// </summary>
    static List<TeamPick> Standouts(List<TeamPick> candidates) =>
        candidates.GroupBy(x => x.Line).SelectMany(g =>
            {
                var mean = g.Average(x => x.Score);
                var spread = Math.Sqrt(g.Average(x => (x.Score - mean) * (x.Score - mean)));
                return g.Select(x => (Pick: x, Z: spread > 0 ? (x.Score - mean) / spread : 0));
            })
            .OrderByDescending(x => x.Z).Select(x => x.Pick).DistinctBy(x => x.Player.PlayerId).ToList();

    /// <summary>Each regular's whole-season score, in the line he played most of his minutes in.</summary>
    List<TeamPick> SeasonScores(int season, List<LeaderRow> regulars, IReadOnlyDictionary<long, int> matches)
    {
        var c = Require();
        var args = new { season, competition = c.CompetitionId };
        var played = _conn.Rows<PlayedAt>("""
            SELECT m.player_id AS PlayerId, m.club_id AS ClubId, m.position AS Position, sum(m.minute_off - m.minute_on) AS Minutes
            FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            WHERE f.season = @season AND f.competition_id = @competition GROUP BY m.player_id, m.club_id, m.position
            """, args).GroupBy(r => (r.PlayerId, r.ClubId)).ToDictionary(g => g.Key, g => g.ToList());
        var defended = _conn.Rows<Defended>("""
            SELECT m.player_id AS PlayerId, m.club_id AS ClubId,
                   sum(CASE WHEN (CASE WHEN f.home_club_id = m.club_id THEN f.away_goals ELSE f.home_goals END) = 0 THEN 1 ELSE 0 END) AS CleanSheets,
                   count(*) AS Full,
                   sum(CASE WHEN f.home_club_id = m.club_id THEN f.away_goals ELSE f.home_goals END) AS Conceded
            FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            WHERE f.season = @season AND f.competition_id = @competition AND f.home_goals IS NOT NULL
              AND m.minute_off - m.minute_on >= 60
            GROUP BY m.player_id, m.club_id
            """, args).ToDictionary(d => (d.PlayerId, d.ClubId));
        var table = Table().Select(r => r.ClubId).ToList();
        var clubs = Math.Max(2, table.Count);

        var candidates = new List<TeamPick>();
        foreach (var l in regulars)
        {
            if (l.Rating is not { } rating || !played.TryGetValue((l.PlayerId, l.ClubId), out var at) || at.Count == 0) continue;
            var line = at.GroupBy(x => LineOf((int)x.Position)).MaxBy(g => g.Sum(x => x.Minutes))!;
            var position = Positions.Names[line.MaxBy(x => x.Minutes)!.Position];
            var nineties = Math.Max(1, l.Minutes) / 90.0;
            var share = Math.Min(1, l.Minutes / (matches.GetValueOrDefault(l.ClubId, 38) * 90.0));
            var d = defended.GetValueOrDefault((l.PlayerId, l.ClubId));
            var full = Math.Max(1, d?.Full ?? 0);
            var cleanSheets = (d?.CleanSheets ?? 0) / (double)Math.Max(1, l.Apps);
            var conceded = (d?.Conceded ?? 0) / (double)full;
            var place = table.IndexOf(l.ClubId);
            var finish = place < 0 ? 0 : (clubs - 1 - place) / (double)(clubs - 1);
            // goals, assists, clean sheets and goals let in, by what the line is there for
            var (goals, assists, sheets, against) = line.Key switch
            {
                "GK" => (0.0, 0.0, 3.0, 1.2),
                "DEF" => (2.5, 1.5, 1.5, 0.6),
                "MID" => (3.0, 3.0, 0.3, 0.0),
                _ => (3.5, 2.0, 0.0, 0.0),
            };
            var score = (rating - 6) * 2 + share * 2
                        + l.Goals / nineties * goals + l.Assists / nineties * assists
                        + cleanSheets * sheets - conceded * against
                        - (0.04 * l.Yellow + 0.4 * l.Red)
                        + finish * 0.5;
            candidates.Add(new TeamPick(l, line.Key, position, score));
        }
        return candidates;
    }

    /// <summary>A rating as the award keeps it, "7.58" whatever the computer's own way of writing numbers.</summary>
    static string Rated(double? rating) => (rating ?? 0).ToString("0.00", CultureInfo.InvariantCulture);

    sealed record AwardRow(long Season, string Award, long PlayerId, string Player, long? ClubId, string? Club, string? Value,
                           long Position, long? NationId, string? Birth, long? CompetitionId);

    /// <summary>
    /// Every award handed out, newest season first, each with the player's own season beside it:
    /// what he did at that club in the league, so a card can say why he won it.
    /// </summary>
    public List<AwardView> Awards(long? competitionId = null)
    {
        var rows = _conn.Rows<AwardRow>($"""
            SELECT a.season AS Season, a.award AS Award, a.player_id AS PlayerId, p.name AS Player, a.club_id AS ClubId, cl.name AS Club,
                   a.value AS Value, p.registered_position AS Position, p.nation_id AS NationId, p.birth_date AS Birth,
                   a.competition_id AS CompetitionId
            FROM career_award a JOIN player p ON p.id = a.player_id LEFT JOIN club cl ON cl.id = a.club_id
            {(competitionId == null ? "" : "WHERE a.competition_id = @competitionId")}
            ORDER BY a.season DESC, a.award LIKE 'Player of the month%', a.award, a.value DESC
            """, new { competitionId });
        var yours = Current?.CompetitionId;
        // the league of the career, season by season: one read for each season that has awards
        var seasons = rows.Where(r => competitionId == null || competitionId == yours).Select(r => (int)r.Season).Distinct()
            .ToDictionary(s => s, s => Leaders(limit: 100_000, season: s).DistinctBy(l => (l.PlayerId, l.ClubId))
                .ToDictionary(l => (l.PlayerId, l.ClubId)));
        return rows.Select(a =>
        {
            var line = seasons.GetValueOrDefault((int)a.Season)?.GetValueOrDefault((a.PlayerId, a.ClubId ?? 0));
            int? age = a.Birth is { Length: > 0 } b ? PlayerItem.AgeAt(b, SeasonCalendar.Start((int)a.Season)) : null;
            // a save written on a computer that puts a comma in its numbers has "7,58" kept
            var value = a.Value is { } v && System.Text.RegularExpressions.Regex.IsMatch(v, @"^\d+,\d+$") ? v.Replace(',', '.') : a.Value;
            // a player of the month keeps his month beside his rating, "7.94 5 4 1"; a team of the
            // week his position and rating, "CF 7.85"
            int? apps = line?.Apps, goals = line?.Goals, assists = line?.Assists;
            var rating = line?.Rating;
            var position = Positions.Names[a.Position];
            if (value?.Split(' ') is [var r, var ap, var g, var asst] && a.Award.StartsWith("Player of the month"))
            {
                value = r;
                (apps, goals, assists) = (int.Parse(ap, CultureInfo.InvariantCulture), int.Parse(g, CultureInfo.InvariantCulture),
                                          int.Parse(asst, CultureInfo.InvariantCulture));
            }
            else if (value?.Split(' ') is [var pos, var rt] && a.Award.StartsWith("Team of the week") && Positions.Names.Contains(pos))
            {
                value = rt;
                position = pos;
                rating = double.Parse(rt, CultureInfo.InvariantCulture);
            }
            var label = a.CompetitionId is { } comp ? LeagueSeasonLabel(comp, (int)a.Season) : SeasonCalendar.Label((int)a.Season);
            return new AwardView(label, a.Award, a.PlayerId, a.Player, a.Club, value,
                (int)a.Season, a.ClubId,
                // the team of the season keeps the position he played most in it, which is where he stands
                a.Award == TeamOfTheSeason && value is { } played && Positions.Names.Contains(played) ? played : position,
                a.NationId, age, apps, goals, assists, rating);
        }).ToList();
    }
}
