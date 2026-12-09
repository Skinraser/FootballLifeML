using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// FIFA's competitions for clubs: the Club World Cup and the Intercontinental Cup
// (data/structures/confederations/fifa, docs/continental-competitions.md).
//
// They are drawn and played like any confederation's cup. What differs is the field. A
// confederation's cup takes clubs from its associations' leagues; FIFA's take them from the
// confederations' own cups. That is why the field is not settled once, when the edition begins,
// but stage by stage, when each is drawn: the Intercontinental Cup's first round is in September,
// and the Libertadores winner it waits for in December has not been crowned by then.
//
//   a holder is the winner of another body's competition, the latest one decided by the time the
//   stage is drawn; with "years" it is the winners of that many editions, each club once;
//
//   with "window" it is FIFA's own count instead: the editions completed in the "years" calendar
//   years before this edition's (the 2029 Club World Cup: Champions Leagues 2024/25 – 2027/28,
//   Libertadores 2025 – 2028), whether or not a later one is decided by the draw;
//
//   a row's places go to the best clubs of the confederations it names, not in yet. With a club
//   ranking named in the entry rules ("fifa_cwc_club", the Club World Cup's), that is FIFA's
//   ranking: the confederation's top cup — the one its holders' places come from — over the same
//   window, from its main stage on, so many points a win and a draw and a bonus for each round
//   reached (UEFA: its club coefficient's numbers), the seasons before the career from the
//   ranking's table. Without one (the Intercontinental Cup), points in all of the confederation's
//   club competitions over the cycle. Short of results — a confederation whose club competitions
//   are not played (Oceania) — the champions of its associations, best association first, fill
//   the rest;
//
//   no country has more than the competition's cap of clubs (entry.cap), unless more are holders.
//
// A place nobody can fill is simply left: a knockout round with one side sends it straight on.

public sealed partial class CareerGame
{
    /// <summary>The places a FIFA competition hands out at this stage, filled when it is drawn.</summary>
    void FillWorldStage(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        var taken = _conn.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition",
            new { edition, competition = competition.Id }).ToHashSet();
        var nations = ClubNations();
        var perCountry = taken.Where(nations.ContainsKey).GroupBy(c => nations[c]).ToDictionary(g => g.Key, g => g.Count());
        var cap = competition.Entry.CountryCap;
        var rows = new List<object>();

        bool Add(long club, bool holder)
        {
            if (taken.Contains(club)) return false;
            var code = nations.GetValueOrDefault(club);
            if (!holder && cap is > 0 && code != null && perCountry.GetValueOrDefault(code) >= cap) return false;
            taken.Add(club);
            if (code != null) perCountry[code] = perCountry.GetValueOrDefault(code) + 1;
            rows.Add(new { edition, competition = competition.Id, stage = stage.Id, club });
            return true;
        }

        // the holders first, so the clubs that won something are in before anybody is picked by results
        var short0 = new List<string>();
        foreach (var holder in competition.Entry.Holders.Where(h => h.Stage == stage.Id))
        {
            var won = holder.Window
                ? WinnersWithin(holder, WindowEditions(holder.Of, competition, edition, Math.Max(1, holder.Years)))
                : WinnersOf(holder, Math.Max(1, holder.Years));
            var got = won.Count(club => Add(club, holder: true));
            // a place no new winner fills goes to the best of the winner's confederation (the
            // Club World Cup's), or is left (the Intercontinental Cup's single holder)
            if (holder.Adds)
                for (var n = got; n < Math.Max(1, holder.Years); n++)
                    if (ConfederationOf(holder.Of) is { } conf) short0.Add(conf);
        }

        var years = Cycle.YearsOf(competition);
        foreach (var row in competition.Entry.Rows.Where(r => r.Edition == null))
        foreach (var place in row.Places.Where(p => p.Stage == stage.Id))
        foreach (var member in row.Members)
            for (var n = 0; n < Math.Max(1, place.Count); n++)
                short0.Add(member);

        var ranking = body.Rankings.FirstOrDefault(r => r.Id == competition.Entry.Ranking && r.Method == "fifa_cwc_club");
        var best = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);
        foreach (var conf in short0)
        {
            if (!best.TryGetValue(conf, out var order))
                best[conf] = order = (ranking != null
                    ? ClubRanking(ranking, competition, edition, conf).Select(r => r.Club).Concat(BestOfConfederation(conf, edition, years, champions: true))
                    : BestOfConfederation(conf, edition, years)).Distinct().ToList();
            foreach (var club in order)
                if (Add(club, holder: false)) break;
        }

        Enter(rows);
    }

    /// <summary>
    /// The clubs that won a competition in its last <paramref name="editions"/> editions decided so
    /// far, latest first, each once.
    /// </summary>
    List<long> WinnersOf(HolderEntry holder, int editions)
    {
        var id = holder.Of.Contains('/') ? holder.Of[(holder.Of.IndexOf('/') + 1)..] : holder.Of;
        // only a winner is recorded; a runner-up place is left for the confederation to fill
        if (holder.Place != "winner") return [];
        return _conn.Rows<long>(
                "SELECT club_id FROM career_cont_won WHERE competition = @id ORDER BY edition DESC LIMIT @editions",
                new { id, editions })
            .Distinct().ToList();
    }

    /// <summary>The confederation a "body/competition" reference belongs to, by its body's file.</summary>
    string? ConfederationOf(string of)
    {
        var bodyId = of.Contains('/') ? of[..of.IndexOf('/')] : null;
        return Bodies().FirstOrDefault(b => b.Id == bodyId && b.Kind == "confederation")?.Confederation;
    }

    /// <summary>
    /// A confederation's clubs, best first: by points won in its own club competitions over the
    /// <paramref name="years"/> editions before this one (3 a win, 1 a draw), then its associations'
    /// champions, best association first. With <paramref name="champions"/>, only the champions:
    /// what is left after a club ranking (<see cref="ClubRanking"/>).
    /// </summary>
    IEnumerable<long> BestOfConfederation(string confederation, int edition, int years, bool champions = false)
    {
        var body = Bodies().FirstOrDefault(b => b.Kind == "confederation"
            && string.Equals(b.Confederation, confederation, StringComparison.OrdinalIgnoreCase));
        var nations = ClubNations();
        var members = AssociationsOfConfederation(confederation);

        if (body != null && !champions)
        {
            var ids = body.Competitions.Where(c => c.Kind == "club").Select(c => c.Id).ToList();
            var results = _conn.Rows<(long Home, long Away, long HomeGoals, long AwayGoals)>("""
                SELECT home_club_id, away_club_id, home_goals, away_goals FROM career_cont_match
                WHERE competition IN @ids AND edition >= @from AND edition < @edition AND home_goals IS NOT NULL
                """, new { ids, from = edition - years, edition });
            var points = new Dictionary<long, int>();
            foreach (var m in results)
            {
                var (h, a) = m.HomeGoals > m.AwayGoals ? (3, 0) : m.HomeGoals < m.AwayGoals ? (0, 3) : (1, 1);
                points[m.Home] = points.GetValueOrDefault(m.Home) + h;
                points[m.Away] = points.GetValueOrDefault(m.Away) + a;
            }
            var strengths = Strengths(points.Keys);
            // a guest of another confederation's league (Vaduz) is ranked with its own association
            foreach (var club in points.Where(p => p.Value > 0 && nations.TryGetValue(p.Key, out var code) && members.Contains(code))
                         .OrderByDescending(p => p.Value).ThenByDescending(p => strengths.GetValueOrDefault(p.Key)).Select(p => p.Key))
                yield return club;
        }

        // the champions, then the clubs below them, association by association
        var order = body != null ? LiveOrder(body, null) : [];
        var codes = order.Where(members.Contains).Concat(members.Where(m => !order.Contains(m, StringComparer.OrdinalIgnoreCase))).ToList();
        var tables = codes.Select(c => TopLeagueOf(c)).Where(l => l != null)
            .Select(l => FinalOrder(l!.CompetitionId, edition)).ToList();
        var depth = tables.Count == 0 ? 0 : tables.Max(t => t.Count);
        for (var i = 0; i < depth; i++)
            foreach (var table in tables.Where(t => i < t.Count))
                yield return table[i];
    }

    /// <summary>The FIFA codes of a confederation's associations.</summary>
    HashSet<string> AssociationsOfConfederation(string confederation)
    {
        var index = Array.FindIndex(Schemas.Confederations, c => string.Equals(c, confederation, StringComparison.OrdinalIgnoreCase));
        return _conn.Rows<string>("SELECT code FROM nation WHERE confederation = @index AND code IS NOT NULL", new { index })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The editions of another body's competition that count for this edition: those whose last day
    /// falls in the <paramref name="years"/> calendar years before this edition's first, oldest
    /// first. Empty when the competition is not known.
    /// </summary>
    internal List<int> WindowEditions(string of, CompetitionDef competition, int edition, int years)
    {
        if (SourceCompetition(of) is not { } source) return [];
        var year = EditionSpan(competition, edition)?.First.Year ?? edition;
        var editions = new List<int>();
        for (var e = year - years - 2; e <= year; e++)
            if (EditionSpan(source.Competition, e) is { } span && span.Last.Year >= year - years && span.Last.Year < year)
                editions.Add(e);
        return editions;
    }

    /// <summary>The winners of these editions of a competition, latest first, each club once.</summary>
    List<long> WinnersWithin(HolderEntry holder, List<int> editions)
    {
        if (holder.Place != "winner" || editions.Count == 0) return [];
        var id = holder.Of.Contains('/') ? holder.Of[(holder.Of.IndexOf('/') + 1)..] : holder.Of;
        return _conn.Rows<long>(
                "SELECT club_id FROM career_cont_won WHERE competition = @id AND edition IN @editions ORDER BY edition DESC",
                new { id, editions })
            .Distinct().ToList();
    }

    /// <summary>A "body/competition" reference, with the body it belongs to.</summary>
    (BodyStructure Body, CompetitionDef Competition)? SourceCompetition(string of)
    {
        if (!of.Contains('/')) return null;
        var bodyId = of[..of.IndexOf('/')];
        var id = of[(of.IndexOf('/') + 1)..];
        return Bodies().FirstOrDefault(b => b.Id == bodyId) is { } body && body.Competitions.FirstOrDefault(c => c.Id == id) is { } c
            ? (body, c) : null;
    }

    /// <summary>One club in FIFA's Club World Cup ranking: its points in each edition of the window, oldest first.</summary>
    internal sealed record CwcRanked(long Club, List<double> Editions)
    {
        public double Total => Editions.Sum();
    }

    /// <summary>
    /// FIFA's ranking of one confederation's clubs for an edition of the Club World Cup, best first.
    /// It counts the confederation's top cup — the competition its holders' places come from —
    /// over the holders' window. A season the career has played is counted from its matches
    /// (<see cref="CwcPoints"/>); one before the career, from the ranking's table, whose columns are
    /// written "body/competition edition" ("uefa/ucl 2024/25") and its rows by club name. Ties go to
    /// the better single season, then the better latest season, then the stronger club. A club with
    /// no points is not ranked: the champions fill what is left.
    /// </summary>
    internal List<CwcRanked> ClubRanking(RankingDef ranking, CompetitionDef competition, int edition, string confederation)
    {
        var nations = ClubNations();
        var members = AssociationsOfConfederation(confederation);
        var points = new Dictionary<long, Dictionary<int, double>>();
        var slot = 0;
        foreach (var holder in competition.Entry.Holders.Where(h => h.Window
                     && string.Equals(ConfederationOf(h.Of), confederation, StringComparison.OrdinalIgnoreCase)))
        {
            if (SourceCompetition(holder.Of) is not { } source) continue;
            foreach (var e in WindowEditions(holder.Of, competition, edition, Math.Max(1, holder.Years)))
            {
                var season = EditionPlayed(source.Competition.Id, e)
                    ? CwcPoints(ranking, source.Competition, e, confederation)
                    : SeededPoints(ranking, holder.Of, source.Competition, e);
                foreach (var (club, p) in season)
                {
                    if (!points.TryGetValue(club, out var by)) points[club] = by = [];
                    by[slot] = by.GetValueOrDefault(slot) + p;
                }
                slot++;
            }
        }
        var ranked = points
            .Where(p => nations.TryGetValue(p.Key, out var code) && members.Contains(code))
            .Select(p => new CwcRanked(p.Key, Enumerable.Range(0, slot).Select(i => p.Value.GetValueOrDefault(i)).ToList()))
            .Where(r => r.Total > 0)
            .ToList();
        var strengths = Strengths(ranked.Select(r => r.Club));
        return ranked
            .OrderByDescending(r => r.Total)
            .ThenByDescending(r => r.Editions.Max())
            .ThenByDescending(r => r.Editions.Count > 0 ? r.Editions[^1] : 0)
            .ThenByDescending(r => strengths.GetValueOrDefault(r.Club))
            .ToList();
    }

    /// <summary>Whether the career has played a match of this edition.</summary>
    bool EditionPlayed(string competition, int edition) =>
        _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = @competition AND edition = @edition AND home_goals IS NOT NULL",
            new { competition, edition }) > 0;

    /// <summary>A season from before the career, as the ranking's table has it: its column for this edition, by club name.</summary>
    Dictionary<long, double> SeededPoints(RankingDef ranking, string of, CompetitionDef cup, int edition)
    {
        var label = $"{of} {EditionLabel(cup, edition)}";
        var column = ranking.Columns.FindIndex(c => string.Equals(c.Label, label, StringComparison.OrdinalIgnoreCase));
        var points = new Dictionary<long, double>();
        if (column < 0) return points;
        foreach (var row in ranking.Table)
            if (column < row.Values.Count && row.Values[column] is { } v && v > 0 && row.Name != null
                && NamedClub(row.Name, row.Code) is { } club)
                points[club] = points.GetValueOrDefault(club) + v;
        return points;
    }

    /// <summary>
    /// What each club earned in one edition of a confederation's top cup, as FIFA counts it for the
    /// Club World Cup. Only the main stage on counts (the group or league stage; all of a cup played
    /// as a knockout throughout): <c>win</c> and <c>draw</c> points a match, the result after extra
    /// time, a shoot-out a draw; <c>main</c> for playing the main stage; then for each round reached
    /// after it, <c>round_of_16</c> for the fourth round from the end, <c>early</c> for any before
    /// it (the knockout play-offs), <c>stage</c> for the quarter-finals, semi-finals and final. Each
    /// number is looked up first with the confederation's prefix ("uefa_win"). Rounds played per
    /// region (the AFC's east and west) are one round.
    /// </summary>
    internal Dictionary<long, double> CwcPoints(RankingDef ranking, CompetitionDef cup, int edition, string confederation)
    {
        var prefix = confederation.ToLowerInvariant() + "_";
        double P(string key, double fallback) =>
            ranking.Points.TryGetValue(prefix + key, out var own) ? own : ranking.Points.GetValueOrDefault(key, fallback);
        var stage = P("stage", 3);
        var (win, draw, main, r16, early) = (P("win", 3), P("draw", 1), P("main", 0), P("round_of_16", stage), P("early", stage));

        static string Round(StageDef s) =>
            s.Region is { Length: > 0 } r && s.Id.EndsWith("-" + r, StringComparison.OrdinalIgnoreCase) ? s.Id[..^(r.Length + 1)] : s.Id;
        var stages = cup.Stages;
        var first = Math.Max(0, stages.FindIndex(s => s.Kind is "groups" or "league_phase" or "column_league"));
        var mainRound = Round(stages[first]);
        var roundOf = stages.Skip(first).ToDictionary(s => s.Id, Round, StringComparer.OrdinalIgnoreCase);
        var later = stages.Skip(first).Select(Round).Distinct().Where(r => r != mainRound).ToList();

        var points = new Dictionary<long, double>();
        var reached = new Dictionary<long, HashSet<string>>();
        var matches = _conn.Rows<(string Stage, long Home, long Away, long? Hg, long? Ag, long? Eh, long? Ea)>("""
            SELECT stage, home_club_id, away_club_id, home_goals, away_goals, extra_home_goals, extra_away_goals
            FROM career_cont_match WHERE competition = @competition AND edition = @edition
            """, new { competition = cup.Id, edition });
        foreach (var m in matches)
        {
            if (!roundOf.TryGetValue(m.Stage, out var round)) continue;
            foreach (var club in new[] { m.Home, m.Away })
            {
                if (!reached.TryGetValue(club, out var set)) reached[club] = set = [];
                set.Add(round);
            }
            if (m.Hg is not { } hg || m.Ag is not { } ag) continue;
            var home = hg + (m.Eh ?? 0);
            var away = ag + (m.Ea ?? 0);
            points[m.Home] = points.GetValueOrDefault(m.Home) + (home > away ? win : home == away ? draw : 0);
            points[m.Away] = points.GetValueOrDefault(m.Away) + (away > home ? win : home == away ? draw : 0);
        }
        foreach (var (club, rounds) in reached)
        {
            var bonus = rounds.Contains(mainRound) ? main : 0;
            foreach (var round in rounds.Where(r => r != mainRound))
            {
                var fromEnd = later.Count - 1 - later.IndexOf(round);
                bonus += fromEnd == 3 ? r16 : fromEnd > 3 ? early : stage;
            }
            points[club] = points.GetValueOrDefault(club) + bonus;
        }
        return points;
    }
}
