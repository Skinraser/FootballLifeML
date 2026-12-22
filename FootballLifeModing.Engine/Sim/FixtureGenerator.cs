namespace FootballLifeModing.Engine.Sim;

public sealed record PlannedFixture(int Round, DateOnly Date, long Home, long Away);

/// <summary>A league season: every club plays every other home and away (the circle method; the second half's rounds shuffled), on weekend dates.</summary>
public static class FixtureGenerator
{
    public static List<PlannedFixture> DoubleRoundRobin(IReadOnlyList<long> clubs, int season, Random rng,
        IReadOnlySet<string>? closed = null)
    {
        if (clubs.Count < 2) throw new ArgumentException("a league needs at least two clubs");
        var rounds = Rounds(clubs, 2, rng);
        var dates = MatchDates(season, rounds.Count, closed);
        return rounds.SelectMany((r, i) => r.Select(p => new PlannedFixture(i + 1, dates[i], p.Home, p.Away))).ToList();
    }

    /// <summary>
    /// Every club meets every other <paramref name="meetings"/> times, as rounds of pairings. The
    /// clubs are drawn into the places of the circle method (one place fixed, the rest turning),
    /// which gives the first pass. Every later pass plays the same pairings with its rounds
    /// shuffled, as real leagues draw the second half of a season instead of playing the first one
    /// again — never the old order shifted along or turned back. A return pass (the second, the
    /// fourth) swaps every venue. The shuffle is searched for one where nobody plays three running
    /// at home or away and pairs meet again only after a while.
    /// </summary>
    public static List<List<(long Home, long Away)>> Rounds(IReadOnlyList<long> clubs, int meetings, Random rng)
    {
        var all = new List<List<(long Home, long Away)>>();
        if (clubs.Count < 2) return all;
        var places = clubs.OrderBy(_ => rng.Next()).Select(c => (long?)c).ToList();
        if (places.Count % 2 == 1) places.Add(null);   // a bye
        var n = places.Count;
        var m = n - 1;
        var circle = Circle(n);

        // the season so far, by place: each place's venue in every round (+1 home, −1 away, 0 free)
        // and the round each two places last met in
        var venues = Enumerable.Range(0, n).Select(_ => new List<int>()).ToList();
        var met = new int[n, n];
        for (var a = 0; a < n; a++) for (var b = 0; b < n; b++) met[a, b] = -1;
        var rounds = new List<List<(int Home, int Away)>>();

        for (var pass = 0; pass < Math.Max(1, meetings); pass++)
        {
            var swap = pass % 2 == 1;
            var order = pass == 0 ? Enumerable.Range(0, m).ToArray() : Shuffled(swap);
            foreach (var k in order)
            {
                var round = circle[k].Select(p => swap ? (Home: p.Away, Away: p.Home) : p).ToList();
                var at = rounds.Count;
                foreach (var (h, a) in round)
                {
                    met[h, a] = met[a, h] = at;
                    var real = places[h] != null && places[a] != null;
                    venues[h].Add(real ? 1 : 0);
                    venues[a].Add(real ? -1 : 0);
                }
                rounds.Add(round);
            }
        }
        return rounds.Select(r => r.Where(p => places[p.Home] != null && places[p.Away] != null)
            .Select(p => (places[p.Home]!.Value, places[p.Away]!.Value)).ToList()).ToList();

        // the first pass's rounds in a drawn order, then bettered by swapping two at a time
        // (annealing: a worse swap is sometimes kept early on, so the search does not settle on
        // the first order that cannot be bettered by one swap)
        int[] Shuffled(bool swapped)
        {
            // what the cost of an order reads, worked out once: each round's real pairings as
            // they will be played, when each pair last met, and every place's run of venues so far
            var pairs = circle.Select(r => r.Where(p => places[p.Home] != null && places[p.Away] != null)
                .Select(p => swapped ? (Home: p.Away, Away: p.Home, Met: met[p.Home, p.Away]) : (p.Home, p.Away, Met: met[p.Home, p.Away]))
                .ToArray()).ToArray();
            var startVenue = new int[n];
            var startLength = new int[n];
            for (var t = 0; t < n; t++)
                for (var i = Math.Max(0, venues[t].Count - 2); i < venues[t].Count; i++)
                    if (venues[t][i] is var x and not 0)
                        (startVenue[t], startLength[t]) = x == startVenue[t] ? (x, startLength[t] + 1) : (x, 1);
            var runVenue = new int[n];
            var runLength = new int[n];

            var order = Enumerable.Range(0, m).OrderBy(_ => rng.Next()).ToArray();
            if (m <= 7)
                // few rounds: every order is weighed, the best drawn among those as good
                return Orders(order).Select(o => (Order: o, Cost: Cost(o))).ToList()
                    .MinBy(x => (x.Cost, rng.Next())).Order;
            var cost = Cost(order);
            var best = (Cost: cost, Order: (int[])order.Clone());
            var heat = 5.0;
            for (var i = 0; i < 120 * m; i++)
            {
                var (x, y) = (rng.Next(m), rng.Next(m - 1));
                if (y >= x) y++;
                (order[x], order[y]) = (order[y], order[x]);
                var next = Cost(order);
                if (next <= cost || rng.NextDouble() < Math.Exp((cost - next) / heat)) cost = next;
                else (order[x], order[y]) = (order[y], order[x]);
                if (cost < best.Cost) best = (cost, (int[])order.Clone());
                heat = Math.Max(0.05, heat * 0.995);
            }
            return best.Order;

            // how badly a pass in this order sits after the rounds so far
            double Cost(int[] order)
            {
                var cost = 0.0;
                // two rounds next to each other in the first pass played next to each other
                // again, forwards or back: the start of a shifted or turned-back order
                for (var s = 1; s < m; s++)
                    if ((order[s] - order[s - 1] + m) % m is 1 || (order[s - 1] - order[s] + m) % m is 1) cost += 15;
                var gap = Math.Max(1, m / 2);
                Array.Copy(startVenue, runVenue, n);
                Array.Copy(startLength, runLength, n);
                for (var step = 0; step < m; step++)
                {
                    var at = rounds.Count + step;
                    foreach (var (h, a, last) in pairs[order[step]])
                    {
                        var apart = at - last;
                        if (last >= 0 && apart <= 1) cost += 50;
                        else if (last >= 0 && apart < gap) cost += 3.0 * (gap - apart);
                        Venue(h, 1);
                        Venue(a, -1);
                    }
                }
                return cost;

                void Venue(int t, int venue)
                {
                    var length = runVenue[t] == venue ? runLength[t] + 1 : 1;
                    (runVenue[t], runLength[t]) = (venue, length);
                    if (length == 2) cost += 1;
                    else if (length >= 3) cost += 30;
                }
            }
        }
    }

    // every order of the given items, the first one included
    static IEnumerable<int[]> Orders(int[] items)
    {
        if (items.Length <= 1) { yield return (int[])items.Clone(); yield break; }
        for (var i = 0; i < items.Length; i++)
            foreach (var rest in Orders(items.Where((_, j) => j != i).ToArray()))
                yield return [items[i], .. rest];
    }

    /// <summary>
    /// One pass by the circle method over <paramref name="n"/> places (even): the last place
    /// fixed, round k pairing it with place k and k+d with k−d. The venues alternate so that
    /// every place has at most one pair of matches running at home or away.
    /// </summary>
    static List<List<(int Home, int Away)>> Circle(int n)
    {
        var m = n - 1;
        var pass = new List<List<(int Home, int Away)>>();
        for (var k = 0; k < m; k++)
        {
            var round = new List<(int Home, int Away)> { k % 2 == 0 ? (m, k) : (k, m) };
            for (var d = 1; d <= (m - 1) / 2; d++)
            {
                var (a, b) = ((k + d) % m, (k - d + m) % m);
                round.Add(d % 2 == 1 ? (a, b) : (b, a));
            }
            pass.Add(round);
        }
        return pass;
    }

    /// <summary>
    /// Saturdays from the second weekend of August to late May, spread evenly over the rounds; when
    /// there are more rounds than Saturdays, Tuesdays are added, as a league with a long season
    /// really does play some rounds midweek. The cups take the rest of midweek
    /// (CareerGame.Cups, RoundDay), which is what keeps two rest days between a club's matches.
    /// </summary>
    public static List<DateOnly> MatchDates(int season, int rounds, IReadOnlySet<string>? closed = null) =>
        Spread(new DateOnly(season, 8, 8), new DateOnly(season + 1, 5, 24), rounds, closed);

    /// <summary>
    /// <paramref name="rounds"/> match days between two dates: Saturdays, and Tuesdays as well
    /// when there are more rounds than Saturdays. <paramref name="closed"/> holds the days club
    /// football is not played on — the international windows (Structures.MatchCalendar) — and no
    /// match day falls on one unless the league has no other day left.
    /// </summary>
    public static List<DateOnly> Spread(DateOnly from, DateOnly to, int rounds, IReadOnlySet<string>? closed = null)
    {
        if (rounds < 1) return [];
        if (to < from) to = from;
        var saturdays = Days(from, to, DayOfWeek.Saturday).Where(Open).ToList();
        if (saturdays.Count == 0) saturdays = Days(from, to, DayOfWeek.Saturday).ToList();
        if (saturdays.Count == 0) saturdays = [from];
        var slots = saturdays;
        if (rounds > saturdays.Count)
            slots = saturdays.Concat(Days(from, to, DayOfWeek.Tuesday).Where(Open).Take(rounds - saturdays.Count))
                .Order().ToList();
        if (rounds > slots.Count)
            slots = slots.Concat(Days(from, to, DayOfWeek.Tuesday).Where(d => !Open(d)).Take(rounds - slots.Count))
                .Order().ToList();

        if (rounds == 1) return [slots[0]];
        if (slots.Count == 1) return Enumerable.Repeat(slots[0], rounds).ToList();
        return Enumerable.Range(0, rounds).Select(i => slots[(int)Math.Round(i * (slots.Count - 1) / (double)(rounds - 1))]).ToList();

        bool Open(DateOnly d) => closed == null || !closed.Contains(d.ToString("yyyy-MM-dd"));
    }

    static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to, DayOfWeek day)
    {
        var d = from;
        while (d.DayOfWeek != day) d = d.AddDays(1);
        for (; d <= to; d = d.AddDays(7)) yield return d;
    }
}
