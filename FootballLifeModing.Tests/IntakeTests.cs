using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The yearly intake and the summer decision on every academy boy (docs/youth.md, parts 1, 2 and 4).
/// </summary>
public class IntakeTests
{
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career(int club = 3)
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[club], season: 2026, seed: 7);
        return (tmp, db, clubs, game);
    }

    [Fact]
    public void A_bigger_academy_takes_more_boys_but_never_a_crowd()
    {
        Assert.Equal(2, Intake.Count(0, 0.0));
        Assert.Equal(5, Intake.Count(100, 0.4));
        Assert.True(Intake.Count(40, 0.5) is 3 or 4);
        Assert.True(Intake.Count(100, 0.99) <= 6);
    }

    [Fact]
    public void A_boy_starts_near_the_world_s_boys_of_his_age_whatever_his_club()
    {
        var rng = new Random(1);
        var poor = Enumerable.Range(0, 2000).Select(_ => Intake.StartLevel(16, 10, 30, rng)).Average();
        var rich = Enumerable.Range(0, 2000).Select(_ => Intake.StartLevel(16, 95, 80, rng)).Average();
        Assert.InRange(rich - poor, 1.5, 6);
        Assert.InRange(Enumerable.Range(0, 2000).Select(_ => Intake.StartLevel(16, 50, 50, rng)).Average(), 58, 60);
    }

    [Fact]
    public void Talent_is_a_country_s_but_no_country_is_without_it()
    {
        var world = 0.08;
        var brazil = Intake.NationTalent(9000, 1600, world);
        var malta = Intake.NationTalent(300, 2, world);
        var tiny = Intake.NationTalent(5, 1, world);
        Assert.True(brazil > 60, $"Brazil {brazil}");
        Assert.True(malta is > 0 and < 40, $"Malta {malta}");
        // one good man among five does not make a nursery of a country
        Assert.InRange(tiny, 45, 65);
        Assert.Equal(50, Intake.Odds(50, 50));
    }

    [Fact]
    public void A_boy_is_decided_on_by_where_he_would_stand_in_the_squad()
    {
        Assert.Equal(AcademyDecision.Keep, Intake.Decide(16, SquadRole.Starter));
        Assert.Equal(AcademyDecision.Promote, Intake.Decide(17, SquadRole.Prospect));
        Assert.Equal(AcademyDecision.Promote, Intake.Decide(19, SquadRole.Cover));
        Assert.Equal(AcademyDecision.Keep, Intake.Decide(18, SquadRole.Surplus));
        Assert.Equal(AcademyDecision.Release, Intake.Decide(19, SquadRole.Surplus));
    }

    [Fact]
    public void Every_club_takes_boys_into_its_academy_with_their_ceilings_kept()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var day = new DateOnly(2027, 6, 30);
            var made = game.YearlyIntake(day);
            Assert.True(made >= 2 * clubs.Count, $"{made} boys for {clubs.Count} clubs");
            var boys = db.Connection.Query<(long Club, long Level, string Birth, long? Potential)>("""
                SELECT p.club_id, p.level, p.birth_date, g.potential FROM player p LEFT JOIN player_growth g ON g.player_id = p.id
                WHERE p.youth = 1
                """).ToList();
            Assert.Equal(made, boys.Count);
            Assert.All(clubs, c => Assert.Contains(boys, b => b.Club == c));
            Assert.All(boys, b => Assert.True(b.Potential >= b.Level, "a ceiling is never below what he already is"));
            Assert.All(boys, b => Assert.InRange((day.DayNumber - DateOnly.Parse(b.Birth).DayNumber) / 365.25, 15, 17));

            // and the boys are in the academy, not the squad the club picks from
            var club = clubs[3];
            Assert.Equal(boys.Count(b => b.Club == club), game.Academy(club, day).Count);
        }
    }

    [Fact]
    public void The_same_seed_brings_the_same_boys()
    {
        string[] Intake()
        {
            var (tmp, db, _, game) = Career();
            using (tmp)
            using (db)
            {
                game.YearlyIntake(new DateOnly(2027, 6, 30));
                return db.Connection.Query<string>("""
                    SELECT p.name || ' ' || p.level || ' ' || g.potential FROM player p JOIN player_growth g ON g.player_id = p.id
                    WHERE p.youth = 1 ORDER BY p.id
                    """).ToArray();
            }
        }
        Assert.Equal(Intake(), Intake());
    }

    [Fact]
    public void Another_club_signs_the_boys_it_would_keep_and_lets_go_the_nineteen_year_olds_it_would_not()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var day = new DateOnly(2027, 6, 30);
            game.YearlyIntake(day);
            var other = clubs[5];
            // a club two deep everywhere and then some, so a boy has to earn a place to be kept
            var seniors = db.Connection.Query<long>("SELECT id FROM player WHERE club_id = @other AND youth = 0", new { other }).ToList();
            using (var tx = db.Connection.BeginTransaction())
            {
                foreach (var id in seniors)
                {
                    var row = db.Row(Schemas.Player, id, tx).ToDictionary(x => x.Key, x => x.Value);
                    row.Remove("id");
                    row.Remove("level");
                    row["name"] = $"{row["name"]} II";
                    db.Insert(Schemas.Player, row, tx);
                }
                tx.Commit();
            }
            var boys = game.Academy(other, day);
            Assert.True(boys.Count >= 2);
            // one boy far better than anybody at the club, and one hopeless one, both made nineteen
            var star = boys[0].Id;
            var hopeless = boys[1].Id;
            var born = (day.AddYears(-19).AddDays(-30)).ToString("yyyy-MM-dd");
            db.Connection.Execute("UPDATE player SET birth_date = @born WHERE id IN (@star, @hopeless)", new { born, star, hopeless });
            db.Connection.Execute("UPDATE player_growth SET potential = 99 WHERE player_id = @star", new { star });
            db.Connection.Execute("UPDATE player_growth SET potential = 41 WHERE player_id = @hopeless", new { hopeless });
            db.Connection.Execute("UPDATE player SET level = 41 WHERE id = @hopeless", new { hopeless });

            var (promoted, released) = game.AcademyDecisions(day);
            Assert.True(promoted >= 1 && released >= 1, $"{promoted} promoted, {released} released");
            var starNow = db.Connection.QuerySingle<(long Youth, long? Club)>("SELECT youth, club_id FROM player WHERE id = @star", new { star });
            Assert.Equal((0L, (long?)other), starNow);
            Assert.Equal(other, db.Connection.ExecuteScalar<long>("SELECT club_id FROM contract WHERE player_id = @star", new { star }));
            var gone = db.Connection.QuerySingle<(long Youth, long? Club)>("SELECT youth, club_id FROM player WHERE id = @hopeless", new { hopeless });
            Assert.Equal((0L, (long?)null), gone);
        }
    }

    [Fact]
    public void Your_own_boys_wait_for_you()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var day = new DateOnly(2027, 6, 30);
            game.YearlyIntake(day);
            var mine = clubs[3];
            var boy = game.Academy(mine, day)[0].Id;
            db.Connection.Execute("UPDATE player SET birth_date = @born WHERE id = @boy",
                new { born = day.AddYears(-19).AddDays(-30).ToString("yyyy-MM-dd"), boy });
            game.AcademyDecisions(day);
            Assert.Equal(1L, db.Connection.ExecuteScalar<long>("SELECT youth FROM player WHERE id = @boy", new { boy }));
            Assert.Equal(1L, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message WHERE subject LIKE '%join the academy'"));
        }
    }

    [Fact]
    public void An_academy_moves_a_little_a_season_and_never_far_above_its_club()
    {
        // an ordinary year's spending keeps it where the club is
        Assert.Equal(0, Intake.MoneyLift(Intake.AiSpend(10_000_000, 1), 10_000_000, inDebt: false), 3);
        Assert.Equal(-5, Intake.MoneyLift(0, 10_000_000, inDebt: true));
        Assert.True(Intake.MoneyLift(1_000_000_000, 10_000_000, inDebt: false) <= 5);
        // lavish spending for ten seasons: up a few points a year, and no further than the cap
        var rating = 40.0;
        var steps = new List<double>();
        for (var season = 0; season < 10; season++)
        {
            var next = Intake.Move(rating, 40, 5, 10);
            steps.Add(next - rating);
            rating = next;
        }
        Assert.All(steps, x => Assert.InRange(x, 0, Intake.MostAYear));
        Assert.InRange(rating, 45, 40 + Intake.AboveStanding);
        // and nothing put in lets it slide back below the club
        Assert.True(Intake.Move(55, 40, -5, 0) < 55);
    }

    [Fact]
    public void Your_plan_is_paid_each_summer_and_your_focus_shapes_the_intake()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var mine = clubs[3];
            var screen = game.SetAcademyPlan(1_000_000, "Goalkeepers");
            Assert.Equal(1_000_000, screen.Spend);
            Assert.Equal("Goalkeepers", screen.Focus);
            Assert.Throws<InvalidOperationException>(() => game.SetAcademyPlan(0, "Strikers"));
            var before = db.Connection.ExecuteScalar<long>("SELECT balance FROM career_club WHERE club_id = @mine", new { mine });
            var day = new DateOnly(2027, 6, 30);
            game.MoveAcademies(day);
            Assert.Equal(before - 1_000_000, db.Connection.ExecuteScalar<long>("SELECT balance FROM career_club WHERE club_id = @mine", new { mine }));
            game.YearlyIntake(day);
            var keepers = (double)game.Academy(mine, day).Count(p => p.Position == 0);
            var others = clubs.Where(c => c != mine).Average(c => game.Academy(c, day).Count(p => p.Position == 0));
            Assert.True(keepers >= others, $"{keepers} keepers in your intake against {others:0.0} elsewhere");
        }
    }
}
