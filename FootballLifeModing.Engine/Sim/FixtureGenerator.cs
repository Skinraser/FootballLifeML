namespace FootballLifeModing.Engine.Sim;

public sealed record PlannedFixture(int Round, DateOnly Date, long Home, long Away);

/// <summary>A league season: every club plays every other home and away (the circle method, drawn afresh for each half), on weekend dates.</summary>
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
    /// which gives the first pass. Every later pass plays the same pairings in another order, as
    /// real leagues draw the second half of a season instead of playing the first one again: the
    /// round at step s of the pass is the first pass's round u·s + c, for a stride u and start c
    /// chosen from all of them. A return pass (the second, the fourth) swaps every venue. Of all
    /// the orders, the ones kept are those where nobody plays three running at home or away, pairs
    /// meet again only after a while, and the order is not the old one shifted or turned back
    /// (stride 1 or −1) — unless a league is too small to have anything else — and of the best of
    /// those one is drawn.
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
            var (u, c) = (1, 0);
            if (pass > 0)
            {
                var scored = new List<(double Cost, int U, int C)>();
                for (var uu = 1; uu < m; uu++)
                {
                    if (Gcd(uu, m) != 1) continue;
                    for (var cc = 0; cc < m; cc++) scored.Add((Cost(uu, cc, swap), uu, cc));
                }
                if (scored.Count == 0) scored.Add((0, 1, 0));
                var least = scored.Min(x => x.Cost);
                var pick = scored.Where(x => x.Cost <= least + 2).ToList();
                (_, u, c) = pick[rng.Next(pick.Count)];
            }
            for (var step = 0; step < m; step++)
            {
                var round = circle[(u * step + c) % m].Select(p => swap ? (Home: p.Away, Away: p.Home) : p).ToList();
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

        // how badly a pass in this order sits after the rounds so far
        double Cost(int uu, int cc, bool swapped)
        {
            var cost = uu == 1 || uu == m - 1 ? 40.0 : 0.0;
            var gap = Math.Max(1, m / 2);
            var run = new (int Venue, int Length)[n];
            for (var t = 0; t < n; t++)
            {
                var v = venues[t];
                var (venue, length) = (0, 0);
                foreach (var x in v.Skip(Math.Max(0, v.Count - 2)))
                    if (x != 0) (venue, length) = x == venue ? (venue, length + 1) : (x, 1);
                run[t] = (venue, length);
            }
            for (var step = 0; step < m; step++)
            {
                var at = rounds.Count + step;
                foreach (var p in circle[(uu * step + cc) % m])
                {
                    var (h, a) = swapped ? (p.Away, p.Home) : p;
                    if (places[h] == null || places[a] == null) continue;
                    var apart = at - met[h, a];
                    if (met[h, a] >= 0 && apart <= 1) cost += 50;
                    else if (met[h, a] >= 0 && apart < gap) cost += 3.0 * (gap - apart);
                    Venue(h, 1);
                    Venue(a, -1);
                }
            }
            return cost;

            void Venue(int t, int venue)
            {
                var length = run[t].Venue == venue ? run[t].Length + 1 : 1;
                run[t] = (venue, length);
                if (length == 2) cost += 1;
                else if (length >= 3) cost += 8;
            }
        }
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

    static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);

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
