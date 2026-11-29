using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

/// <summary>
/// The competitions your own club is in: its league, the cups it has entered, and its European
/// campaign if it has one. The Competition screen is built from this, so a cup run is read where
/// the league table is, rather than only showing up as fixtures in the calendar. A season of its
/// own can be asked for, which is how the screen looks back over the ones already played.
/// </summary>
public sealed partial class CareerGame
{
    /// <param name="of">The season to read, or the one being played when none is given.</param>
    /// <param name="team">
    /// Whose competitions: the country you manage when it is named, your club otherwise
    /// (CareerGame.NationSide).
    /// </param>
    public List<MyCompetitionView> MyCompetitions(int? of = null, long? team = null)
    {
        EnsureWorldSeason();
        var c = Current;
        if (c != null && team is { } t && t == c.NationClubId) return NationCompetitions(t, of ?? YourSeason(c));
        // the last club's while you are between jobs: this screen is for watching football, not
        // for running a club, and the league you were in is the one you go on following. Nothing
        // on it is claimed as yours any more — no table row is marked, and no match is yours to
        // play (CareerGame.Jobs, MyClub)
        if (c?.ClubId is not { } clubId) return [];
        var season = of ?? YourSeason(c);
        var mine = new List<MyCompetitionView>();

        // the league it played in that season, which is not today's if it has gone up or down
        var league = _conn.Rows<(long Id, string Name)>("""
            SELECT co.id, co.name FROM career_league_final f JOIN competition co ON co.id = f.competition_id
            WHERE f.season = @season AND f.club_id = @clubId
            """, new { season, clubId }).FirstOrDefault();
        if (league.Name == null)
            league = _conn.Rows<(long Id, string Name)>(
                "SELECT co.id, co.name FROM club cl JOIN competition co ON co.id = cl.competition_id WHERE cl.id = @clubId",
                new { clubId }).FirstOrDefault();
        if (league.Name != null)
            mine.Add(new MyCompetitionView(league.Id.ToString(CultureInfo.InvariantCulture),
                league.Name, "league", "competitions", league.Id));

        // and any other league it is playing in. A season written out in stages can send a club
        // into a group the division above owns — Moldova's Liga 1 clubs play the Super Liga's
        // relegation group — and that group is where its season is being decided, so it belongs
        // on the screen beside its own league rather than being football it cannot look at.
        foreach (var other in _conn.Rows<(long Id, string Name)>("""
                     SELECT DISTINCT co.id, co.name FROM fixture f JOIN competition co ON co.id = f.competition_id
                     WHERE f.season = @season AND f.competition_id IS NOT NULL AND f.competition_id <> @league
                       AND (f.home_club_id = @clubId OR f.away_club_id = @clubId)
                     """, new { season, clubId, league = league.Id }))
            mine.Add(new MyCompetitionView(other.Id.ToString(CultureInfo.InvariantCulture),
                other.Name, "league", "competitions", other.Id));



        var cups = AllCups();
        foreach (var id in _conn.Rows<string>(
                     "SELECT DISTINCT cup FROM career_cup_entry WHERE season = @season AND club_id = @clubId",
                     new { season, clubId }))
        {
            var cup = cups.FirstOrDefault(w => w.Cup.Id == id)?.Cup;
            if (cup != null) mine.Add(new MyCompetitionView(cup.Id, cup.Name, "cup", CupBadge.Kind, CupBadge.IdOf(cup.Id)));
        }

        // the edition being played, which is the latest one the club was entered into. A
        // confederation's season runs July to June whatever the league's does, so a calendar-year
        // league's season meets two editions: the one finishing in its spring, the one starting
        // in its summer (an edition is named for the year it starts)
        var continental = ContinentalCompetitions().ToList();
        var editions = OnCountryYear(c) ? new[] { season - 1, season } : [season];
        foreach (var id in _conn.Rows<string>("""
                     SELECT competition FROM career_cont_entry WHERE club_id = @clubId AND edition IN @editions
                     GROUP BY competition ORDER BY max(edition), competition
                     """, new { clubId, editions }))
        {
            var found = continental.FirstOrDefault(x => x.Competition.Id == id);
            if (found.Competition == null) continue;
            mine.Add(new MyCompetitionView($"{found.Body.Id}/{found.Competition.Id}", found.Competition.Name,
                "continental", CupBadge.Kind, CupBadge.IdOf(found.Competition.Id)));
        }

        return mine;
    }
}

/// <summary>
/// One competition your club is in: its id as the screens ask for it back, what kind it is (so
/// the screen knows whether to draw a table or a bracket), and its badge.
/// </summary>
public sealed record MyCompetitionView(string Id, string Name, string Kind, string BadgeKind, long BadgeId);
