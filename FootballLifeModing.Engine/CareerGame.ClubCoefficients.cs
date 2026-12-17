using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// The confederations' rankings of their clubs, kept as the career plays, the way their rankings
// of associations are (CareerGame.Coefficients). A body's file seeds the ranking with the seasons
// before the career, by club name; every edition the career plays adds a season of each club's
// own, and the oldest drops out once there are more than the ranking counts.
//
//   UEFA (uefa_club): two points a win and one a draw from the league phase on — the knockout
//   phase play-offs and the qualifying rounds not counted — the same bonuses its association
//   coefficient counts (a league-phase place, a round from the round of 16 on), at least
//   uel_minimum / uecl_minimum for a club in that competition's league phase, and for a club whose
//   season ended in the Conference League's qualifying, uecl_out_q1 … uecl_out_po. A club never has
//   less than association_floor (20%) of its association's coefficient. Only a club with points of
//   its own in a season the ranking counts is ranked at all.
//
//   CAF (caf_club): the points for the furthest each club got, as its association ranking counts.
//
// A ranking of another kind (CONCACAF's Elo rating, CONMEBOL's) is shown as the file published it.
//
// UEFA hands a title holder's place out by it (CareerGame.Continental, HolderEntry.VacatedFrom):
// the club with the best coefficient as the season started, among the qualifiers the file names.

public sealed partial class CareerGame
{
    /// <param name="ClubId">Our club, or null for a club of the file the database does not have.</param>
    /// <param name="Floored">The total is its association's share, not its own points.</param>
    /// <param name="Moved">Places gained (+) or lost since the season before the one shown.</param>
    public sealed record ClubRankRow(int Rank, long? ClubId, string Club, string Code, string Nation, long NationId,
                                     IReadOnlyList<double?> Values, double Total, bool Floored, int Moved, bool Yours);

    /// <param name="Live">Counted from the career's matches; otherwise the file's table as published.</param>
    /// <param name="Seasons">For a ranking the career keeps, the seasons it can be shown as it stood after,
    /// newest first, back to the file's published table; <see cref="Back"/> is the index of the one shown.</param>
    public sealed record ClubRankingView(string BodyId, string BodyName, string RankingId, string Name, bool Live,
                                         IReadOnlyList<string> Columns, IReadOnlyList<ClubRankRow> Rows,
                                         IReadOnlyList<string>? Seasons = null, int Back = 0);

    static bool LiveClubMethod(string method) => method is "uefa_club" or "caf_club";

    /// <summary>Every confederation's ranking of its clubs, as it stands in the career.</summary>
    /// <param name="bodyId">Only that confederation's rankings; with <paramref name="rankingId"/>, only that one.</param>
    /// <param name="back">How many of the latest played editions to leave out: the ranking as it stood that many seasons ago.</param>
    public List<ClubRankingView> ClubRankings(string? bodyId = null, string? rankingId = null, int back = 0)
    {
        var nations = _conn.Rows<(string Code, string Name, long Id)>("SELECT code, name, id FROM nation WHERE code IS NOT NULL")
            .GroupBy(n => n.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.First().Name, g.First().Id), StringComparer.OrdinalIgnoreCase);
        var mine = Current is { } c && Managing(c) ? c.ClubId : (long?)null;
        var views = new List<ClubRankingView>();
        foreach (var body in Bodies().Where(b => b.Kind == "confederation"
                                                 && (bodyId == null || string.Equals(b.Id, bodyId, StringComparison.OrdinalIgnoreCase))))
        foreach (var def in body.Rankings.Where(r => r.Of == "club" && r.Table.Count > 0 && (rankingId == null || r.Id == rankingId)))
        {
            var live = LiveClubMethod(def.Method);
            var seasons = live ? RankingSeasons(body, def.Columns.LastOrDefault()?.Label) : null;
            var leaveOut = seasons == null ? 0 : Math.Clamp(back, 0, seasons.Count - 1);
            // the ranking as the edition after the last one counted began: every edition from it on left out
            var editions = PlayedEditions(body);
            int? before = leaveOut > 0 ? editions[^leaveOut] : null;
            var (columns, rows, ranked) = live ? LiveClubs(body, def, before) : PublishedClubs(body, def);
            // the places moved since the season before the one shown: the ranking as the shown
            // season began, which for the oldest season played is the file's own table. Clubs are
            // matched by our id where there is one, by the file's name where not.
            var was = new Dictionary<string, int>();
            if (live && leaveOut + 1 < seasons!.Count)
            {
                var (_, prevRows, prevRanked) = LiveClubs(body, def, editions[^(leaveOut + 1)]);
                foreach (var r in prevRanked)
                    was.TryAdd(Key(r.Row.Code, r.Row.Name, prevRows[r.Row]), r.Rank);
            }
            views.Add(new ClubRankingView(body.Id, body.Name, def.Id, def.Name, live, columns,
                ranked.Select(r =>
                {
                    var club = rows[r.Row];
                    var name = club is { } id ? ClubName(id) : r.Row.Name ?? "";
                    var n = nations.TryGetValue(r.Row.Code, out var x) ? x : (r.Row.Code, 0L);
                    var moved = was.TryGetValue(Key(r.Row.Code, r.Row.Name, club), out var earlier) ? earlier - r.Rank : 0;
                    return new ClubRankRow(r.Rank, club, name, r.Row.Code, n.Item1, n.Item2,
                        r.Row.Values.ToList(), r.Total, r.Floored, moved, club != null && club == mine);
                }).ToList(), seasons, leaveOut));
        }
        return views;

        static string Key(string code, string? name, long? club) => club is { } id ? $"#{id}" : $"{code}/{name}".ToLowerInvariant();
    }

    /// <summary>A ranking the career does not keep: the file's table, its clubs found by name.</summary>
    (List<string> Columns, Dictionary<RankingRow, long?> Clubs, List<RankedRow> Ranked) PublishedClubs(BodyStructure body, RankingDef def)
    {
        var clubs = def.Table.ToDictionary(r => r, r => r.Name is { } n ? RankedClub(n, r.Code) : null, ReferenceEqualityComparer.Instance as IEqualityComparer<RankingRow>);
        // a club with nothing to its name is left off, as in the career's own rankings; it ranks last anyway
        return (def.Columns.Select(c => c.Label).ToList(), clubs, RankingTable.Ranked(body, def).Where(r => r.Total > 0).ToList());
    }

    /// <summary>
    /// A ranking of clubs as the career has it: the file's seasons, then one for every edition
    /// played, the oldest dropped once there are more than it counts. With <paramref name="before"/>,
    /// only the editions before that one: the ranking as that edition began.
    /// </summary>
    (List<string> Columns, Dictionary<RankingRow, long?> Clubs, List<RankedRow> Ranked) LiveClubs(BodyStructure body, RankingDef def, int? before = null)
    {
        var editions = PlayedEditions(body);
        var key = $"{body.Id}/{def.Id}/{before}/{editions.Count}/{(editions.Count > 0 ? editions[^1] : 0)}/{LastResultDay()}";
        _liveClubs ??= [];
        if (_liveClubs.TryGetValue(key, out var kept)) return kept;

        var nations = ClubNations();
        var labels = def.Columns.Select(c => c.Label).ToList();
        // the file's rows, each with its club where the database has it; a club the file does not
        // list joins with nothing for the seasons before the career. A season is null where the
        // club did not play in the body's competitions at all, which is not the same as playing
        // and scoring nothing: only a club that played in one of the seasons counted is ranked.
        var byClub = new Dictionary<long, (RankingRow Row, List<double?> Values)>();
        var rows = new List<(long? Club, RankingRow Row, List<double?> Values)>();
        foreach (var row in def.Table)
        {
            var club = row.Name is { } n ? RankedClub(n, row.Code) : null;
            var values = def.Columns.Select((_, i) => i < row.Values.Count ? row.Values[i] : null).ToList();
            if (club is { } id && byClub.ContainsKey(id)) continue;
            var entry = (club, new RankingRow { Code = row.Code, Name = row.Name }, values);
            rows.Add(entry);
            if (club is { } c) byClub[c] = (entry.Item2, values);
        }
        var ids = body.Competitions.Where(c => c.Kind == "club").Select(c => c.Id).ToList();
        var played = editions.Where(e => before == null || e < before).ToList();
        foreach (var edition in played)
        {
            var season = def.Method == "caf_club" ? ClubRoundsReached(body, def, edition, null) : UefaClubSeason(body, def, edition);
            // everybody who entered played the season, whatever they scored
            foreach (var club in _conn.Rows<long>(
                         "SELECT DISTINCT club_id FROM career_cont_entry WHERE edition = @edition AND competition IN @ids", new { edition, ids }))
                season.TryAdd(club, 0);
            labels.Add(EditionLabel(body, edition));
            foreach (var (club, _) in season.Where(s => !byClub.ContainsKey(s.Key) && nations.ContainsKey(s.Key)))
            {
                var values = Enumerable.Repeat<double?>(null, labels.Count - 1).ToList();
                var row = new RankingRow { Code = nations[club], Name = ClubName(club) };
                rows.Add((club, row, values));
                byClub[club] = (row, values);
            }
            foreach (var (_, row, values) in rows)
                values.Add(null);
            foreach (var (club, points) in season)
                if (byClub.TryGetValue(club, out var r)) r.Values[^1] = Cut(points, def);
        }
        var keep = def.Seasons is { } s && s > 0 ? s : labels.Count;
        var drop = Math.Max(0, labels.Count - keep);
        foreach (var (_, row, values) in rows)
            row.Values = values.Skip(drop).ToList();
        var columns = labels.Skip(drop).ToList();
        // a club with no points of its own in the window — no season played, or seasons played
        // without scoring — is not ranked, floor or not
        var liveDef = LiveDef(def, columns, rows.Where(r => r.Row.Values.Any(v => v > 0)).Select(r => r.Row).ToList());
        var ranked = RankingTable.Ranked(liveDef, ClubFloor(body, def, before));
        var clubs = rows.ToDictionary(r => r.Row, r => r.Club, ReferenceEqualityComparer.Instance as IEqualityComparer<RankingRow>);
        return _liveClubs[key] = (columns, clubs, ranked);
    }

    Dictionary<string, (List<string>, Dictionary<RankingRow, long?>, List<RankedRow>)>? _liveClubs;

    /// <summary>The latest day a continental result was played: the cache's guard within an edition.</summary>
    string LastResultDay() =>
        _conn.ExecuteScalar<string?>("SELECT max(date) FROM career_cont_match WHERE home_goals IS NOT NULL") ?? "";

    /// <summary>
    /// UEFA's floor: a club's coefficient is never below a share of its association's, the
    /// association's as the career has it (over the same seasons).
    /// </summary>
    Func<string, double>? ClubFloor(BodyStructure body, RankingDef def, int? before)
    {
        if (def.Method != "uefa_club" || !def.Points.TryGetValue("association_floor", out var share)) return null;
        if (body.Rankings.FirstOrDefault(r => r.Method == "uefa_association") is not { } associations) return null;
        var leaveOut = before is { } b ? PlayedEditions(body).Count(e => e >= b) : 0;
        var (columns, rows) = LiveAssociation(body, associations, leaveOut);
        var totals = RankingTable.Ranked(LiveDef(associations, columns, rows))
            .ToDictionary(r => r.Row.Code, r => r.Total, StringComparer.OrdinalIgnoreCase);
        return code => totals.TryGetValue(code, out var t) ? Cut(t * share, def) : 0;
    }

    /// <summary>One edition of UEFA's club coefficient, club by club (see the top of this file).</summary>
    internal Dictionary<long, double> UefaClubSeason(BodyStructure body, RankingDef def, int edition)
    {
        var p = def.Points;
        var (win, draw) = (p.GetValueOrDefault("win", 2), p.GetValueOrDefault("draw", 1));
        var season = new Dictionary<long, double>();
        foreach (var competition in body.Competitions.Where(c => c.Kind == "club"))
        {
            var stages = competition.Stages;
            var phase = stages.FindIndex(s => s.Kind is "league_phase" or "groups");
            if (phase < 0) continue;
            // the league phase, then the last four rounds: never the knockout play-off between
            var counted = stages.Skip(Math.Max(phase + 1, stages.Count - 4)).Select(s => s.Id).Append(stages[phase].Id).ToList();
            var own = new Dictionary<long, double>();
            foreach (var m in _conn.Rows<(long Home, long Away, long Hg, long Ag)>("""
                         SELECT home_club_id, away_club_id, home_goals, away_goals
                         FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage IN @counted
                           AND home_goals IS NOT NULL
                         """, new { edition, competition = competition.Id, counted }))
            {
                // the whole match counts, extra time already in its score
                var (home, away) = (m.Hg, m.Ag);
                own[m.Home] = own.GetValueOrDefault(m.Home) + (home > away ? win : home == away ? draw : 0);
                own[m.Away] = own.GetValueOrDefault(m.Away) + (away > home ? win : home == away ? draw : 0);
            }
            foreach (var (club, bonus) in BonusPoints(body, edition, [competition.Id]))
                own[club] = own.GetValueOrDefault(club) + bonus;
            // a club in the league phase has at least the competition's minimum
            if (p.TryGetValue($"{competition.Id}_minimum", out var least))
                foreach (var club in StageClubs(edition, competition.Id, stages[phase].Id))
                    own[club] = Math.Max(own.GetValueOrDefault(club), least);
            // a club whose season ended in this competition's qualifying scores for the round it went out in
            foreach (var (club, stage) in OutInQualifying(edition, competition, phase))
                if (p.TryGetValue($"{competition.Id}_out_{RoundName(stage)}", out var outPoints))
                    own[club] = Math.Max(own.GetValueOrDefault(club), outPoints);
            foreach (var (club, points) in own)
                season[club] = season.GetValueOrDefault(club) + points;
        }
        return season;

        // "uecl-q2-mp" → "q2", "uecl-po-cp" → "po"
        string RoundName(string stage) => stage.Split('-').Skip(1).FirstOrDefault() ?? stage;
    }

    /// <summary>The clubs drawn into a stage of an edition.</summary>
    List<long> StageClubs(int edition, string competition, string stage) =>
        _conn.Rows<long>("""
            SELECT home_club_id FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage = @stage
            UNION SELECT away_club_id FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage = @stage
            """, new { edition, competition, stage }).ToList();

    /// <summary>
    /// The clubs knocked out in a competition's qualifying (the stages before its main one) that
    /// went no further in any competition of the edition, with the round they went out in.
    /// </summary>
    List<(long Club, string Stage)> OutInQualifying(int edition, CompetitionDef competition, int phase)
    {
        var qualifying = competition.Stages.Take(phase).Select(s => s.Id).ToList();
        if (qualifying.Count == 0) return [];
        var ties = _conn.Rows<(string Stage, long Home, long Away, long? Winner)>("""
            SELECT stage, home_club_id, away_club_id, winner_club_id FROM career_cont_match
            WHERE edition = @edition AND competition = @competition AND stage IN @qualifying AND winner_club_id IS NOT NULL
            """, new { edition, competition = competition.Id, qualifying });
        var later = _conn.Rows<(long Club, string Date)>("""
            SELECT home_club_id, max(date) FROM career_cont_match WHERE edition = @edition GROUP BY home_club_id
            UNION ALL SELECT away_club_id, max(date) FROM career_cont_match WHERE edition = @edition GROUP BY away_club_id
            """, new { edition }).GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.Max(x => x.Date));
        var lastHere = _conn.Rows<(long Club, string Date)>("""
            SELECT home_club_id, max(date) FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage IN @qualifying GROUP BY home_club_id
            UNION ALL SELECT away_club_id, max(date) FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage IN @qualifying GROUP BY away_club_id
            """, new { edition, competition = competition.Id, qualifying }).GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.Max(x => x.Date));
        var outs = new List<(long, string)>();
        foreach (var t in ties)
        {
            var loser = t.Winner == t.Home ? t.Away : t.Home;
            // its last match of the edition was this tie: it dropped into nothing further
            if (later.GetValueOrDefault(loser) is { } last && lastHere.GetValueOrDefault(loser) is { } here && string.CompareOrdinal(last, here) <= 0)
                outs.Add((loser, t.Stage));
        }
        return outs.DistinctBy(o => o.Item1).ToList();
    }

    /// <summary>
    /// A club a ranking names the way the body prints it ("Man City", "B. Dortmund", "Leverkusen"):
    /// by the database's name first (<see cref="NamedClub"/>), then by every word of the printed
    /// name starting a word of the club's own, in any order — the one club of the
    /// association that fits, or the one of its top league. A name that fits several clubs and
    /// none of them alone in the top league is not guessed at; the file should give the
    /// database's name for it.
    /// </summary>
    long? RankedClub(string name, string code)
    {
        if (NamedClub(name, code) is { } exact) return exact;
        var words = NameWords(name);
        if (words.Count == 0) return null;
        _clubWords ??= _conn.Rows<(long Id, string Name, string Code, long? League)>("""
                SELECT c.id, c.name, n.code, c.competition_id FROM club c JOIN nation n ON n.id = c.nation_id
                WHERE c.kind = 0 AND c.parent_club_id IS NULL AND n.code IS NOT NULL
                """)
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => (x.Id, NameWords(x.Name), x.League)).ToList(), StringComparer.OrdinalIgnoreCase);
        if (!_clubWords.TryGetValue(code, out var clubs)) return null;
        var fits = clubs.Where(c => Fits(words, c.Item2)).ToList();
        if (fits.Count == 1) return fits[0].Id;
        var top = TopLeagueOf(code)?.CompetitionId;
        var inTop = fits.Where(c => top != null && c.League == top).ToList();
        return inTop.Count == 1 ? inTop[0].Id : null;

        // every printed word starts a different word of the club's name
        static bool Fits(List<string> printed, List<string> own)
        {
            var used = new bool[own.Count];
            foreach (var w in printed)
            {
                var at = Enumerable.Range(0, own.Count).FirstOrDefault(i => !used[i] && own[i].StartsWith(w, StringComparison.Ordinal), -1);
                if (at < 0) return false;
                used[at] = true;
            }
            return true;
        }
    }

    Dictionary<string, List<(long Id, List<string>, long? League)>>? _clubWords;

    /// <summary>A name's words, lower case and without accents: "Raków Częstochowa" → "rakow", "czestochowa".</summary>
    static List<string> NameWords(string name)
    {
        var plain = new string(name.Normalize(System.Text.NormalizationForm.FormD)
            .Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray()).ToLowerInvariant();
        return System.Text.RegularExpressions.Regex.Split(plain, "[^a-z0-9]+").Where(w => w.Length > 0).ToList();
    }

    /// <summary>
    /// The clubs of a body ranked by its club coefficient as an edition began, best first, keyed
    /// by club: what a title holder's vacated place is handed out by. Empty for a body that keeps
    /// no club ranking the career can count.
    /// </summary>
    internal Dictionary<long, double> ClubCoefficientsBefore(BodyStructure body, int edition)
    {
        if (body.Rankings.FirstOrDefault(r => r.Of == "club" && LiveClubMethod(r.Method)) is not { } def) return [];
        var (_, clubs, ranked) = LiveClubs(body, def, edition);
        var totals = new Dictionary<long, double>();
        foreach (var r in ranked)
            if (clubs.GetValueOrDefault(r.Row) is { } club && !totals.ContainsKey(club))
                totals[club] = r.Total;
        return totals;
    }
}
