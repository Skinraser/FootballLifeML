using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Where the money goes (docs/economy.md, docs/club-and-money-plan.md item 1).
//
// The budgets are set once a season, on 30 June, from what the club took the season before. Money
// it takes beyond that during the season — a cup run, a European night, prize money, a fuller ground
// than the plan reckoned on — used to go into the bank and reach the budgets only next summer, and
// half of every fee received went to the transfer budget whatever anybody wanted.
//
// You set one standing rule instead: what share of the money beyond the plan goes to the transfer
// budget, what share to wages, and what stays in the bank; and what share of a sale fee reaches the
// budgets at all. With no rule set the club does exactly what it always did. The board decides how
// far the rule may go, from what the club is like, and says so in its own words; its character is
// never shown.
public sealed partial class CareerGame
{
    /// <summary>The share of a sale fee that reaches the budgets with no rule set: half, all of it to transfers.</summary>
    internal const int DefaultSalePc = 50;

    internal sealed record MoneyRuleRow(long ToTransfers, long ToWages, long SalePc, long Season, long Shared);

    /// <summary>
    /// How far the board lets the rule go: the most of a windfall and of a sale fee that may reach the
    /// budgets, in percent, whether any of it may become wages, and how the board puts it.
    /// </summary>
    internal sealed record MoneyBounds(int Windfall, int Sale, bool Wages, string Line);

    MoneyRuleRow? MoneyRuleOf(long club) => _conn.Rows<MoneyRuleRow>("""
        SELECT to_transfers AS ToTransfers, to_wages AS ToWages, sale_pc AS SalePc, season AS Season, shared AS Shared
        FROM career_money_rule WHERE club_id = @club
        """, new { club }).FirstOrDefault();

    /// <summary>
    /// What the board allows, read off the club as its character is. A careful board keeps most of
    /// it and turns none of it into wages while they already take most of the income; a backed one
    /// leaves it to you; a club that lives on selling wants half of every fee kept.
    /// </summary>
    MoneyBounds MoneyBoundsOf(Row c, long club, FinanceView f)
    {
        var b = BoardCharacterOf(club, YourSeason(c)) ?? BoardCharacterToday(c, club, c.Date);
        var income = Math.Max(1, SeasonIncome(club, f));
        if (b.Careful >= 0.6)
        {
            var wages = f.WageBill * 52 <= income * 0.6;
            var month = Math.Max(1.0, f.WageBill * 52 / 12.0);
            var months = (int)Math.Floor(Math.Max(0, f.Balance) / month);
            var line = months < 1
                ? "The board want most of it kept: the bank is less than a month from empty."
                : $"The board want most of it kept: the bank is {months} month{(months == 1 ? "" : "s")} from empty.";
            return new MoneyBounds(30, 30, wages, wages ? line : line + " And none of it on wages: wages are what sink clubs like this one.");
        }
        if (b.Backed >= 0.5)
            return new MoneyBounds(100, 100, true, "The board leave it to you. There is money in the bank.");
        if (b is { Develops: >= 0.5, Careful: >= 0.4 })
            return new MoneyBounds(100, 50, true, "The board want half of every fee kept. Selling is how this club pays its way.");
        return new MoneyBounds(70, 70, true, "The board want some of it kept for a rainy day.");
    }

    /// <summary>
    /// What the club has taken this season beyond what its budgets were planned on: everything it
    /// took from football — the gate, broadcasting, sponsors, prize money — less the plan's share so
    /// far, which is the month's broadcasting and sponsors' money for every 1st since the season
    /// opened and the reckoned gate for every home league match played. Cup and European home gates,
    /// prize money and sponsors' bonuses are not in the plan, so they are all beyond it. It can be
    /// less than nothing: a ground emptier than the plan reckoned on.
    /// </summary>
    long BeyondPlan(Row c, long club, FinanceView f)
    {
        // the books of a career begun mid-season start empty on its first day, and the month's money
        // of that day was never paid into them: the plan is counted from the day after
        var opens = YourSeasonOpens(c, YourSeason(c));
        var began = _conn.ExecuteScalar<string?>("SELECT min(started) FROM career_job") is { } first
            ? DateOnly.ParseExact(first, "yyyy-MM-dd", CultureInfo.InvariantCulture) : opens;
        var from = began >= opens ? began.AddDays(1) : opens;
        var firsts = 0;
        for (var m = new DateOnly(from.Year, from.Month, 1); m <= c.Date; m = m.AddMonths(1))
            if (m >= from) firsts++;
        var homes = _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_club_id = @club AND home_goals IS NOT NULL AND cup IS NULL
              AND cont_match_id IS NULL AND international_id IS NULL AND date >= @from AND date <= @today
            """, new { club, from = Iso(from), today = Iso(c.Date) });
        var planned = firsts * ((f.Income.Tv + f.Income.Commercial) / 12) + homes * f.GateMatch;
        var taken = f.Season.Gate + f.Season.Tv + f.Season.Commercial + f.Season.Prize;
        return taken - planned;
    }

    /// <summary>The rule as it stands, what the board allows, and what this season has shared out.</summary>
    public MoneyRuleView? MoneyRule()
    {
        var c = Require();
        if (!Managing(c) || MyClub(c) is not { } club) return null;
        var f = Finance(club);
        var bounds = MoneyBoundsOf(c, club, f);
        var rule = MoneyRuleOf(club);
        var season = YourSeason(c);
        var shared = rule is { } r && r.Season == season ? r.Shared : 0;
        return new MoneyRuleView((int)(rule?.ToTransfers ?? 0), (int)(rule?.ToWages ?? 0), (int)(rule?.SalePc ?? DefaultSalePc),
            bounds.Windfall, bounds.Sale, bounds.Wages, bounds.Line, Math.Max(0, BeyondPlan(c, club, f)), shared);
    }

    /// <summary>
    /// Sets the rule. Shares are in steps of ten and held to what the board allows: asking for more
    /// is refused with the board's reason, so the screen's stepper stops where the board does.
    /// </summary>
    public MoneyRuleView SetMoneyRule(int toTransfers, int toWages, int salePc)
    {
        var c = Require();
        if (!Managing(c) || MyClub(c) is not { } club) throw new InvalidOperationException("you have no club");
        if (new[] { toTransfers, toWages, salePc }.Any(v => v < 0 || v > 100 || v % 10 != 0))
            throw new InvalidOperationException("a share is a step of ten, from nothing to all of it");
        var bounds = MoneyBoundsOf(c, club, Finance(club));
        if (toTransfers + toWages > bounds.Windfall || salePc > bounds.Sale) throw new InvalidOperationException(bounds.Line);
        if (toWages > 0 && !bounds.Wages) throw new InvalidOperationException(bounds.Line);
        var season = YourSeason(c);
        _conn.Execute("""
            INSERT INTO career_money_rule (club_id, to_transfers, to_wages, sale_pc, season, shared)
            VALUES (@club, @toTransfers, @toWages, @salePc, @season, 0)
            ON CONFLICT(club_id) DO UPDATE SET to_transfers = excluded.to_transfers, to_wages = excluded.to_wages,
                                               sale_pc = excluded.sale_pc
            """, new { club, toTransfers, toWages, salePc, season });
        return MoneyRule()!;
    }

    /// <summary>
    /// The 1st of the month, after the month's money is paid: whatever the club has taken beyond its
    /// plan since the last time is shared out by your rule. A month that falls behind takes nothing
    /// back — budgets that shrink mid-window would break deals already agreed — and the next windfall
    /// first makes the shortfall up. Nothing reaches a budget while the club is in debt: the money
    /// went to paying it.
    /// </summary>
    internal void ShareWindfall(DateOnly d)
    {
        var c = Current;
        if (c == null || !Managing(c) || MyClub(c) is not { } club) return;
        var rule = MoneyRuleOf(club);
        // with nothing to share the high-water mark is still kept, so money left in the bank stays
        // there when the rule changes later rather than being shared after the fact
        if (rule is null) return;
        var season = YourSeason(c);
        var f = Finance(club);
        var beyond = BeyondPlan(c, club, f);
        var shared = rule.Season == season ? rule.Shared : 0;
        var fresh = beyond - shared;
        if (fresh <= 0)
        {
            if (rule.Season != season) KeepShared(club, season, 0);
            return;
        }
        KeepShared(club, season, beyond);
        if (f.Balance < 0 || rule.ToTransfers + rule.ToWages == 0) return;
        var bounds = MoneyBoundsOf(c, club, f);
        var room = ClubFinance.BreakEvenWages(SeasonIncome(club, f)) - f.WageBudget;
        var (transfers, weekly, _) = ClubFinance.SplitWindfall(fresh, (int)rule.ToTransfers, (int)rule.ToWages,
            bounds.Windfall, bounds.Wages, room);
        if (transfers == 0 && weekly == 0) return;
        _conn.Execute("""
            UPDATE career_club SET transfer_budget = transfer_budget + @transfers, wage_budget = wage_budget + @weekly
            WHERE club_id = @club
            """, new { transfers, weekly, club });
        var month = d.AddDays(-1).ToString("MMMM", CultureInfo.InvariantCulture);
        var parts = new List<string>();
        if (transfers > 0) parts.Add($"€{Money(transfers)} to transfers");
        if (weekly > 0) parts.Add($"€{Money(weekly)} a week more for wages");
        Send(d, "finance", $"Money beyond the plan in {month}",
            $"The club took €{Money(fresh)} beyond the plan in {month}: {string.Join(" and ", parts)}, the rest kept.",
            data: new { card = "windfall", month, amount = fresh, transfers, weekly, kept = fresh - transfers - weekly * 52 });
    }

    void KeepShared(long club, int season, long shared) =>
        _conn.Execute("UPDATE career_money_rule SET season = @season, shared = @shared WHERE club_id = @club",
            new { club, season, shared });

    /// <summary>
    /// What of a sale fee reaches your budgets: your sale share, divided between transfers and wages
    /// as your rule divides a windfall (all of it to transfers when the rule sends nothing anywhere),
    /// and held to what the board allows. With no rule set it is half, to transfers, as it always was.
    /// </summary>
    internal (long Transfers, long WagesWeekly) SaleToBudgets(long club, long fee)
    {
        var rule = MoneyRuleOf(club);
        if (rule is null) return (fee / 2, 0);
        var c = Require();
        var f = Finance(club);
        var bounds = MoneyBoundsOf(c, club, f);
        var sale = (int)Math.Min(rule.SalePc, bounds.Sale);
        var ways = rule.ToTransfers + (bounds.Wages ? rule.ToWages : 0);
        var t = ways == 0 ? sale : (int)Math.Round(sale * rule.ToTransfers / (double)ways);
        var w = ways == 0 ? 0 : sale - t;
        var room = ClubFinance.BreakEvenWages(SeasonIncome(club, f)) - f.WageBudget;
        var (transfers, weekly, _) = ClubFinance.SplitWindfall(fee, t, w, 100, bounds.Wages, room);
        return (transfers, weekly);
    }
}

/// <param name="ToTransfers">Your share of money beyond the plan that goes to the transfer budget, in percent.</param>
/// <param name="ToWages">Your share that goes to the wage budget, weighed at a year of wages.</param>
/// <param name="SalePc">The share of a sale fee that reaches the budgets.</param>
/// <param name="MostToBudgets">The most of a windfall the board lets go to the budgets together.</param>
/// <param name="MostOfSales">The most of a sale fee it lets go to them.</param>
/// <param name="WagesAllowed">Whether it lets any of it become wages.</param>
/// <param name="Board">How the board puts it, in its own words.</param>
/// <param name="BeyondPlan">What the club has taken beyond its plan this season.</param>
/// <param name="Shared">What of it has been shared out so far.</param>
public sealed record MoneyRuleView(int ToTransfers, int ToWages, int SalePc, int MostToBudgets, int MostOfSales, bool WagesAllowed,
                                   string Board, long BeyondPlan, long Shared);
