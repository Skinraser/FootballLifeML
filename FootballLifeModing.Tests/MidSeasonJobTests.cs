using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Taking a club in January. The board asks for what the table it hands you and the fixtures it
/// has left can still deliver, and it judges you on what you have done with the side you were
/// given rather than on the number it named in August (CareerGame.MidSeason, docs/objectives.md).
/// </summary>
public class MidSeasonJobTests
{
    const int Seed = 20260214;

    /// <summary>Plays the career on, as a player would, until a date or the season's end.</summary>
    static void PlayOn(CareerGame game, long mine, string until)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } f) game.Simulate(f);
            if (r.Stopped is "season-end" or "season" || string.CompareOrdinal(r.Date, until) >= 0) return;
        }
    }

    /// <summary>
    /// Writes the league's played matches into a table we can reason about: one club beaten in
    /// every match it has played, everybody else drawing. The simulation decides nothing here —
    /// what is being tested is what the board makes of a table, so the table is written down.
    /// </summary>
    static void TheyLoseEverything(WorldDb db, long club, string from, string to) => db.Connection.Execute("""
        UPDATE fixture
        SET home_goals = CASE WHEN home_club_id = @club THEN 0 WHEN away_club_id = @club THEN 2 ELSE 1 END,
            away_goals = CASE WHEN home_club_id = @club THEN 2 WHEN away_club_id = @club THEN 0 ELSE 1 END
        WHERE season = 2026 AND cup IS NULL AND home_goals IS NOT NULL AND date > @from AND date <= @to
        """, new { club, from, to });

    /// <summary>The same, the other way up: that club wins everything and the rest go on drawing.</summary>
    static void TheyWinEverything(WorldDb db, long club, string from, string to) => db.Connection.Execute("""
        UPDATE fixture
        SET home_goals = CASE WHEN home_club_id = @club THEN 3 WHEN away_club_id = @club THEN 0 ELSE 1 END,
            away_goals = CASE WHEN home_club_id = @club THEN 0 WHEN away_club_id = @club THEN 3 ELSE 1 END
        WHERE season = 2026 AND cup IS NULL AND home_goals IS NOT NULL AND date > @from AND date <= @to
        """, new { club, from, to });

    /// <summary>Puts the job on the market and offers it to you, as a club that wanted you would.</summary>
    static long OfferTheJob(WorldDb db, long club)
    {
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            VALUES (@club, @competition, '2027-01-01', '2027-02-01', 'between managers', 50)
            """, new { club, competition });
        return db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note)
            VALUES (@club, @competition, 'approach', '2027-01-01', '2027-01-01', '2027-02-01', 'open', 'They want you.')
            RETURNING id
            """, new { club, competition });
    }

    static string Name(WorldDb db, long club) => db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @club", new { club })!;

    static int PlaceOf(CareerGame game, long club) =>
        game.Table().Single(r => r.ClubId == club).Position;

    /// <summary>
    /// The arithmetic on its own: where the board's ask lands for a club in a given place with a
    /// given run-in. A place is worth about two matches, so the ask is the squad's deserts pulled
    /// back to what is left — and it never names a place the points on the table cannot reach.
    /// </summary>
    [Fact]
    public void What_is_still_askable_narrows_as_the_season_runs_out()
    {
        // 18th of 20 in January, a side the league reads as a top-six one, 16 matches left: a
        // climb of eight places is the most a run-in like that gives, so 10th is the ask
        var open = Enumerable.Range(0, 20).Select(i => 60 - i * 3).ToList();
        Assert.Equal(10, CareerGame.TargetFromHere(18, 6, 20, 16, open));
        // the same club in April with four matches left is asked for two places, not eight
        Assert.Equal(16, CareerGame.TargetFromHere(18, 6, 20, 4, open));
        // and with one match left, for nothing but the place it is in
        Assert.Equal(18, CareerGame.TargetFromHere(18, 6, 20, 1, open));

        // a place the points left cannot reach is not named at all: 12th is 40 clear of us with
        // ten matches — thirty points — to play, so the ask comes down to the first place that is
        // actually catchable
        var runaway = Enumerable.Range(0, 20).Select(i => i < 12 ? 90 - i : 20 - i).ToList();
        var asked = CareerGame.TargetFromHere(18, 6, 20, 10, runaway);
        Assert.True(asked > 12, $"the board asked for {asked}th, which the fixtures cannot deliver");
        Assert.True(runaway[asked - 1] - runaway[17] <= 30, "the place asked for is further off than the points left");

        // and a side flattering itself is not asked to hold a place it has no business in: 3rd
        // with the tenth-best squad and four matches left is asked for 5th
        Assert.Equal(5, CareerGame.TargetFromHere(3, 10, 20, 4, open));
        // nothing is re-based upwards past the top of the table
        Assert.Equal(1, CareerGame.TargetFromHere(2, 1, 20, 20, open));
    }

    /// <summary>
    /// The strongest squad in the league, bottom of it, taken over in January. The board wanted
    /// the title in August; what it asks the new man for is the climb the run-in can give.
    /// </summary>
    [Fact]
    public void A_job_taken_in_January_is_asked_for_what_the_run_in_can_give()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        var mine = clubs[7];
        game.Start("Manager", clubs[1], season: 2026, seed: Seed);
        // the ask you were given on day one is the squad's own, with nothing re-based: there was
        // no season behind it to read
        var opening = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Null(opening.Reason);

        PlayOn(game, clubs[1], "2027-01-10");
        var day = game.Info().Date!;
        TheyLoseEverything(db, mine, "2026-07-01", day);

        var was = PlaceOf(game, mine);
        Assert.Equal(game.Table().Count, was);
        var left = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE season = 2026 AND cup IS NULL AND home_goals IS NULL
              AND (home_club_id = @club OR away_club_id = @club)
            """, new { club = mine });

        game.AcceptJob(OfferTheJob(db, mine));

        var asked = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        // not the title the board wanted of this squad in August — that season has been played
        Assert.DoesNotContain("Win the league", asked.Text, StringComparison.Ordinal);
        Assert.Equal(was - left / 2, asked.Target);
        Assert.True(asked.Target > 1 && asked.Target < was, $"the board asked for {asked.Target}, from {was}");
        // and it says what it is reading: where you came in, and how much football is left
        Assert.Contains($"{left} matches left", asked.Detail, StringComparison.Ordinal);
        Assert.NotNull(asked.Reason);
        Assert.Contains("the day you took the job", asked.Reason, StringComparison.Ordinal);
        // the ask was written the day you walked in, not whenever a screen was next opened
        Assert.Equal(day, asked.SetOn);
    }

    /// <summary>
    /// The same season, the same results, and the only thing that differs is the day the manager
    /// walked in. A man who found the club bottom and has it climbing keeps his job however low
    /// the board's patience has fallen; one who was handed it already up there does not.
    /// </summary>
    [Fact]
    public void A_manager_who_has_lifted_the_club_is_not_sacked_for_the_season_he_inherited()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        var mine = clubs[7];
        game.Start("Manager", clubs[1], season: 2026, seed: Seed);
        PlayOn(game, clubs[1], "2027-01-10");
        var arrived = game.Info().Date!;
        TheyLoseEverything(db, mine, "2026-07-01", arrived);
        var was = PlaceOf(game, mine);
        game.AcceptJob(OfferTheJob(db, mine));

        // and from the day he walked in, a run of wins
        PlayOn(game, mine, "2027-05-01");
        var now = game.Info().Date!;
        TheyWinEverything(db, mine, arrived, now);
        Assert.True(PlaceOf(game, mine) < was, "the club did not climb, so there is nothing to judge");

        // the board has run out of patience all the same — the season as a whole is still a bad one
        db.Connection.Execute("UPDATE career SET board_confidence = 1 WHERE id = 1");
        Assert.True(game.AboveWhereYouFoundThem(game.Require()));
        var day = DateOnly.Parse(now);
        for (var i = 0; i < 20; i++)
            Assert.False(game.SackCheck(day.AddDays(i)), "sacked for the half-season he did not play");
        Assert.True(game.Jobs().Managing);

        // move the day he walked in to after the climb and nothing else about the season changes:
        // now he was handed a side where it already stood, and the run of results is his own
        db.Connection.Execute("UPDATE career_job SET started = @day WHERE ended IS NULL AND kind = 'club'",
            new { day = now });
        Assert.False(game.AboveWhereYouFoundThem(game.Require()));
        var sacked = Enumerable.Range(0, 40).Any(i => game.SackCheck(day.AddDays(i)));
        Assert.True(sacked, "a board with no patience left never looked at the table at all");
    }

    /// <summary>
    /// The objective written on 1 July is untouched by any of this: a season that has not been
    /// played has no table to re-base an ask from, so the board asks what the squad deserves.
    /// </summary>
    [Fact]
    public void A_job_taken_before_a_ball_is_kicked_is_asked_for_the_whole_season()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[1], season: 2026, seed: Seed);
        game.AcceptJob(OfferTheJob(db, clubs[7]));

        var asked = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        var (_, target, text, _) = game.LeagueTarget(
            db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[7] }), 1, 8);
        Assert.Equal(target, asked.Target);
        Assert.Equal(text, asked.Text);
        Assert.Null(asked.Reason);
    }

    /// <summary>
    /// The supporters screen is the club you are at: the crowds and the gate the club you left
    /// took that season stay with it.
    /// </summary>
    [Fact]
    public void The_new_clubs_supporters_screen_has_none_of_the_old_clubs_gates()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[1], season: 2026, seed: Seed);
        PlayOn(game, clubs[1], "2027-01-10");
        Assert.NotEmpty(game.Support()!.Gates);

        game.AcceptJob(OfferTheJob(db, clubs[7]));
        var fans = game.Support()!;
        Assert.Empty(fans.Gates);
        Assert.Equal(0, fans.Average);
        Assert.Equal(0, fans.Last);
        Assert.Equal(0, fans.Taken);
    }

    /// <summary>
    /// A season split between two clubs is a row for each: the one you left, where it stood the
    /// day you went, and the one you finished it at.
    /// </summary>
    [Fact]
    public void A_season_shared_by_two_clubs_has_a_row_for_each()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[1], season: 2026, seed: Seed);
        PlayOn(game, clubs[1], "2027-01-10");
        var day = game.Info().Date!;
        var stood = game.Table().Single(r => r.ClubId == clubs[1]);

        game.AcceptJob(OfferTheJob(db, clubs[7]));
        PlayOn(game, clubs[7], "2027-07-01");

        var seasons = game.Manager().Seasons;
        Assert.Equal(2, seasons.Count);
        // the club you finished at first, as the list is newest first
        var (finished, left) = (seasons[0], seasons[1]);
        Assert.Equal(Name(db, clubs[7]), finished.Club);
        Assert.Null(finished.Left);
        Assert.Equal(Name(db, clubs[1]), left.Club);
        Assert.Equal(day, left.Left);
        Assert.StartsWith("left for ", left.Why);
        Assert.Equal(stood.Position, left.Position);
        Assert.Equal(stood.Points, left.Points);
        Assert.Equal(stood.Played, left.Played);
        Assert.Equal(finished.Season, left.Season);
    }

    /// <summary>
    /// Sacked or gone of your own accord in the middle of a season: the club you left keeps its
    /// row, and nothing of the end of the season is written for it — no finish, no write-up.
    /// </summary>
    [Fact]
    public void A_season_you_resign_from_is_kept_where_it_stood_and_not_as_a_finish()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[1], season: 2026, seed: Seed);
        PlayOn(game, clubs[1], "2027-01-10");
        var stood = game.Table().Single(r => r.ClubId == clubs[1]);

        game.Resign();
        var row = Assert.Single(game.Manager().Seasons);
        Assert.Equal("resigned", row.Why);
        Assert.Equal(stood.Position, row.Position);
        Assert.Contains("Resigned on", db.Connection.ExecuteScalar<string>("SELECT summary FROM career_season"));
        // the season plays out without you, and its end writes nothing more
        PlayOn(game, clubs[1], "2027-07-01");
        Assert.Single(game.Manager().Seasons);
    }
}
