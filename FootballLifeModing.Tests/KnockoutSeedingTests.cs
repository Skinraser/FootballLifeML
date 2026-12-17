using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using static FootballLifeModing.Engine.CareerGame;

namespace FootballLifeModing.Tests;

/// <summary>
/// The first knockout round after a group stage is seeded on the group places and never pairs
/// two teams of one group: a World Cup round of 32 had Brazil meeting the Uzbekistan it had just
/// played in its group.
/// </summary>
public class KnockoutSeedingTests
{
    /// <summary>
    /// A field as the group stage sends it, best seed first: every group's winner, then the
    /// runners-up, then the best thirds (groups numbered from 1, team id = group * 10 + place).
    /// </summary>
    static List<KnockoutSeed> Field(int groups, int perPlace, int thirds, Random rng)
    {
        var seeds = new List<KnockoutSeed>();
        for (var place = 1; place <= perPlace; place++)
            foreach (var g in Enumerable.Range(1, groups).OrderBy(_ => rng.Next()))
                seeds.Add(new KnockoutSeed(g * 10 + place, $"gs/{g}"));
        foreach (var g in Enumerable.Range(1, groups).OrderBy(_ => rng.Next()).Take(thirds))
            seeds.Add(new KnockoutSeed(g * 10 + 3, $"gs/{g}"));
        return seeds;
    }

    static List<(long A, long B)> Ties(List<long> board) =>
        Enumerable.Range(0, board.Count / 2).Select(i => (board[2 * i], board[2 * i + 1])).ToList();

    [Theory]
    [InlineData(12, 2, 8, true)]   // World Cup: 32
    [InlineData(12, 2, 8, false)]
    [InlineData(6, 2, 4, true)]    // Euro, AFCON, Asian Cup: 16
    [InlineData(8, 2, 0, true)]    // Club World Cup: 16
    [InlineData(8, 2, 0, false)]   // Libertadores: 16
    [InlineData(4, 2, 0, false)]   // CAF Champions League: 8
    [InlineData(4, 2, 0, true)]    // Copa América, Gold Cup: 8
    [InlineData(2, 2, 0, true)]    // Caribbean Cup: 4
    public void No_team_meets_its_own_group_and_winners_meet_lower_placed_teams(int groups, int perPlace, int thirds, bool fixedDraw)
    {
        for (var run = 0; run < 200; run++)
        {
            var rng = new Random(run);
            var seeds = Field(groups, perPlace, thirds, rng);
            var board = PlacedBracket(seeds, fixedDraw, rng);
            Assert.Equal(seeds.Select(s => s.Club).Order(), board.Order());
            var group = seeds.ToDictionary(s => s.Club, s => s.Group);
            var rank = seeds.Select((s, i) => (s.Club, i)).ToDictionary(x => x.Club, x => x.i);
            var half = seeds.Count / 2;
            foreach (var (a, b) in Ties(board))
            {
                Assert.NotEqual(group[a], group[b]);
                // one seeded team in every tie
                Assert.True(rank[a] < half ^ rank[b] < half, $"{a} v {b}");
            }
            // a fixed bracket puts group-mates in the two halves of the board: two teams per group
            // into the round always allow it (a drawn round promises no such thing)
            if (thirds == 0 && fixedDraw)
            {
                var top = board.Take(board.Count / 2).Select(c => group[c]).ToList();
                Assert.Equal(top.Count, top.Distinct().Count());
            }
        }
    }

    [Fact]
    public void Group_mates_meet_no_earlier_than_they_must_in_a_world_cup()
    {
        // 12 groups send three teams at most into a board of 16 ties: each group's teams can
        // always sit in different quarters, so none can meet before the quarter-finals
        for (var run = 0; run < 200; run++)
        {
            var rng = new Random(run);
            var seeds = Field(12, 2, 8, rng);
            var board = PlacedBracket(seeds, run % 2 == 0, rng);
            var group = seeds.ToDictionary(s => s.Club, s => s.Group);
            var at = board.Select((c, i) => (c, Tie: i / 2)).ToList();
            foreach (var x in at)
            foreach (var y in at)
                if (x.c != y.c && group[x.c] == group[y.c])
                    Assert.NotEqual(x.Tie / 4, y.Tie / 4); // same quarter of the board
        }
    }

    [Fact]
    public void Associations_are_kept_apart_where_the_stage_asks()
    {
        var seeds = Field(4, 2, 0, new Random(3));
        // winners of groups 1 and 2 from one country, runners-up of 3 and 4 from it too
        string? Nation(long club) => club is 11 or 21 or 32 or 42 ? "BRA" : $"X{club}";
        for (var run = 0; run < 100; run++)
        {
            var board = PlacedBracket(seeds, false, new Random(run), Nation);
            foreach (var (a, b) in Ties(board))
                Assert.False(Nation(a) == "BRA" && Nation(b) == "BRA");
        }
    }

    /// <summary>
    /// A qualifying round (no table behind it) whose file keeps associations apart does so too:
    /// it used to be paired off seeded against unseeded with no look at the clubs' countries.
    /// </summary>
    [Fact]
    public void A_qualifying_round_keeps_associations_apart_and_seeded_meet_unseeded()
    {
        var pool = Enumerable.Range(1, 16).Select(i => (long)i).ToList();
        var strengths = pool.ToDictionary(c => c, c => 100.0 - c);
        // two seeded and two unseeded clubs of one country
        string? Nation(long club) => club is 1 or 3 or 10 or 14 ? "ENG" : $"X{club}";
        for (var run = 0; run < 200; run++)
        {
            var board = SeededBracket(pool, strengths, new Random(run), Nation);
            Assert.Equal(16, board.Distinct().Count());
            foreach (var (a, b) in Ties(board))
            {
                Assert.False(Nation(a) == "ENG" && Nation(b) == "ENG");
                Assert.True((a <= 8) != (b <= 8));
            }
        }
    }

    [Fact]
    public void A_qualifying_round_that_cannot_keep_them_apart_is_still_drawn()
    {
        var pool = Enumerable.Range(1, 4).Select(i => (long)i).ToList();
        var board = SeededBracket(pool, pool.ToDictionary(c => c, c => 10.0 - c), new Random(1), _ => "ENG");
        Assert.Equal(4, board.Distinct().Count());
    }
}

/// <summary>
/// The World Cup's round of 32 keeps 2026's shape — four group winners against runners-up, eight
/// against third-placed teams, four runners-up against each other — with the groups drawn.
/// </summary>
public class WorldCupBracketTests
{
    static StageDef RoundOf32()
    {
        var body = BodyStore.Load(StructureTests.RepoFile("data", "structures", "confederations", "fifa"));
        return body.Competitions.Single(c => c.Id == "wc").Stages.Single(s => s.Id == "wc-r32");
    }

    /// <summary>Every group's winner and runner-up, and eight thirds: team id = group * 10 + place.</summary>
    static List<KnockoutSeed> Field(Random rng)
    {
        var seeds = new List<KnockoutSeed>();
        for (var place = 1; place <= 2; place++)
            for (var g = 1; g <= 12; g++)
                seeds.Add(new KnockoutSeed(g * 10 + place, $"gs/{g}", place));
        foreach (var g in Enumerable.Range(1, 12).OrderBy(_ => rng.Next()).Take(8))
            seeds.Add(new KnockoutSeed(g * 10 + 3, $"gs/{g}", 3));
        return seeds;
    }

    [Fact]
    public void The_round_of_32_has_2026s_shape_and_no_group_rematch()
    {
        var stage = RoundOf32();
        var pairings = new HashSet<(long, long)>();
        for (var run = 0; run < 300; run++)
        {
            var rng = new Random(run);
            var board = ShapedBracket(stage.Bracket!, Field(rng), rng);
            Assert.NotNull(board);
            Assert.Equal(32, board.Distinct().Count());
            var ties = Enumerable.Range(0, 16).Select(i => (A: board[2 * i], B: board[2 * i + 1])).ToList();
            foreach (var t in ties)
            {
                Assert.NotEqual(t.A / 10, t.B / 10);
                pairings.Add(t);
            }
            var kinds = ties.Select(t => $"{t.A % 10}-{t.B % 10}").ToList();
            Assert.Equal(4, kinds.Count(k => k == "1-2"));
            Assert.Equal(8, kinds.Count(k => k == "1-3"));
            Assert.Equal(4, kinds.Count(k => k == "2-2"));
            // group-mates are in different quarters of the board: none meet before the quarter-finals
            var at = board.Select((c, i) => (c, Quarter: i / 8)).ToList();
            foreach (var x in at)
            foreach (var y in at)
                if (x.c != y.c && x.c / 10 == y.c / 10) Assert.NotEqual(x.Quarter, y.Quarter);
        }
        // drawn, not set: Brazil's group winner meets many different opponents over the runs
        Assert.True(pairings.Count(p => p.Item1 == 11) > 10);
    }
}

/// <summary>The Sudamericana pairs by record, not by draw: 9 v 24, 10 v 23 …, then 1 v 16.</summary>
public class RankedBracketTests
{
    [Fact]
    public void The_best_seed_meets_the_worst_and_the_best_two_meet_only_in_the_final()
    {
        var seeds = Enumerable.Range(1, 16).Select(i => new KnockoutSeed(i, null)).ToList();
        var board = RankedBracket(seeds);
        var ties = Enumerable.Range(0, 8).Select(i => (board[2 * i], board[2 * i + 1])).ToList();
        foreach (var (a, b) in ties) Assert.Equal(17, a + b);
        Assert.Equal((1L, 16L), ties[0]);
        Assert.Equal((8L, 9L), ties[1]);
        // 1 and 2 in different halves, 1–4 in different quarters
        int At(long seed) => board.IndexOf(seed) / 2;
        Assert.NotEqual(At(1) < 4, At(2) < 4);
        Assert.Equal(4, new[] { 1L, 2, 3, 4 }.Select(s => At(s) / 2).Distinct().Count());
    }

    [Fact]
    public void The_24_team_tournaments_keep_their_shape()
    {
        foreach (var (folder, id, stage) in new[] { ("uefa", "euro", "euro-r16"), ("caf", "afcon", "afcon-r16"), ("afc", "asian-cup", "ac-r16") })
        {
            var body = BodyStore.Load(StructureTests.RepoFile("data", "structures", "confederations", folder));
            var shape = body.Competitions.Single(c => c.Id == id).Stages.Single(s => s.Id == stage).Bracket!;
            for (var run = 0; run < 100; run++)
            {
                var rng = new Random(run);
                var seeds = new List<KnockoutSeed>();
                for (var place = 1; place <= 2; place++)
                    for (var g = 1; g <= 6; g++) seeds.Add(new KnockoutSeed(g * 10 + place, $"gs/{g}", place));
                foreach (var g in Enumerable.Range(1, 6).OrderBy(_ => rng.Next()).Take(4)) seeds.Add(new KnockoutSeed(g * 10 + 3, $"gs/{g}", 3));
                var board = ShapedBracket(shape, seeds, rng)!;
                var kinds = Enumerable.Range(0, 8).Select(i => (board[2 * i], board[2 * i + 1])).ToList();
                Assert.All(kinds, t => Assert.NotEqual(t.Item1 / 10, t.Item2 / 10));
                Assert.Equal(4, kinds.Count(t => t.Item1 % 10 == 1 && t.Item2 % 10 == 3));
                Assert.Equal(2, kinds.Count(t => t.Item1 % 10 == 1 && t.Item2 % 10 == 2));
                Assert.Equal(2, kinds.Count(t => t.Item1 % 10 == 2 && t.Item2 % 10 == 2));
            }
        }
    }
}
