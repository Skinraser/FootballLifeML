using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The world's awards of the year (docs/news-and-stories.md, item 10): the Ballon d'Or, Keeper of
// the year and Manager of the year, for the season that ended in the summer. The shortlists are
// out on 20 September and the winners named on 1 December. A player is judged on many things
// (Sim.BallonDor): form, output for his line, minutes, the league, his club's trophies and run, his
// country's summer, the honours he won at home, and a little of who he already was. There is no
// young player's award.
public sealed partial class CareerGame
{
    public const string BallonDorAward = "Ballon d'Or", KeeperAward = "Keeper of the year", ManagerAward = "Manager of the year";

    /// <summary>The top club competition of each continent, worth twice a second one.</summary>
    static readonly HashSet<string> TopContinental = ["ucl", "lib", "acle", "cl", "ccc", "cwc"];

    static readonly HashSet<string> SecondContinental = ["uel", "sud", "acl2", "cc", "uecl"];

    /// <summary>The tournaments a country's summer is judged on.</summary>
    static readonly HashSet<string> NationalTournaments = ["wc", "euro", "copa-america", "afcon", "asian-cup", "gold-cup"];

    static string TournamentName(string id) => id switch
    {
        "wc" => "World Cup", "euro" => "Euros", "copa-america" => "Copa América", "afcon" => "Africa Cup of Nations",
        "asian-cup" => "Asian Cup", "gold-cup" => "Gold Cup", _ => id,
    };

    public sealed record WorldAwardLine(int Place, long? PlayerId, long? ManagerId, string Name, long? ClubId, string? Club, double Score,
                                        string? Why, JsonElement? Parts, bool Yours);

    /// <param name="Revealed">The winners have been named; before that the shortlist is in no order.</param>
    public sealed record WorldAwardsView(int Season, string Label, bool Revealed, List<WorldAwardLine> Ballon, List<WorldAwardLine> Keeper,
                                         List<WorldAwardLine> Manager, List<int> Seasons);

    internal void BallonDorDay(DateOnly d)
    {
        var c = Current;
        if (c == null) return;
        var season = d.Year - 1;
        if ((d.Month, d.Day) == BallonDor.Shortlist) JudgeWorldAwards(season, d);
        else if ((d.Month, d.Day) == BallonDor.Night) NameWorldAwards(season, d);
    }

    /// <summary>The season's three awards, judged and kept; the shortlist told the same day.</summary>
    internal void JudgeWorldAwards(int season, DateOnly d)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_world_award WHERE season = @season", new { season }) > 0) return;
        var mine = Current is { } c ? MyClub(c) : null;
        var players = PlayerSeasons(season);
        if (players.Count == 0) return;
        var ballon = players.Where(p => p.Line > 0).OrderByDescending(p => p.Score).Take(BallonDor.ShortlistSize).ToList();
        var keepers = players.Where(p => p.Line == 0).OrderByDescending(p => p.Score).Take(BallonDor.KeeperShortlist).ToList();
        Keep(BallonDorAward, ballon);
        Keep(KeeperAward, keepers);
        var managers = ManagerYear(season);
        var place = 0;
        foreach (var m in managers)
            _conn.Execute("""
                INSERT OR REPLACE INTO career_world_award (season, award, place, manager_id, name, club_id, score, why, parts, yours, named)
                VALUES (@season, @award, @place, @manager, @name, @club, @score, @why, NULL, @yours, @day)
                """, new { season, award = ManagerAward, place = ++place, manager = m.Manager, name = m.Name, club = m.Club, score = Math.Round(m.Score, 3),
                           why = m.Why, yours = m.Yours ? 1 : 0, day = Iso(d) });
        var yours = ballon.Where(p => p.Club == mine).Select(p => p.Name).ToList();
        Send(d, "award", $"The Ballon d'Or shortlist · {SeasonCalendar.Label(season)}",
            $"Thirty names, named on {BallonDor.Night.Day} December." + (yours.Count > 0 ? $" Yours on it: {string.Join(", ", yours)}." : ""),
            importance: yours.Count > 0 ? Importance.Stop : Importance.Normal, data: new { card = "ballon", season, stage = "shortlist", yours = yours.Count });
        return;

        void Keep(string award, List<AwardCandidate> list)
        {
            var at = 0;
            foreach (var p in list)
                _conn.Execute("""
                    INSERT OR REPLACE INTO career_world_award (season, award, place, player_id, name, club_id, score, why, parts, yours, named)
                    VALUES (@season, @award, @place, @player, @name, @club, @score, @why, @parts, @yours, @day)
                    """, new
                {
                    season, award, place = ++at, player = p.Player, name = p.Name, club = p.Club, score = Math.Round(p.Score, 3), why = p.Why,
                    parts = JsonSerializer.Serialize(p.Parts, PaperJson), yours = p.Club == mine ? 1 : 0, day = Iso(d),
                });
        }
    }

    /// <summary>The night: the winners named, as breaking news.</summary>
    internal void NameWorldAwards(int season, DateOnly d)
    {
        var won = _conn.Rows<(string Award, string Name, long? Club, string? Why)>(
            "SELECT award, name, club_id, why FROM career_world_award WHERE season = @season AND place = 1", new { season }).ToList();
        if (won.Count == 0) return;
        var ballon = won.FirstOrDefault(w => w.Award == BallonDorAward);
        if (ballon.Name == null) return;
        var keeper = won.FirstOrDefault(w => w.Award == KeeperAward);
        var manager = won.FirstOrDefault(w => w.Award == ManagerAward);
        var facts = new List<(string, string)>();
        if (keeper.Name != null) facts.Add((KeeperAward, keeper.Name));
        if (manager.Name != null) facts.Add((ManagerAward, manager.Name));
        Breaking(d, "ballon", $"{ballon.Name} wins the Ballon d'Or",
            $"{ballon.Name}{(ballon.Club is { } cl ? $" of {ClubName(cl)}" : "")}: {ballon.Why}.", ballon.Club, yours: Current is { } c && ballon.Club == MyClub(c),
            weight: 92, facts: facts, stops: Current is { } you && ballon.Club == MyClub(you));
        _conn.Execute("UPDATE message SET data = json_set(data, '$.stage', 'named') WHERE json_extract(data, '$.card') = 'ballon' AND json_extract(data, '$.season') = @season",
            new { season });
    }

    sealed record AwardCandidate(long Player, string Name, long Club, int Line, double Score, string Why, Dictionary<string, double> Parts);

    /// <summary>Every man with a season worth weighing, scored.</summary>
    List<AwardCandidate> PlayerSeasons(int season)
    {
        var rows = _conn.Rows<(long Player, string Name, long Level, long Position, long? Nation, long Apps, long Minutes, long Goals, long Assists,
                               double Sum, long Rated)>("""
            SELECT s.player_id, p.name, p.level, p.registered_position, p.nation_id, sum(s.apps), sum(s.minutes), sum(s.goals), sum(s.assists),
                   sum(s.rating_sum), sum(s.rated)
            FROM player_season s JOIN player p ON p.id = s.player_id
            WHERE s.season = @season GROUP BY s.player_id
            HAVING sum(s.apps) >= 12 AND (p.level >= 76 OR sum(s.goals) >= 18)
            """, new { season });
        if (rows.Count == 0) return [];
        // the club each man played most of his season for
        var clubOf = _conn.Rows<(long Player, long Club)>("""
            SELECT player_id, club_id FROM player_season s WHERE season = @season
              AND minutes = (SELECT max(minutes) FROM player_season o WHERE o.player_id = s.player_id AND o.season = s.season)
            """, new { season }).GroupBy(x => x.Player).ToDictionary(g => g.Key, g => g.First().Club);
        var strength = _conn.Rows<(long Club, double Strength)>("SELECT club_id, strength FROM career_strength").ToDictionary(x => x.Club, x => x.Strength);
        var competitionOf = _conn.Rows<(long Club, long? Competition)>("SELECT id, competition_id FROM club WHERE competition_id IS NOT NULL")
            .ToDictionary(x => x.Club, x => x.Competition);
        var leagueStanding = competitionOf.Where(x => x.Value != null).GroupBy(x => x.Value!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => strength.TryGetValue(x.Key, out var s) ? Standing(s) : 0).DefaultIfEmpty(0).Average());
        var champions = _conn.Rows<long>("SELECT club_id FROM career_league_final WHERE season = @season AND position = 1", new { season }).ToHashSet();
        var cups = _conn.Rows<long>("""
            SELECT t.winner_club_id FROM career_cup_tie t WHERE t.season = @season AND t.winner_club_id IS NOT NULL
              AND t.round_no = (SELECT max(round_no) FROM career_cup_tie o WHERE o.season = t.season AND o.cup = t.cup)
              AND (SELECT count(*) FROM career_cup_tie o WHERE o.season = t.season AND o.cup = t.cup AND o.round_no = t.round_no) = 1
            """, new { season }).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var continental = _conn.Rows<(string Competition, long Club)>("SELECT competition, club_id FROM career_cont_won WHERE edition = @season", new { season })
            .GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.Max(x => TopContinental.Contains(x.Competition) ? 2 : SecondContinental.Contains(x.Competition) ? 1 : 0));
        var runs = KnockoutRounds(season);
        var honours = _conn.Rows<(long Player, string Award)>("SELECT player_id, award FROM career_award WHERE season = @season", new { season })
            .GroupBy(x => x.Player).ToDictionary(g => g.Key, g => g.Select(x => x.Award).ToList());
        var summer = Summer(season);
        var conceded = KeeperConceded(season);

        var list = new List<AwardCandidate>();
        foreach (var r in rows)
        {
            if (!clubOf.TryGetValue(r.Player, out var club)) continue;
            var line = Positions.Line((int)r.Position) switch { "Goalkeepers" => 0, "Defenders" => 1, "Midfielders" => 2, _ => 3 };
            var standing = strength.TryGetValue(club, out var cs) ? Standing(cs) : 0;
            var league = competitionOf.GetValueOrDefault(club) is { } comp ? leagueStanding.GetValueOrDefault(comp) : 0;
            var rating = r.Rated >= 8 ? r.Sum / r.Rated : (double?)null;
            var aw = honours.GetValueOrDefault(r.Player) ?? [];
            var nation = summer.GetValueOrDefault(r.Player);
            var season0 = new BallonDor.Season(
                BallonDor.FormOf(rating, (int)r.Level),
                line == 0 ? BallonDor.KeeperOutputOf(conceded.GetValueOrDefault(club, 1.3)) : BallonDor.OutputOf(line, (int)r.Apps, (int)r.Goals, (int)r.Assists),
                BallonDor.MinutesOf((int)r.Minutes),
                BallonDor.LeagueOf(league),
                BallonDor.TrophiesOf(champions.Contains(club), cups.GetValueOrDefault(club), continental.GetValueOrDefault(club)),
                BallonDor.RunOf(runs.GetValueOrDefault(club)),
                BallonDor.InternationalOf(nation.Won, nation.Rounds, nation.Goals, nation.Games),
                BallonDor.HonoursOf(aw.Contains(PlayerOfTheSeason), aw.Contains(GoldenBoot), aw.Contains(TeamOfTheSeason),
                    aw.Count(a => a.StartsWith("Player of the month", StringComparison.Ordinal))),
                BallonDor.ProfileOf((int)r.Level, standing));
            var score = BallonDor.Score(season0);
            var why = string.Join(", ", BallonDor.Strongest(season0).Select(part => BallonDor.Why(part, part switch
            {
                "form" => rating is { } rr ? $"rated {rr.ToString("0.00", CultureInfo.InvariantCulture)} a game" : null,
                "output" => line == 0 ? $"{conceded.GetValueOrDefault(club, 1.3).ToString("0.0", CultureInfo.InvariantCulture)} let in a game" : $"{r.Goals} goals and {r.Assists} made",
                "club" => TrophyWords(champions.Contains(club), cups.GetValueOrDefault(club), continental.GetValueOrDefault(club)),
                "continental" => "a long run in the continent's cups",
                "international" => nation.Won ? "won it with his country" : $"{nation.Goals} goals for his country in the summer",
                "honours" => aw.Contains(PlayerOfTheSeason) ? "player of the season at home" : aw.Contains(GoldenBoot) ? "his league's top scorer" : null,
                "league" => competitionOf.GetValueOrDefault(club) is { } lc ? $"in the {CompetitionLabel(lc, null)}" : null,
                _ => null,
            })));
            var parts = new Dictionary<string, double>
            {
                ["form"] = Math.Round(season0.Form, 2), ["output"] = Math.Round(season0.Output, 2), ["minutes"] = Math.Round(season0.Minutes, 2),
                ["league"] = Math.Round(season0.League, 2), ["club"] = Math.Round(season0.ClubTrophies, 2),
                ["continental"] = Math.Round(season0.ContinentalRun, 2), ["international"] = Math.Round(season0.International, 2),
                ["honours"] = Math.Round(season0.Honours, 2), ["profile"] = Math.Round(season0.Profile, 2),
            };
            list.Add(new AwardCandidate(r.Player, r.Name, club, line, score, why, parts));
        }
        return list;
    }

    static string? TrophyWords(bool league, int cups, int continental)
    {
        var w = new List<string>();
        if (continental == 2) w.Add("the continent's top trophy");
        else if (continental == 1) w.Add("a continental trophy");
        if (league) w.Add("the league");
        if (cups > 0) w.Add("the cup");
        return w.Count == 0 ? null : "won " + string.Join(" and ", w);
    }

    /// <summary>Knockout rounds each club played in a continental competition of the season.</summary>
    /// <summary>
    /// How far each club went in its continent's cups: the knockout rounds after the league or
    /// group phase (never the qualifiers), each weighed by the cup — the top one in full, the second
    /// at a little over half, the third at a third.
    /// </summary>
    Dictionary<long, double> KnockoutRounds(int season)
    {
        var rows = _conn.Rows<(long Home, long Away, string Competition, string Stage, string Date, long Tie, long Matchday)>(
            "SELECT home_club_id, away_club_id, competition, stage, date, tie, matchday FROM career_cont_match WHERE edition = @season",
            new { season });
        // the league or group phase: a stage of no ties played over three match days or more (a
        // qualifier is ties, a final is one day)
        var groupEnd = rows.GroupBy(r => (r.Competition, r.Stage))
            .Where(g => g.All(r => r.Tie == 0) && g.Max(r => r.Matchday) >= 3)
            .GroupBy(g => g.Key.Competition)
            .ToDictionary(g => g.Key, g => g.SelectMany(x => x).Max(r => r.Date));
        return rows.Where(r => groupEnd.TryGetValue(r.Competition, out var ended) && string.CompareOrdinal(r.Date, ended) > 0)
            .SelectMany(r => new[] { (Club: r.Home, r.Competition, r.Stage), (Club: r.Away, r.Competition, r.Stage) })
            .Distinct()
            .GroupBy(x => x.Club)
            .ToDictionary(g => g.Key, g => g.Sum(x => CupWeight(x.Competition)));
    }

    static double CupWeight(string competition) =>
        TopContinental.Contains(competition) ? 1.0 : competition == "uecl" ? 0.35 : SecondContinental.Contains(competition) ? 0.55 : 0.3;

    /// <summary>Each man's summer with his country after the season: games and goals at a tournament, how far it went, whether it won.</summary>
    Dictionary<long, (bool Won, int Rounds, int Goals, int Games)> Summer(int season)
    {
        var from = Iso(new DateOnly(season + 1, 5, 15));
        var to = Iso(new DateOnly(season + 1, 7, 31));
        var caps = _conn.Rows<(long Player, long Club, string Competition, long Games, long Goals)>("""
            SELECT player_id, club_id, competition, count(*), sum(goals) FROM career_national_cap
            WHERE date >= @from AND date <= @to AND competition IS NOT NULL GROUP BY player_id, club_id, competition
            """, new { from, to }).Where(x => NationalTournaments.Contains(x.Competition)).ToList();
        if (caps.Count == 0) return [];
        var won = _conn.Rows<(string Competition, long Club)>("SELECT competition, club_id FROM career_cont_won WHERE edition IN (@a, @b)",
            new { a = season, b = season + 1 }).Where(x => NationalTournaments.Contains(x.Competition)).Select(x => x.Club).ToHashSet();
        var rounds = _conn.Rows<(long Club, long Rounds)>("""
            SELECT club, count(DISTINCT competition || stage) FROM (
                SELECT home_club_id AS club, competition, stage, date FROM career_cont_match WHERE tie > 0
                UNION ALL SELECT away_club_id, competition, stage, date FROM career_cont_match WHERE tie > 0)
            WHERE date >= @from AND date <= @to GROUP BY club
            """, new { from, to }).ToDictionary(x => x.Club, x => (int)x.Rounds);
        return caps.GroupBy(x => x.Player).ToDictionary(g => g.Key, g =>
        {
            var x = g.OrderByDescending(y => y.Games).First();
            return (won.Contains(x.Club), rounds.GetValueOrDefault(x.Club), (int)g.Sum(y => y.Goals), (int)g.Sum(y => y.Games));
        });
    }

    /// <summary>Goals each club let in a league game in the season.</summary>
    Dictionary<long, double> KeeperConceded(int season) =>
        _conn.Rows<(long Club, long Against, long Games)>("""
            SELECT club, sum(against), count(*) FROM (
                SELECT home_club_id AS club, away_goals AS against FROM fixture WHERE season = @season AND home_goals IS NOT NULL AND cup IS NULL AND competition_id IS NOT NULL
                UNION ALL SELECT away_club_id, home_goals FROM fixture WHERE season = @season AND home_goals IS NOT NULL AND cup IS NULL AND competition_id IS NOT NULL)
            GROUP BY club HAVING count(*) >= 10
            """, new { season }).ToDictionary(x => x.Club, x => (double)x.Against / x.Games);

    sealed record ManagerYearLine(long? Manager, string Name, long Club, double Score, string Why, bool Yours);

    /// <summary>
    /// Manager of the year: each league's manager of the season, his score weighted by how strong
    /// the league is, plus a continental trophy, plus a country's summer.
    /// </summary>
    List<ManagerYearLine> ManagerYear(int season)
    {
        var strength = _conn.Rows<(long Club, double Strength)>("SELECT club_id, strength FROM career_strength").ToDictionary(x => x.Club, x => x.Strength);
        var winners = _conn.Rows<(long Competition, long Club, long? Manager, long Yours, string Name, double Score, string Why)>("""
            SELECT competition_id, club_id, manager_id, yours, name, score, why FROM career_manager_award
            WHERE season = @season AND award = @award AND place = 1
            """, new { season, award = ManagerOfTheSeasonAward });
        var continental = _conn.Rows<(string Competition, long Club)>("SELECT competition, club_id FROM career_cont_won WHERE edition IN (@a, @b)",
            new { a = season, b = season + 1 });
        var lines = new List<ManagerYearLine>();
        foreach (var w in winners)
        {
            var league = _conn.Rows<long>("SELECT id FROM club WHERE competition_id = @c", new { c = w.Competition })
                .Select(id => strength.TryGetValue(id, out var s) ? Standing(s) : 0).DefaultIfEmpty(0).Average();
            var trophy = continental.Where(x => x.Club == w.Club)
                .Select(x => TopContinental.Contains(x.Competition) ? 1.0 : SecondContinental.Contains(x.Competition) ? 0.5 : 0).DefaultIfEmpty(0).Max();
            var score = w.Score * (0.4 + BallonDor.LeagueOf(league)) + trophy * 2;
            lines.Add(new ManagerYearLine(w.Manager, w.Name, w.Club, score,
                (trophy >= 1 ? "won the continent's top trophy; " : "") + w.Why, w.Yours == 1));
        }
        // the manager of a country that won its summer
        foreach (var n in continental.Where(x => NationalTournaments.Contains(x.Competition)))
            if (ManagerAt(n.Club) is { } m && lines.All(l => l.Club != n.Club))
                lines.Add(new ManagerYearLine(m.Id, m.Name, n.Club, 3.0, $"won the {TournamentName(n.Competition)} with {ClubName(n.Club)}",
                    Current is { } c && c.NationClubId == n.Club));
        return lines.OrderByDescending(l => l.Score).Take(BallonDor.ManagerShortlist).ToList();
    }

    // ---- reading them ----

    /// <summary>A season's world awards; before the night the shortlists come alphabetically, with no scores.</summary>
    public WorldAwardsView? WorldAwards(int? season = null)
    {
        var c = Current;
        if (c == null) return null;
        var seasons = _conn.Rows<long>("SELECT DISTINCT season FROM career_world_award ORDER BY season DESC").Select(x => (int)x).ToList();
        if (seasons.Count == 0) return null;
        var s = season ?? seasons[0];
        var night = new DateOnly(s + 1, BallonDor.Night.Month, BallonDor.Night.Day);
        var revealed = c.Date >= night;
        return new WorldAwardsView(s, SeasonCalendar.Label(s), revealed, Lines(BallonDorAward), Lines(KeeperAward), Lines(ManagerAward), seasons);

        List<WorldAwardLine> Lines(string award)
        {
            var rows = _conn.Rows<(long Place, long? Player, long? Manager, string Name, long? Club, double Score, string? Why, string? Parts, long Yours)>("""
                SELECT place, player_id, manager_id, name, club_id, score, why, parts, yours FROM career_world_award
                WHERE season = @s AND award = @award ORDER BY place
                """, new { s, award })
                .Select(r => new WorldAwardLine(revealed ? (int)r.Place : 0, r.Player, r.Manager, r.Name, r.Club, r.Club is { } k ? ClubName(k) : null,
                    revealed ? r.Score : 0, revealed ? r.Why : null, revealed ? CardOf(r.Parts) : null, r.Yours == 1)).ToList();
            return revealed ? rows : rows.OrderBy(r => r.Name).ToList();
        }
    }
}
