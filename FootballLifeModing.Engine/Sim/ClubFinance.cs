namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a club earns, what it costs to run, and what it may spend next season (docs/economy.md).
///
/// There is no attendance, sponsorship or television data for twelve thousand clubs, so income is
/// worked out from the two things the database does know: what the squad is worth
/// (<see cref="Economy.Value"/> over its players) and which league it plays in — the league's
/// level in its country's pyramid, and how strong that country is, which is the average squad
/// value of the clubs in its top division ("the country's pull").
///
/// Everything here is a pure function of those numbers, so it can be tested and tuned in one
/// place. <see cref="CareerGame"/> decides when each one is paid.
/// </summary>
public static class ClubFinance
{
    /// <summary>A season's gate, as a share of what the squad is worth, before the league's level.</summary>
    public const double GateOfValue = 0.06;
    /// <summary>Sponsors, merchandise and whoever owns the club, as a share of what the squad is worth.</summary>
    public const double CommercialOfValue = 0.22;
    /// <summary>What it costs to turn up: the travelling, the matchday staff, as a share of the wage bill.</summary>
    public const double RunningOfWages = 0.35;

    /// <summary>
    /// The rest of what a club pays to be the club it is — the ground, the academy, the offices,
    /// and above all the transfer fees it is still writing off — as a share of a season's income.
    /// It is read off income rather than off the wage bill because that is how those costs really
    /// behave: a club with a two-hundred-million turnover carries a stadium, an academy and five
    /// years of amortised fees, and one with a two-million turnover carries almost none of it.
    /// Charging all of it per wage euro, as this used to, got both ends wrong at once — the big
    /// clubs paid far too little and the small ones far too much (docs/economy.md).
    /// </summary>
    public static double OperatingShare(long income) =>
        Math.Clamp(0.05 + 0.15 * (income / OperatingScale), 0.05, 0.20);

    /// <summary>The turnover a club carries the whole of those costs by.</summary>
    const double OperatingScale = 1.0e8;

    /// <summary>A season's operating costs, beside the wages and what they drag with them.</summary>
    public static long Operating(long income) => Economy.Round(income * OperatingShare(income));
    /// <summary>How much of a season's income may go on wages.</summary>
    public const double WageShare = 0.55;
    /// <summary>How much of a season's income may go on fees.</summary>
    public const double TransferShare = 0.15;
    /// <summary>How much of the money already in the bank may go on fees.</summary>
    public const double BalanceShare = 0.40;
    /// <summary>
    /// The wage budget is never less than this much of the bill the club already pays. A club
    /// whose budget fell under its own wages could never sign anyone again, not even a
    /// replacement for a player who left, and the world's market would quietly stop.
    /// </summary>
    public const double WageFloor = 1.15;
    /// <summary>The transfer budget is never less than this much of what the squad is worth.</summary>
    public const double TransferFloor = 0.05;
    /// <summary>How full a ground is on an ordinary day.</summary>
    public const double FillRate = 0.62;
    /// <summary>The home matches a season's gate is divided over.</summary>
    public const int HomeMatches = 19;
    /// <summary>
    /// What one continental match pays each club in it, as a share of what the competition's own
    /// entrants earn. It is the competition that pays, not the club that earns: that is what
    /// makes a European run worth a fortune to a small club and a useful season to a big one,
    /// which is how the money really falls (docs/economy.md).
    /// </summary>
    public const double ContinentalShare = 0.025;
    /// <summary>What a league pays out in prize money, as a share of its clubs' television money.</summary>
    public const double PrizeOfTv = 0.35;

    // Broadcasting against the country's pull. Both numbers were fitted to squad values that
    // were wrong down the pyramid; with the values recalibrated the pulls spread much further
    // apart, and an exponent of 1.45 turned a five-fold difference in squad value into a
    // ten-fold difference in television money. The Eredivisie came out on a twelfth of the
    // Bundesliga's deal (docs/economy.md).
    const double TvScale = 0.0895, TvExponent = 1.163;

    /// <summary>A season's income, by where it comes from.</summary>
    public sealed record Income(long Gate, long Tv, long Commercial)
    {
        public long Total => Gate + Tv + Commercial;
        public static readonly Income None = new(0, 0, 0);
    }

    /// <summary>
    /// What a club takes in over a season. <paramref name="level"/> is its league's level in the
    /// country's pyramid (1 is the top), <paramref name="countryPull"/> the average squad value
    /// of that country's top division.
    /// </summary>
    public static Income Of(long squadValue, int level, double countryPull)
    {
        var tier = Math.Clamp(level, 1, 8);
        var pull = Math.Max(0.05, countryPull / 1e6);
        return new Income(
            // the gate is not divided by the level: what a club takes at the turnstile is already
            // carried by what its squad is worth, and dividing by the level as well counted the
            // drop down a pyramid twice over
            Economy.Round(squadValue * GateOfValue),
            // broadcasting falls away fast down a pyramid, because it really does: a country's
            // second division earns a fraction of its first, and its fourth next to nothing
            Economy.Round(TvScale * Math.Pow(pull, TvExponent) * 1e6 / Math.Pow(tier, 3)),
            Economy.Round(squadValue * CommercialOfValue));
    }

    /// <summary>What the ground holds, from what the squad is worth.</summary>
    public static int Capacity(long squadValue) =>
        (int)Math.Clamp(Math.Round(800 + 2400 * Math.Pow(Math.Max(0.01, squadValue / 1e6), 0.45)), 500, 90_000);

    /// <summary>What a home match brings in: a season's gate over the matches it is taken at.</summary>
    public static long GatePerMatch(long gate) => Economy.Round(gate / (double)HomeMatches);

    /// <summary>
    /// What one head through the turnstile is worth — derived, so that a believable crowd at a
    /// believable price comes to the season's gate above rather than to some other figure.
    /// </summary>
    public static long Ticket(long gate, int capacity) =>
        Math.Max(1, (long)Math.Round(gate / Math.Max(1.0, capacity * FillRate * HomeMatches)));

    /// <summary>
    /// The crowd at one match. It is worked out when a match is shown rather than kept, because
    /// the money it stands for is already the club's: what varies here is only the look of it.
    /// </summary>
    public static int Attendance(int capacity, long fixtureId)
    {
        var jitter = (fixtureId * 2654435761L % 1000) / 1000.0;   // 0 … 1, settled by the fixture
        return (int)Math.Round(capacity * Math.Clamp(FillRate - 0.12 + jitter * 0.3, 0.15, 1.0));
    }

    public static long Running(long wageBill) => Economy.Round(wageBill * RunningOfWages);

    /// <summary>What a club may pay in wages a week next season.</summary>
    public static long WageBudget(long wageBill, long income) =>
        Math.Max(Economy.Round(wageBill * WageFloor), Economy.Round(income * WageShare / 52.0));

    /// <summary>What a club may spend in fees next season.</summary>
    public static long TransferBudget(long squadValue, long income, long balance) =>
        Math.Max(Economy.Round(squadValue * TransferFloor),
            Economy.Round(income * TransferShare + Math.Min(Math.Max(0, balance) * BalanceShare, income * 0.5)));

    /// <summary>
    /// A club's prize money for where it finished: merit money out of the league's own television
    /// pool, so a rich league pays a lot more for the same place than a poor one. The champions
    /// take about three and a half times what the bottom club does.
    /// </summary>
    public static long LeaguePrize(long tv, int position, int clubs)
    {
        var share = clubs <= 1 ? 1.8 : 0.5 + 1.3 * (clubs - position) / (double)(clubs - 1);
        return Economy.Round(tv * PrizeOfTv * share);
    }

    /// <summary>What one night of a competition pays, from what the clubs in it earn.</summary>
    public static long ContinentalFee(long fieldIncome) => Economy.Round(fieldIncome * ContinentalShare);
}
