using System.Globalization;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <summary>
/// What is being played in the world on the career's day: every league, cup and continental
/// competition the structure files describe, with the round each one is on. The files hold one
/// edition's dates, so they are moved on by whole years to the career's season.
/// </summary>
static class WorldCalendarEndpoints
{
    public static void MapWorldCalendar(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/career/world");

        // the whole world's calendar runs to a third of a megabyte and changes only when the career
        // does, so it is kept until then (World.Cached), as the overview and the rankings are
        g.MapGet("", (World w, string? date, string? state, string? scope, string? kind, string? text) =>
            w.Cached($"world|{date}|{state}|{scope}|{kind}|{text}", () => w.Read(db =>
            {
                var on = Parse(date) ?? CareerDate(db);
                var badges = Badges(w, db);
                var rows = Competitions(w, on, Game(w, db).WorldBegan(), Game(w, db).CupRoundDays())
                    .Select(c => Row(c, on, badges))
                    .Where(r => state is null or "" || r.State == state)
                    .Where(r => scope is null or "" || string.Equals(r.ScopeId, scope, StringComparison.OrdinalIgnoreCase))
                    .Where(r => kind is null or "" || r.Kind == kind)
                    .Where(r => text is null or "" || r.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                                                   || r.Scope.Contains(text, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(r => r.State switch { "underway" => 0, "upcoming" => 1, _ => 2 })
                    .ThenBy(r => r.Scope, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r.Level ?? 99)
                    .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                return new WorldCalendarView(Iso(on), rows.Count(r => r.State == "underway"), rows,
                    rows.Select(r => new ScopeCount(r.ScopeId, r.Scope, 0)).DistinctBy(s => s.Id)
                        .Select(s => s with { Underway = rows.Count(r => r.ScopeId == s.Id && r.State == "underway") })
                        .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList());
            })));

        // a league's table and its fixtures, as the career has played them
        // competitionId names one group of a division played in groups, whose phases are read as
        // one league (CareerGame.LeaguePhases); without it the league the id names is read
        g.MapGet("/table", (World w, string id, string? phase, int? season, bool? regularOnly, long? competitionId) => w.Read(db =>
        {
            var game = Game(w, db);
            // a league opens on the season it is playing, which need not be the career's
            season ??= game.WorldSeasonNow(id);
            // the places come with every table: a group's own are marked with its name, so the
            // screen shows the ones of the table it has open
            if (competitionId is { } only)
                return new WorldTableView(game.WorldLeagueOf(id, season),
                    game.Table(only, regularOnly ?? false, phase, season), game.TablePlaces(id, season));
            // the places that lead into Europe, Asia or Africa, so the table can colour them in.
            // A season already played keeps them too — promotion and relegation are the league's
            // own rules, and where it led in Europe is read from the clubs that really went.
            // a tournament played in zones is shown as its zones' tables, the way it is decided
            // and each table is marked with what it decides: a tournament its knockout, the season
            // the continental places and relegation once it has been decided (CareerGame.TableMarks)
            var marks = game.TableMarks(id, phase, season);
            if (phase != null && !(regularOnly ?? false) && game.WorldZoneTables(id, phase, season) is { } zones)
                return new WorldTableView(game.WorldLeagueOf(id, season), zones, marks);
            return new WorldTableView(game.WorldLeagueOf(id, season), game.WorldTable(id, phase, season, regularOnly ?? false), marks);
        }));

        // how a season ended for a league: champions, who went up and down, who is in Europe
        // one country's whole season: its divisions top to bottom, and what became of each of
        // them. Promotion and relegation are a country's business rather than a division's — a
        // club going down out of one is the club coming up into the next (CareerGame.CountrySeason)
        g.MapGet("/country", (World w, string scope, int? season) => w.Read(db =>
        {
            var country = new StructureStore(w.PlayingDir).LoadAllShared().Select(f => f.Structure)
                .FirstOrDefault(s => string.Equals(WorldCalendar.Slug(s.Name), scope, StringComparison.OrdinalIgnoreCase));
            return country == null
                ? new CareerGame.CountrySeasonView(0, "", null, 0, [], [])
                : Game(w, db).CountrySeason(country.Country, season);
        }));

        g.MapGet("/outcome", (World w, string id, int? season) => w.Read(db =>
        {
            var game = Game(w, db);
            season ??= game.WorldSeasonNow(id);
            return game.WorldLeagueOf(id, season) is { } league
                ? game.SeasonOutcome(league.CompetitionId, season)
                : new CareerGame.SeasonOutcomeView(false, []);
        }));

        // the parts of a league's season that have a table of their own
        g.MapGet("/phases", (World w, string id, int? season) => w.Read(db =>
        {
            var game = Game(w, db);
            season ??= game.WorldSeasonNow(id);
            return game.WorldLeagueOf(id, season) is { } league ? game.LeaguePhases(league.CompetitionId, season) : [];
        }));

        // what a division played in groups is called as a whole: "Moldovan Liga 1", not its groups
        g.MapGet("/family", (World w, string id) => w.Read(db =>
        {
            var game = Game(w, db);
            // an object rather than a bare string: a bare one goes back as text/plain, which the
            // UI's client cannot read, and the whole screen falls over on it
            return new { name = game.WorldLeagueOf(id) is { } league ? game.LeagueFamilyName(league.CompetitionId) : "" };
        }));

        // the confederations' rankings of their associations, as the career has them now
        // with a nation: only the ranking it is in, and only its row (a country's own screen);
        // with a body: only that confederation's (a continental competition's screen)
        // with a ranking and back: that one ranking as it stood that many seasons ago
        g.MapGet("/rankings", (World w, long? nation, string? body, string? ranking, int? back) =>
            w.Cached($"rankings|{nation}|{body}|{ranking}|{back}", () => w.Read(db =>
                Game(w, db).NationRankings(nation, string.IsNullOrEmpty(body) ? null : body,
                    string.IsNullOrEmpty(ranking) ? null : ranking, back ?? 0))));
        // the confederations' rankings of their clubs: UEFA's and CAF's as the career has them, the rest as published
        g.MapGet("/club-rankings", (World w, string? body, string? ranking, int? back) =>
            w.Cached($"club-rankings|{body}|{ranking}|{back}", () => w.Read(db =>
                Game(w, db).ClubRankings(string.IsNullOrEmpty(body) ? null : body, string.IsNullOrEmpty(ranking) ? null : ranking, back ?? 0))));

        // FIFA's ranking of the countries, every one, as the career's internationals have moved it;
        // with a season, as it stood when that season ended
        g.MapGet("/fifa-ranking", (World w, string? confederation, int? season) =>
            w.Read(db => Game(w, db).FifaRanking(string.IsNullOrEmpty(confederation) ? null : confederation, season: season)));
        g.MapGet("/fifa-ranking/seasons", (World w) => w.Read(db => Game(w, db).FifaSeasons()));

        g.MapGet("/fixtures", (World w, string id, int? round, int? season) => w.Read(db =>
        {
            var game = Game(w, db);
            season ??= game.WorldSeasonNow(id);
            var league = game.WorldLeagueOf(id, season);
            return new WorldFixturesView(league, game.WorldFixtures(id, round, season));
        }));

        // a continental competition's season: its stages, their tables and their ties
        g.MapGet("/continental", (World w, string id, int? season) => w.Read(db => Game(w, db).Continental(id, season)));

        // a cup's season: its rounds, their ties and who went through
        g.MapGet("/cup", (World w, string id, int? season) => w.Read(db => Game(w, db).Cup(id, season)));

        // one competition's whole season, round by round (the id carries a slash for a body's, so it's a query)
        // what the world screen's lists are made of: a line a league, with the clubs it has, who
        // leads it today and how much of it your scouting knows, and the world's clubs in order
        g.MapGet("/overview", (World w, int? top) => w.Cached($"overview|{top}", () => w.Read(db =>
        {
            var game = Game(w, db);
            var on = CareerDate(db);
            var badges = Badges(w, db);
            var facts = game.Overview(top ?? 8);
            var byCompetition = facts.Leagues.ToDictionary(l => l.CompetitionId);
            var mine = new CareerGame(db).Info().CompetitionId;
            var rows = Competitions(w, on, game.WorldBegan()).Where(c => c.Kind == WorldCalendar.League)
                .Select(c => Row(c, on, badges))
                .Where(r => r.CompetitionId is { } id && byCompetition.ContainsKey(id))
                .Select(r =>
                {
                    var f = byCompetition[r.CompetitionId!.Value];
                    return new WorldLeagueRow(r.Id, r.Name, r.Scope, r.ScopeId, r.NationId, r.CompetitionId.Value,
                        r.Level ?? 1, f.Clubs, f.LeaderId, f.Leader, f.Scouted, r.CompetitionId == mine,
                        r.BadgeKind, r.BadgeId, r.State, r.Stage, f.LeaderPoints, f.Round, f.Rounds, f.Strength);
                })
                .OrderBy(r => r.Country, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Tier)
                .ToList();
            return new WorldOverviewView(rows, facts.Ranking, facts.You);
        })));

        g.MapGet("/competition", (World w, string id, string? date) =>
            w.Read(db =>
            {
                var on = Parse(date) ?? CareerDate(db);
                var c = Competitions(w, on, Game(w, db).WorldBegan(), Game(w, db).CupRoundDays()).FirstOrDefault(c => c.Id == id)
                        ?? throw new ArgumentException($"there's no competition \"{id}\" in the structure files");
                return new WorldCompetitionView(Row(c, on, Badges(w, db)),
                    c.Stages.Select(s => new StageRow(s.Id, s.Name, Iso(s.From), s.To == s.From ? null : Iso(s.To),
                        s.To < on ? "finished" : s.From > on ? "upcoming" : "underway")).ToList());
            }));
    }

    /// <summary>
    /// Every competition, with its dates moved on to the season the career is in. An edition that
    /// had begun before the world did (<paramref name="began"/>) is never played — the July-to-June
    /// countries' 2025/26 and the confederations' cups of then keep their real results
    /// (docs/league-structures.md, "The world begins on 1 January") — so the next one is shown
    /// instead, as the career will play it, rather than one "under way" with nothing in it.
    /// </summary>
    static List<CalendarCompetition> Competitions(World w, DateOnly on, DateOnly? began,
                                                  IReadOnlyDictionary<string, string>? cupDays = null)
    {
        var countries = new StructureStore(w.PlayingDir).LoadAllShared().Select(f => f.Structure).ToList();
        var bodies = new BodyStore(Path.Combine(w.PlayingDir, "confederations")).LoadAllShared().Select(f => f.Structure).ToList();
        // the career's season a date belongs to
        var season = on.Month >= 7 ? on.Year : on.Year - 1;
        // Each file is moved by its own years. The files do not all describe the same year —
        // England's season starts in July 2026, Argentina's in January 2027, and both are the
        // football of the same moment — so one shift for the lot, read off whichever file came
        // first, placed every calendar-year country a year late (CareerGame.WorldSeason, ShiftFor).
        var all = countries
            .SelectMany(country =>
            {
                var shift = season - (WorldCalendar.BaseSeason(country) ?? season);
                // a country's season is played whole or not at all: a July-to-June one already
                // going on the day the world began is not joined, cups and play-offs included.
                // A calendar-year country's is always played, from the world's first day or on
                // the way in for a career begun in July (CareerGame.ShiftFor)
                if (!WorldCalendar.CalendarYear(country) && began is { } first
                    && DateOnly.TryParse(country.Season.Starts, CultureInfo.InvariantCulture, out var starts)
                    && WorldCalendar.AddYears(starts, shift) < first)
                    shift++;
                return WorldCalendar.Of(country).Select(c => Edition(c, shift, on));
            })
            .Concat(bodies.SelectMany(body => WorldCalendar.Of(body).Select(c => c.Kind == WorldCalendar.NationalTeam
                // a national-team tournament comes round on its own cycle, not with the clubs' season
                ? NationalEdition(c, body.Competitions.First(d => c.Id == $"{body.Id}/{d.Id}"), on, began)
                // a confederation's or FIFA's club cup already going is not joined either
                // (CareerGame.BeganBeforeTheCareer)
                : Edition(c, season - c.Starts.Year, on) is var e && began is { } first && e.Starts < first ? e.Shift(1) : e)));
        return all.Select(c => OnTheDay(c, cupDays))
            .OrderBy(c => c.Starts).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The edition of a competition to show on a date: the one of the career's season, unless the
    /// next has already begun. A calendar-year competition opens its next edition while the career
    /// is still in its year — Argentina's 2027 league in January, the Libertadores in February —
    /// and that is the one being played, not the finished one before it.
    /// </summary>
    static CalendarCompetition Edition(CalendarCompetition c, int shift, DateOnly on)
    {
        var next = c.Shift(shift + 1);
        return next.Starts <= on ? next : c.Shift(shift);
    }

    /// <summary>
    /// The edition of a national-team tournament to show on a date. Its file is written for one
    /// edition (the World Cup's for 2030) and the others come every so many years from it
    /// (<see cref="Cycle"/>), as the career plays them — not moved with the clubs' season, which
    /// put the 2026 World Cup in 2025. The one being played if there is one; else the one that
    /// finished since the clubs' season began; else the next. An edition already going on the
    /// day the world began is not joined (its qualifying, the 2025 AFCON) and counts as not there.
    /// </summary>
    static CalendarCompetition NationalEdition(CalendarCompetition c, CompetitionDef def, DateOnly on, DateOnly? began)
    {
        if (Cycle.FileYear(def) is not { } file) return c;
        var every = Cycle.YearsOf(def);
        var first = Cycle.NextFrom(def, on.Year - Cycle.Span(def) - every);
        var editions = Enumerable.Range(0, 4).Select(k => Entered(c.Shift(first + k * every - file), def, first + k * every))
            .Where(e => began is not { } b || e.Starts >= b).ToList();
        var seasonBegan = new DateOnly(on.Month >= 7 ? on.Year : on.Year - 1, 7, 1);
        return editions.FirstOrDefault(e => e.Starts <= on && on <= e.Ends)
               ?? editions.LastOrDefault(e => e.Ends < on && e.Ends >= seasonBegan)
               ?? editions.FirstOrDefault(e => e.Starts > on)
               ?? c;
    }

    /// <summary>
    /// An edition filled by rows of its own (the 2026 World Cup's real 48) plays nothing before
    /// the stage those rows enter: its play-off tournament has nobody, so it starts with its groups.
    /// </summary>
    static CalendarCompetition Entered(CalendarCompetition c, CompetitionDef def, int edition)
    {
        var entering = def.Entry.Rows.Where(r => r.Edition == edition)
            .SelectMany(r => r.Places).Select(p => p.Stage).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (entering.Count == 0 || c.Stages.Where(st => entering.Contains(st.Id)).Select(st => (DateOnly?)st.From).Min() is not { } from)
            return c;
        var stages = c.Stages.Where(st => st.From >= from).ToList();
        return stages.Count == 0 ? c : c with { Stages = stages, Starts = stages[0].From };
    }

    /// <summary>
    /// A cup's rounds on the days the career really plays them: a round written for a day its
    /// country's leagues are playing on is moved, and this screen shows the day it moved to
    /// (CareerGame.Cups, RoundDay).
    /// </summary>
    static CalendarCompetition OnTheDay(CalendarCompetition c, IReadOnlyDictionary<string, string>? days)
    {
        if (days == null || days.Count == 0 || c.Kind is not (WorldCalendar.Cup or WorldCalendar.SuperCup)) return c;
        // a round is moved by days, never by a season: a day further off than that is another
        // edition's — the cup the career is in and the one shown here can be a year apart for a
        // few weeks of a calendar-year country's winter — and the file's own day is kept
        static bool Near(DateOnly day, DateOnly written) => Math.Abs(day.DayNumber - written.DayNumber) <= 31;
        var stages = c.Stages.Select(s =>
        {
            var from = days.TryGetValue($"{c.Id}/{s.Id}", out var one) && Parse(one) is { } d && Near(d, s.From) ? d : s.From;
            var to = days.TryGetValue($"{c.Id}/{s.Id}/2", out var two) && Parse(two) is { } e && Near(e, s.To) ? e : s.To == s.From ? from : s.To;
            return s with { From = from, To = to < from ? from : to };
        }).OrderBy(s => s.From).ToList();
        return stages.Count == 0 ? c : c with { Stages = stages, Starts = stages[0].From, Ends = stages[^1].To };
    }

    /// <summary>
    /// What the pictures are drawn by: our own nation id for each country of FL26's data, and our
    /// own competition id for each league of the structure files. The structure files write
    /// FL26's country id, which is not ours, so a flag taken straight from them is another
    /// country's.
    /// </summary>
    /// <param name="Confederations">FL26's country id to the confederation it plays in ("UEFA", "CAF", …).</param>
    /// <param name="Bodies">That confederation's code to the body whose competitions its clubs play in.</param>
    sealed record BadgeIds(Dictionary<int, int> Nations, Dictionary<string, long> Leagues,
                           Dictionary<int, string> Confederations, Dictionary<string, BodyRef> Bodies);

    /// <summary>A confederation, or FIFA, as a competition says which one it belongs to.</summary>
    public sealed record BodyRef(string Id, string Name, string Kind);

    static BadgeIds Badges(World w, FootballLifeModing.Data.WorldDb db)
    {
        var rows = db.Connection.Rows<(long GameId, long Id, string? Confederation)>(
            "SELECT game_id, id, confederation FROM nation").ToList();
        var nations = rows.GroupBy(n => (int)n.GameId).ToDictionary(g => g.Key, g => (int)g.First().Id);
        var confederations = rows.Select(n => (n.GameId, Name: ConfederationName(n.Confederation)))
            .Where(n => n.Name != null)
            .GroupBy(n => (int)n.GameId).ToDictionary(g => g.Key, g => g.First().Name!);
        var bodies = new BodyStore(Path.Combine(w.PlayingDir, "confederations")).LoadAllShared().Select(f => f.Structure)
            .Where(b => !string.IsNullOrWhiteSpace(b.Confederation))
            .GroupBy(b => b.Confederation!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => new BodyRef(g.First().Id, g.First().Name, g.First().Kind), StringComparer.OrdinalIgnoreCase);
        return new BadgeIds(nations, Game(w, db).WorldLeagueCompetitions(), confederations, bodies);
    }

    /// <summary>
    /// The confederation a nation row names. The column is a choice, so it holds the number of
    /// the name in <see cref="Schemas.Confederations"/> rather than the name itself; a row that
    /// has the name written out is taken as it is.
    /// </summary>
    static string? ConfederationName(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return null;
        if (!int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var choice))
            return stored;
        return choice > 0 && choice < Schemas.Confederations.Length ? Schemas.Confederations[choice] : null;
    }

    /// <summary>
    /// Which confederation a competition sits under: a body's own competitions say so in their id
    /// ("uefa/ucl"), and a country's leagues and cups take their country's. A country whose
    /// confederation has no file of its own is still grouped by its code, so nothing is homeless.
    /// </summary>
    static BodyRef? BodyOf(CalendarCompetition c, BadgeIds badges)
    {
        if (c.Id.IndexOf('/') is var slash and > 0)
        {
            var id = c.Id[..slash];
            return badges.Bodies.Values.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase))
                   ?? new BodyRef(id, c.Scope, id.Equals("fifa", StringComparison.OrdinalIgnoreCase) ? "world" : "confederation");
        }
        if (c.CountryCode is not { } code || !badges.Confederations.TryGetValue(code, out var confederation)) return null;
        return badges.Bodies.TryGetValue(confederation, out var body) ? body : new BodyRef(confederation.ToLowerInvariant(), confederation, "confederation");
    }

    static CompetitionRow Row(CalendarCompetition c, DateOnly on, BadgeIds badges)
    {
        var state = c.StateOn(on);
        var stage = state == CompetitionState.Upcoming ? null : c.StageOn(on);
        var next = c.NextStage(on);
        var playingToday = c.Stages.Any(s => on >= s.From && on <= s.To);
        var nation = c.CountryCode is { } code && badges.Nations.TryGetValue(code, out var ours) ? ours : (int?)null;
        var league = badges.Leagues.TryGetValue(c.Id, out var competition) ? competition : (long?)null;
        // a league wears its own logo, anything else its trophy's; a body's id carries its body
        // in front of it ("uefa/ucl"), and the badge is kept under the competition's own id
        var (badgeKind, badgeId) = league is { } id
            ? ("competitions", id)
            : (CupBadge.Kind, CupBadge.IdOf(c.Id[(c.Id.IndexOf('/') + 1)..]));
        var body = BodyOf(c, badges);
        return new CompetitionRow(c.Id, c.Name, c.Kind, c.Scope, c.ScopeId, nation, league, c.Level,
            Iso(c.Starts), Iso(c.Ends),
            state switch { CompetitionState.Underway => "underway", CompetitionState.Upcoming => "upcoming", _ => "finished" },
            stage?.Name, stage == null ? null : c.Stages.ToList().IndexOf(stage) + 1, c.Stages.Count,
            playingToday, next?.Name, next == null ? null : Iso(next.From), badgeKind, badgeId,
            body?.Id ?? "", body?.Name ?? "", body?.Kind ?? "");
    }

    static DateOnly CareerDate(FootballLifeModing.Data.WorldDb db)
    {
        var info = new CareerGame(db).Info();
        return Parse(info.Date) ?? DateOnly.FromDateTime(DateTime.Today);
    }

    static CareerGame Game(World w, FootballLifeModing.Data.WorldDb db) => new(db, w.PlayingDir);

    static DateOnly? Parse(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed record WorldCalendarView(string Date, int Underway, List<CompetitionRow> Competitions, List<ScopeCount> Scopes);

public sealed record ScopeCount(string Id, string Name, int Underway);

/// <param name="BodyId">The confederation it is played under ("uefa"), or "fifa"; empty when nothing says.</param>
/// <param name="BodyKind">"confederation", or "world" for FIFA's own competitions.</param>
public sealed record CompetitionRow(string Id, string Name, string Kind, string Scope, string ScopeId, int? NationId, long? CompetitionId, int? Level,
                                    string Starts, string Ends, string State, string? Stage, int? StageNumber, int Stages,
                                    bool PlayingToday, string? NextStage, string? NextDate, string BadgeKind = "competitions", long BadgeId = 0,
                                    string BodyId = "", string Body = "", string BodyKind = "");

public sealed record StageRow(string Id, string Name, string Date, string? EndDate, string State);

public sealed record WorldCompetitionView(CompetitionRow Competition, List<StageRow> Stages);

public sealed record WorldTableView(WorldLeagueView? League, List<StandingRow> Table,
                                    List<CareerGame.PlaceMark>? Places = null);

public sealed record WorldFixturesView(WorldLeagueView? League, List<FixtureView> Fixtures);

/// <param name="Scouted">0–100: what your staff know of the players in that league, on average.</param>
public sealed record WorldLeagueRow(string Id, string Name, string Country, string CountryId, int? NationId,
                                    long CompetitionId, int Tier, int Clubs, long LeaderId, string Leader,
                                    int Scouted, bool Yours, string BadgeKind, long BadgeId, string State, string? Stage,
                                    int LeaderPoints = 0, int Round = 0, int Rounds = 0, int Strength = 0);

public sealed record WorldOverviewView(IReadOnlyList<WorldLeagueRow> Leagues,
                                       IReadOnlyList<CareerGame.ClubRank> Ranking, CareerGame.ClubRank? You);
