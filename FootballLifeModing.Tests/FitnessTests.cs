using FootballLifeModing.Engine.Sim;
using Xunit.Abstractions;

namespace FootballLifeModing.Tests;

/// <summary>
/// Fitness against real football (Sim.FitnessRules, docs/match-engine.md "Fitness"): what a match
/// takes, what a tired man plays like, how quickly it comes back, and what never rotating costs.
/// </summary>
public class FitnessTests(ITestOutputHelper output)
{
    static Dictionary<long, SquadPlayer> Players(Side a, Side b) => a.Lineup.Filled.Select(x => x.Player).Concat(a.Bench)
        .Concat(b.Lineup.Filled.Select(x => x.Player)).Concat(b.Bench).ToDictionary(p => p.Id);

    /// <summary>A side of one level whose men have staminas from 50 to 90, as a real XI does.</summary>
    static Side Mixed(int level, TeamPlan plan, long from, double fitness = 100)
    {
        var side = MatchCalibrationTests.Side(level, plan, from);
        int[] staminas = [60, 70, 80, 55, 85, 90, 65, 75, 50, 72, 68];
        var xi = side.Lineup.Players.Select((p, i) => p! with { Stamina = staminas[i], Fitness = fitness }).ToList();
        return side with { Lineup = side.Lineup with { Players = xi } };
    }

    [Fact]
    public void A_full_ninety_leaves_men_apart_and_the_bench_is_used_after_the_hour()
    {
        foreach (var plan in new[] { TeamPlan.Default, TeamPlan.Default with { Pressing = Pressing.High, Tempo = Tempo.Fast } })
        {
            var home = Mixed(75, plan, 1);
            var away = Mixed(75, plan, 100);
            var players = Players(home, away);
            var ends = new List<double>(); var keepers = new List<double>();
            var subs = new List<int>(); var subMinutes = new List<int>();
            for (var i = 0; i < 400; i++)
            {
                var s = MatchEngine.Start(i, home, away);
                MatchEngine.Play(s, 90, players, m => new Random(i * 101 + m));
                ends.AddRange(s.Lines.Where(l => l.Started && l.OnPitch && l.Position != Positions.GK).Select(l => l.Fitness));
                keepers.AddRange(s.Lines.Where(l => l.Started && l.OnPitch && l.Position == Positions.GK).Select(l => l.Fitness));
                subs.Add(s.HomeSubs); subs.Add(s.AwaySubs);
                subMinutes.AddRange(s.Events.Where(e => e.Kind == "sub").Select(e => e.Minute));
            }
            ends.Sort();
            double At(double q) => ends[(int)(ends.Count * q)];
            var after60 = subMinutes.Count(m => m > 60) / (double)subMinutes.Count;
            output.WriteLine($"{plan.Pressing}/{plan.Tempo}: full-90 outfield fitness at the whistle p10 {At(0.1):0} median {At(0.5):0} p90 {At(0.9):0}, keepers {keepers.Average():0}; " +
                $"subs a side {subs.Average():0.00}, after the 60th {after60:P0}, median minute {subMinutes.Order().ElementAt(subMinutes.Count / 2)}");
            // about four of five; a pressing side, which tires sooner, nearly all of them
            Assert.InRange(subs.Average(), 3.4, plan == TeamPlan.Default ? 4.4 : 5.0);
            Assert.True(after60 > 0.7, $"only {after60:P0} of changes after the hour");
            Assert.True(keepers.Average() > 70, "keepers tire like outfield men");
            if (plan == TeamPlan.Default)
            {
                // the runners finish on 30-40, centre-backs higher, and men of different engines well apart
                Assert.InRange(At(0.1), 22, 36);
                Assert.InRange(At(0.5), 33, 46);
                Assert.True(At(0.9) - At(0.1) >= 12, "everybody finishes at the same figure");
            }
        }
    }

    /// <summary>What a man who plays every minute starts each match on, over six weeks of a schedule.</summary>
    static List<double> Schedule(int[] gaps, Func<double, double> drain, Func<double, double> night)
    {
        var fit = 100.0;
        var before = new List<double>();
        for (var week = 0; week < 6; week++)
            foreach (var gap in gaps)
            {
                before.Add(fit);
                fit = drain(fit);
                for (var d = 0; d < gap; d++) fit = night(fit);
            }
        return before;
    }

    [Fact]
    public void Two_matches_a_week_are_felt_and_one_is_not()
    {
        // before: 27.5 a full 90, 8 back a day, tiredness from 90 down at 0.04 a level a point
        Func<double, double> oldDrain = f => Math.Max(20, f - 27.5), oldNight = f => Math.Min(100, f + 8);
        Func<double, double> newDrain = f => Math.Max(20, f - FitnessRules.Drain(90, 70)), newNight = f => FitnessRules.Recover(f);
        double OldLevels(double f) => Math.Max(0, 90 - f) * 0.04;
        foreach (var (name, gaps) in new[] { ("weekly", new[] { 7 }), ("Sat–Wed", new[] { 4, 3 }), ("every 3 days", new[] { 3 }) })
        {
            var was = Schedule(gaps, oldDrain, oldNight).Skip(4).Average();
            var now = Schedule(gaps, newDrain, newNight).Skip(4).Average();
            output.WriteLine($"{name,-13} starts on: before {was:0} ({OldLevels(was):0.00} levels down), now {now:0} ({FitnessRules.Levels(now):0.00} levels down)");
        }
        var weekly = Schedule([7], newDrain, newNight).Skip(4).Average();
        var twice = Schedule([4, 3], newDrain, newNight).Skip(4).Average();
        Assert.InRange(weekly, 92, 97);
        Assert.InRange(twice, 50, 62);
        // three days after a full 90 he is still well short; a week, and he is nearly himself
        var three = Enumerable.Range(0, 3).Aggregate(100 - FitnessRules.Drain(90, 70), (f, _) => FitnessRules.Recover(f));
        var week = Enumerable.Range(0, 7).Aggregate(100 - FitnessRules.Drain(90, 70), (f, _) => FitnessRules.Recover(f));
        Assert.InRange(three, 72, 84);
        Assert.InRange(week, 92, 97);
    }

    [Fact]
    public void A_week_of_two_matches_between_two_of_one()
    {
        // Saturday, Wednesday, Saturday, a week, Saturday: what a man who plays every minute starts on
        var before = Schedule([4, 3, 7], f => Math.Max(20, f - FitnessRules.Drain(90, 70)), f => FitnessRules.Recover(f)).Take(4).ToList();
        output.WriteLine("kick-off: " + string.Join(", ", before.Select(f => $"{f:0} ({FitnessRules.Levels(f):0.0} levels down)")));
        Assert.Equal(100, before[0]);
        Assert.InRange(before[1], 82, 90);
        Assert.InRange(before[2], 62, 74);   // the second match of the week
        Assert.InRange(before[3], 78, 88);   // a week on, still not all back
    }

    [Fact]
    public void A_side_that_never_rotates_pays_for_it()
    {
        // an XI that has played every minute of a run of Saturdays and Wednesdays, against the same
        // players fresh. Before the retune it started on 100 and lost nothing
        var tired = Schedule([4, 3], f => Math.Max(20, f - FitnessRules.Drain(90, 70)), f => FitnessRules.Recover(f)).Skip(4).Average();
        var fresh = MatchCalibrationTests.Run(Mixed(75, TeamPlan.Default, 1), Mixed(75, TeamPlan.Default, 100), 2000, seed: 3);
        var worn = MatchCalibrationTests.Run(Mixed(75, TeamPlan.Default, 1, tired), Mixed(75, TeamPlan.Default, 100), 2000, seed: 3);
        output.WriteLine($"never rotated (starts on {tired:0}): home wins {fresh.HomeWins:P0} → {worn.HomeWins:P0}, " +
                         $"goals {fresh.HomeGoals:0.00}–{fresh.AwayGoals:0.00} → {worn.HomeGoals:0.00}–{worn.AwayGoals:0.00}");
        // it costs about a home advantage, not the match
        Assert.InRange(fresh.HomeWins - worn.HomeWins, 0.08, 0.22);
    }

    [Fact]
    public void A_fresh_substitute_is_worth_bringing_on()
    {
        // the last twenty minutes: the same man at 35, and fresh off the bench
        var abilities = PlayerAbilities.Typical(Positions.LB, 75);
        var tired = new Playing(abilities, FitnessRules.General(35), FitnessRules.Legs(35));
        var fresh = new Playing(abilities, 0);
        output.WriteLine($"at 35 he is {fresh.Pace - tired.Pace:0.0} points of pace, {fresh.Marking - tired.Marking:0.0} of marking and {fresh.Passing - tired.Passing:0.0} of passing behind himself fresh");
        // his legs go far more than his touch
        Assert.InRange(fresh.Pace - tired.Pace, 5, 10);
        Assert.InRange(fresh.Passing - tired.Passing, 0.5, 2.5);
    }
}
