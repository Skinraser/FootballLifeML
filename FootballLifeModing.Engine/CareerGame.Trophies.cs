using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// The manager's honours: every competition he has taken a side into, how far he got in each
// season of it, and the trophies among them. Nothing is kept for this on its own — it is read
// from what the career already writes down: the season rows of your league (career_season),
// every cup tie (career_cup_tie), every continental and national-team match (career_cont_match)
// and their winners — and only the part of each that falls inside one of your spells
// (career_job), so a club's cup run before you came, or after you left, is not yours.
public sealed partial class CareerGame
{
    const int WinnersRank = 10_000;

    /// <summary>Your trophies, newest first, and your best in every competition you have been in.</summary>
    public TrophiesView Trophies()
    {
        Require();
        var spells = _conn.Rows<(long Club, string Started, string? Ended, string Kind)>(
            "SELECT club_id, started, ended, kind FROM career_job ORDER BY started").ToList();
        var entries = new List<(string Competition, string Kind, HonourEntry Entry, string Date, string Confederation, string Area)>();
        // a country's confederation, from the nation the database keeps for it
        var confOfGame = _conn.Rows<(long GameId, long Confederation)>("SELECT game_id, confederation FROM nation WHERE game_id IS NOT NULL")
            .GroupBy(n => n.GameId).ToDictionary(g => g.Key, g => ConfederationName(g.First().Confederation));

        // ---- the league: the seasons the career wrote up for you ----
        var moves = _conn.Rows<(long Season, long Club, long Up)>("SELECT season, club_id, up FROM career_division_move")
            .ToDictionary(m => (m.Season, m.Club), m => m.Up != 0);
        // a season you left part-way is yours too, as far as it went: it is where the grid shows the
        // club you left, beside the one you went to
        foreach (var s in _conn.Rows<(long Season, long Club, long Competition, string League, long Position, string? Closed, string? Left, string? Nation, long? Conf)>("""
                     SELECT s.season, s.club_id, s.competition_id, co.name, s.position, s.closed_on, s.left_on, n.name, n.confederation
                     FROM career_season s JOIN competition co ON co.id = s.competition_id LEFT JOIN nation n ON n.id = co.nation_id
                     """))
        {
            var day = s.Left ?? s.Closed ?? "";
            if (s.Left != null)
            {
                entries.Add((s.League, "league", new HonourEntry(LeagueSeasonLabel(s.Competition, (int)s.Season), ClubName(s.Club), s.Club,
                    $"{Ordinal((int)s.Position)} when you left", 500 - (int)s.Position, false, false, null, $"league:{s.Competition}:{s.Season}",
                    SpellStart(spells, s.Club, day)), day, ConfederationName(s.Conf ?? 0), s.Nation ?? "Other"));
                continue;
            }
            var clubs = _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_league_final WHERE season = @Season AND competition_id = @Competition", new { s.Season, s.Competition });
            var note = moves.TryGetValue((s.Season, s.Club), out var up) ? up ? "Promoted" : "Relegated" : null;
            var won = s.Position == 1;
            entries.Add((s.League, "league", new HonourEntry(LeagueSeasonLabel(s.Competition, (int)s.Season), ClubName(s.Club), s.Club,
                won ? "Champions" : clubs > 0 ? $"{Ordinal((int)s.Position)} of {clubs}" : Ordinal((int)s.Position),
                won ? WinnersRank : 1000 - (int)s.Position, won, false, note, $"league:{s.Competition}:{s.Season}",
                SpellStart(spells, s.Club, day)), day, ConfederationName(s.Conf ?? 0), s.Nation ?? "Other"));
        }

        // ---- the cups: the furthest round reached in each season of each, inside a spell ----
        var cupWhere = AllCups().GroupBy(w => w.Cup.Id).ToDictionary(g => g.Key, g => g.First());
        var cups = cupWhere.ToDictionary(c => c.Key, c => c.Value.Cup);
        foreach (var spell in spells)
        {
            var ties = _conn.Rows<(long Season, string Cup, string Round, long RoundNo, string Date, long? Winner, long Home, long? Away)>("""
                SELECT season, cup, round, round_no, date, winner_club_id, home_club_id, away_club_id FROM career_cup_tie
                WHERE (home_club_id = @Club OR away_club_id = @Club) AND date >= @Started AND (@Ended IS NULL OR date <= @Ended)
                """, new { spell.Club, spell.Started, spell.Ended });
            foreach (var run in ties.GroupBy(t => (t.Season, t.Cup)))
            {
                if (!cups.TryGetValue(run.Key.Cup, out var cup)) continue;
                var last = run.MaxBy(t => t.RoundNo);
                var index = cup.Rounds.FindIndex(r => r.Id == last.Round);
                var final = index >= 0 && index == cup.Rounds.Count - 1;
                var won = final && last.Winner == spell.Club;
                // out once a later round has been drawn without you; through a round (a bye, or a
                // tie won) with the next not drawn yet, you are in the next one
                var later = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_tie WHERE season = @Season AND cup = @Cup AND round_no > @RoundNo",
                    new { run.Key.Season, run.Key.Cup, last.RoundNo }) > 0;
                var through = !final && last.Winner == spell.Club && !later && index + 1 < cup.Rounds.Count;
                var live = last.Winner == null || through;
                var reached = through ? index + 1 : index;
                var name = reached >= 0 ? cup.Rounds[reached].Name : last.Round;
                var result = won ? "Winners" : final && !live ? "Runners-up" : live ? $"In the {LowerFirst(name)}" : name;
                entries.Add((cup.Name, "cup", new HonourEntry(SpanLabel("career_cup_tie", "season", "cup", run.Key.Season, run.Key.Cup),
                    ClubName(spell.Club), spell.Club, result, won ? WinnersRank : (reached + 1) * 10 + (final ? 5 : 0), won, live, null,
                    $"cup:{run.Key.Cup}:{run.Key.Season}", spell.Started), last.Date,
                    confOfGame.GetValueOrDefault(cupWhere[run.Key.Cup].Country.Country, ""), cupWhere[run.Key.Cup].Country.Name));
            }
        }

        // ---- the continental competitions and the national teams' tournaments ----
        var defs = Bodies().SelectMany(b => b.Competitions.Where(c => c.Stages.Count > 0).Select(c => (Body: b, Def: c))).ToList();
        foreach (var spell in spells)
        {
            var matches = _conn.Rows<(long Edition, string Competition, string Stage, string Date, long? HomeGoals, long? Winner)>("""
                SELECT edition, competition, stage, date, home_goals, winner_club_id FROM career_cont_match
                WHERE (home_club_id = @Club OR away_club_id = @Club) AND date >= @Started AND (@Ended IS NULL OR date <= @Ended)
                """, new { spell.Club, spell.Started, spell.Ended });
            foreach (var run in matches.GroupBy(m => (m.Edition, m.Competition)))
            {
                // a competition id is shared between confederations ("wcq"): the one meant is the one
                // whose stages these are
                var stages = run.Select(m => m.Stage).Distinct().ToList();
                var match = defs.Where(d => d.Def.Id == run.Key.Competition && stages.All(s => d.Def.Stages.Any(x => x.Id == s))).ToList();
                if (match.Count == 0) continue;
                var (body, def) = match[0];
                var shared = defs.Count(d => d.Def.Id == def.Id) > 1;
                var last = run.Select(m => (m, i: def.Stages.FindIndex(s => s.Id == m.Stage))).MaxBy(x => x.i);
                var index = last.i;
                var final = index == def.Stages.Count - 1;
                var won = _conn.ExecuteScalar<long>(
                    "SELECT count(*) FROM career_cont_won WHERE edition = @Edition AND competition = @Competition AND club_id = @Club",
                    new { run.Key.Edition, run.Key.Competition, spell.Club }) > 0 && final;
                var done = _conn.ExecuteScalar<long>(
                    "SELECT count(*) FROM career_cont_won WHERE edition = @Edition AND competition = @Competition",
                    new { run.Key.Edition, run.Key.Competition }) > 0;
                // still in it: the edition has no winner yet and your last stage has a match to come
                // or one you have not lost
                // out once a later stage has matches without you in them
                var laterStages = def.Stages.Skip(index + 1).Select(x => x.Id).ToList();
                var later = laterStages.Count > 0 && _conn.ExecuteScalar<long>(
                    "SELECT count(*) FROM career_cont_match WHERE edition = @Edition AND competition = @Competition AND stage IN @laterStages",
                    new { run.Key.Edition, run.Key.Competition, laterStages }) > 0;
                var live = !done && !later
                           && run.Where(m => m.Stage == last.m.Stage).All(m => m.HomeGoals == null || m.Winner == null || m.Winner == spell.Club);
                var name = def.Stages[index].Name;
                var result = won ? "Winners" : final && !live ? "Runners-up" : live ? $"In the {LowerFirst(name)}" : name;
                var kind = def.Kind == "national_team" ? "international" : "continental";
                entries.Add((shared ? $"{def.Name} ({body.Name})" : def.Name, kind,
                    new HonourEntry(SpanLabel("career_cont_match", "edition", "competition", run.Key.Edition, run.Key.Competition),
                        ClubName(spell.Club), spell.Club, result, won ? WinnersRank : (index + 1) * 10 + (final ? 5 : 0), won, live, null,
                        $"cont:{run.Key.Competition}:{run.Key.Edition}:{body.Id}", spell.Started),
                    run.Max(m => m.Date), body.Kind == "world" ? "FIFA" : body.Confederation ?? body.Name,
                    kind == "international" ? "National" : body.Kind == "world" ? "Clubs" : "Continental"));
            }
        }

        var trophies = entries.Where(e => e.Entry.Won)
            .OrderByDescending(e => e.Date)
            .Select(e => new TrophyView(e.Competition, e.Kind, e.Entry.Season, e.Entry.Club, e.Entry.ClubId, e.Date))
            .ToList();
        string[] order = ["league", "cup", "continental", "international"];
        var competitions = entries.GroupBy(e => (e.Competition, e.Kind))
            .Select(g =>
            {
                var seasons = g.OrderByDescending(e => e.Date).Select(e => e.Entry).ToList();
                var best = seasons.MaxBy(e => e.Rank)!;
                var first = g.First();
                return new HonourRow(g.Key.Competition, g.Key.Kind, best.Result, best.Won, seasons.Count(e => e.Won), seasons.Count, seasons,
                    first.Confederation, first.Area);
            })
            .OrderBy(r => Array.IndexOf(order, r.Kind))
            .ThenByDescending(r => r.Titles)
            .ThenByDescending(r => r.Seasons.Max(e => e.Rank))
            .ToList();
        return new TrophiesView(trophies, competitions, WorldTrophies());
    }

    /// <summary>
    /// Every trophy there is to win: each country's leagues and cups, under its confederation, and
    /// each confederation's and FIFA's own competitions. Named exactly as the honours above name
    /// them, so the screen can tell which you have. Oceania is left out, as it is everywhere else.
    /// </summary>
    List<WorldTrophyView> WorldTrophies()
    {
        var confederationOf = _conn.Rows<(long GameId, long Confederation)>("SELECT game_id, confederation FROM nation WHERE game_id IS NOT NULL")
            .GroupBy(n => n.GameId).ToDictionary(g => g.Key, g => g.First().Confederation);
        string Conf(int country) =>
            confederationOf.TryGetValue(country, out var i) && i > 0 && i < Schemas.Confederations.Length ? Schemas.Confederations[i] : "";
        var list = new List<WorldTrophyView>();
        foreach (var l in WorldLeagues())
            list.Add(new WorldTrophyView(l.Name, "league", Conf(l.CountryCode), l.Country.Name, l.League.Level));
        // the cups a country plays for — not a league's play-off, which decides a place, not a trophy
        var countries = WorldLeagues().Select(l => l.Country).Concat(LeaguelessCountries()).DistinctBy(c => c.Country);
        foreach (var c in countries)
        foreach (var cup in c.Cups.Where(cup => cup.Kind == CupKinds.Knockout && cup.Rounds.Count > 0))
            list.Add(new WorldTrophyView(cup.Name, "cup", Conf(c.Country), c.Name, 100));
        foreach (var w in SuperCups())
            list.Add(new WorldTrophyView(w.Cup.Name, "cup", Conf(w.Country.Country), w.Country.Name, 101));
        var defs = Bodies().SelectMany(b => b.Competitions.Where(c => c.Stages.Count > 0).Select(c => (Body: b, Def: c))).ToList();
        foreach (var (body, def) in defs)
        {
            // a qualifying competition only sends its teams on to the tournament: it has no trophy.
            // It is told by its name — by its stages it looks like a Leagues Cup, whose final also
            // sends its winners on, and a Champions League, which drops its losers into another cup
            if (def.Name.Contains("qualif", StringComparison.OrdinalIgnoreCase)
                || def.Name.Contains("play-off", StringComparison.OrdinalIgnoreCase)) continue;
            var shared = defs.Count(d => d.Def.Id == def.Id) > 1;
            list.Add(new WorldTrophyView(shared ? $"{def.Name} ({body.Name})" : def.Name,
                def.Kind == "national_team" ? "international" : "continental",
                body.Kind == "world" ? "FIFA" : body.Confederation ?? body.Name, null, def.Kind == "national_team" ? 1 : 0));
        }
        return list.Where(t => t.Confederation != "OFC")
            .DistinctBy(t => (t.Competition, t.Kind, t.Country)).ToList();
    }

    /// <summary>The day the spell at a club that covers a day began: the latest one there begun by then.</summary>
    static string SpellStart(IEnumerable<(long Club, string Started, string? Ended, string Kind)> spells, long club, string day) =>
        spells.Where(j => j.Club == club && (day == "" || string.CompareOrdinal(j.Started, day) <= 0))
            .Select(j => j.Started).DefaultIfEmpty("").Max()!;

    /// <summary>
    /// A season or an edition as its matches span it: "2026" for one played inside a year,
    /// "2026/27" for one that crosses the new year.
    /// </summary>
    string SpanLabel(string table, string seasonColumn, string idColumn, long season, string id)
    {
        var span = _conn.Rows<(string? From, string? To)>(
            $"SELECT min(date), max(date) FROM {table} WHERE {seasonColumn} = @season AND {idColumn} = @id", new { season, id }).First();
        if (span.From is not { Length: >= 4 } from || span.To is not { Length: >= 4 } to) return season.ToString(CultureInfo.InvariantCulture);
        return from[..4] == to[..4] ? from[..4] : $"{from[..4]}/{to[2..4]}";
    }
}

/// <summary>One trophy: what, when, and with whom.</summary>
/// <param name="Kind">league, cup, continental or international.</param>
/// <param name="Date">The day it was won, as near as the career knows it.</param>
public sealed record TrophyView(string Competition, string Kind, string Season, string Club, long ClubId, string Date);

/// <summary>One season of one competition under you.</summary>
/// <param name="Result">"Champions", "3rd of 16", "Winners", "Runners-up", "Semi-final", "In the quarter-final".</param>
/// <param name="Rank">How good a result it was against the others in the same competition: higher is better.</param>
/// <param name="Live">Still being played.</param>
/// <param name="Note">Promoted or relegated, for a league season.</param>
/// <param name="Ref">What <see cref="CareerGame.SeasonDetail"/> is asked with: "league:id:season", "cup:id:season", "cont:id:edition:body".</param>
/// <param name="Since">The day the spell it was played in began: what tells two clubs of one year apart, in order.</param>
public sealed record HonourEntry(string Season, string Club, long ClubId, string Result, int Rank, bool Won, bool Live, string? Note,
                                 string Ref = "", string Since = "");

/// <summary>A competition you have been in: your best in it, how often you won it, and every season.</summary>
/// <param name="Confederation">"UEFA", "CONMEBOL", … "FIFA"; empty where the database does not say.</param>
/// <param name="Area">The country for its league and cups; "Continental" or "National" for a confederation's own, "Clubs" or "National" for FIFA's.</param>
public sealed record HonourRow(string Competition, string Kind, string Best, bool Won, int Titles, int Entered,
                               IReadOnlyList<HonourEntry> Seasons, string Confederation = "", string Area = "");

/// <param name="World">Every trophy there is to win, for the cabinet's empty shelves.</param>
public sealed record TrophiesView(IReadOnlyList<TrophyView> Trophies, IReadOnlyList<HonourRow> Competitions,
                                  IReadOnlyList<WorldTrophyView> World);

/// <summary>A trophy there is to win, and where it belongs.</summary>
/// <param name="Confederation">"UEFA", "CONMEBOL", … or "FIFA"; empty where the database does not say.</param>
/// <param name="Country">The country it is played in; null for a confederation's or FIFA's own.</param>
/// <param name="Order">Within a country: a league's level, then its cups.</param>
public sealed record WorldTrophyView(string Competition, string Kind, string Confederation, string? Country, int Order);
