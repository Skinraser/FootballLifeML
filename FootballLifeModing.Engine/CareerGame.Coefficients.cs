using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// The confederations' rankings of their associations, kept as the career plays rather than as the
// files published them. A body's file seeds the ranking with the seasons before the career began;
// every edition the career plays adds a season of its own and pushes the oldest one out, exactly
// as a coefficient rolls. The rankings are what the access lists count with, so a country that
// does well in Europe really does climb into another Champions League place a season or two later,
// and the league tables can say which place is which.

public sealed partial class CareerGame
{
    /// <summary>One association's season in a ranking: what its clubs earned, over how many of them.</summary>
    internal sealed record Season(double Points, int Clubs)
    {
        public double Coefficient => Clubs == 0 ? 0 : Points / Clubs;
    }

    /// <summary>
    /// A body's association ranking as it stands now: the file's published seasons, then a column
    /// for every edition the career has played, the oldest dropped once there are more than the
    /// ranking counts.
    /// </summary>
    /// <param name="leaveOut">How many of the latest played editions not to count yet: a ranking
    /// that decides places two seasons on hands out the next edition's from the one before the
    /// newest (<see cref="RankingDef.Delay"/>).</param>
    internal (List<string> Columns, List<RankingRow> Rows) LiveAssociation(BodyStructure body, RankingDef def, int leaveOut = 0)
    {
        var labels = def.Columns.Select(c => c.Label).ToList();
        var rows = def.Table.ToDictionary(r => r.Code, r => r.Values.ToList(), StringComparer.OrdinalIgnoreCase);
        var played = PlayedEditions(body);
        foreach (var edition in played.Take(Math.Max(0, played.Count - leaveOut)))
        {
            // a ranking that counts its competitions apart (CAF's Champions League and
            // Confederation Cup) has a column for each of them every season, else one for all
            var parts = def.Split.Count > 0 ? def.Split.Select(id => (string?)id).ToList() : [null];
            foreach (var part in parts)
            {
                var season = SeasonOf(body, def, edition, part);
                labels.Add(part == null ? EditionLabel(body, edition) : $"{EditionLabel(body, edition)} {ShortOf(body, part)}");
                foreach (var (code, values) in rows)
                    values.Add(season.TryGetValue(code, out var v) ? Cut(v, def) : 0);
            }
        }
        // the ranking counts only its own number of seasons, the latest ones: as many columns as
        // a season has, times the seasons
        var keep = def.Seasons is { } n && n > 0 ? n * Math.Max(1, def.Split.Count) : labels.Count;
        var drop = Math.Max(0, labels.Count - keep);
        return (labels.Skip(drop).ToList(),
                rows.Select(r => new RankingRow { Code = r.Key, Values = r.Value.Skip(drop).Select(v => (double?)v).ToList() }).ToList());
    }

    /// <summary>The association codes of a body, best first, as the ranking has them now.</summary>
    /// <param name="now">The ranking as it stands today, for showing, rather than the one that
    /// hands out the next edition's places (<see cref="RankingDef.Delay"/>).</param>
    internal List<string> LiveOrder(BodyStructure body, string? rankingId, string? region = null, bool now = false)
    {
        // the cache is only good while no further edition has been played
        var played = PlayedEditions(body);
        var key = $"{body.Id}/{rankingId}/{region}/{now}/{played.Count}/{(played.Count > 0 ? played[^1] : 0)}";
        _liveOrder ??= [];
        if (_liveOrder.TryGetValue(key, out var kept)) return kept;
        var def = AssociationRanking(body, rankingId, region);
        if (def == null) return _liveOrder[key] = AssociationOrder(body, rankingId, region);
        // the places an edition is filled with come from the ranking its delay says, not the newest:
        // the AFC fills 2027/28 from 2025/26 although 2026/27 has been played by then. The edition
        // being filled is always the one after the latest played, so that is the latest left out.
        // The ranking as it stands now, for showing, leaves nothing out.
        var (columns, rows) = LiveAssociation(body, def, now ? 0 : Math.Max(0, (def.Delay ?? 1) - 1));
        var order = RankingTable.Ranked(LiveDef(def, columns, rows)).Select(r => r.Row.Code).ToList();
        if (region != null && body.Regions.FirstOrDefault(r => r.Id == region) is { } members)
            order = order.Where(c => members.Members.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        return _liveOrder[key] = order;
    }

    Dictionary<string, List<string>>? _liveOrder;

    /// <summary>
    /// The ranking as the career has it now, to be ranked: its seasons, each weighted as the file
    /// weights the season in that place. The weights belong to the places, oldest to newest, not to
    /// the seasons — the AFC counts its latest season whole and the one eight back at 0.3 — so a
    /// season played in the career takes the newest weight and every one before it moves down one.
    /// Counted at 1 each, the AFC's 2017 weighed as much as its 2025/26, and the order that hands
    /// out its places was not the AFC's (Saudi Arabia 187.717 rather than 132.545).
    /// </summary>
    internal static RankingDef LiveDef(RankingDef def, List<string> columns, List<RankingRow> rows)
    {
        var offset = def.Columns.Count - columns.Count;
        return new RankingDef
        {
            Id = def.Id, Method = def.Method, Decimals = def.Decimals, Truncate = def.Truncate,
            Columns = columns.Select((label, i) => new RankingColumn
            {
                Label = label,
                Weight = i + offset >= 0 && i + offset < def.Columns.Count ? def.Columns[i + offset].Weight : 1,
            }).ToList(),
            Table = rows,
        };
    }

    /// <summary>The ranking of associations an entry rule means, by its id, or the body's only one.</summary>
    internal static RankingDef? AssociationRanking(BodyStructure body, string? rankingId, string? region = null) =>
        body.Rankings.FirstOrDefault(r => r.Id == rankingId && (region == null || r.Region == region))
        ?? body.Rankings.FirstOrDefault(r => r.Of == "association" && r.Region == region)
        ?? body.Rankings.FirstOrDefault(r => r.Id == rankingId && r.Of == "association")
        ?? body.Rankings.FirstOrDefault(r => r.Of == "association");

    /// <summary>The editions of a body the career has played a match of, oldest first.</summary>
    internal List<int> PlayedEditions(BodyStructure body)
    {
        var ids = body.Competitions.Where(c => c.Kind == "club").Select(c => c.Id).ToList();
        if (ids.Count == 0) return [];
        return _conn.Rows<long>("""
            SELECT DISTINCT edition FROM career_cont_match
            WHERE competition IN @ids AND home_goals IS NOT NULL ORDER BY edition
            """, new { ids }).Select(e => (int)e).ToList();
    }

    /// <summary>
    /// What each association earned in one edition: two points a win and one a draw across the
    /// body's competitions (halved in the rounds before the main stage), over the clubs it entered.
    /// A tie settled on penalties is a draw, as the coefficients have always counted it.
    /// </summary>
    internal Dictionary<string, Season> EditionSeasons(BodyStructure body, int edition, string? only = null)
    {
        var points = PointsOf(body);
        var ids = body.Competitions.Where(c => c.Kind == "club" && (only == null || c.Id == only)).Select(c => c.Id).ToList();
        var seasons = new Dictionary<string, Season>(StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0) return seasons;
        var codes = ClubNations();
        var qualifying = QualifyingStages(body);

        var entries = _conn.Rows<long>(
            "SELECT DISTINCT club_id FROM career_cont_entry WHERE edition = @edition AND competition IN @ids", new { edition, ids });
        var clubs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var club in entries)
            if (codes.TryGetValue(club, out var code))
                clubs[code] = clubs.GetValueOrDefault(code) + 1;

        var earned = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var matches = _conn.Rows<(string Stage, long Home, long Away, long Hg, long Ag, long? Eh, long? Ea)>("""
            SELECT stage, home_club_id, away_club_id, home_goals, away_goals, extra_home_goals, extra_away_goals
            FROM career_cont_match WHERE edition = @edition AND competition IN @ids AND home_goals IS NOT NULL
            """, new { edition, ids });
        foreach (var m in matches)
        {
            var qual = qualifying.Contains(m.Stage);
            var home = m.Hg + (m.Eh ?? 0);
            var away = m.Ag + (m.Ea ?? 0);
            Give(m.Home, home > away, home == away);
            Give(m.Away, away > home, home == away);
            continue;

            void Give(long club, bool won, bool drew)
            {
                if (!won && !drew) return;
                if (!codes.TryGetValue(club, out var code)) return;
                var p = won ? qual ? points.QualifyingWin : points.Win : qual ? points.QualifyingDraw : points.Draw;
                earned[code] = earned.GetValueOrDefault(code) + p;
            }
        }
        foreach (var (code, count) in clubs)
            seasons[code] = new Season(earned.GetValueOrDefault(code), count);
        return seasons;
    }

    /// <summary>
    /// One association's points for one edition, in the ranking's own formula: one of the body's
    /// competitions, or all of them when <paramref name="competition"/> is null. CAF counts the
    /// round each club reached; the others count wins and draws over the clubs entered.
    /// </summary>
    Dictionary<string, double> SeasonOf(BodyStructure body, RankingDef def, int edition, string? competition) =>
        def.Method == "caf_association"
            ? RoundsReached(body, def, edition, competition)
            : EditionSeasons(body, edition, competition).ToDictionary(x => x.Key, x => x.Value.Coefficient, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// CAF's season: each club scores for the furthest it got — the file's "cl_winner",
    /// "cl_runner_up", "cl_semi_final", "cl_quarter_final", "cl_group_third", "cl_group_fourth" and
    /// the same for "cc_" — and an association has the sum of its clubs, not their average. The
    /// rounds are read from the end: the final, the round before it is the semi-finals, the one
    /// before that the quarter-finals; a club out in the groups scores by its place in its group.
    /// </summary>
    Dictionary<string, double> RoundsReached(BodyStructure body, RankingDef def, int edition, string? only)
    {
        var codes = ClubNations();
        var sums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var competition in body.Competitions.Where(c => c.Kind == "club" && (only == null || c.Id == only)))
        {
            var best = new Dictionary<long, double>();
            void Score(long club, string result)
            {
                if (def.Points.TryGetValue($"{competition.Id}_{result}", out var p) && p > best.GetValueOrDefault(club))
                    best[club] = p;
            }
            var stages = competition.Stages;
            var groups = stages.FindIndex(st => st.Kind is "groups" or "league_phase");
            for (var i = Math.Max(0, groups); i < stages.Count; i++)
            {
                var stage = stages[i];
                var matches = _conn.Rows<(long Home, long Away, long? Winner, long? Hg)>(
                    "SELECT home_club_id, away_club_id, winner_club_id, home_goals FROM career_cont_match " +
                    "WHERE edition = @edition AND competition = @competition AND stage = @stage",
                    new { edition, competition = competition.Id, stage = stage.Id }).ToList();
                if (matches.Count == 0) continue;
                if (i == groups)
                {
                    // out in the groups: third and fourth score; the top two go on and score later
                    if (matches.Any(m => m.Hg == null)) continue;
                    foreach (var (_, clubs) in StandingsOf(edition, competition.Id, stage.Id))
                    {
                        if (clubs.Count > 2) Score(clubs[2], "group_third");
                        if (clubs.Count > 3) Score(clubs[3], "group_fourth");
                    }
                    continue;
                }
                var fromEnd = stages.Count - 1 - i;
                var winners = matches.Where(m => m.Winner != null).Select(m => m.Winner!.Value).ToHashSet();
                foreach (var club in matches.SelectMany(m => new[] { m.Home, m.Away }).Distinct())
                {
                    // a tie still to be settled scores nothing yet
                    if (!matches.Any(m => (m.Home == club || m.Away == club) && m.Winner != null)) continue;
                    var through = winners.Contains(club);
                    if (fromEnd == 0) Score(club, through ? "winner" : "runner_up");
                    else if (!through && fromEnd == 1) Score(club, "semi_final");
                    else if (!through && fromEnd == 2) Score(club, "quarter_final");
                }
            }
            foreach (var (club, points) in best)
                if (codes.TryGetValue(club, out var code)) sums[code] = sums.GetValueOrDefault(code) + points;
        }
        return sums;
    }

    /// <summary>A competition's short name as a ranking's column has it: "CL", "CC".</summary>
    static string ShortOf(BodyStructure body, string competition) =>
        body.Competitions.FirstOrDefault(c => c.Id == competition) is { } c && c.Short.Length > 0
            ? c.Short : competition.ToUpperInvariant();

    /// <summary>What a win and a draw are worth to a body, with the file's numbers where it gives them.</summary>
    static (double Win, double Draw, double QualifyingWin, double QualifyingDraw) PointsOf(BodyStructure body)
    {
        var p = AssociationRanking(body, null)?.Points ?? [];
        var win = p.GetValueOrDefault("win", 2);
        var draw = p.GetValueOrDefault("draw", 1);
        return (win, draw, p.GetValueOrDefault("qualifying_win", win / 2), p.GetValueOrDefault("qualifying_draw", draw / 2));
    }

    /// <summary>
    /// The rounds that come before a competition's main stage: its qualifying, where a win is
    /// worth half. A competition played as a knockout throughout has none.
    /// </summary>
    static HashSet<string> QualifyingStages(BodyStructure body)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in body.Competitions.Where(c => c.Kind == "club"))
        {
            var main = c.Stages.FindIndex(s => s.Kind is "groups" or "league_phase" or "column_league");
            if (main <= 0) continue;
            foreach (var s in c.Stages.Take(main)) set.Add(s.Id);
        }
        return set;
    }

    Dictionary<long, string>? _clubNations;

    /// <summary>
    /// Every club's association code: its nation's, or the country's whose cup names it, for a
    /// club that plays in another country's leagues (Vaduz is Liechtenstein's, not Switzerland's).
    /// </summary>
    internal Dictionary<long, string> ClubNations()
    {
        if (_clubNations != null) return _clubNations;
        var map = _conn
            .Rows<(long Club, string Code)>("SELECT c.id, n.code FROM club c JOIN nation n ON n.id = c.nation_id WHERE n.code IS NOT NULL")
            .ToDictionary(x => x.Club, x => x.Code);
        foreach (var (club, country) in GuestClubs())
            if (_conn.ExecuteScalar<string?>("SELECT code FROM nation WHERE game_id = @country", new { country }) is { } code)
                map[club] = code;
        return _clubNations = map;
    }

    /// <summary>"2026/27" where the body writes its editions that way, else "2026".</summary>
    static string EditionLabel(BodyStructure body, int edition)
    {
        var sample = body.Competitions.FirstOrDefault(c => c.Kind == "club")?.Edition ?? "";
        return sample.Contains('/') ? $"{edition}/{(edition + 1) % 100:00}" : edition.ToString();
    }

    static double Cut(double value, RankingDef r)
    {
        if (r.Decimals is not { } d) return value;
        var scale = Math.Pow(10, d);
        return r.Truncate ? Math.Floor(value * scale + 1e-6) / scale : Math.Round(value, d, MidpointRounding.AwayFromZero);
    }
}
