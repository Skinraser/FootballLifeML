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
        // how much is scored and shot is measured on real squads (RealSquadCalibrationTests): eleven
        // identical players have none of the spread of abilities real duels are won in, and score
        // the better part of a goal less than the squads that actually play. What two sides alike
        // still show is the shape of a match: the home edge, the cards, the set pieces, possession
        var s = Run(Side(70, TeamPlan.Default, 1), Side(70, TeamPlan.Default, 100), 2000);
        output.WriteLine(s.ToString());
        Assert.InRange(s.HomeGoals - s.AwayGoals, 0.1, 0.55);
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
        // 12 levels: in this database England's divisions are about three levels apart, so this is
        // a Premier League side away at a National League one — the FA Cup's third round
        var s = Run(Side(62, TeamPlan.Default, 1), Side(74, TeamPlan.Default, 100), 2000);
        output.WriteLine(s.ToString());
        // the big side wins about 4–0: a duel's gap counts in full up to about ten points
        // (MatchEngine.DuelCap), so twelve levels is close to the most a side can be worth
        Assert.InRange(s.AwayGoals, 3.0, 4.4);
        Assert.InRange(s.HomeGoals, 0.15, 0.6);
        // the giant-killing still happens, now and then
        Assert.InRange(s.HomeWins, 0.002, 0.05);
        // and a hiding is common at this distance without being the rule
        Assert.InRange(s.BigWins, 0.3, 0.6);
        Assert.True(s.MostGoals <= 12, $"a match had {s.MostGoals} goals");
        Assert.Equal(11, s.MostOnPitch);
    }

    [Fact]
    public void A_few_levels_inside_a_league_tell_but_do_not_decide()
    {
        // three levels is a top-four squad against a mid-table one. At home it should win about
        // two matches in three, as such a side does; away it still drops points half the time
        var home = Run(Side(81, TeamPlan.Default, 1), Side(78, TeamPlan.Default, 100), 2000, seed: 1);
        var away = Run(Side(78, TeamPlan.Default, 1), Side(81, TeamPlan.Default, 100), 2000, seed: 2);
        output.WriteLine(home.ToString());
        output.WriteLine(away.ToString());
        Assert.InRange(home.HomeWins, 0.56, 0.70);
        Assert.InRange(1 - away.HomeWins - away.Draws, 0.44, 0.60);
        // and it is a football score, not a rout
        Assert.InRange(home.BigWins, 0.02, 0.12);
    }

    [Fact]
    public void No_way_of_playing_is_worth_a_season_on_its_own()
    {
        // every manager's style against every other, with the same players: what each takes over a
        // season. Instructions are trades — a deep block wins the ball deep, a narrow side gives the
        // flanks away — so none of them should carry a side up the table by itself
        var styles = ManagerStyles.All;
        var points = new double[styles.Count];
        var games = new int[styles.Count];
        const int matches = 120;
        for (var i = 0; i < styles.Count; i++)
        for (var j = 0; j < styles.Count; j++)
        {
            if (i == j) continue;
            var home = Side(78, styles[i].Plan, 1, styles[i].Formation);
            var away = Side(78, styles[j].Plan, 100, styles[j].Formation);
            for (var k = 0; k < matches; k++)
            {
                var r = MatchSim.Play(home, away, new Random(k * 977 + i * 31 + j));
                points[i] += r.HomeGoals > r.AwayGoals ? 3 : r.HomeGoals == r.AwayGoals ? 1 : 0;
                points[j] += r.AwayGoals > r.HomeGoals ? 3 : r.HomeGoals == r.AwayGoals ? 1 : 0;
                games[i]++; games[j]++;
            }
        }
        var season = Enumerable.Range(0, styles.Count).Select(i => (styles[i].Name, Points: 38 * points[i] / games[i])).ToList();
        foreach (var s in season) output.WriteLine($"{s.Name}: {s.Points:0.0} a season");
        var mean = season.Average(s => s.Points);
        // it used to be 63 for counter-attacking and 44 for pressing high
        Assert.All(season, s => Assert.InRange(s.Points, mean - 5, mean + 5));
    }
}
