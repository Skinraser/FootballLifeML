using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// The season review's other two pages (docs/history.md): what the board made of the season, read
// back from what the career wrote down when it ended (the objectives, the confidence, the promises),
// and the league's season around yours — its table, awards, numbers and the records that fell.
// Nothing here is kept for the review: a season opened five years on reads the same as the night
// it ended, from the same rows.
public sealed partial class CareerGame
{
    /// <summary>A row of a table as the review cuts it, with what the place led to.</summary>
    /// <param name="Zone">What the place led to ("Champions League", "Relegation"); null for a place that led nowhere.</param>
    /// <param name="ZoneKind">The mark's kind: a continental competition's id, or promotion | playoff | relegation | group.</param>
    public sealed record ReviewTableRow(int Position, long ClubId, string Club, int Points, int GoalDifference, bool Yours,
                                        string? Zone = null, string? ZoneKind = null, string? Group = null);

    /// <summary>A promise about where you would finish, and whether you kept it.</summary>
    public sealed record ReviewPledge(string To, string Detail, bool Kept);

    /// <summary>The board's page: the target, its confidence over the season, what it asked and what it asks next.</summary>
    /// <param name="ConfidenceWas">Where the board's confidence stood as the season began at the club; null when nothing says.</param>
    /// <param name="NextAsk">What the board asks of the season after, once it has asked; null until then.</param>
    /// <param name="ContractEnds">The last day of your contract, on the latest season at the club you are still at.</param>
    /// <param name="TransferBudget">The club's transfer budget now, on the same latest season.</param>
    public sealed record ReviewBoard(int? Target, string? TargetText, long? ChampionId, string? Champion, int? ChampionPoints,
                                     int Confidence, int? ConfidenceWas, IReadOnlyList<ObjectiveView> Objectives,
                                     IReadOnlyList<ReviewPledge> Pledges, IReadOnlyList<ReviewTableRow> Around,
                                     string? NextAsk, string? ContractEnds, long? TransferBudget);

    /// <summary>The season in figures, over every competitive match of the club's.</summary>
    public sealed record ReviewFigures(int Matches, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst, int CleanSheets, int PlayersUsed);

    /// <summary>A league award of the season, or a place in its team of the season.</summary>
    public sealed record ReviewAward(string Award, long PlayerId, string Player, long? ClubId, string? Club, string? Value, bool Yours);

    /// <summary>A man near the top of a league's scorers or assists.</summary>
    public sealed record ReviewLeader(long PlayerId, string Player, long ClubId, string Club, int Value, bool Yours);

    /// <summary>A club that came up into the league this season, and the league it came from.</summary>
    public sealed record ReviewUp(long ClubId, string Club, string From);

    /// <summary>A cup of the league's country, and who won it.</summary>
    public sealed record ReviewCup(string Cup, long ClubId, string Club);

    /// <summary>A match of the league's season, named for the numbers.</summary>
    public sealed record ReviewLeagueMatch(long FixtureId, string Home, string Away, int HomeGoals, int AwayGoals);

    /// <summary>The league's season in numbers, from its own fixtures.</summary>
    public sealed record ReviewNumbers(int Matches, int Goals, int HomeWins, int Draws, int AwayWins,
                                       string? BestAttack, int? BestAttackGoals, string? BestDefence, int? BestDefenceConceded,
                                       ReviewLeagueMatch? BiggestWin);

    /// <summary>The league's page.</summary>
    /// <param name="Up">The clubs that came up into it this season, each with where from.</param>
    /// <param name="Records">The league's records since the career began that fell this season.</param>
    public sealed record ReviewLeague(long CompetitionId, string League, IReadOnlyList<ReviewTableRow> Table, IReadOnlyList<ReviewUp> Up,
                                      IReadOnlyList<ReviewCup> Cups, IReadOnlyList<ReviewAward> Awards, IReadOnlyList<ReviewAward> Team,
                                      IReadOnlyList<ReviewLeader> Scorers, IReadOnlyList<ReviewLeader> Assists, ReviewNumbers Numbers,
                                      IReadOnlyList<string> Records);

    /// <summary>A season of yours the review can open, newest first: every season the career wrote up at a club.</summary>
    public sealed record ReviewSeasonView(int Season, long ClubId, string Club, string Label);

    /// <summary>Every season of yours that has a review, newest first.</summary>
    public List<ReviewSeasonView> ReviewSeasons() =>
        _conn.Rows<(long Season, long ClubId, string Club, long Competition, string? Left)>("""
                SELECT s.season, s.club_id, cl.name, s.competition_id, s.left_on FROM career_season s JOIN club cl ON cl.id = s.club_id
                ORDER BY s.rowid DESC
                """)
            // written as each season ended, so the newest row is the latest season, whichever calendar its league keeps
            .Select(r => new ReviewSeasonView((int)r.Season, r.ClubId, r.Club, LeagueSeasonLabel(r.Competition, (int)r.Season)))
            .ToList();

    /// <summary>
    /// The league's page of a season of yours (the review's third), read on its own: the places'
    /// marks and the season's moves are read off the whole country's structure and take a while,
    /// so the review's first two pages are not kept waiting for them.
    /// </summary>
    public ReviewLeague? SeasonReviewLeague(int season, long? club = null)
    {
        var id = club ?? Require().ClubId;
        var row = _conn.Rows<(long Competition, string League)>("""
            SELECT s.competition_id, co.name FROM career_season s JOIN competition co ON co.id = s.competition_id
            WHERE s.season = @season AND s.club_id = @id
            """, new { season, id }).FirstOrDefault();
        return row.League == null ? null : ReviewLeagueOf(row.Competition, row.League, season, id, ReviewTable(row.Competition, season, id, marked: true));
    }

    /// <summary>The final table of a league's season; marked, each row with what its place led to.</summary>
    List<ReviewTableRow> ReviewTable(long competition, int season, long club, bool marked = false)
    {
        var table = Table(competition, season: season);
        var structure = marked ? WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition)?.League.Id : null;
        var marks = structure == null ? [] : TableMarks(structure, null, season);
        // a group's places are numbered from its own first row, as the table screen numbers them
        var seen = new Dictionary<string, int>();
        var rows = new List<ReviewTableRow>();
        foreach (var r in table)
        {
            var key = r.Group ?? "";
            var nth = seen.GetValueOrDefault(key) + 1;
            seen[key] = nth;
            var at = r.Group is { Length: > 0 } ? nth : r.Position;
            var mark = marks.Where(m => (m.Group ?? "") == key && m.Position == at)
                .OrderBy(m => m.Kind is "promotion" or "playoff" or "relegation" or "group" ? 1 : 0).FirstOrDefault();
            rows.Add(new ReviewTableRow(at, r.ClubId, r.Club, r.Points, r.GoalDifference, r.ClubId == club, mark?.Label, mark?.Kind, r.Group));
        }
        return rows;
    }

    ReviewBoard ReviewBoardOf(int season, long club, List<ReviewTableRow> table, long confidence)
    {
        var objectives = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND outcome IS NOT '{ObjectiveOutcomes.Superseded}' ORDER BY id
            """, new { season, club }).Select(ToView).ToList();
        var league = objectives.FirstOrDefault(o => o.Kind == ObjectiveKinds.League);
        var pledges = _conn.Rows<(string Audience, string Detail, string Status)>("""
            SELECT audience, detail, status FROM career_pledge
            WHERE kind = @kind AND season = @season AND club_id = @club AND status IN ('kept', 'broken') ORDER BY id
            """, new { kind = PledgeKinds.Finish, season, club })
            .DistinctBy(p => (p.Audience, p.Detail))
            .Select(p => new ReviewPledge(p.Audience, p.Detail, p.Status == "kept")).ToList();

        // where the board stood as the season began: the first move of the season at the club,
        // before it moved; else where the last season there ended
        var first = _conn.Rows<(long Value, long Delta)>("""
            SELECT value, delta FROM career_confidence WHERE club_id = @club AND season = @season ORDER BY date, id LIMIT 1
            """, new { club, season }).FirstOrDefault();
        int? was = first != default ? (int)(first.Value - first.Delta)
            : (int?)_conn.ExecuteScalar<long?>("SELECT board_confidence FROM career_season WHERE club_id = @club AND season = @prev",
                new { club, prev = season - 1 });

        // the rows around yours, in your group where the league split
        var mine = table.FindIndex(r => r.Yours);
        var group = mine < 0 ? [] : table.Where(r => r.Group == table[mine].Group).ToList();
        var at = group.FindIndex(r => r.Yours);
        var around = at < 0 ? [] : group.Skip(Math.Clamp(at - 2, 0, Math.Max(0, group.Count - 5))).Take(5).ToList();
        var champion = table.FirstOrDefault();

        var next = _conn.Rows<string>($"""
            SELECT text FROM career_objective WHERE season = @next AND club_id = @club AND outcome IS NOT '{ObjectiveOutcomes.Superseded}'
            ORDER BY kind <> '{ObjectiveKinds.League}', id
            """, new { next = season + 1, club }).ToList();

        // the contract and the money are today's, so they are said only on the latest season at the club you are at
        var c = Current;
        var latest = c != null && c.ClubId == club && Managing(c)
            && _conn.ExecuteScalar<long?>("SELECT max(season) FROM career_season WHERE club_id = @club", new { club }) == season;
        var contract = latest ? Contract() : null;
        long? budget = latest ? Finance(club).TransferBudget : null;

        return new ReviewBoard((int?)league?.Target, league?.Text, champion?.ClubId, champion?.Club, champion?.Points,
            (int)confidence, was, objectives, pledges, around, next.Count > 0 ? string.Join(" · ", next) : null,
            contract?.ClubId == club ? contract.Expires : null, budget);
    }

    ReviewLeague ReviewLeagueOf(long competition, string leagueName, int season, long club, List<ReviewTableRow> table)
    {
        var wl = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition);
        var up = Moves(season, wl?.CountryCode).Where(m => m.Up && m.ToId == competition)
            .Select(m => new ReviewUp(m.ClubId, m.Club, m.From)).ToList();

        var cups = new List<ReviewCup>();
        if (wl != null)
            foreach (var cup in wl.Country.Cups.Where(x => x.Kind == CupKinds.Knockout))
                if (_conn.ExecuteScalar<long?>("SELECT club_id FROM career_cup_won WHERE season = @season AND cup = @cup",
                        new { season, cup = cup.Id }) is { } winner)
                    cups.Add(new ReviewCup(cup.Name, winner, ClubName(winner)));

        // the awards the league handed out; a save from before awards carried their league has them
        // against no competition, and they were always your league's
        var rows = _conn.Rows<(string Award, long PlayerId, string Player, long? ClubId, string? Club, string? Value)>("""
            SELECT a.award, a.player_id, p.name, a.club_id, cl.name, a.value
            FROM career_award a JOIN player p ON p.id = a.player_id LEFT JOIN club cl ON cl.id = a.club_id
            WHERE a.season = @season AND (a.competition_id = @competition OR a.competition_id IS NULL)
              AND a.award IN @names
            ORDER BY a.rowid
            """, new { season, competition, names = new[] { PlayerOfTheSeason, YoungPlayer, GoldenBoot, TopAssists, TeamOfTheSeason } })
            .Select(a => new ReviewAward(a.Award, a.PlayerId, a.Player, a.ClubId, a.Club, a.Value, a.ClubId == club)).ToList();
        string[] order = [PlayerOfTheSeason, YoungPlayer, GoldenBoot, TopAssists];
        var team = rows.Where(a => a.Award == TeamOfTheSeason).ToList();

        var leaders = Leaders(limit: 100_000, competitionId: competition, season: season);
        List<ReviewLeader> Top(Func<LeaderRow, int> by) => leaders.Where(l => by(l) > 0).OrderByDescending(by).ThenBy(l => l.Apps).Take(4)
            .Select(l => new ReviewLeader(l.PlayerId, l.Player, l.ClubId, l.Club, by(l), l.ClubId == club)).ToList();
        var assists = Top(l => l.Assists);
        // a season ended before Top assists was handed out has its maker read from the same figures
        // the award is given on (SeasonAwards), so every season's page shows it
        if (!rows.Any(a => a.Award == TopAssists) && rows.Any(a => a.Award == GoldenBoot) && assists.FirstOrDefault() is { } maker)
            rows.Add(new ReviewAward(TopAssists, maker.PlayerId, maker.Player, maker.ClubId, maker.Club, $"{maker.Value}", maker.Yours));
        var awards = rows.Where(a => order.Contains(a.Award)).DistinctBy(a => a.Award).OrderBy(a => Array.IndexOf(order, a.Award)).ToList();

        // the league's matches of the season, and of every season of it the career has played
        var games = LeagueGames(competition, season);
        var now = games.Where(g => g.Season == season).ToList();
        var big = now.OrderByDescending(g => Math.Abs(g.Hg - g.Ag)).ThenByDescending(g => g.Hg + g.Ag).FirstOrDefault();
        var full = Table(competition, season: season);
        var bestAttack = full.OrderByDescending(r => r.GoalsFor).FirstOrDefault();
        var bestDefence = full.OrderBy(r => r.GoalsAgainst).FirstOrDefault();
        var numbers = new ReviewNumbers(now.Count, (int)now.Sum(g => g.Hg + g.Ag), now.Count(g => g.Hg > g.Ag), now.Count(g => g.Hg == g.Ag),
            now.Count(g => g.Hg < g.Ag), bestAttack?.Club, bestAttack?.GoalsFor, bestDefence?.Club, bestDefence?.GoalsAgainst,
            big == null || big.Hg == big.Ag ? null : new ReviewLeagueMatch(big.Id, ClubName(big.Home), ClubName(big.Away), (int)big.Hg, (int)big.Ag));

        return new ReviewLeague(competition, leagueName, table, up, cups, awards, team, Top(l => l.Goals), assists, numbers,
            LeagueRecordsSet(competition, season, games));
    }

    sealed record LeagueGame(long Id, long Season, long Home, long Away, long Hg, long Ag);

    /// <summary>The seasons up to one, listed so a read goes season by season through fixture's (season, competition) index.</summary>
    List<long> SeasonsTo(int upTo) => _conn.Rows<long>("SELECT DISTINCT season FROM fixture").Where(x => x <= upTo).ToList();

    List<LeagueGame> LeagueGames(long competition, int upTo) => _conn.Rows<LeagueGame>("""
        SELECT id AS Id, season AS Season, home_club_id AS Home, away_club_id AS Away, home_goals AS Hg, away_goals AS Ag
        FROM fixture INDEXED BY fixture_season_competition
        WHERE season IN @seasons AND competition_id = @competition AND cup IS NULL AND home_goals IS NOT NULL
        """, new { competition, seasons = SeasonsTo(upTo) }).ToList();

    /// <summary>
    /// The league's records since the career began that fell in this season: a club's most and
    /// fewest points, most goals and fewest conceded, the biggest win and a player's most goals.
    /// A record needs a season before it to beat, so the career's first season sets none.
    /// </summary>
    List<string> LeagueRecordsSet(long competition, int season, List<LeagueGame> games)
    {
        if (!games.Any(g => g.Season < season) || !games.Any(g => g.Season == season)) return [];
        var lines = games.SelectMany(g => new[]
            {
                (g.Season, Club: g.Home, Pts: g.Hg > g.Ag ? 3 : g.Hg == g.Ag ? 1 : 0, For: g.Hg, Against: g.Ag),
                (g.Season, Club: g.Away, Pts: g.Ag > g.Hg ? 3 : g.Hg == g.Ag ? 1 : 0, For: g.Ag, Against: g.Hg),
            })
            .GroupBy(x => (x.Season, x.Club))
            .Select(x => (x.Key.Season, x.Key.Club, Pts: x.Sum(y => y.Pts), For: x.Sum(y => y.For), Against: x.Sum(y => y.Against)))
            .ToList();
        var now = lines.Where(l => l.Season == season).ToList();
        var before = lines.Where(l => l.Season < season).ToList();
        var set = new List<string>();
        void Higher(string title, Func<(long Season, long Club, int Pts, long For, long Against), long> by, string unit = "")
        {
            var top = now.MaxBy(by);
            if (top != default && by(top) > before.Max(by)) set.Add($"{title} · {ClubName(top.Club)}, {by(top)}{unit}");
        }
        void Lower(string title, Func<(long Season, long Club, int Pts, long For, long Against), long> by)
        {
            var low = now.MinBy(by);
            if (low != default && by(low) < before.Min(by)) set.Add($"{title} · {ClubName(low.Club)}, {by(low)}");
        }
        Higher("Most points", l => l.Pts);
        Lower("Fewest points", l => l.Pts);
        Higher("Most goals", l => l.For);
        Lower("Fewest conceded", l => l.Against);

        var win = games.Where(g => g.Season == season).MaxBy(g => Math.Abs(g.Hg - g.Ag));
        if (win != null && win.Hg != win.Ag && Math.Abs(win.Hg - win.Ag) > games.Where(g => g.Season < season).Max(g => Math.Abs(g.Hg - g.Ag)))
            set.Add($"Biggest win · {ClubName(win.Home)} {win.Hg}–{win.Ag} {ClubName(win.Away)}");

        var scorers = _conn.Rows<(long Season, long Player, string Name, long Goals)>("""
            SELECT f.season, m.player_id, p.name, sum(m.goals) FROM fixture f INDEXED BY fixture_season_competition
            JOIN player_match m ON m.fixture_id = f.id JOIN player p ON p.id = m.player_id
            WHERE f.season IN @seasons AND f.competition_id = @competition AND f.cup IS NULL
            GROUP BY f.season, m.player_id
            """, new { competition, seasons = SeasonsTo(season) }).ToList();
        var best = scorers.Where(x => x.Season == season).MaxBy(x => x.Goals);
        var bar = scorers.Where(x => x.Season < season).Select(x => x.Goals).DefaultIfEmpty(0).Max();
        if (best.Name != null && best.Goals > bar) set.Add($"Most goals by a player · {best.Name}, {best.Goals}");
        return set;
    }

    /// <summary>The club's season in figures, over every competitive match it played in it.</summary>
    static ReviewFigures FiguresOf(IReadOnlyList<ClubResult> results, int playersUsed) => new(
        results.Count, results.Count(r => r.For > r.Against), results.Count(r => r.For == r.Against), results.Count(r => r.For < r.Against),
        results.Sum(r => r.For), results.Sum(r => r.Against), results.Count(r => r.Against == 0), playersUsed);
}
