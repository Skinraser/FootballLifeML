using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Training and the people who run it (docs/training-and-staff.md).</summary>
public class TrainingTests
{
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career(int club = 3)
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[club], season: 2026, seed: 7);
        return (tmp, db, clubs, game);
    }

    [Fact]
    public void A_better_club_coaches_better_and_a_small_one_keeps_fewer_people()
    {
        var big = TrainingRules.Derived(90);
        var small = TrainingRules.Derived(10);
        Assert.True(big.Coach > small.Coach && big.Physio > small.Physio);
        Assert.Equal(4, TrainingRules.CoachCount(90));
        Assert.Equal(1, TrainingRules.CoachCount(10));
        // a club near the bottom has nobody running its youth, which is why its youngsters never become anything
        Assert.False(TrainingRules.Keeps(StaffRole.Youth, 10));
        Assert.True(TrainingRules.Keeps(StaffRole.Youth, 60));
        // and the assistant lends a little to every other job
        Assert.True(big.With(StaffRole.Coach) >= big.Coach);
    }

    [Fact]
    public void Coaching_and_how_hard_they_work_decide_how_fast_players_come_on()
    {
        var good = TrainingRules.Derived(90);
        var none = Coaching.None;
        double Factor(Coaching staff, string intensity) =>
            TrainingRules.GrowthFactor(staff, keeper: false, Emphasis.Balanced, intensity, Positions.CMF, 24);
        Assert.True(Factor(good, Intensity.Normal) > Factor(none, Intensity.Normal));
        Assert.True(Factor(good, Intensity.Hard) > Factor(good, Intensity.Normal));
        Assert.True(Factor(good, Intensity.Light) < Factor(good, Intensity.Normal));
        // work that suits a player brings him on a little faster than work that does not
        var suits = TrainingRules.GrowthFactor(good, false, Emphasis.Defensive, Intensity.Normal, Positions.CB, 24);
        var does_not = TrainingRules.GrowthFactor(good, false, Emphasis.Defensive, Intensity.Normal, Positions.CF, 24);
        Assert.True(suits > does_not);
    }

    [Fact]
    public void Working_them_hard_costs_fitness_and_players()
    {
        var staff = TrainingRules.Derived(60);
        Assert.True(TrainingRules.Recovery(staff, Intensity.Hard) < TrainingRules.Recovery(staff, Intensity.Light));
        Assert.True(TrainingRules.InjuryChance(staff, Intensity.Hard) > TrainingRules.InjuryChance(staff, Intensity.Light));
        // and a better fitness coach makes the same week safer
        Assert.True(TrainingRules.InjuryChance(TrainingRules.Derived(95), Intensity.Hard)
                    < TrainingRules.InjuryChance(TrainingRules.Derived(10), Intensity.Hard));
        // a physio has a player back sooner, and never in no time at all
        Assert.True(TrainingRules.Treated(30, TrainingRules.Derived(95)) < TrainingRules.Treated(30, Coaching.None));
        Assert.True(TrainingRules.Treated(30, TrainingRules.Derived(95)) > 0);
    }

    [Fact]
    public void Your_club_has_the_staff_its_standing_says_it_has_and_a_market_to_hire_from()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var s = game.Staff();
            Assert.NotEmpty(s.Mine);
            Assert.NotEmpty(s.Market);
            Assert.All(s.Mine, m => Assert.True(m.Quality > 0 && m.Wage > 0 && m.Age >= 34));
            // never more of a job than a club will employ
            foreach (var role in s.Roles)
                Assert.True(role.Have <= role.Room, $"{role.Title}: {role.Have} of {role.Room}");
            // a club nobody manages is a number, not a payroll
            Assert.Empty(db.Connection.Query<long>("SELECT id FROM staff WHERE club_id = @club", new { club = clubs[0] }));
        }
    }

    [Fact]
    public void Hiring_and_sacking_move_the_wage_bill()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var money = game.Finance(clubs[3]);
            var before = money.WageBill;
            var s = game.Staff();
            // a job the club has room for, somebody out of work who does it, and wages it can pay
            var man = s.Market
                .Where(m => s.Roles.First(r => r.Role == m.Role).Have < s.Roles.First(r => r.Role == m.Role).Room)
                .Where(m => before + m.Wage <= money.WageBudget)
                .OrderBy(m => m.Wage).First();
            game.Hire(man.Id);
            Assert.Equal(before + man.Wage, game.Finance(clubs[3]).WageBill);
            Assert.Contains(game.Staff().Mine, m => m.Id == man.Id);

            game.Sack(man.Id);
            Assert.Equal(before, game.Finance(clubs[3]).WageBill);
            Assert.DoesNotContain(game.Staff().Mine, m => m.Id == man.Id);
            // and he is back on the market
            Assert.Contains(game.Staff().Market, m => m.Id == man.Id);
        }
    }

    [Fact]
    public void A_club_will_not_employ_two_men_for_a_one_man_job()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var s = game.Staff();
            // fill every one-man job the club has room for, then try to hire another of one
            foreach (var m in s.Market)
            {
                var role = s.Roles.First(r => r.Role == m.Role);
                if (role.Room == 1 && role.Have == 0) { game.Hire(m.Id); s = game.Staff(); }
            }
            var after = game.Staff();
            var taken = after.Roles.First(r => r.Room == 1 && r.Have == 1);
            var another = after.Market.FirstOrDefault(m => m.Role == taken.Role);
            Assert.NotNull(another);
            Assert.Throws<InvalidOperationException>(() => game.Hire(another!.Id));
        }
    }

    [Fact]
    public void The_training_plan_is_kept_and_a_player_can_work_on_his_own_thing()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var t = game.SetTraining(Emphasis.Defensive, Intensity.Hard);
            Assert.Equal(Emphasis.Defensive, t.Emphasis);
            Assert.Equal(Intensity.Hard, t.Intensity);
            // working them harder costs fitness and raises the risk, and the screen says so
            Assert.True(t.InjuryRisk > game.SetTraining(Emphasis.Defensive, Intensity.Light).InjuryRisk);

            var p = game.SquadList().First();
            Assert.Equal(Emphasis.Physical, game.SetFocus(p.Id, Emphasis.Physical).Squad.First(q => q.Id == p.Id).Focus);
            Assert.Throws<ArgumentException>(() => game.SetFocus(p.Id, "sunbathing"));
        }
    }

    [Fact]
    public void A_season_under_good_coaching_brings_more_out_of_a_squad_than_none()
    {
        // the same league, the same seed, the same club: only the coaching differs
        static int Grown(bool coached)
        {
            var (tmp, db, clubs) = CareerTests.League();
            using (tmp)
            using (db)
            {
                new CareerGame(db).Start("Test Manager", clubs[3], season: 2026, seed: 7);
                db.Connection.Execute("UPDATE staff SET quality = @quality WHERE club_id = @club",
                    new { quality = coached ? 95 : 5, club = clubs[3] });
                // a fresh career reads the staff as they are now rather than as they were made
                var game = new CareerGame(db);
                var before = game.SquadList().Where(p => p.Age <= 23).Sum(p => p.Level);
                for (var i = 0; i < 500 && string.CompareOrdinal(game.Info().Date!, "2027-06-30") < 0; i++)
                {
                    if (game.Info().SeasonOver) break;
                    game.SimulateTo("2027-06-30");
                }
                return game.SquadList().Where(p => p.Age <= 23).Sum(p => p.Level) - before;
            }
        }
        Assert.True(Grown(true) > Grown(false), "a well-coached squad should come on further over a season");
    }
}
