using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using Microsoft.Data.Sqlite;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Each competition's own season. A country's file says when its season runs, and the windows of
// the world do not agree: England plays July to June, Brazil and Sweden a calendar year. A league
// therefore has a season of its own, which opens when it is laid out and settles on the day it
// plays its last match, whatever the rest of the world is doing.
//
// What is here records that; the career's own July-to-June year still drives time (docs/season.md).

public sealed partial class CareerGame
{
    public const string SeasonPlaying = "playing";
    public const string SeasonSettled = "settled";

    /// <summary>A competition's season: when it runs, and whether it has been settled.</summary>
    public sealed record CompetitionSeason(long CompetitionId, int Season, string Starts, string Ends, string State, string? SettledOn);

    /// <summary>
    /// The window a league's season runs over, as its own country's file has it, moved by the
    /// years between that file's season and this one. It is the window the fixtures are laid out
    /// in, so what is recorded describes the football that is actually played.
    /// </summary>
    internal (DateOnly Starts, DateOnly Ends)? SeasonWindow(WorldLeague league, int season)
    {
        var shift = ShiftFor(league.Country, season);
        var starts = ParseDate(league.Country.Season.Starts);
        var ends = ParseDate(league.Country.Season.Ends);
        if (starts == null || ends == null) return null;
        return (WorldCalendar.AddYears(starts.Value, shift), WorldCalendar.AddYears(ends.Value, shift));
    }

    /// <summary>A league's season begins: its window is written down, so its end can be its own.</summary>
    internal void OpenCompetitionSeason(WorldLeague league, int season, SqliteTransaction? tx = null)
    {
        if (SeasonWindow(league, season) is not { } window) return;
        _conn.Execute("""
            INSERT OR IGNORE INTO career_competition_season (competition_id, season, starts, ends, state)
            VALUES (@competitionId, @season, @starts, @ends, @state)
            """,
            new { competitionId = league.CompetitionId, season, starts = Iso(window.Starts), ends = Iso(window.Ends), state = SeasonPlaying },
            tx);
    }

    /// <summary>A league has played its last match: its season is over, on its own date.</summary>
    internal void SettleCompetitionSeason(long competitionId, int season, DateOnly day) =>
        _conn.Execute("""
            UPDATE career_competition_season SET state = @settled, settled_on = @day
            WHERE competition_id = @competitionId AND season = @season AND state <> @settled
            """, new { settled = SeasonSettled, day = Iso(day), competitionId, season });

    bool _seasonsChecked;

    /// <summary>Once per career loaded: a save made before any of this gets its windows written.</summary>
    internal void EnsureCompetitionSeasonsOnce(int season)
    {
        if (_seasonsChecked) return;
        _seasonsChecked = true;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_competition_season WHERE season = @season", new { season }) == 0)
            EnsureCompetitionSeasons(season);
    }

    /// <summary>
    /// An older save, or your own league, has no row for a season it is already playing: the
    /// windows are written now so nothing depends on when the career was started.
    /// </summary>
    internal void EnsureCompetitionSeasons(int season)
    {
        var leagues = WorldLeagues();
        if (leagues.Count == 0) return;
        var have = _conn.Rows<long>("SELECT competition_id FROM career_competition_season WHERE season = @season", new { season })
            .ToHashSet();
        var playing = _conn.Rows<long>(
            "SELECT DISTINCT competition_id FROM fixture WHERE season = @season AND competition_id IS NOT NULL", new { season })
            .ToHashSet();
        foreach (var league in leagues.Where(l => playing.Contains(l.CompetitionId) && !have.Contains(l.CompetitionId)))
            OpenCompetitionSeason(league, season);
        // a league that finished before any of this existed is settled on the day of its last
        // match, not left looking as though it were still playing. A save made part-way through a
        // season has months of finished football behind it and nothing written down about it.
        // the ones already settled are not settled again. Doing it changed nothing, but it was a
        // write all the same, and every screen that asks about the cups comes through here
        // (EnsureWorldSeason): a write keeps a screen off the readers that work beside the day
        // being played (Api.World.Read)
        var settled = _conn.Rows<long>(
            "SELECT competition_id FROM career_competition_season WHERE season = @season AND state = @settled",
            new { season, settled = SeasonSettled }).ToHashSet();
        foreach (var competition in playing)
        {
            if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @competition AND home_goals IS NULL
                """, new { season, competition }) > 0) continue;
            if (MoreStagesToCome(competition, season)) continue;
            var last = _conn.ExecuteScalar<string?>("""
                SELECT max(date) FROM fixture WHERE season = @season AND competition_id = @competition AND home_goals IS NOT NULL
                """, new { season, competition });
            if (last == null) continue;
            if (!settled.Contains(competition)) SettleCompetitionSeason(competition, season, DateOnly.Parse(last));
            if (WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition) is { } done)
                SettleCountryIfDone(done.CountryCode, season, DateOnly.Parse(last));
        }
    }

    /// <summary>
    /// Whether a league has a stage still to come: it splits into groups, or plays a second
    /// tournament, and the fixtures for it have not been laid out yet. Such a league runs out of
    /// matches between its stages without its season being over.
    /// </summary>
    internal bool MoreStagesToCome(long competitionId, int season)
    {
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId);
        if (league == null) return false;
        var stages = SeasonStages.Of(league.League);
        if (stages.Count > 1 && StagesBegun(league, stages, season) < stages.Count) return true;
        // a group of another league takes this one's clubs on: Moldova's two divisions share a
        // group, and the division that does not own it is not finished until that group is
        return WorldLeagues().Any(other => other.CountryCode == league.CountryCode
                                           && other.CompetitionId != competitionId
                                           && SeasonStages.Of(other.League).Skip(1)
                                               .Any(stage => stage.Groups.Any(g => g.From.Any(e => e.League == league.League.Id)))
                                           && MoreStagesToCome(other.CompetitionId, season));
    }

    /// <summary>
    /// A country whose every league has settled: its clubs change division now, on the day its
    /// own season ended, rather than waiting for a date the rest of the world agrees on. The row
    /// it writes is what keeps it from being done twice.
    /// </summary>
    internal void SettleCountryIfDone(int country, int season, DateOnly day)
    {
        if (_conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_country_season WHERE season = @season AND country = @country",
                new { season, country }) > 0) return;
        var leagues = WorldLeagues().Where(l => l.CountryCode == country).Select(l => l.CompetitionId).ToList();
        if (leagues.Count == 0) return;
        var states = _conn.Rows<string>(
            """
            SELECT state FROM career_competition_season WHERE season = @season AND competition_id IN @leagues
            """, new { season, leagues });
        // a league of the country that is not playing this season has no row, and is not waited for
        if (states.Count == 0 || states.Any(x => x != SeasonSettled)) return;
        // a country's last league finishing is not the end of it: the play-offs that decide the
        // places the tables leave open are played afterwards, and nobody moves until they are won
        // (a continental play-off moves nobody, so the country does not wait for it)
        var playoffs = Playoffs().Where(po => po.League.CountryCode == country && po.Rules.For != PlayoffPurposes.Continental).ToList();
        if (playoffs.Any(po => PlayoffWinner(po, season) == null && !PlayoffOver(po, season, day))) return;
        ApplyMoves(season, country);
        // the season is over, so the country takes the general folder's version of itself — its
        // leagues and its rules, and its cups not being played — and whatever the world has gained
        // for it: new clubs, new players, new names (CareerGame.StructureRefresh, CareerGame.WorldSync)
        if (RefreshCountry(country, leagues: true)) ForgetStructures();
        SyncWithWorld(day, country);
        // your club's country plays the calendar year, so its next season is weeks away rather
        // than waiting for July: the career goes where the club went now, not at the turn of the
        // career's year (NextSeason does that for a July-to-June league)
        if (Current is { } career && OnCountryYear(career) && YourCountry(career) == country)
            _conn.Execute(
                "UPDATE career SET competition_id = (SELECT competition_id FROM club WHERE id = career.club_id) WHERE id = 1 "
                + "AND (SELECT competition_id FROM club WHERE id = career.club_id) IS NOT NULL");
        // leagues played side by side at one level are halves of a competition, not leagues a
        // club belongs to: they are dealt again now, once the clubs that changed division have
        // moved, so neither half carries last season's crossings into the new one
        RedealParallelLeagues(country, season);
        // the clubs are where they belong now, so the country's next season can be laid out:
        // its leagues start again on their own dates, with no world-wide turn of the year
        foreach (var league in WorldLeagues().Where(l => l.CountryCode == country))
            BeginLeagueSeason(league, season + 1);
        // and its cups, where the next one opens before the career's year turns
        BeginCupsAhead(country, season + 1);
        _conn.Execute(
            """
            INSERT OR IGNORE INTO career_country_season (season, country, settled_on) VALUES (@season, @country, @day)
            """, new { season, country, day = Iso(day) });
    }

    /// <summary>
    /// The countries still inside their own season on <paramref name="today"/>: a calendar-year
    /// country (Brazil, Sweden) is halfway through it when the career turns its year in June. Its
    /// tables say nothing yet about who goes up or down, so the career's turn of the year leaves
    /// it alone; it settles on its own date (<see cref="SettleCountryIfDone"/>), which moves its
    /// clubs and lays out its next season with them.
    /// </summary>
    /// <remarks>
    /// Only matches the career has actually laid out count: when a career begins, the season
    /// before its first has no fixtures anywhere, and nobody is waiting for it to end.
    /// </remarks>
    internal HashSet<int> CountriesStillPlaying(int season, DateOnly today)
    {
        var playing = LeaguesStillPlaying(season, today);
        return WorldLeagues().Where(l => playing.Contains(l.CompetitionId)).Select(l => l.CountryCode).ToHashSet();
    }

    /// <summary>
    /// The leagues with matches of that season still to come after <paramref name="today"/>. A
    /// match left unplayed on a day already gone by (an older build skipped some) doesn't count:
    /// nothing will ever play it, and waiting on it would hold the league up for good.
    /// </summary>
    internal HashSet<long> LeaguesStillPlaying(int season, DateOnly today) =>
        _conn.Rows<long>("""
            SELECT DISTINCT competition_id FROM fixture
            WHERE season = @season AND competition_id IS NOT NULL AND home_goals IS NULL AND date > @today
            """, new { season, today = Iso(today) }).ToHashSet();

    /// <summary>The countries whose moves have already been made, which are not made again.</summary>
    internal HashSet<int> SettledCountries(int season) =>
        _conn.Rows<long>("SELECT country FROM career_country_season WHERE season = @season", new { season })
            .Select(x => (int)x).ToHashSet();


    bool _repairChecked;

    /// <summary>
    /// Once per career loaded: matches left by an older build on days after the season they
    /// belong to. A league that splits used to be given ten fresh weeks for its groups, counted
    /// from its last match rather than from its season, which put them past the end of the year.
    /// Only matches still to be played are moved, so nothing that happened is rewritten.
    /// </summary>
    internal int RepairOverrunningStagesOnce()
    {
        if (_repairChecked) return 0;
        _repairChecked = true;
        RepairCareerLeague();
        FirstWatchList();
        return RepairOverrunningStages();
    }

    /// <summary>
    /// An older build moved the career into its club's new division the moment the club went up
    /// or down, months before the season it was still playing had ended — so the career showed
    /// the new league's table while the old season was still on. The career belongs to the league
    /// it has been playing until you start the next season.
    /// </summary>
    internal void RepairCareerLeague()
    {
        var c = Current;
        // a calendar-year league of yours moves you with your club the day its country settles,
        // weeks before its next season: the league you played most in this career year is not the
        // one you belong to then (CareerGame.YourSeason)
        if (c == null || OnCountryYear(c)) return;
        var played = _conn.ExecuteScalar<long?>(
            """
            SELECT competition_id FROM fixture
            WHERE season = @season AND competition_id IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            GROUP BY competition_id ORDER BY count(*) DESC LIMIT 1
            """, new { season = c.Season, club = c.ClubId });
        if (played is not { } league || league == c.CompetitionId) return;
        _conn.Execute("UPDATE career SET competition_id = @league WHERE id = 1", new { league });
    }

    internal int RepairOverrunningStages()
    {
        var over = _conn.Rows<(long Competition, long Season, string Ends)>(
            """
            SELECT DISTINCT f.competition_id, f.season, cs.ends FROM fixture f
            JOIN career_competition_season cs ON cs.competition_id = f.competition_id AND cs.season = f.season
            WHERE f.home_goals IS NULL AND f.date > cs.ends
            """);
        if (over.Count == 0) return 0;
        var closed = ClosedDays();
        var moved = 0;
        foreach (var (competition, season, endsText) in over)
        {
            if (ParseDate(endsText) is not { } ends) continue;
            var late = _conn.Rows<string>(
                """
                SELECT DISTINCT date FROM fixture
                WHERE competition_id = @competition AND season = @season AND home_goals IS NULL AND date > @ends
                ORDER BY date
                """, new { competition, season, ends = endsText });
            if (late.Count == 0) continue;
            // the matches go in the weeks before the season ends — but never on a day the career
            // has already gone past, which would strand them: a day that has been and gone is
            // never played again. Where that leaves no room inside the season they stay as they are.
            var played = ParseDate(_conn.ExecuteScalar<string?>(
                """
                SELECT max(date) FROM fixture WHERE competition_id = @competition AND season = @season AND home_goals IS NOT NULL
                """, new { competition, season }));
            var earliest = Require().Date.AddDays(1);
            if (played is { } p && p.AddDays(1) > earliest) earliest = p.AddDays(1);
            var room = ends.AddDays(-7 * late.Count);
            var from = room > earliest ? room : earliest;
            if (from >= ends) continue;
            var slots = FixtureGenerator.Spread(from, ends, late.Count, closed);
            if (slots.Count < late.Count) continue;
            using var tx = _conn.BeginTransaction();
            for (var i = 0; i < late.Count; i++)
                moved += _conn.Execute(
                    """
                    UPDATE fixture SET date = @to
                    WHERE competition_id = @competition AND season = @season AND home_goals IS NULL AND date = @from
                    """, new { to = Iso(slots[i]), competition, season, from = late[i] }, tx);
            tx.Commit();
        }
        return moved;
    }

    /// <summary>Every competition's season, the ones still being played first.</summary>
    public List<CompetitionSeason> CompetitionSeasons(int? season = null) => _conn.Rows<CompetitionSeasonRow>("""
        SELECT competition_id AS CompetitionId, season AS Season, starts AS Starts, ends AS Ends,
               state AS State, settled_on AS SettledOn
        FROM career_competition_season
        WHERE (@season IS NULL OR season = @season)
        ORDER BY state, ends, competition_id
        """, new { season })
        .Select(r => new CompetitionSeason(r.CompetitionId, (int)r.Season, r.Starts, r.Ends, r.State, r.SettledOn))
        .ToList();

    // SQLite gives every whole number back as a long, so the row is read as one and narrowed here
    sealed record CompetitionSeasonRow(long CompetitionId, long Season, string Starts, string Ends, string State, string? SettledOn);
}
