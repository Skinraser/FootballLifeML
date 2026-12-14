using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Your club's money as it moves, not only as it stands at a season's end (docs/economy.md). The
// books kept one row a season, so a screen could draw a season as one point; every Monday after the
// wages the balance and the season's takings and spending so far are written down too, and from
// what the club is reckoned to earn and spend a week the rest of the season is projected: the
// money that will come in — the monthly broadcasting and commercial share, the gate at the home
// matches still to play — against the wages and running costs of the weeks left.
public sealed partial class CareerGame
{
    /// <summary>Writes where your club's books stand today. Run on a Monday, after the wages.</summary>
    internal void KeepFinanceWeek(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        _conn.Execute("""
            INSERT OR REPLACE INTO career_finance_week (club_id, date, season, balance, income, costs,
                                                        in_gate, in_tv, in_commercial, in_prize, in_transfers, out_wages, out_running, out_transfers)
            SELECT club_id, @day, @season, balance, in_gate + in_tv + in_commercial + in_prize + in_transfers,
                   out_wages + out_running + out_transfers,
                   in_gate, in_tv, in_commercial, in_prize, in_transfers, out_wages, out_running, out_transfers
            FROM career_club WHERE club_id = @club
            """, new { club, day = Iso(d), season = YourSeason(c) });
    }

    /// <summary>
    /// Your club's balance week by week, every season's closing balance, and where this season is
    /// heading: a point at the end of each month to come and what it ends on.
    /// </summary>
    public FinanceOutlookView? FinanceOutlook()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return null;
        var label = SeasonLabelOf(club);
        var weeks = _conn.Rows<(string Date, long Season, long Balance, long Income, long Costs)>("""
                SELECT date, season, balance, income, costs FROM career_finance_week WHERE club_id = @club ORDER BY date
                """, new { club })
            .Select(w => new FinanceWeekView(w.Date, label((int)w.Season), w.Balance, w.Income, w.Costs)).ToList();
        // the seasons before the weeks were kept: one point each, on the day the next one opened
        var closes = _conn.Rows<(long Season, long Balance)>(
                "SELECT season, balance FROM career_club_finance WHERE club_id = @club ORDER BY season", new { club })
            .Select(s => new SeasonCloseView(label((int)s.Season), Iso(YourSeasonOpens(c, (int)s.Season + 1).AddDays(-1)), s.Balance))
            .ToList();

        var season = YourSeason(c);
        var ends = YourSeasonOpens(c, season + 1).AddDays(-1);
        var m = _conn.Rows<(long Balance, long Tv, long Commercial, long GateMatch, long Wages, long Running, long Operating)>("""
            SELECT balance, tv_income, commercial_income, gate_match, wage_bill, running_cost, operating_cost
            FROM career_club WHERE club_id = @club
            """, new { club }).FirstOrDefault();
        var weekly = m.Wages + m.Running + m.Operating;
        var monthly = (m.Tv + m.Commercial) / 12;
        var homes = _conn.Rows<string>($"""
            SELECT date FROM fixture f WHERE home_club_id = @club AND home_goals IS NULL AND date > @today AND date <= @ends AND {NotFriendly("f")}
            """, new { club, today = Iso(c.Date), ends = Iso(ends) }).Select(DateOnly.Parse).ToList();

        // walk the days left, month by month, the way the calendar will pay them
        var balance = m.Balance;
        var points = new List<ProjectionPointView>();
        var months = PlayedMonths(club, season);
        var ahead = new Dictionary<string, long[]>(StringComparer.Ordinal);
        long[] Month(DateOnly day)
        {
            var key = day.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            if (!ahead.TryGetValue(key, out var a)) ahead[key] = a = new long[8];
            return a;
        }
        for (var day = c.Date.AddDays(1); day <= ends; day = day.AddDays(1))
        {
            if (day.DayOfWeek == DayOfWeek.Monday) { balance -= weekly; Month(day)[5] += m.Wages; Month(day)[6] += m.Running + m.Operating; }
            if (day.Day == 1) { balance += monthly; Month(day)[1] += m.Tv / 12; Month(day)[2] += m.Commercial / 12; }
            if (homes.Contains(day)) { balance += m.GateMatch; Month(day)[0] += m.GateMatch; }
            if (day.AddDays(1).Day == 1 || day == ends) points.Add(new ProjectionPointView(Iso(day), balance));
        }
        // the month under way is part played, part to come: what is still due in it is added to it
        foreach (var (key, a) in ahead)
        {
            var at = months.FindIndex(x => x.Month == key);
            var next = new FinanceMonthView(key, false, true, a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[0] + a[1] + a[2], a[5] + a[6]);
            if (at < 0) months.Add(next);
            else months[at] = months[at] with
            {
                Gate = months[at].Gate + a[0], Tv = months[at].Tv + a[1], Commercial = months[at].Commercial + a[2],
                Wages = months[at].Wages + a[5], Running = months[at].Running + a[6],
                In = months[at].In + a[0] + a[1] + a[2], Out = months[at].Out + a[5] + a[6], Current = true,
            };
        }
        var mondays = Enumerable.Range(1, Math.Max(0, ends.DayNumber - c.Date.DayNumber))
            .Count(i => c.Date.AddDays(i).DayOfWeek == DayOfWeek.Monday);
        return new FinanceOutlookView(weeks, closes, points, Iso(ends), label(season), m.Balance, balance,
            weekly, monthly, homes.Count, m.GateMatch, mondays, months);
    }

    /// <summary>
    /// The season's months so far, by source: each month is the difference between the last week
    /// written in it and the last before it (the season's figures start at nothing). Weeks written
    /// before the sources were kept give a month its totals only.
    /// </summary>
    List<FinanceMonthView> PlayedMonths(long club, int season)
    {
        var rows = _conn.Rows<(string Date, long Income, long Costs, long? Gate, long? Tv, long? Commercial, long? Prize, long? Sales,
                               long? Wages, long? Running, long? Signings)>("""
            SELECT date, income, costs, in_gate, in_tv, in_commercial, in_prize, in_transfers, out_wages, out_running, out_transfers
            FROM career_finance_week WHERE club_id = @club AND season = @season ORDER BY date
            """, new { club, season }).ToList();
        var months = new List<FinanceMonthView>();
        var prev = new long[10];
        foreach (var g in rows.GroupBy(r => r.Date[..7]))
        {
            var r = g.Last();
            var now = new[] { r.Gate ?? 0, r.Tv ?? 0, r.Commercial ?? 0, r.Prize ?? 0, r.Sales ?? 0, r.Wages ?? 0, r.Running ?? 0, r.Signings ?? 0, r.Income, r.Costs };
            var d = now.Select((v, i) => v - prev[i]).ToArray();
            months.Add(new FinanceMonthView(g.Key, true, r.Gate != null && g.First().Gate != null, d[0], d[1], d[2], d[3], d[4], d[5], d[6], d[7], d[8], d[9]));
            prev = now;
        }
        return months;
    }

    /// <summary>
    /// What each competition earned the club in a season: the gate at its home matches in it, and
    /// the prize money it paid (the league's merit money, each cup's rounds, Europe's), from the
    /// prize lines already worked out for the season's books.
    /// </summary>
    List<EarnedView> EarnedIn(long club, int season, long booksGate, LeaguePrizeView? league, IReadOnlyList<PrizeLineView> cups,
                              IReadOnlyList<PrizeLineView> continental)
    {
        var counted = _conn.Rows<(long? Competition, string? Cup, long? ContMatch, long Gate, long Matches)>("""
            SELECT f.competition_id, CASE WHEN f.cont_match_id IS NULL THEN f.cup END, max(f.cont_match_id), sum(a.gate), count(*)
            FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
            WHERE f.home_club_id = @club AND f.season = @season
            GROUP BY f.competition_id, CASE WHEN f.cont_match_id IS NULL THEN f.cup END, f.cont_match_id IS NOT NULL
            """, new { club, season });
        // each match's gate is kept as it was taken, and the books may since have been rescaled
        // (CareerGame.Money): the season's gate is the books' figure, shared out as the matches took it
        var sum = counted.Sum(g => g.Gate);
        var share = sum > 0 && booksGate > 0 ? (double)booksGate / sum : 1;
        var gates = counted.Select(g => (g.Competition, g.Cup, g.ContMatch, Gate: (long)Math.Round(g.Gate * share), g.Matches)).ToList();
        var earned = new List<EarnedView>();
        var leagueGate = gates.Where(g => g.Competition != null && g.Cup == null && g.ContMatch == null).ToList();
        var leagueName = league?.Competition
                         ?? (leagueGate.FirstOrDefault().Competition is { } lc ? db.NameOf("competition", lc) : null);
        if (leagueName != null)
            earned.Add(new EarnedView(leagueName, "league",
                league == null ? null : $"{Ordinal(league.Position)}{(league.Of > 0 ? $" of {league.Of}" : "")}",
                leagueGate.Sum(g => g.Gate), (int)leagueGate.Sum(g => g.Matches), league?.Prize ?? 0));

        var cupNames = WorldCups().GroupBy(w => w.Cup.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Cup.Name, StringComparer.Ordinal);
        foreach (var cup in cups)
        {
            var g = gates.Where(x => x.Cup != null && x.ContMatch == null && cupNames.GetValueOrDefault(x.Cup) == cup.Name).ToList();
            earned.Add(new EarnedView(cup.Name, "cup", cup.Reached, g.Sum(x => x.Gate), (int)g.Sum(x => x.Matches), cup.Amount));
        }
        // a cup you went out of in its first tie paid nothing, but its gate still counted
        foreach (var g in gates.Where(x => x.Cup != null && x.ContMatch == null).GroupBy(x => cupNames.GetValueOrDefault(x.Cup!) ?? x.Cup!))
            if (earned.All(e => e.Name != g.Key))
                earned.Add(new EarnedView(g.Key, "cup", null, g.Sum(x => x.Gate), (int)g.Sum(x => x.Matches), 0));
        var europeGate = gates.Where(x => x.ContMatch != null).ToList();
        for (var i = 0; i < continental.Count; i++)
            earned.Add(new EarnedView(continental[i].Name, "continental", continental[i].Reached,
                // the gate of the European nights is one figure; it goes with the competition that paid most
                i == 0 ? europeGate.Sum(x => x.Gate) : 0, i == 0 ? (int)europeGate.Sum(x => x.Matches) : 0, continental[i].Amount));
        return earned.OrderByDescending(e => e.Gate + e.Prize).ToList();
    }
}

/// <param name="Income">The season's takings so far, transfers in among them.</param>
/// <param name="Costs">The season's spending so far, transfers out among them.</param>
public sealed record FinanceWeekView(string Date, string Season, long Balance, long Income, long Costs);

/// <summary>A season's closing balance, for the seasons before the weeks were kept.</summary>
public sealed record SeasonCloseView(string Season, string Date, long Balance);

public sealed record ProjectionPointView(string Date, long Balance);

/// <param name="Projection">The balance at the end of each month left, and on the season's last day.</param>
/// <param name="Projected">What the season ends on, as things stand.</param>
/// <param name="WeeklyCosts">Wages and running costs, paid every Monday.</param>
/// <param name="MonthlyIncome">Broadcasting and commercial money, paid on the first of the month.</param>
public sealed record FinanceOutlookView(IReadOnlyList<FinanceWeekView> Weeks, IReadOnlyList<SeasonCloseView> Closes,
                                        IReadOnlyList<ProjectionPointView> Projection, string SeasonEnds, string Season,
                                        long Balance, long Projected, long WeeklyCosts, long MonthlyIncome,
                                        int HomeMatchesLeft, long GateMatch, int WeeksLeft, IReadOnlyList<FinanceMonthView> Months);

/// <summary>
/// One month of the season's money, by source: played (from the weeks kept) or to come (as the
/// club reckons it, without prize money or transfers, which nobody can know). The month under way
/// is played with what is still due in it added. BySource is false for months kept before the
/// sources were, which have only In and Out.
/// </summary>
public sealed record FinanceMonthView(string Month, bool Played, bool BySource, long Gate, long Tv, long Commercial, long Prize,
                                      long Sales, long Wages, long Running, long Signings, long In, long Out)
{
    public bool Current { get; init; }
}

/// <summary>What one competition earned the club in a season.</summary>
/// <param name="Kind">league, cup or continental.</param>
/// <param name="Result">Where it finished or how far it went; null while it is still being played.</param>
/// <param name="Gate">Taken at its home matches.</param>
public sealed record EarnedView(string Name, string Kind, string? Result, long Gate, int HomeMatches, long Prize)
{
    public long Total => Gate + Prize;
}
