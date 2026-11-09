using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;
using Xunit.Abstractions;

namespace FootballLifeModing.Tests;

/// <summary>
/// The match engine against real football: thousands of matches, and their averages set against
/// what top leagues produce per team and match (goals ~1.35, shots ~12.5, on target ~4.3,
/// corners ~5, fouls ~11, yellow cards ~2; home wins ~44%, draws ~26%).
/// </summary>
public class MatchCalibrationTests(ITestOutputHelper output)
{
    public static Side Side(int level, TeamPlan plan, long from, string formation = "4-3-3")
    {
        var f = Formations.ByName(formation);
        var ratings = Enumerable.Repeat(1, Schemas.Positions.Length).ToArray();
        SquadPlayer Make(long id, int position) => new(from + id, $"P{from + id}", from, position, level, 25, level, ratings);
        var xi = f.Slots.Select((slot, i) => Make(i, slot.Position)).ToList();
        int[] bench = [Positions.GK, Positions.CB, Positions.LB, Positions.CMF, Positions.AMF, Positions.LWF, Positions.CF];
        return new Side(new Lineup(f, xi), bench.Select((p, i) => Make(11 + i, p)).ToList(), plan);
    }

    public sealed record Summary(int Matches, double HomeGoals, double AwayGoals, double Shots, double OnTarget, double Xg, double Corners,
                                 double Fouls, double Yellows, double Reds, double Possession, double HomeWins, double Draws,
                                 double SecondHalfGoals, int MostGoals, double Penalties, int MostOnPitch, double BigWins, string Kinds = "", double InPlay = 0)
    {
        public override string ToString() =>
            $"{Matches} matches: goals {HomeGoals:0.00}–{AwayGoals:0.00}, per team: shots {Shots:0.0}, on target {OnTarget:0.0}, xG {Xg:0.00}, " +
            $"corners {Corners:0.0}, fouls {Fouls:0.0}, yellows {Yellows:0.00}, reds {Reds:0.000}, penalties {Penalties:0.000}; " +
            $"home possession {Possession:0.0}%, home wins {HomeWins:P0}, draws {Draws:P0}, 2nd-half goals {SecondHalfGoals:P0}, " +
            $"most goals in a match {MostGoals}, wins by 4+ {BigWins:P1}, most on the pitch {MostOnPitch}, ball in play {InPlay:0.0} min\n  shots per team by kind (count, xG, goals): {Kinds}";
    }

    public static Summary Run(Side home, Side away, int matches, int seed = 0)
    {
        double hg = 0, ag = 0, shots = 0, on = 0, xg = 0, corners = 0, fouls = 0, yellows = 0, reds = 0, poss = 0, wins = 0, draws = 0, second = 0, pens = 0, big = 0;
        var most = 0;
        var mostOn = 0;
        var kinds = new Dictionary<string, (double Count, double Xg, double Goals)>();
        double inPlay = 0;
        var players = home.Lineup.Filled.Select(x => x.Player).Concat(home.Bench).Concat(away.Lineup.Filled.Select(x => x.Player)).Concat(away.Bench)
            .ToDictionary(p => p.Id);
        for (var i = 0; i < matches; i++)
        {
            var state = MatchEngine.Start(i, home, away);
            for (var m = 1; m <= 90; m++)
            {
                MatchEngine.Play(state, m, players, minute => new Random(seed * 1_000_003 + i * 101 + minute));
                mostOn = Math.Max(mostOn, Math.Max(state.OnPitch(true).Count(), state.OnPitch(false).Count()));
            }
            var r = MatchEngine.Result(state, players, new Random(i));
            var st = r.Stats!;
            hg += r.HomeGoals; ag += r.AwayGoals;
            shots += st.HomeShots + st.AwayShots; on += st.HomeOnTarget + st.AwayOnTarget; xg += st.HomeXg + st.AwayXg;
            corners += st.HomeCorners + st.AwayCorners; fouls += st.HomeFouls + st.AwayFouls;
            yellows += r.Events.Count(e => e.Kind == "yellow"); reds += r.Events.Count(e => e.Kind == "red");
            poss += st.HomePossession;
            inPlay += state.HomeTally.PossessionMinutes + state.AwayTally.PossessionMinutes;
            wins += r.HomeGoals > r.AwayGoals ? 1 : 0; draws += r.HomeGoals == r.AwayGoals ? 1 : 0;
            second += r.Goals.Count(g => g.Minute > 45);
            pens += state.Chances.Count(c => c.Kind == "penalty");
            foreach (var c in state.Chances)
            {
                var k = kinds.GetValueOrDefault(c.Kind);
                kinds[c.Kind] = (k.Count + 1, k.Xg + c.Quality, k.Goals + (c.Goal ? 1 : 0));
            }
            big += Math.Abs(r.HomeGoals - r.AwayGoals) >= 4 ? 1 : 0;
            most = Math.Max(most, r.HomeGoals + r.AwayGoals);
        }
        var n = (double)matches;
        return new Summary(matches, hg / n, ag / n, shots / n / 2, on / n / 2, xg / n / 2, corners / n / 2, fouls / n / 2, yellows / n / 2,
            reds / n / 2, poss / n, wins / n, draws / n, second / Math.Max(1, hg + ag), most, pens / n / 2, mostOn, big / n,
            string.Join(", ", kinds.OrderByDescending(k => k.Value.Count).Select(k => $"{k.Key} {k.Value.Count / n / 2:0.00}/{k.Value.Xg / n / 2:0.00}/{k.Value.Goals / n / 2:0.00}")), inPlay / n);
    }

    [Fact]
    public void Two_equal_sides_play_like_a_real_league()
    {
        var s = Run(Side(70, TeamPlan.Default, 1), Side(70, TeamPlan.Default, 100), 2000);
        output.WriteLine(s.ToString());
        Assert.InRange(s.HomeGoals + s.AwayGoals, 2.45, 3.05);
        Assert.InRange(s.HomeGoals - s.AwayGoals, 0.1, 0.55);
        Assert.InRange(s.Shots, 10.5, 14.5);
        Assert.InRange(s.OnTarget, 3.6, 5.2);
        // goals and expected goals agree over a season
        Assert.InRange((s.HomeGoals + s.AwayGoals) / 2 / s.Xg, 0.88, 1.12);
        Assert.InRange(s.Corners, 4, 6.5);
        Assert.InRange(s.Fouls, 9, 14);
        Assert.InRange(s.Yellows, 1.4, 2.6);
        Assert.InRange(s.HomeWins, 0.38, 0.5);
        Assert.InRange(s.Draws, 0.2, 0.32);
        Assert.InRange(s.SecondHalfGoals, 0.5, 0.62);
        Assert.InRange(s.Possession, 47, 56);
        Assert.Equal(11, s.MostOnPitch);
    }

    [Fact]
    public void A_much_better_side_wins_but_not_by_cricket_scores()
    {
        // two divisions apart, about 12 levels
        var s = Run(Side(62, TeamPlan.Default, 1), Side(74, TeamPlan.Default, 100), 2000);
        output.WriteLine(s.ToString());
        Assert.InRange(s.AwayGoals, 1.8, 2.9);
        Assert.InRange(s.HomeGoals, 0.45, 1.1);
        Assert.InRange(s.HomeWins, 0.06, 0.2);
        // a cup tie between sides this far apart ends in a hiding now and then, not as a rule
        Assert.InRange(s.BigWins, 0.05, 0.25);
        Assert.True(s.MostGoals <= 10, $"a match had {s.MostGoals} goals");
        Assert.Equal(11, s.MostOnPitch);
    }
}
