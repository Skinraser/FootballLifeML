namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// Who sells a club and who buys one (docs/club-and-money-plan.md, item 5). A club changes hands
/// when an owner wants out and a buyer wants in, and both are read off the club: its losses, its
/// debt and a relegation on one side; its country's money, its city, how far it is below what it
/// should be and what it would cost on the other. No dice: the world's seed only breaks ties.
/// </summary>
public static class Takeover
{
    public const string Investor = "investor", Consortium = "consortium", Stripper = "stripper";

    /// <summary>How much the owner wants out, 0-1: losses two seasons running, debt, and going down.</summary>
    /// <param name="debtOfIncome">Debt as a share of a season's income; 0 for a club in credit.</param>
    public static double WantsOut(bool lostTwoSeasons, double debtOfIncome, bool relegated) =>
        Math.Clamp((lostTwoSeasons ? 0.45 : 0) + Math.Clamp(debtOfIncome - 0.25, 0, 1) * 0.7 + (relegated ? 0.35 : 0), 0, 1);

    /// <summary>
    /// How much a buyer wants it, 0-1: a rich country's football, a big city, a club finishing below
    /// what its squad should, and a price not swollen by debt.
    /// </summary>
    /// <param name="countryMoney">What the country's football earns against the richest (CareerGame.MoneyOf), 0-1.</param>
    /// <param name="underAchieved">Places finished below what the squad was expected to, as a share of the league, 0-1.</param>
    public static double Appeal(double countryMoney, bool bigCity, double underAchieved, double debtOfIncome) =>
        Math.Clamp(0.45 * Math.Clamp(countryMoney, 0, 1) + (bigCity ? 0.15 : 0) + 0.4 * Math.Clamp(underAchieved * 3, 0, 1)
                   - 0.2 * Math.Clamp(debtOfIncome, 0, 1), 0, 1);

    /// <summary>A club is sold where wanting out and wanting in together pass this.</summary>
    public const double Threshold = 0.16;

    /// <summary>
    /// Who buys it. Money goes where it can grow: an appealing club of a rich country without much
    /// debt. A club of its own town's players goes to the people of the town. The rest, in trouble
    /// and with little to want, go to a man who wants what can be sold.
    /// </summary>
    public static string OwnerKind(double countryMoney, double appeal, double debtOfIncome, double localShare) =>
        countryMoney >= 0.5 && appeal >= 0.4 && debtOfIncome < 0.5 ? Investor
        : localShare >= 0.55 ? Consortium
        : Stripper;

    /// <summary>What an investor puts in on the day, in seasons of income: half a season to a season and a half.</summary>
    public static double PutIn(double appeal) => 0.5 + Math.Clamp(appeal, 0, 1);

    /// <summary>And what he backs it with every season after, a share of its income, for five seasons.</summary>
    public static double Backing(double appeal) => 0.10 + 0.15 * Math.Clamp(appeal, 0, 1);

    public const int BackingSeasons = 5;

    /// <summary>What the people of the town take off its running costs.</summary>
    public const double ConsortiumSaving = 0.10;

    /// <summary>The names the papers give them; never a real one.</summary>
    public static string NameOf(string kind, string? country, int seed) => kind switch
    {
        Investor => new[] { "an American investment group", "a Gulf investment fund", "a private equity firm", "a tech billionaire" }[Math.Abs(seed) % 4],
        Consortium => country is { Length: > 0 } ? "a consortium of local businessmen" : "a supporters' consortium",
        _ => new[] { "a property developer", "an offshore holding company", "a businessman nobody in the town has met" }[Math.Abs(seed) % 3],
    };
}
