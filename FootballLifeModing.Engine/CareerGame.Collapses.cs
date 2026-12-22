using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The world's deals that fell through, and the clubs spending past their means
// (docs/world-market-plan.md, item 6). A deal that failed used to leave no trace: the market simply
// went on to the next club. Now one that failed after a club had picked its man is written down
// with the stage and the reason, so the market report can say what loses most deals and the
// Transfer Centre can show it; a club that found nobody is not a collapse. And every club's
// transfer budget is kept as it stood the day a window opened, which is what its spending is
// judged against.
public sealed partial class CareerGame
{
    internal static class CollapseStages
    {
        /// <summary>His club said no, or asked more than the buyer had.</summary>
        public const string Seller = "seller";
        /// <summary>He would not come.</summary>
        public const string Player = "player";
        /// <summary>The buyer could not pay: the fee, or the wage.</summary>
        public const string Money = "money";
    }

    /// <summary>A deal of the world's that fell through, written as it happens.</summary>
    void Collapsed(DateOnly d, long player, long? from, long to, long fee, long wage, string stage, string reason) =>
        _conn.Execute("""
            INSERT INTO career_world_collapse (date, player_id, from_club_id, to_club_id, fee, wage, stage, reason)
            VALUES (@date, @player, @from, @to, @fee, @wage, @stage, @reason)
            """, new { date = Iso(d), player, from, to, fee, wage, stage, reason });

    /// <summary>The collapses of seasons before the last go: they are kept for the report and the Transfer Centre, not for ever.</summary>
    void PruneCollapses(DateOnly d) =>
        _conn.Execute("DELETE FROM career_world_collapse WHERE date < @since", new { since = Iso(d.AddYears(-2)) });

    /// <summary>The day a window opens: every club's transfer budget is kept as it stands, to judge its window by.</summary>
    void KeepWindowBudgets() => _conn.Execute("UPDATE career_club SET window_budget = transfer_budget");

    /// <summary>
    /// Whether a club is spending past its means this window: it has paid out more in fees than it
    /// had to spend when the window opened, with what it took in counted, or its wage bill is over
    /// its budget, or its balance has gone below nothing. Read, not stored.
    /// </summary>
    internal (bool Over, long Spent, long Budget) Overspending(long club, DateOnly d)
    {
        var since = SeasonCalendar.WindowOpened(d) is { } o ? Iso(o) : Iso(d);
        var row = _conn.Rows<(long? Budget, long Bill, long Wage, long Balance)>(
            "SELECT window_budget, wage_bill, wage_budget, balance FROM career_club WHERE club_id = @club", new { club }).FirstOrDefault();
        var spent = _conn.ExecuteScalar<long>("SELECT coalesce(sum(fee), 0) FROM transfer WHERE to_club_id = @club AND date >= @since", new { club, since })
                  - _conn.ExecuteScalar<long>("SELECT coalesce(sum(fee), 0) FROM transfer WHERE from_club_id = @club AND date >= @since", new { club, since });
        // a window that opened before its budget was kept (an older save) has no mark to be past
        var budget = row.Budget ?? 0;
        return ((row.Budget != null && spent > budget) || row.Bill > row.Wage || row.Balance < 0, spent, budget);
    }
}
