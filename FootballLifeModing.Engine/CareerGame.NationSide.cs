using Dapper;
using FootballLifeModing.Engine.Sim;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The country you manage, read the way your club is read. The screens show one team at a time —
// the club or the country, switched in the bar — and the Season tab's fixtures, calendar and
// competitions follow whichever is on show, so a national manager reads his qualifiers where he
// reads his league rather than only on a page of his own.
public sealed partial class CareerGame
{
    /// <summary>Kept clear of the cup ties' and the continental matches' ids, which are negative too.</summary>
    const long FriendlyIds = 2_000_000_000;

    /// <summary>A country's continental match that is not a row of <c>fixture</c>, kept clear of the clubs' (ContinentalFixtures).</summary>
    const long CountryMatchIds = 1_000_000_000;

    /// <summary>
    /// Every match of the country you manage this season: its qualifiers and tournament games
    /// (rows of <c>fixture</c>, played like your club's matches), the ones of them it played
    /// before they were yours, and its friendlies, which live in their own table and are played
    /// from the national team's screen. A country's season is the confederations' — July to June
    /// — whatever its league's is. Empty when you manage no country.
    /// </summary>
    public List<FixtureView> NationFixtures()
    {
        EnsureWorldSeason();
        var c = Require();
        if (c.NationClubId is not { } team) return [];
        SyncCountryFriendlies();
        var from = Iso(SeasonCalendar.Start(c.SeasonYear));
        var own = YourCupFixtures(team).Select(f => f with { Yours = true }).ToList();
        // the country's competitive matches nobody mirrored: the ones played before you took over
        var names = NationalCompetitions().ToDictionary(x => x.Competition.Id, x => x.Competition);
        var before = _conn.Rows<ContFixtureRow>("""
                SELECT m.id AS Id, m.competition AS Competition, m.stage AS Stage, m.date AS Date,
                       m.home_club_id AS HomeId, h.name AS Home, m.away_club_id AS AwayId, a.name AS Away,
                       m.home_goals AS HomeGoals, m.away_goals AS AwayGoals, m.pens_home AS PensHome, m.pens_away AS PensAway
                FROM career_cont_match m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
                WHERE (m.home_club_id = @team OR m.away_club_id = @team) AND m.date >= @from
                  AND m.id NOT IN (SELECT cont_match_id FROM fixture WHERE cont_match_id IS NOT NULL)
                """, new { team, from })
            .Where(m => names.ContainsKey(m.Competition))
            .Select(m =>
            {
                var comp = names[m.Competition];
                return new FixtureView(-(CountryMatchIds + m.Id), 0, m.Date, m.HomeId, m.Home, m.AwayId, m.Away,
                    (int?)m.HomeGoals, (int?)m.AwayGoals, null, false, null, comp.Name, WorldCalendar.Continental,
                    comp.Stages.FirstOrDefault(s => s.Id == m.Stage)?.Name ?? m.Stage, CupBadge.Kind, CupBadge.IdOf(comp.Id),
                    (int?)m.PensHome, (int?)m.PensAway);
            });
        var friendlies = _conn.Rows<(long Id, string Date, string Kind, long HomeId, string Home, long AwayId, string Away,
                long? HomeGoals, long? AwayGoals)>("""
                SELECT m.id, m.date, m.kind, m.home_club_id, h.name, m.away_club_id, a.name, m.home_goals, m.away_goals
                FROM career_international m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
                WHERE (m.home_club_id = @team OR m.away_club_id = @team) AND m.date >= @from
                  AND m.id NOT IN (SELECT international_id FROM fixture WHERE international_id IS NOT NULL)
                """, new { team, from })
            .Select(m => new FixtureView(-(FriendlyIds + m.Id), 0, m.Date, m.HomeId, m.Home, m.AwayId, m.Away,
                (int?)m.HomeGoals, (int?)m.AwayGoals, null, true, null,
                m.Kind == Friendly ? "Friendly" : "International", "international", null));
        return own.Concat(before).Concat(friendlies)
            .Where(f => string.CompareOrdinal(f.Date, from) >= 0)
            .OrderBy(f => f.Date, StringComparer.Ordinal).ThenBy(f => f.Id).ToList();
    }

    /// <summary>
    /// The competitions the country you manage can play: first the ones it is in this season, by
    /// the day it plays them, then every other one open to it — its confederation's and FIFA's —
    /// so the Asian Cup is on the screen beside the World Cup whether or not it has been drawn.
    /// A country's season is the confederations' July to June, and an edition's number is not
    /// that season's (the Asian Cup of January 2031 is played in the season 2030/31), so what the
    /// country is in is read by the days of its matches, not by the edition they carry.
    /// </summary>
    List<MyCompetitionView> NationCompetitions(long team, int season)
    {
        var c = Require();
        // the confederations' season holding the one asked for: a calendar-year league's 2031 is
        // read as the July to June season it ends in or starts, whichever the date is in
        var year = season == YourSeason(c) ? c.SeasonYear : season;
        var from = Iso(SeasonCalendar.Start(year));
        var to = Iso(SeasonCalendar.End(year));
        var national = NationalCompetitions().ToList();
        var ids = _conn.Rows<string>("""
            SELECT competition FROM (
                SELECT competition, min(date) AS first FROM career_cont_match
                WHERE (home_club_id = @team OR away_club_id = @team)
                  AND (date BETWEEN @from AND @to OR home_goals IS NULL)
                GROUP BY competition
                UNION ALL
                -- entered and not drawn yet: on the screen before its first match is
                SELECT e.competition, @to FROM career_cont_entry e
                WHERE e.club_id = @team AND e.edition >= @year
                  AND NOT EXISTS (SELECT 1 FROM career_cont_match m
                                  WHERE m.competition = e.competition AND m.edition = e.edition
                                    AND (m.home_club_id = @team OR m.away_club_id = @team)))
            GROUP BY competition ORDER BY min(first), competition
            """, new { team, from, to, year });

        // and the rest of what is open to it: its own confederation's competitions, then FIFA's
        var confederation = _conn.ExecuteScalar<long?>(
            "SELECT n.confederation FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.id = @team", new { team }) ?? 0;
        var own = confederation > 0 && confederation < Schemas.Confederations.Length ? Schemas.Confederations[confederation] : null;
        var open = national
            .Where(x => x.Body.Kind == "world"
                        || own != null && string.Equals(x.Body.Confederation, own, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Body.Kind == "world" ? 1 : 0)
            .Select(x => x.Competition.Id);

        var mine = new List<MyCompetitionView>();
        foreach (var id in ids.Concat(open).Distinct(StringComparer.Ordinal))
        {
            var found = national.FirstOrDefault(x => x.Competition.Id == id);
            if (found.Competition == null) continue;
            mine.Add(new MyCompetitionView($"{found.Body.Id}/{found.Competition.Id}", found.Competition.Name,
                "continental", CupBadge.Kind, CupBadge.IdOf(found.Competition.Id)));
        }
        return mine;
    }

    // ---- the country's matches being yours ----

    /// <summary>
    /// Puts every match the country you manage still has to play in a drawn stage on your list,
    /// as the draw does for a country that was already yours (ScheduleYourNights). A country taken
    /// between a draw and its matches would otherwise have them played by the world while you
    /// watched. Matches already on the list are left alone, so it costs nothing to ask again.
    /// </summary>
    void SyncCountryNights()
    {
        var c = Current;
        if (c?.NationClubId is not { } team) return;
        // read first: this is asked on every read of the career, and a read that so much as tries
        // to write is sent on to the writer, behind whatever the day loop is doing (World.Read)
        if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_cont_match m
                WHERE (m.home_club_id = @team OR m.away_club_id = @team) AND m.home_goals IS NULL AND m.date >= @today
                  AND m.id NOT IN (SELECT cont_match_id FROM fixture WHERE cont_match_id IS NOT NULL)
                """, new { team, today = c.GameDate }) == 0) return;
        _conn.Execute($"""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup, cup_round, cont_match_id, leg)
            SELECT {SeasonOfMatch}, NULL, m.matchday, m.date, m.home_club_id, m.away_club_id, m.competition, m.stage, m.id, m.leg
            FROM career_cont_match m
            WHERE (m.home_club_id = @team OR m.away_club_id = @team) AND m.home_goals IS NULL AND m.date >= @today
              AND m.id NOT IN (SELECT cont_match_id FROM fixture WHERE cont_match_id IS NOT NULL)
            """, new { season = c.Season, nextOpens = Iso(YourSeasonOpens(c, c.SeasonYear + 1)), team, today = c.GameDate });
    }

    /// <summary>
    /// Gives a country you no longer manage its unplayed matches back: they stop being rows of
    /// your fixture list, so the world plays them on their day like anyone else's.
    /// </summary>
    void DropCountryNights(long team, SqliteTransaction tx) =>
        _conn.Execute("""
            DELETE FROM fixture
            WHERE home_goals IS NULL AND (home_club_id = @team OR away_club_id = @team)
              AND (cont_match_id IN (SELECT id FROM career_cont_match WHERE home_goals IS NULL)
                   OR international_id IN (SELECT id FROM career_international WHERE home_goals IS NULL))
            """, new { team }, tx);

    /// <summary>
    /// Puts the friendlies of the country you manage on your fixture list, as its qualifiers are
    /// (SyncCountryNights): a friendly is played on match day — the line-up, the team talk, FL26 —
    /// and the international it stands for takes its score afterwards (SettleFriendly). Asked on
    /// every read and after a window's friendlies are arranged; it writes only when there is one
    /// to put there.
    /// </summary>
    void SyncCountryFriendlies()
    {
        var c = Current;
        if (c?.NationClubId is not { } team) return;
        const string waiting = """
            FROM career_international m
            WHERE (m.home_club_id = @team OR m.away_club_id = @team) AND m.home_goals IS NULL AND m.date >= @today
              AND m.id NOT IN (SELECT international_id FROM fixture WHERE international_id IS NOT NULL)
            """;
        if (_conn.ExecuteScalar<long>("SELECT count(*) " + waiting, new { team, today = c.GameDate }) == 0) return;
        _conn.Execute("""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup, international_id)
            SELECT @season, NULL, 0, m.date, m.home_club_id, m.away_club_id, @friendly, m.id
            """ + "\n" + waiting, new { season = c.Season, team, today = c.GameDate, friendly = Friendly });
    }

    /// <summary>
    /// A friendly of yours once played: the international takes the score, and the country's
    /// rating moves as it does for anybody's friendly. The caps were kept with the match (Finish).
    /// </summary>
    void SettleFriendly(long fixtureId)
    {
        var f = _conn.Rows<(long? Match, long Home, long Away, long? Hg, long? Ag)>(
            "SELECT international_id, home_club_id, away_club_id, home_goals, away_goals FROM fixture WHERE id = @fixtureId",
            new { fixtureId }).FirstOrDefault();
        if (f.Match is not { } id || f.Hg is not { } hg || f.Ag is not { } ag) return;
        _conn.Execute("UPDATE career_international SET home_goals = @hg, away_goals = @ag WHERE id = @id", new { id, hg, ag });
        RateResult(f.Home, f.Away, (int)hg, (int)ag, MatchImportance.Friendly);
    }

    /// <summary>The fixture a friendly of yours is played as, when it has one.</summary>
    internal long? FriendlyFixture(long internationalId) => _conn.ExecuteScalar<long?>(
        "SELECT id FROM fixture WHERE international_id = @internationalId", new { internationalId });

    /// <summary>Whether a fixture is a friendly of the country you manage.</summary>
    internal bool IsFriendly(long fixtureId) => _conn.ExecuteScalar<long?>(
        "SELECT international_id FROM fixture WHERE id = @fixtureId", new { fixtureId }) != null;
}
