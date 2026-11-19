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
    internal (List<string> Columns, List<RankingRow> Rows) LiveAssociation(BodyStructure body, RankingDef def)
    {
        var labels = def.Columns.Select(c => c.Label).ToList();
        var rows = def.Table.ToDictionary(r => r.Code, r => r.Values.ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (var edition in PlayedEditions(body))
        {
            var season = EditionSeasons(body, edition);
            labels.Add(EditionLabel(body, edition));
            foreach (var (code, values) in rows)
                values.Add(season.TryGetValue(code, out var s) ? Cut(s.Coefficient, def) : 0);
        }
        // the ranking counts only its own number of seasons, the latest ones
        var keep = def.Seasons is { } n && n > 0 ? n : labels.Count;
        var drop = Math.Max(0, labels.Count - keep);
        return (labels.Skip(drop).ToList(),
                rows.Select(r => new RankingRow { Code = r.Key, Values = r.Value.Skip(drop).Select(v => (double?)v).ToList() }).ToList());
    }

    /// <summary>The association codes of a body, best first, as the ranking has them now.</summary>
    internal List<string> LiveOrder(BodyStructure body, string? rankingId, string? region = null)
    {
        // the cache is only good while no further edition has been played
        var played = PlayedEditions(body);
        var key = $"{body.Id}/{rankingId}/{region}/{played.Count}/{(played.Count > 0 ? played[^1] : 0)}";
        _liveOrder ??= [];
        if (_liveOrder.TryGetValue(key, out var kept)) return kept;
        var def = AssociationRanking(body, rankingId, region);
        if (def == null) return _liveOrder[key] = AssociationOrder(body, rankingId, region);
        var (columns, rows) = LiveAssociation(body, def);
        var live = new RankingDef
        {
            Id = def.Id, Method = def.Method, Decimals = def.Decimals, Truncate = def.Truncate,
            Columns = columns.Select(l => new RankingColumn { Label = l, Weight = 1 }).ToList(),
            Table = rows,
        };
        var order = RankingTable.Ranked(live).Select(r => r.Row.Code).ToList();
        if (region != null && body.Regions.FirstOrDefault(r => r.Id == region) is { } members)
            order = order.Where(c => members.Members.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        return _liveOrder[key] = order;
    }

    Dictionary<string, List<string>>? _liveOrder;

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
    internal Dictionary<string, Season> EditionSeasons(BodyStructure body, int edition)
    {
        var points = PointsOf(body);
        var ids = body.Competitions.Where(c => c.Kind == "club").Select(c => c.Id).ToList();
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
