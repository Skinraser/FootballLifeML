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
    public void Staff_are_paid_as_their_club_pays_and_far_flatter_than_players()
    {
        // a middling coach against the real medians: about €3k a week in the Premier League
        // (players €80k), about €700–1,000 in League One (players €2.3k), and at a club paying its
        // players €300 a week about what they earn
        Assert.InRange(TrainingRules.Wage(StaffRole.Coach, 50, 82_000), 2_200, 3_600);
        Assert.InRange(TrainingRules.Wage(StaffRole.Coach, 50, 2_300), 550, 1_000);
        Assert.InRange(TrainingRules.Wage(StaffRole.Coach, 50, 300), 200, 400);
        // the same man costs a richer club more, and a better man more at the same club
        Assert.True(TrainingRules.Wage(StaffRole.Coach, 90, 20_000) > TrainingRules.Wage(StaffRole.Coach, 90, 5_000));
        Assert.True(TrainingRules.Wage(StaffRole.Coach, 90, 20_000) > TrainingRules.Wage(StaffRole.Coach, 40, 20_000));
        // the number two above a coach, a physio below
        Assert.True(TrainingRules.Wage(StaffRole.Assistant, 70, 20_000) > TrainingRules.Wage(StaffRole.Coach, 70, 20_000));
        Assert.True(TrainingRules.Wage(StaffRole.Physio, 70, 20_000) < TrainingRules.Wage(StaffRole.Coach, 70, 20_000));
        // a whole top-class coaching team at a club paying €25k a week costs a few percent of a
        // squad's bill, not the two-thirds of it Dynamo Kyiv were once asked for
        var team = new[] { StaffRole.Assistant, StaffRole.Coach, StaffRole.Coach, StaffRole.Coach, StaffRole.Coach,
                           StaffRole.Goalkeeping, StaffRole.Fitness, StaffRole.Physio, StaffRole.Youth }
            .Sum(r => TrainingRules.Wage(r, 95, 25_000));
        Assert.InRange(team, 10_000, 40_000);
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
    public void The_staff_screen_says_what_the_backroom_costs_and_what_it_is_buying()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var s = game.Staff()!;
            // the wage bill on the screen is the club's own, and the backroom is a part of it
            var money = game.Finance(clubs[3]);
            Assert.Equal(money.WageBill, s.WageBill);
            Assert.Equal(money.WageBudget, s.WageBudget);
            Assert.Equal(s.Mine.Sum(m => m.Wage), s.Wages);
            Assert.True(s.Wages > 0 && s.Wages < s.WageBill);
            // every job says what it costs, and the jobs together are the backroom
            Assert.Equal(s.Wages, s.Roles.Sum(r => r.Wages));
            foreach (var role in s.Roles)
                Assert.Equal(s.Mine.Where(m => m.Role == role.Role).Sum(m => m.Wage), role.Wages);
            // a club that employs its own people is coaching about as well as its standing says it
            // should: what the screen marks on each bar is the rest of the world's number
            Assert.All(s.Roles, r => Assert.InRange(r.Standard, 5, 95));
            // and the men going at each job are the best of whoever is out of work at it
            foreach (var role in s.Roles)
                Assert.Equal(s.Market.Where(m => m.Role == role.Role).Select(m => m.Quality).DefaultIfEmpty(0).Max(), role.Best);
        }
    }

    [Fact]
    public void Staff_are_worth_having_and_the_screen_says_by_how_much()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var effect = game.Staff()!.Effect;
            // the point of paying coaches: players come on faster than they would with nobody, which
            // is the one thing a quality out of 100 never tells a manager on its own
            Assert.True(effect.Growth > 100, $"coached players grew at {effect.Growth}% of an uncoached club's");
            Assert.True(effect.GrowthKeeper > 100);
            Assert.True(effect.GrowthYoung > 100);
            // and the rest of the week is theirs too: fitness back overnight, men kept out of the
            // treatment room, injuries cut short, and a potential range you can believe
            Assert.True(effect.Recovery > 0);
            Assert.True(effect.InjuryRisk > 0);
            Assert.True(effect.InjuryWeeks < 115, "a physio has a man back sooner than no physio would");
            Assert.InRange(effect.PotentialSpread, 1, 4);
        }
    }

    [Fact]
    public void Working_the_squad_harder_shows_up_on_the_staff_screen()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            // the screen answers for the week the club is actually having, not for training in the
            // abstract: drive them hard and the same staff bring them on faster and lose more of them
            game.SetTraining(Emphasis.Balanced, Intensity.Light);
            var easy = game.Staff()!.Effect;
            game.SetTraining(Emphasis.Balanced, Intensity.Hard);
            var hard = game.Staff()!.Effect;
            Assert.True(hard.InjuryRisk > easy.InjuryRisk);
            Assert.True(hard.Recovery < easy.Recovery);
        }
    }

    [Fact]
    public void A_better_man_in_a_job_shows_as_a_better_squad()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var s = game.Staff()!;
            // sack whoever is coaching the outfield players and the squad's growth falls away:
            // what the screen promises for a wage is what sacking the man takes back
            var before = s.Effect.Growth;
            foreach (var coach in s.Mine.Where(m => m.Role == StaffRole.Coach).ToList()) game.Sack(coach.Id);
            var after = game.Staff()!.Effect.Growth;
            Assert.True(after < before, $"growth was {before}% with coaches and {after}% without");
            Assert.Equal(0, game.Staff()!.Roles.First(r => r.Role == StaffRole.Coach).Wages);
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
