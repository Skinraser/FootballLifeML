using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The manager market: holding a job, leaving one, and taking another. The world of these tests
/// has no structure files, so no league falls into crisis on its own — the jobs here are put on
/// the market the way the career itself puts one there, which is what the moves are read from.
/// </summary>
public class JobMarketTests
{
    const int Seed = 20260131;

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: Seed);
        return (tmp, db, game, clubs);
    }

    /// <summary>Puts a club on the market and offers you the job, as a club that wanted you would.</summary>
    static long OfferTheJob(WorldDb db, long club, int reputation = 50)
    {
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            VALUES (@club, @competition, '2026-09-01', '2026-09-29', 'between managers', @reputation)
            """, new { club, competition, reputation });
        return db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note)
            VALUES (@club, @competition, 'approach', '2026-09-01', '2026-09-01', '2026-09-15', 'open', 'They want you.')
            RETURNING id
            """, new { club, competition });
    }

    [Fact]
    public void A_career_begins_in_a_job_with_a_spell_of_its_own()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var jobs = game.Jobs();
        Assert.True(jobs.Managing);
        Assert.Null(jobs.UnemployedSince);
        var spell = Assert.Single(jobs.Spells);
        Assert.Null(spell.Ended);
        Assert.Equal("appointed", spell.Why);
        Assert.True(game.Manager().Managing);
    }

    [Fact]
    public void Resigning_leaves_you_between_jobs_and_puts_your_club_on_the_market()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        game.Resign();
        var jobs = game.Jobs();
        Assert.False(jobs.Managing);
        Assert.Equal("2026-07-01", jobs.UnemployedSince);
        Assert.Equal("resigned", Assert.Single(jobs.Spells).Why);
        // the club you walked out on is now looking for a manager, like any other open job
        Assert.Contains(jobs.Vacancies, v => v.ClubId == clubs[0]);
        Assert.False(game.Info().Managing);
    }

    [Fact]
    public void A_manager_not_looking_for_a_club_is_called_only_by_a_club_he_told()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        game.Resign();
        var day = new DateOnly(2026, 7, 6);
        // a second job open, at a club you told you would listen to
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            SELECT id, competition_id, '2026-07-01', '2026-07-29', 'between managers', 40 FROM club WHERE id = @club
            """, new { club = clubs[^1] });
        db.Connection.Execute("INSERT INTO career_watch (club_id, since, interest) VALUES (@club, '2026-07-01', 1)", new { club = clubs[^1] });
        List<long> MayCall()
        {
            var c = game.Require();
            return game.MayCall(c, game.CaseFor(c), day).Jobs.Select(v => v.ClubId).ToList();
        }

        Assert.True(game.Jobs().LookingForClub);
        Assert.Contains(clubs[0], MayCall());
        Assert.Contains(clubs[^1], MayCall());

        var jobs = game.SetLooking("club", false);
        Assert.False(jobs.LookingForClub);
        Assert.True(jobs.LookingForNation);
        Assert.DoesNotContain(clubs[0], MayCall());
        Assert.Contains(clubs[^1], MayCall());

        Assert.True(game.SetLooking("club", true).LookingForClub);
        Assert.Contains(clubs[0], MayCall());
    }

    [Fact]
    public void Your_old_clubs_matches_are_no_longer_yours_once_you_leave()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // in the job, its matches are yours and the screens are built on them
        Assert.NotEmpty(game.Fixtures(clubs[0]));
        Assert.NotNull(game.Home().Next);
        Assert.Equal(clubs[0], game.MyClubId());

        game.Resign();

        // out of it, there is no club of yours at all, so nothing is yours to play
        Assert.Null(game.MyClubId());
        Assert.Null(game.Home().Next);
        Assert.Empty(game.Home().Recent);
        // the league's own fixtures are still readable — you can watch the division you left —
        // but not one of them is marked as yours
        Assert.NotEmpty(game.Fixtures());
        Assert.DoesNotContain(game.Fixtures(), f => f.Yours);
        // and the club still has them: it plays on, they are simply not yours
        Assert.NotEmpty(game.Fixtures(clubs[0]));
    }

    [Fact]
    public void Your_old_clubs_screens_are_no_longer_yours_once_you_leave()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // in the job every club screen is built from the club you run
        Assert.NotEmpty(game.SquadList());
        Assert.NotNull(game.Tactics());
        Assert.NotNull(game.Club());
        var plan = game.Training();
        Assert.NotNull(plan);
        Assert.NotNull(game.Staff());
        Assert.NotNull(game.Home().Board);
        Assert.NotNull(game.Home().Finances);

        game.Resign();

        // out of it they have nothing to show: the club you were last at keeps its own players,
        // its own staff and its own books, and none of them is yours to read any more
        Assert.Empty(game.SquadList());
        Assert.Null(game.Tactics());
        Assert.Null(game.Club());
        Assert.Null(game.Training());
        Assert.Null(game.Staff());
        Assert.Null(game.Home().Board);
        Assert.Null(game.Home().Finances);
        Assert.Empty(game.FinanceHistory());
        Assert.Empty(game.Loans().Out);
        Assert.Empty(game.Offers());
        Assert.DoesNotContain(game.Table(), r => r.Yours);
        // the club is still there to look at by asking for it by name
        Assert.NotEmpty(game.SquadList(clubs[0]));
        // but running it is somebody else's job now
        Assert.Throws<InvalidOperationException>(() => game.AutoPick());
        Assert.Throws<InvalidOperationException>(() => game.SetTraining(plan.Emphasis, plan.Intensity));
        Assert.Throws<InvalidOperationException>(() => game.MatchSquads(game.Fixtures(clubs[0])[0].Id));
    }

    [Fact]
    public void The_world_plays_on_while_you_have_no_club()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        game.Resign();
        // the career never stops for a match of yours now, because none of them is yours
        for (var i = 0; i < 12; i++)
        {
            var r = game.Continue();
            Assert.NotEqual("match", r.Stopped);
        }
        var played = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            """, new { club = clubs[0] });
        // your old club's matches are played for it, like every other club's
        Assert.True(played > 0, "the club you left played no match");
    }

    [Fact]
    public void Taking_a_job_closes_the_spell_you_were_in_and_opens_another()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var offer = OfferTheJob(db, clubs[3]);
        game.AcceptJob(offer);

        var jobs = game.Jobs();
        Assert.True(jobs.Managing);
        Assert.Equal(2, jobs.Spells.Count);
        Assert.Equal("Club 3", jobs.Spells[0].Club);
        Assert.Null(jobs.Spells[0].Ended);
        Assert.Equal("2026-07-01", jobs.Spells[1].Ended);
        Assert.Equal("left for Club 3", jobs.Spells[1].Why);
        Assert.Equal(clubs[3], game.Info().ClubId);
        // the club you left is looking for a manager, and the one you joined no longer is
        Assert.Contains(jobs.Vacancies, v => v.ClubId == clubs[0]);
        Assert.DoesNotContain(jobs.Vacancies, v => v.ClubId == clubs[3]);
        Assert.Empty(jobs.Talking);
    }

    [Fact]
    public void The_squad_you_pick_is_the_one_you_have_just_joined()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        game.AcceptJob(OfferTheJob(db, clubs[3]));
        var picked = db.Connection.Query<long>("""
            SELECT p.club_id FROM career_lineup l JOIN player p ON p.id = l.player_id
            """).Distinct().ToList();
        Assert.Equal([clubs[3]], picked);
    }

    [Fact]
    public void A_job_far_too_big_for_you_takes_your_application_and_turns_it_down()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[5] });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            VALUES (@club, @competition, '2026-07-01', '2026-07-29', 'between managers', 95)
            """, new { club = clubs[5], competition });
        // any job takes an application, however far above you; the screen says before you try how it will go
        var job = game.Jobs().Vacancies.Single(v => v.ClubId == clubs[5]);
        Assert.Equal("no", job.Verdict);
        Assert.Contains("well short", job.Read);
        game.Apply(clubs[5]);
        game.SimulateTo("2026-07-09");
        Assert.Equal("rejected", db.Connection.ExecuteScalar<string>(
            "SELECT status FROM career_job_offer WHERE club_id = @club ORDER BY id DESC LIMIT 1", new { club = clubs[5] }));
    }

    [Fact]
    public void An_application_goes_in_once_and_the_club_answers_within_the_week()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[5] });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            VALUES (@club, @competition, '2026-07-01', '2026-07-29', 'between managers', 45)
            """, new { club = clubs[5], competition });
        var said = game.Apply(clubs[5]);
        Assert.Contains("8 July", said);
        var talking = Assert.Single(game.Jobs().Talking);
        Assert.Equal("application", talking.Kind);
        Assert.Throws<InvalidOperationException>(() => game.Apply(clubs[5]));
    }

    [Fact]
    public void Turning_a_job_down_leaves_it_open_for_somebody_else()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var offer = OfferTheJob(db, clubs[3]);
        game.DeclineJob(offer);
        var jobs = game.Jobs();
        Assert.Empty(jobs.Talking);
        Assert.Contains(jobs.Vacancies, v => v.ClubId == clubs[3]);
        Assert.Equal(clubs[0], game.Info().ClubId);
        Assert.Throws<InvalidOperationException>(() => game.AcceptJob(offer));
    }

    [Fact]
    public void A_managers_record_is_his_spells_and_not_his_clubs()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // a couple of months of your own matches, played at the club you started at
        for (var i = 0; i < 6 && game.Manager().Played == 0; i++) game.SimulateTo("2026-10-01");
        var before = game.Manager().Played;
        Assert.True(before > 0, "no match of yours was played");

        game.AcceptJob(OfferTheJob(db, clubs[3]));
        var after = game.Manager();
        // the matches Club 3 played before you came are not yours
        Assert.Equal(before, after.Played);
        Assert.Equal(before, after.Spells!.Sum(s => s.Record.Played));
    }
}
