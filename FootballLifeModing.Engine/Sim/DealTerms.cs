namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a fee comes with (docs/transfer-deals-plan.md, 1): the seasons it is paid over, the money
/// that follows only if something happens, and the seller's share of the profit if he is sold on.
/// </summary>
/// <param name="Seasons">The seasons the fee is paid over: 1 is all of it now.</param>
/// <param name="Apps">Paid once he has played <paramref name="AppsAt"/> matches for the buyer.</param>
/// <param name="Goals">Paid once he has scored <paramref name="GoalsAt"/> for the buyer.</param>
/// <param name="Trophy">Paid when the buyer next wins a league, a cup or a continental title with him there.</param>
/// <param name="SellOn">The share of the profit the seller gets when the buyer sells him, in percent.</param>
public sealed record DealTerms(int Seasons = 1, long Apps = 0, int AppsAt = 25, long Goals = 0, int GoalsAt = 10, long Trophy = 0, int SellOn = 0)
{
    public const int MostSeasons = 4, MostSellOn = 30, SellOnStep = 5;

    public static readonly DealTerms None = new();

    /// <summary>A plain fee, all of it now.</summary>
    public bool Plain => Seasons <= 1 && Apps == 0 && Goals == 0 && Trophy == 0 && SellOn == 0;

    /// <summary>What of a fee changes hands on the day he moves; an odd euro is paid first.</summary>
    public long Now(long fee) => fee - Part(fee) * (Seasons - 1);

    /// <summary>What of it is paid on each 1 July after that.</summary>
    public long Part(long fee) => Seasons <= 1 ? 0 : fee / Seasons;

    public void Check()
    {
        if (Seasons is < 1 or > MostSeasons) throw new ArgumentException($"a fee is paid over 1 to {MostSeasons} seasons");
        if (Apps < 0 || Goals < 0 || Trophy < 0) throw new ArgumentException("an add-on can't be negative");
        if ((Apps > 0 && AppsAt < 1) || (Goals > 0 && GoalsAt < 1)) throw new ArgumentException("an add-on needs a number to reach");
        if (SellOn is < 0 or > MostSellOn) throw new ArgumentException($"a share of the next sale is at most {MostSellOn}% of the profit");
    }
}

/// <summary>What one side knows when it counts what a deal's terms are worth to it.</summary>
/// <param name="Need">How badly the seller is short of money, 0 for not at all (Listing.Need).</param>
/// <param name="Playing">The share of the buyer's matches a man of his level would play.</param>
/// <param name="GoalsPerMatch">What he scores a match when he plays.</param>
/// <param name="TitleChance">The chance the buyer wins something in a season, by where its strength stands in its league.</param>
/// <param name="Later">What he could be worth once he has grown into some of what he may become.</param>
/// <param name="YearsToPeak">How far off that is.</param>
/// <param name="Years">The seasons of the contract he would sign.</param>
public readonly record struct DealOutlook(double Need, double Playing, double GoalsPerMatch, double TitleChance, long Later, int YearsToPeak, int Years);

/// <summary>What a deal's terms are worth to a side, beside the fee: nothing here is a roll.</summary>
/// <param name="Wait">What paying it over seasons takes off (never above nothing).</param>
/// <param name="Capped">The add-ons came to more than they will count on promises.</param>
public sealed record DealCount(long Wait, long Apps, long Goals, long Trophy, long SellOn, long Total, bool Capped);

public static class DealCounting
{
    /// <summary>The matches a club plays in a season, near enough.</summary>
    const double Matches = 42;

    /// <summary>However likely a thing is, a promise is not money in the bank.</summary>
    const double Surest = 0.9;

    /// <summary>The most of a fee a seller will count in promises.</summary>
    const double MostPromised = 0.5;

    /// <summary>What a season's wait costs a club at ease, and how much more one in need.</summary>
    const double WaitCost = 0.05, WaitCostInNeed = 0.15;

    /// <summary>What each season until he is at his best takes off a share of the next sale.</summary>
    const double YearsOff = 0.07;

    /// <summary>What a season's delay takes off each later part.</summary>
    public static double WaitRate(double need) => WaitCost + WaitCostInNeed * Math.Clamp(need, 0, 1);

    /// <summary>How likely he is to get to a number he is expected to reach <paramref name="expected"/> of.</summary>
    public static double Reaching(double expected, int target) =>
        target <= 0 ? Surest : Math.Clamp(expected / target / 1.5, 0, 1) * Surest;

    /// <summary>What a share of the profit is worth: nothing for a man who will never sell for more.</summary>
    public static long SellOnWorth(int share, long fee, DealOutlook o) => share <= 0 ? 0 :
        (long)(Math.Max(0, o.Later - fee) * (share / 100.0) * Math.Max(0, 1 - YearsOff * o.YearsToPeak));

    /// <summary>What the parts paid later lose by coming later.</summary>
    public static long WaitLoss(long fee, DealTerms t, double need)
    {
        var loss = 0.0;
        for (var i = 1; i < t.Seasons; i++) loss += t.Part(fee) * WaitRate(need) * i;
        return (long)loss;
    }

    /// <summary>What a seller counts the whole package at, the fee included.</summary>
    public static DealCount Count(long fee, DealTerms t, DealOutlook o)
    {
        // a club that needs the money today counts tomorrow's for half
        var trust = 1 - 0.5 * Math.Clamp(o.Need, 0, 1);
        var played = Matches * o.Playing * Math.Max(1, o.Years);
        var apps = t.Apps * Reaching(played, t.AppsAt) * trust;
        var goals = t.Goals * Reaching(played * o.GoalsPerMatch, t.GoalsAt) * trust;
        var trophy = t.Trophy * Math.Min(Surest, 1 - Math.Pow(1 - Math.Clamp(o.TitleChance, 0, 1), Math.Max(1, o.Years))) * trust;
        var most = fee * MostPromised;
        var promised = apps + goals + trophy;
        var capped = promised > most;
        if (capped) { var k = most / promised; apps *= k; goals *= k; trophy *= k; }
        var share = SellOnWorth(t.SellOn, fee, o) * trust;
        var wait = -WaitLoss(fee, t, o.Need);
        return new DealCount(wait, (long)apps, (long)goals, (long)trophy, (long)share,
            fee + wait + (long)apps + (long)goals + (long)trophy + (long)share, capped);
    }

    /// <summary>The chance of winning something in a season for the side whose strength stands at this place in its league: there is always a cup.</summary>
    public static double TitleChance(int place) =>
        Math.Max(0.02, 0.55 * Math.Pow(0.6, Math.Max(0, place - 1)));
}
