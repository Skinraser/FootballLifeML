using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Jobs between seasons. A board judges its manager on the league table, and a table a few weeks
/// into a season says nothing yet — so before this, a world just past its season's end had no job
/// falling open anywhere until six matches into the next. It is the season just finished that a
/// close-season sacking is about, and the market reads that one until the new one has spoken.
/// </summary>
public class CloseSeasonJobTests
{
    [Fact]
    public void A_club_that_finished_far_below_its_squad_opens_a_job_before_the_new_season_has_told_anyone_anything()
    {
        var year = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, mine) = CalendarYearStartTests.World(year);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", mine, seed: 7);
        var c = game.Require();
        var league = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Home League'");
        var season = db.Connection.ExecuteScalar<long>("SELECT max(season) FROM fixture WHERE competition_id = @league", new { league });
        // strongest last: the squads are built stronger with each club, so the table is upside down
        var clubs = db.Connection.Query<long>("SELECT id FROM club WHERE competition_id = @league ORDER BY id", new { league }).ToList();
        void Final(long s) => db.Connection.Execute("""
            INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position) VALUES (@s, @league, @club, @position)
            """, clubs.Select((club, i) => new { s, league, club, position = i + 1 }).Reverse().Select((x, i) => new { x.s, x.league, x.club, position = clubs.Count - i }));
        long HomeJobs() => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_vacancy WHERE competition_id = @league", new { league });

        // the real season before the career is history: its managers were judged in the real world
        Final(season - 1);
        game.OpenVacancies(c.Date, c.SeasonYear);
        Assert.Equal(0, HomeJobs());

        // one the career played is not: with the new season not yet a table, it is what is read
        db.Connection.Execute("DELETE FROM career_league_final WHERE competition_id = @league", new { league });
        db.Connection.Execute("""
            UPDATE fixture SET home_goals = 1, away_goals = 0
            WHERE id = (SELECT min(id) FROM fixture WHERE competition_id = @league AND season = @season)
            """, new { league, season });
        Final(season);
        game.OpenVacancies(c.Date, c.SeasonYear);

        var strongest = clubs[^1];
        Assert.True(clubs.Count - 1 >= game.ClubPatience(c, strongest), "the test's worst case is not past the board's patience");
        var reason = db.Connection.ExecuteScalar<string?>("SELECT reason FROM career_vacancy WHERE club_id = @strongest", new { strongest });
        Assert.NotNull(reason);
        Assert.StartsWith($"Finished {clubs.Count}th in the Home League", reason);
        // and your own club is never on the market for it
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy WHERE club_id = @mine", new { mine }));
    }
}
