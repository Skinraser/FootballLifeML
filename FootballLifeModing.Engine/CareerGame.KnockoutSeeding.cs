using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// The first knockout round after a group stage or league phase is seeded by where the teams
// finished, not by how strong they are: group winners first, then runners-up, then the best
// third-placed, each place ranked across the groups on points, goal difference and goals. Seeded
// meet unseeded, and never a team of their own group — Brazil does not meet the Uzbekistan it
// has just played in the round of 32. Which seeded team meets which unseeded one is drawn —
// unless the file pairs them by record (seeded_by_record: 1 v 16). The ties are then laid out so
// group-mates sit in different parts of the board, meeting as late as the bracket allows; the rounds after
// follow that board (BracketOrder). A stage whose file gives its ties' shape (the World Cup's
// round of 32: four winners against runners-up, eight against third-placed teams, four
// runners-up against each other; StageDef.Bracket) keeps it, the groups in each drawn.

public sealed partial class CareerGame
{
    /// <summary>
    /// A team in a knockout round, best seed first; Group names its group (stage/group), null when
    /// it came from no group, and Place where it finished there (0: from no table).
    /// </summary>
    public sealed record KnockoutSeed(long Club, string? Group, int Place = 0);

    /// <summary>
    /// The round's field in seed order when some of it played a group stage or league phase that
    /// sends teams into this competition — its own, or a sister's (the Libertadores' thirds into
    /// the Sudamericana): its own competition's tables first, by stage (League A's before League
    /// B's), then place, points, goal difference and goals. A team that has come on through a
    /// play-off since keeps that seed (the Champions League's play-off winners rank 9 to 24). The
    /// best of a ranking sent straight to this round (StageDef byes: the CONCACAF Nations League's
    /// four) come before them all; anyone else from no table after them, strongest first. Null
    /// when nobody came from a table.
    /// </summary>
    List<KnockoutSeed>? PlacedSeeds(BodyStructure body, CompetitionDef competition, StageDef stage, int edition, List<long> pool)
    {
        var stages = StagesOf(body);
        var inPool = pool.ToHashSet();
        var placed = new List<(int Order, ContStandingRow Row, string? Group)>();
        var seen = new HashSet<long>();
        var competitions = body.Competitions.OrderBy(c => c.Id == competition.Id ? 0 : 1).ToList();
        var order = 0;
        foreach (var c in competitions)
            for (var i = 0; i < c.Stages.Count; i++)
            {
                var st = c.Stages[i];
                order++;
                if (st.Kind is not ("groups" or "league_phase")) continue;
                if (!st.Out.Any(f => !f.Next && f.Who == "places" && Target(body, stages, f.To) is { } t
                                     && t.Competition.Id == competition.Id)) continue;
                foreach (var r in ContinentalStandings(edition, c.Id, st.Id))
                    if (inPool.Contains(r.ClubId) && seen.Add(r.ClubId))
                        placed.Add((order, r, st.Kind == "groups" ? $"{c.Id}/{st.Id}/{r.Group}" : null));
            }
        if (placed.Count == 0) return null;
        var strengths = Strengths(pool);
        var unplaced = pool.Where(c => !seen.Contains(c))
            .OrderByDescending(c => strengths.GetValueOrDefault(c, DefaultStrength)).ThenBy(c => c)
            .Select(c => new KnockoutSeed(c, null)).ToList();
        var byes = competition.Byes.Any(b => b.To == stage.Id);
        var ranked = placed
            .OrderBy(p => p.Order).ThenBy(p => p.Row.Position).ThenByDescending(p => p.Row.Points)
            .ThenByDescending(p => p.Row.GoalsFor - p.Row.GoalsAgainst).ThenByDescending(p => p.Row.GoalsFor)
            .ThenBy(p => p.Row.Group)
            .Select(p => new KnockoutSeed(p.Row.ClubId, p.Group, p.Row.Position));
        return (byes ? unplaced.Concat(ranked) : ranked.Concat(unplaced)).ToList();
    }

    /// <summary>
    /// Ties by record, as the Sudamericana pairs its play-off and round of 16 (seeded_by_record):
    /// the best seed against the worst, the second against the second-worst, and the ties laid
    /// out as a seeded bracket, so the best two can meet only in the final.
    /// </summary>
    public static List<long> RankedBracket(List<KnockoutSeed> seeds)
    {
        var n = seeds.Count / 2;
        var ties = Enumerable.Range(0, n).Select(i => (A: seeds[i].Club, B: seeds[seeds.Count - 1 - i].Club)).ToList();
        return SeedPositions(n).SelectMany(k => new[] { ties[k].A, ties[k].B }).ToList();
    }

    /// <summary>
    /// The order a seeded bracket puts its ties in, by the seed of each tie (0 the best): 0, 3, 1, 2
    /// for four — the best two can only meet in the final.
    /// </summary>
    static List<int> SeedPositions(int ties)
    {
        var order = new List<int> { 0 };
        while (order.Count < ties)
        {
            var size = order.Count * 2;
            order = order.SelectMany(s => new[] { s, size - 1 - s }).ToList();
        }
        return order.Where(s => s < ties).ToList();
    }

    /// <summary>
    /// The round's ties from the stage's own shape (<see cref="StageDef.Bracket"/>): each tie a
    /// pair of places, "1-3" for a group winner against a third-placed team. Which teams of those
    /// places meet is drawn — never two of one group — and the ties are laid out so group-mates
    /// meet as late as the board allows. Null when the field does not fit the shape (a group stage
    /// short of teams) or no draw keeps every group apart, and the round is then seeded as any other.
    /// </summary>
    public static List<long>? ShapedBracket(List<string> bracket, List<KnockoutSeed> seeds, Random rng)
    {
        var ties = new List<(int A, int B)>();
        foreach (var tie in bracket)
        {
            var two = tie.Split('-', StringSplitOptions.TrimEntries);
            if (two.Length != 2 || !int.TryParse(two[0], out var a) || !int.TryParse(two[1], out var b)) return null;
            ties.Add((a, b));
        }
        var places = ties.SelectMany(t => new[] { t.A, t.B }).GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
        var byPlace = seeds.GroupBy(s => s.Place).ToDictionary(g => g.Key, g => g.OrderBy(_ => rng.Next()).ToList());
        if (places.Count != byPlace.Count || places.Any(p => byPlace.GetValueOrDefault(p.Key)?.Count != p.Value)) return null;

        // the teams drawn into the ties in turn, each of a place the tie wants and of another group
        // than its opponent; where every group sent two at most, also so that each group's two can
        // go in different halves (Splittable)
        var twoAtMost = seeds.Where(s => s.Group != null).GroupBy(s => s.Group).All(g => g.Count() <= 2);
        var used = new HashSet<long>();
        var drawn = new (KnockoutSeed A, KnockoutSeed B)[ties.Count];
        var steps = 0;
        bool Draw(int k, bool split)
        {
            if (k == ties.Count) return !split || Splittable(drawn.ToList());
            if (++steps > 200_000) return false;
            foreach (var x in byPlace[ties[k].A].Where(x => !used.Contains(x.Club)).ToList())
            {
                used.Add(x.Club);
                foreach (var y in byPlace[ties[k].B].Where(y => !used.Contains(y.Club) && (y.Group == null || y.Group != x.Group)).ToList())
                {
                    used.Add(y.Club);
                    drawn[k] = (x, y);
                    if (Draw(k + 1, split)) return true;
                    used.Remove(y.Club);
                }
                used.Remove(x.Club);
            }
            return false;
        }
        if (!(twoAtMost && Draw(0, true)) && !(Reset() && Draw(0, false))) return null;
        return KeepGroupsApart(drawn.OrderBy(_ => rng.Next()).ToList(), rng).SelectMany(t => new[] { t.A.Club, t.B.Club }).ToList();

        bool Reset()
        {
            used.Clear();
            steps = 0;
            return true;
        }
    }

    /// <summary>
    /// The round's ties as a board — the first two teams one tie, the next two the next — from a
    /// field in seed order: the better half seeded, each drawn against one of the other half, never
    /// of its own group (nor of its own association, where <paramref name="association"/> keeps
    /// them apart), unless the field leaves no other way. The layout is then mended so teams of one
    /// group meet as late as it allows; <paramref name="fixedDraw"/> (a bracket, not a draw each
    /// round) also draws them so that each group's two can always go in different halves.
    /// </summary>
    public static List<long> PlacedBracket(List<KnockoutSeed> seeds, bool fixedDraw, Random rng,
                                           Func<long, string?>? association = null)
    {
        var half = seeds.Count / 2;
        var top = seeds.Take(half).ToList();
        var bottom = seeds.Skip(half).Take(half).ToList();
        top = top.OrderBy(_ => rng.Next()).ToList();
        bottom = bottom.OrderBy(_ => rng.Next()).ToList();

        bool SameGroup(KnockoutSeed a, KnockoutSeed b) => a.Group != null && a.Group == b.Group;
        bool SameAssociation(KnockoutSeed a, KnockoutSeed b) =>
            association != null && association(a.Club) is { } x && x == association(b.Club);
        // strictest first: groups and associations apart, then groups only, then anything
        var rules = new List<Func<KnockoutSeed, KnockoutSeed, bool>>
        {
            (a, b) => !SameGroup(a, b) && !SameAssociation(a, b),
            (a, b) => !SameGroup(a, b),
            (_, _) => true,
        };
        // a fixed bracket also pairs them so every group's two teams can go in different halves
        // (A1–B2 with B1–A2, not A1–B2, B1–C2, C1–A2, which no layout can split): a drawn round
        // makes no such promise
        var twoAtMost = seeds.Where(s => s.Group != null).GroupBy(s => s.Group).All(g => g.Count() <= 2);
        List<(KnockoutSeed A, KnockoutSeed B)>? ties = null;
        foreach (var allowed in rules)
            if ((fixedDraw && twoAtMost && (ties = Pair(top, bottom, allowed, Splittable)) != null)
                || (ties = Pair(top, bottom, allowed)) != null) break;
        ties ??= top.Zip(bottom).ToList();

        return KeepGroupsApart(ties, rng).SelectMany(t => new[] { t.A.Club, t.B.Club }).ToList();
    }

    /// <summary>
    /// A knockout round drawn from no table (a qualifying round) whose stage keeps associations
    /// apart, as a board: the stronger half seeded, each drawn against one of the weaker half of
    /// another association — or of any, where the field leaves no other way. Paired off without
    /// it, the file's same_association_apart on such a round was never applied.
    /// </summary>
    public static List<long> SeededBracket(List<long> pool, Dictionary<long, double> strengths, Random rng,
                                           Func<long, string?> association)
    {
        var ordered = pool.OrderByDescending(p => strengths.GetValueOrDefault(p, DefaultStrength)).ThenBy(p => p)
            .Select(c => new KnockoutSeed(c, null)).ToList();
        var half = ordered.Count / 2;
        var top = ordered.Take(half).OrderBy(_ => rng.Next()).ToList();
        var bottom = ordered.Skip(half).Take(half).OrderBy(_ => rng.Next()).ToList();
        var ties = Pair(top, bottom, (a, b) => !(association(a.Club) is { } x && x == association(b.Club)))
                   ?? top.Zip(bottom).ToList();
        return ties.SelectMany(t => new[] { t.Item1.Club, t.Item2.Club }).ToList();
    }

    /// <summary>Each of <paramref name="top"/> against one of <paramref name="bottom"/>, earliest choice first; null when the rule leaves no way.</summary>
    static List<(KnockoutSeed A, KnockoutSeed B)>? Pair(List<KnockoutSeed> top, List<KnockoutSeed> bottom,
                                                       Func<KnockoutSeed, KnockoutSeed, bool> allowed,
                                                       Func<List<(KnockoutSeed A, KnockoutSeed B)>, bool>? accept = null)
    {
        var used = new bool[bottom.Count];
        var with = new int[top.Count];
        var steps = 0;
        bool Place(int i)
        {
            if (i == top.Count) return accept == null || accept(top.Select((t, k) => (t, bottom[with[k]])).ToList());
            if (++steps > 200_000) return false;
            for (var j = 0; j < bottom.Count; j++)
            {
                if (used[j] || !allowed(top[i], bottom[j])) continue;
                used[j] = true;
                with[i] = j;
                if (Place(i + 1)) return true;
                used[j] = false;
            }
            return false;
        }
        return Place(0) ? top.Select((t, i) => (t, bottom[with[i]])).ToList() : null;
    }

    /// <summary>
    /// Whether the ties can be laid out with each group's two teams in different halves: the ties
    /// linked by a shared group make chains and rings, and a ring of an odd number of ties cannot
    /// be split in two.
    /// </summary>
    static bool Splittable(List<(KnockoutSeed A, KnockoutSeed B)> ties)
    {
        var side = new int?[ties.Count];
        var byGroup = ties.SelectMany((t, i) => new[] { (t.A.Group, i), (t.B.Group, i) })
            .Where(x => x.Group != null).GroupBy(x => x.Group).Select(g => g.Select(x => x.i).ToList()).ToList();
        var links = Enumerable.Range(0, ties.Count).Select(_ => new List<int>()).ToList();
        foreach (var g in byGroup.Where(g => g.Count == 2))
        {
            links[g[0]].Add(g[1]);
            links[g[1]].Add(g[0]);
        }
        for (var start = 0; start < ties.Count; start++)
        {
            if (side[start] != null) continue;
            side[start] = 0;
            var queue = new Queue<int>([start]);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                foreach (var next in links[at])
                {
                    if (side[next] == null) { side[next] = 1 - side[at]; queue.Enqueue(next); }
                    else if (side[next] == side[at]) return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// The ties moved round so teams of one group meet as late as the board allows: two in ties
    /// next to each other would meet in the next round, two in opposite halves only in the final.
    /// The layout given is mended first, swap by swap, each kept only when it makes that better,
    /// so a seeded layout is otherwise left alone; where that gets stuck, shuffled layouts are
    /// mended too and the best of all is taken.
    /// </summary>
    static List<(KnockoutSeed A, KnockoutSeed B)> KeepGroupsApart(List<(KnockoutSeed A, KnockoutSeed B)> ties, Random rng)
    {
        var best = Mend(ties.ToList());
        for (var restart = 0; restart < 20; restart++)
        {
            var tried = Mend(ties.OrderBy(_ => rng.Next()).ToList());
            if (tried.Cost < best.Cost) best = tried;
        }
        return best.Board;
    }

    static (List<(KnockoutSeed A, KnockoutSeed B)> Board, long Cost) Mend(List<(KnockoutSeed A, KnockoutSeed B)> board)
    {
        long Cost(int i, int j)
        {
            // the round they would meet in: 1 for the next, more the further apart they sit
            var round = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)(i ^ j));
            long cost = 0;
            foreach (var a in new[] { board[i].A, board[i].B })
            foreach (var b in new[] { board[j].A, board[j].B })
                if (a.Group != null && a.Group == b.Group) cost += 1L << Math.Max(0, 16 - round);
            return cost;
        }
        long At(int k)
        {
            long sum = 0;
            for (var m = 0; m < board.Count; m++)
                if (m != k) sum += Cost(k, m);
            return sum;
        }
        long best = 0;
        for (var k = 0; k < board.Count; k++) best += At(k);
        best /= 2;
        for (var pass = 0; pass < 50 && best > 0; pass++)
        {
            var better = false;
            for (var i = 0; i < board.Count; i++)
            for (var j = i + 1; j < board.Count; j++)
            {
                var before = At(i) + At(j) - Cost(i, j);
                (board[i], board[j]) = (board[j], board[i]);
                var after = At(i) + At(j) - Cost(i, j);
                if (after < before) { best += after - before; better = true; }
                else (board[i], board[j]) = (board[j], board[i]);
            }
            if (!better) break;
        }
        return (board, best);
    }
}
