using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>The managers of the world as people (docs/managers.md, "The men themselves").</summary>
public class ManagerPeopleTests
{
    const int Seed = 20260131;

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: Seed);
        return (tmp, db, game, clubs);
    }

    static DateOnly Today(WorldDb db) => DateOnly.Parse(db.Connection.ExecuteScalar<string>("SELECT game_date FROM career")!);

    [Fact]
    public void Every_other_club_has_one_man_in_its_dugout_playing_the_style_it_was_given()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        Assert.Null(game.ManagerAt(clubs[0]));
        foreach (var club in clubs.Skip(1))
        {
            var man = game.ManagerAt(club);
            Assert.NotNull(man);
            Assert.Equal(game.StyleOf(club).Name, man!.Style);
            Assert.Contains(' ', man.Name);
            Assert.InRange(man.AgeIn(Today(db).Year), 33, 70);
            Assert.Equal(1, db.Connection.ExecuteScalar<long>(
                "SELECT count(*) FROM career_manager_spell WHERE manager_id = @id AND ended IS NULL", new { id = man.Id }));
        }
    }

    [Fact]
    public void A_sacked_man_is_out_of_work_and_his_spell_closed_on_his_record()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.ManagerAt(clubs[3])!;
        game.ManagerLeaves(clubs[3], Today(db), "sacked", "Bottom with a squad built for the top half");
        var after = game.ManagerById(man.Id)!;
        Assert.Equal("free", after.Status);
        Assert.Null(after.ClubId);
        Assert.Equal("sacked", db.Connection.QuerySingle<string>(
            "SELECT how FROM career_manager_spell WHERE manager_id = @id", new { id = man.Id }));
        Assert.Null(game.ManagerAt(clubs[3]));
    }

    [Fact]
    public void A_manager_brings_his_style_and_his_shape_to_the_club_he_joins()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = Today(db);
        var mover = game.ManagerAt(clubs[2])!;
        var different = ManagerStyles.All.First(s => s.Name != game.StyleOf(clubs[4]).Name && s.Formation != game.ShapeOfClub(clubs[4]));
        db.Connection.Execute("UPDATE career_manager SET style = @s WHERE id = @id", new { s = different.Name, id = mover.Id });
        game.ManagerLeaves(clubs[4], day, "sacked");
        game.Appoint(mover.Id, clubs[4], day);

        Assert.Equal(different.Name, game.StyleOf(clubs[4]).Name);
        Assert.Equal(different.Formation, game.ShapeOfClub(clubs[4]));
        Assert.Equal(mover.Id, game.ManagerAt(clubs[4])!.Id);
        // the job he left has nobody in it, and his old spell says why
        Assert.Null(game.ManagerAt(clubs[2]));
        Assert.Equal("left", db.Connection.QuerySingle<string>(
            "SELECT how FROM career_manager_spell WHERE manager_id = @id AND club_id = @club", new { id = mover.Id, club = clubs[2] }));
    }

    [Fact]
    public void A_job_goes_to_a_man_out_of_work_the_country_knows_before_anybody_new()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = Today(db);
        var free = game.ManagerAt(clubs[5])!;
        game.ManagerLeaves(clubs[5], day, "sacked");
        game.ManagerLeaves(clubs[6], day, "sacked");

        // the man out of work is a name in the country, so he is on the list, above the club's own
        // assistant; whoever is best of the men on it has the job, and nobody new is made up for it
        var job = new CareerGame.VacancyRow(clubs[6], null, day.ToString("yyyy-MM-dd"), day.AddDays(30).ToString("yyyy-MM-dd"), "", game.StandingOf(clubs[6], "club"), "club");
        Assert.Contains(game.CandidatesFor(job, day), x => x.Man.Id == free.Id && x.Score >= job.Reputation - 5);
        var before = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_manager");
        game.FillJob(clubs[6], "club", day);
        Assert.Equal(before, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_manager"));
    }

    [Fact]
    public void A_man_out_of_work_turns_down_a_much_smaller_job_at_first_and_takes_it_after_months_out()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = Today(db);
        var man = game.ManagerAt(clubs[2])!;
        game.ManagerLeaves(clubs[2], day, "sacked");
        db.Connection.Execute("UPDATE career_manager SET born = @born, nation_id = NULL WHERE id = @id", new { born = day.Year - 45, id = man.Id });
        man = game.ManagerById(man.Id)!;
        var k = game.ManagerCaseFor(man, day);
        CareerGame.VacancyRow Job(int size) => new(clubs[6], null, "2026-08-01", "2026-09-01", "", size, "club");

        Assert.True(game.WouldTake(man, k, Job(k.StepFrom), -1, day));
        Assert.False(game.WouldTake(man, k, Job(k.StepFrom - 30), -1, day));
        // forty months later he is less proud
        var later = day.AddMonths(40);
        Assert.True(game.WouldTake(man, k, Job(k.StepFrom - 30), -1, later));
    }

    [Fact]
    public void A_notable_player_with_the_drive_for_it_comes_back_as_a_manager_in_the_style_he_played()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = Today(db);
        var player = db.Connection.Query<long>("SELECT id FROM player ORDER BY id").First(id =>
        {
            var who = Personality.Of(Seed, id);
            return (who.AmbitionShare + who.DeterminationShare + who.ProfessionalismShare) / 3 >= CareerGame.ManagerDrive;
        });
        var passer = Abilities(lowPass: 96, tightPossession: 94, ballControl: 92);
        var p = new SquadPlayer(player, "Marco Passer", 0, Positions.CMF, 80, 35, 50, [], Abilities: passer);
        using (var tx = db.Connection.BeginTransaction())
        {
            game.PlayersIntoManagement([(p, 84), (p with { Id = player + 1, Name = "Nobody Special" }, 70)], day, tx);
            tx.Commit();
        }
        var made = db.Connection.Query<(string Name, string Style, long Reputation, string Status)>(
            "SELECT name, style, reputation, status FROM career_manager WHERE player_id IS NOT NULL").ToList();
        var man = Assert.Single(made);
        Assert.Equal("Marco Passer", man.Name);
        Assert.Equal("Possession", man.Style);
        Assert.Equal("free", man.Status);
        Assert.InRange(man.Reputation, 40, 60);
    }

    [Fact]
    public void A_man_stops_at_the_oldest_age_whatever_else()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = Today(db);
        var man = game.ManagerAt(clubs[1])!;
        db.Connection.Execute("UPDATE career_manager SET born = @born WHERE id = @id",
            new { born = day.Year - CareerGame.OldestManager, id = man.Id });
        game.ManagersSummer(day, day.Year);
        Assert.Equal("retired", game.ManagerById(man.Id)!.Status);
        // and the job he leaves does not stay empty for long: it is open, or already filled
        Assert.True(game.ManagerAt(clubs[1]) != null
                    || db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy WHERE club_id = @c", new { c = clubs[1] }) == 1);
    }

    static PlayerAbilities Abilities(int lowPass = 50, int tightPossession = 50, int ballControl = 50) =>
        new(50, ballControl, 50, tightPossession, lowPass, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50);

    [Fact]
    public void A_sacking_and_an_appointment_in_your_league_are_news_and_show_on_the_screens()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = Today(db);
        var mover = game.ManagerAt(clubs[2])!;
        game.ManagerLeaves(clubs[4], day, "sacked", "Bottom with a squad built for the top half");
        game.Appoint(mover.Id, clubs[4], day);

        var news = db.Connection.Query<(string Subject, string Data)>(
            "SELECT subject, data FROM message WHERE kind = 'news' AND data LIKE '%\"card\":\"manager\"%'").ToList();
        Assert.Contains(news, n => n.Subject.Contains("sack"));
        Assert.Contains(news, n => n.Subject.Contains(mover.Name) && n.Data.Contains("\"stage\":\"appointed\""));

        // the dugout on the club's page and on match day: the man, his style, how long he has had it
        var dugout = game.ManagerOf(clubs[4])!;
        Assert.Equal(mover.Id, dugout.ManagerId);
        Assert.Equal(mover.Name, dugout.Name);
        Assert.Equal(game.StyleOf(clubs[4]).Name, dugout.Style);
        Assert.NotNull(dugout.Read);
        Assert.Null(game.ManagerOf(clubs[0]));

        // his page: in charge at the new club, both spells in his record
        var page = game.ManagerProfile(mover.Id)!;
        Assert.Equal(clubs[4], page.ClubId);
        Assert.Contains(page.Record, r => r.ClubId == clubs[4]);
        Assert.Contains(page.Record, r => r.ClubId == clubs[2]);

        // the World's list: the sacked man is out of work, the mover in work
        var rows = game.Managers().Rows;
        Assert.Equal("work", rows.Single(r => r.Id == mover.Id).Group);
        Assert.Contains(rows, r => r.Group == "free" && r.Note!.StartsWith("Sacked"));
    }
}
