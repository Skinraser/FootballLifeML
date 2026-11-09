namespace FootballLifeModing.Engine.Sim;

public sealed record PlannedFixture(int Round, DateOnly Date, long Home, long Away);

/// <summary>A league season: every club plays every other home and away (the circle method), on weekend dates.</summary>
public static class FixtureGenerator
{
    public static List<PlannedFixture> DoubleRoundRobin(IReadOnlyList<long> clubs, int season, Random rng,
        IReadOnlySet<string>? closed = null)
    {
        if (clubs.Count < 2) throw new ArgumentException("a league needs at least two clubs");
        var teams = clubs.OrderBy(_ => rng.Next()).Select(c => (long?)c).ToList();
        if (teams.Count % 2 == 1) teams.Add(null);   // a bye
        var n = teams.Count;
        var firstHalf = new List<List<(long Home, long Away)>>();
        for (var round = 0; round < n - 1; round++)
        {
            var pairs = new List<(long Home, long Away)>();
            for (var i = 0; i < n / 2; i++)
            {
                var a = teams[i];
                var b = teams[n - 1 - i];
                if (a == null || b == null) continue;
                // swap sides every other round so nobody gets a long run at home
                pairs.Add(round % 2 == 0 ^ i == 0 ? (a.Value, b.Value) : (b.Value, a.Value));
            }
            firstHalf.Add(pairs);
            // keep the first team fixed, turn the others one place
            var last = teams[n - 1];
            teams.RemoveAt(n - 1);
            teams.Insert(1, last);
        }
        var rounds = firstHalf.Concat(firstHalf.Select(r => r.Select(p => (Home: p.Away, Away: p.Home)).ToList())).ToList();
        var dates = MatchDates(season, rounds.Count, closed);
        return rounds.SelectMany((r, i) => r.Select(p => new PlannedFixture(i + 1, dates[i], p.Home, p.Away))).ToList();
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
