namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// How big a club is, as the market reads it (docs/world-market-plan.md, item 12): where its wage
/// budget stands among the world's, 0 for the smallest and 1 for the biggest. No label shown
/// anywhere and no fixed figures for what a big or a small club does: the budget decides, and the
/// few rules that differ by size are scaled by this one number.
/// </summary>
public static class Stature
{
    /// <summary>Where a club's wage budget stands among the world's, sorted low to high: the share of clubs it is above.</summary>
    public static double Of(long wageBudget, IReadOnlyList<long> sortedBudgets)
    {
        if (sortedBudgets.Count == 0) return 0.5;
        int low = 0, high = sortedBudgets.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (sortedBudgets[mid] < wageBudget) low = mid + 1;
            else high = mid;
        }
        return low / (double)sortedBudgets.Count;
    }

    /// <summary>
    /// How many young men a club brings on at once for what they will be: two for the smallest,
    /// five for the biggest, which buy talent above their need and lend it out.
    /// </summary>
    public static int TalentsHeld(double stature) => 2 + (int)Math.Round(3 * Math.Clamp(stature, 0, 1));

    /// <summary>
    /// How much bigger a buyer has to be before a club stops asking its key-man premium: a small
    /// club sells its best when a much bigger one comes, as it does in football.
    /// </summary>
    public const double MuchBigger = 0.35;

    /// <summary>Whether a club asks the premium for one of its best men from this buyer.</summary>
    public static bool HoldsOut(bool keyPlayer, double seller, double buyer) => keyPlayer && buyer - seller < MuchBigger;
}
