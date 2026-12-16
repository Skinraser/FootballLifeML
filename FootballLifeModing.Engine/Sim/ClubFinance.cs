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
    /// <summary>
    /// What a squad of this worth draws over a season at the turnstile and from its sponsors,
    /// before a penny of broadcasting.
    ///
    /// It is deliberately NOT a share of what the squad is worth. Measured against the real thing,
    /// a club's commercial size grows a good deal more slowly than its players do: a Premier
    /// League squad is worth three hundred times a National League one and takes about a hundred
    /// times as much at the gate and from its sponsors. A flat share got the top roughly right and
    /// then had the bottom of the pyramid earning a few thousand euros a season against a wage
    /// bill of a million — which is why those clubs bled however the season went (docs/economy.md).
    ///
    /// Fitted against the published turnover of a club in eleven real divisions, from the Premier
    /// League to the English fifth tier and the Moldovan first.
    ///
    /// Above a squad of <see cref="GlobalFrom"/> the curve steepens again. That is where a club
    /// stops selling to its own town and starts selling to the world: Real Madrid, Bayern and
    /// Liverpool take three to five times what Everton or Mainz do at the gate and from their
    /// sponsors, against squads worth three or four times as much, while television pays the
    /// whole league much the same. Without it a giant's turnover came out at a third of the real
    /// one and its wage bill at its whole income, while a mid-table Premier League side kept two
    /// thirds of what it earned (docs/economy.md, the 2026-11-10 income refit).
    /// </summary>
    public static double Trading(long squadValue) =>
        TradingScale * Math.Pow(Math.Max(1.0, squadValue), TradingExponent)
        * Math.Pow(Math.Max(1.0, squadValue / GlobalFrom), GlobalExponent);

    public const double TradingScale = 18.5, TradingExponent = 0.77;

    /// <summary>The squad's worth above which a club trades on a name known outside its country.</summary>
    public const double GlobalFrom = 2.5e8;

    /// <summary>How much faster than the curve below it a global name's takings rise.</summary>
    public const double GlobalExponent = 0.6;

    /// <summary>How much of that a club takes at the turnstile, and how much from its sponsors.</summary>
    public const double GateOfTrading = 6.0 / 28.0, CommercialOfTrading = 22.0 / 28.0;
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
    /// <summary>
    /// How much of a season's income may go on wages: a little above what a league pays at its
    /// going rate (CareerGame.WageTarget, 55%), so a club paying it has room to sign somebody.
    /// </summary>
    public const double WageShare = 0.62;
    /// <summary>How much of a season's income may go on fees.</summary>
    public const double TransferShare = 0.15;
    /// <summary>How much of the money already in the bank may go on fees.</summary>
    public const double BalanceShare = 0.40;
    /// <summary>
    /// When your club takes on staff it already had, the board covers their wages: its wage budget
    /// is raised to at least this much of the new bill (CareerGame.Staff, CareerGame.Scouting).
    /// It used to be the floor under every club's wage budget, which let a club losing money keep
    /// adding wages it could not pay — see <see cref="WageBudget"/>.
    /// </summary>
    public const double WageFloor = 1.15;

    /// <summary>How much of the money a club has saved it may put into wages over a season.</summary>
    public const double SavingsToWages = 0.10;

    /// <summary>How much of what a club owes it pays off out of its wage budget over a season.</summary>
    public const double DebtFromWages = 0.25;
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
    /// <summary>
    /// What a league pays out in prize money, as a share of its clubs' television money. A real
    /// league's merit money comes out of its broadcasting pool rather than on top of it, so this
    /// is the spread between top and bottom, not a second deal: at 35% it handed a mid-table
    /// Premier League club ninety million a season beyond its television money.
    /// </summary>
    public const double PrizeOfTv = 0.20;

    // Broadcasting against the country's pull, refitted beside the new squad values and the new
    // trading curve above, against the published turnover of a club in eleven real divisions.
    const double TvScale = 0.125, TvExponent = 1.15;

    /// <summary>A season's income, by where it comes from.</summary>
    public sealed record Income(long Gate, long Tv, long Commercial)
    {
        public long Total => Gate + Tv + Commercial;
        /// <summary>The same income at a country's money (CareerGame.MoneyOf).</summary>
        public Income Scaled(double money) => money >= 1 ? this
            : new(Economy.Round(Gate * money), Economy.Round(Tv * money), Economy.Round(Commercial * money));
        public static readonly Income None = new(0, 0, 0);
    }

    /// <summary>
    /// What a club takes in over a season. <paramref name="level"/> is its league's level in the
    /// country's pyramid (1 is the top), <paramref name="countryPull"/> the average squad value
    /// of that country's top division.
    /// </summary>
    /// <param name="tvOfTop">The league's broadcasting as a share of the top division's, where its
    /// structure file names one (LeagueStructure.TvOfTop); null for <c>1 / level³</c>.</param>
    public static Income Of(long squadValue, int level, double countryPull, double? tvOfTop = null)
    {
        return new Income(
            // the gate is not divided by the level: what a club takes at the turnstile is already
            // carried by what its squad is worth, and dividing by the level as well counted the
            // drop down a pyramid twice over
            Economy.Round(Trading(squadValue) * GateOfTrading),
            Economy.Round(TopTv(countryPull) * TvOfTop(level, tvOfTop)),
            Economy.Round(Trading(squadValue) * CommercialOfTrading));
    }

    /// <summary>
    /// What a club of a country's top division takes from broadcasting in a season, on average:
    /// the deal its clubs share, before each club's share of it (<see cref="TvShare"/>).
    /// </summary>
    public static double TopTv(double countryPull) =>
        TvScale * Math.Pow(Math.Max(0.05, countryPull / 1e6), TvExponent) * 1e6;

    /// <summary>
    /// A league's broadcasting as a share of its country's top division's. Broadcasting falls away
    /// fast down a pyramid, because it really does, but not at the same rate everywhere: where the
    /// structure file names the share it is that, and otherwise <c>1 / level³</c>: an eighth at the second level, a twenty-seventh at the third.
    /// </summary>
    public static double TvOfTop(int level, double? named = null) =>
        level <= 1 ? 1.0 : named is > 0 ? Math.Min(1.0, named.Value) : 1.0 / Math.Pow(Math.Clamp(level, 1, 8), 3);

    /// <summary>
    /// What a club relegated from a top division is still paid from broadcasting in its
    /// <paramref name="seasonsDown"/>th season below (1 is the first), as a share of a top-division
    /// club's: the parachute its top division's file names (LeagueStructure.Parachute), or nothing.
    /// </summary>
    public static double ParachuteShare(IReadOnlyList<double>? parachute, int seasonsDown) =>
        parachute == null || seasonsDown < 1 || seasonsDown > parachute.Count ? 0 : Math.Max(0, parachute[seasonsDown - 1]);

    /// <summary>
    /// What a player of a top division earns a week on average, from how strong it is (the mean
    /// level of its best two hundred men): fitted to the real averages of thirty-two European
    /// leagues, from the Premier League's €92k to Georgia's €258. Each point of strength is about
    /// half as much again. Used where a country's file gives no figure of its own.
    /// </summary>
    public static double TargetWage(double strength) => Math.Max(LeastWage, Math.Exp(WageFitA + WageFitB * strength));

    /// <summary>
    /// The least a top division pays on average, however weak: the fit is of leagues from 67 to 82,
    /// and run on below them it would have a league of 55 paying its men two euros a week. The
    /// poorest professional top flights pay something like this.
    /// </summary>
    public const double LeastWage = 150;

    const double WageFitA = -20.558, WageFitB = 0.385;

    /// <summary>
    /// How far over its real wages a league's reckoning may come out before its money is brought
    /// down: the big leagues sit within this of the real figures, and they are left as they were.
    /// </summary>
    public const double WageTolerance = 1.25;

    /// <summary>
    /// From this strength up (the Premier League, LaLiga, Serie A, the Bundesliga, Ligue 1, the
    /// Süper Lig, Portugal, Brazil, the MLS) a league's money is the reckoning's: it was fitted to
    /// what those clubs really turn over, and it is not measured against wages.
    /// </summary>
    public const double CalibratedStrength = 77.0;

    /// <summary>
    /// What a cup's winner earns over its whole run, as a share of a season of television for the
    /// clubs of the best league in it, where the cup has no real figure of its own. Fitted to the
    /// real cups (FA Cup, DFB-Pokal, Coppa Italia, Copa del Rey, Coupe de France, Türkiye Kupası,
    /// Emperor's Cup, Copa do Brasil, Georgian Cup): across them the prize goes with the league's
    /// money almost exactly in proportion, at about this share — though any one cup can be a third
    /// of it or three times it, which is why the real figure is written on the cup where it is known.
    /// </summary>
    public const double CupWinnerShare = 0.056;

    /// <summary>
    /// A country's second cup for the same clubs — a league cup beside the national cup — when it
    /// has no figure of its own: the real ones pay a small part of what the main cup does (the EFL
    /// Cup about a twentieth of the FA Cup), and a quarter is the cautious side of that.
    /// </summary>
    public const double SecondCupShare = 0.25;

    /// <summary>
    /// What winning one round of a cup pays, out of what the winner earns over the run (<paramref name="winnerTotal"/>):
    /// each round pays half the next, and the rounds from <paramref name="from"/> — where the cup's
    /// best clubs come in — add up to the whole. The rounds before it pay on at the same halving.
    /// </summary>
    public static long CupRoundPrize(long winnerTotal, int round, int rounds, int from)
    {
        if (rounds <= 0 || winnerTotal <= 0 || round < 0 || round >= rounds) return 0;
        from = Math.Clamp(from, 0, rounds - 1);
        var whole = Enumerable.Range(from, rounds - from).Sum(r => Math.Pow(2, r - (rounds - 1)));
        return Economy.Round(winnerTotal * Math.Pow(2, round - (rounds - 1)) / whole);
    }

    /// <summary>
    /// A club's share of its league's broadcasting money, against an equal split (1.0): half the
    /// pool is shared equally, and half by how big the club is, which is how the real leagues
    /// share it out — by results over the years, by audience, by how many people follow the club.
    /// Its size here is what its squad is worth, under a square root, so a giant takes about twice
    /// what the smallest club in its league does and not twenty times. The league's pool is the
    /// same as it was: the shares average 1. It used to be an equal split, which handed Lecce what
    /// Inter got and Mainz what Bayern got, and left the small clubs of a big league with half as
    /// much again as they spent on wages while the big clubs had almost no room at all.
    /// </summary>
    /// <param name="squadValue">What the club's squad is worth.</param>
    /// <param name="leagueMeanRoot">The average square root of squad value over the clubs of its league.</param>
    public static double TvShare(double squadValue, double leagueMeanRoot) =>
        leagueMeanRoot <= 0 ? 1.0 : TvEqual + (1 - TvEqual) * Math.Sqrt(Math.Max(0, squadValue)) / leagueMeanRoot;

    /// <summary>The part of a league's broadcasting money every club gets alike.</summary>
    public const double TvEqual = 0.5;

    /// <summary>
    /// What the owners put into each club of a country's top division a season, on top of anything
    /// its football earns. Everywhere else a club lives on what its squad and its league bring in;
    /// in these countries it does not. The Saudi clubs are owned by the state's investment fund,
    /// the Qatari and Emirati ones by the state or its families; MLS clubs are paid out of the
    /// league's central pot and its owners' pockets, which is how a league whose football earns a
    /// fraction of the Premier League's pays Messi; Liga MX, the Brasileirão and the Süper Lig
    /// clubs are backed by owners and presidents who spend beyond the gate. It is a fact about the
    /// world the database does not hold, so it is kept here, by country (docs/economy.md).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, long> OwnerMoney = new Dictionary<string, long>
    {
        ["KSA"] = 50_000_000, ["QAT"] = 25_000_000, ["UAE"] = 25_000_000, ["USA"] = 25_000_000,
        ["BRA"] = 15_000_000, ["MEX"] = 12_000_000, ["TUR"] = 12_000_000,
    };

    /// <summary>What the owners put into a club a season (<see cref="OwnerMoney"/>): the top division only.</summary>
    public static long Backing(string? nationCode, bool topFlight) =>
        topFlight && nationCode != null && OwnerMoney.TryGetValue(nationCode, out var money) ? money : 0;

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

    /// <summary>
    /// What a club may pay in wages a week next season: the share of what it earns that a club
    /// can spend on wages and still pay its way, with a little of what it has saved on top, or,
    /// if it owes money, less by a quarter of its debt a season. Nothing about it depends on what
    /// it already pays. A club whose bill is over its budget signs nobody and offers its men no
    /// more than they have, so those who want more leave when their deals run out and the bill
    /// comes down to what it can afford, as a real club's does.
    ///
    /// It used to be never less than its bill and a sixth again, so that a club over its budget
    /// could still sign a replacement. That let a club spending more than it earned go on adding
    /// wages for ever: a third of the world's clubs were in debt after two seasons.
    ///
    /// Nor may it be more than the club can carry with everything a wage drags along with it:
    /// every euro of wages costs another <see cref="RunningOfWages"/> in running costs, and the
    /// operating costs are paid whatever the bill. 62% of income in wages plus its running costs
    /// is already 84%, and a big club's operating costs are a fifth of what it earns, so a club
    /// spending its whole budget used to pay out more than it took in, every season, until the
    /// bank was empty. So the budget is also held to what leaves every cost covered by what the
    /// club earns and the same tenth of its savings (or less the same quarter of its debt): at its
    /// budget a club breaks even, drawing on its savings only as fast as it was allowed to.
    /// </summary>
    public static long WageBudget(long income, long balance)
    {
        var savings = Math.Max(0, balance) * SavingsToWages - Math.Max(0, -balance) * DebtFromWages;
        var share = income * WageShare + savings;
        var covered = (income - Operating(income) + savings) / (1 + RunningOfWages);
        return Math.Max(0, Economy.Round(Math.Min(share, covered) / 52.0));
    }

    /// <summary>
    /// What a club may spend in fees next season. A club in debt pays the debt first: what it
    /// owes comes off the budget, so one deep in the red has nothing to spend until it sells.
    /// </summary>
    public static long TransferBudget(long squadValue, long income, long balance)
    {
        var budget = Math.Max(Economy.Round(squadValue * TransferFloor),
            Economy.Round(income * TransferShare + Math.Min(Math.Max(0, balance) * BalanceShare, income * 0.5)));
        return Math.Max(0, budget - Math.Max(0, -balance));
    }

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

    /// <summary>
    /// How money the club did not plan on is shared between the budgets (docs/economy.md, "Where
    /// the money goes"): your shares to transfers and to wages, scaled down together to the most the
    /// board lets go to the budgets. Money for wages is weighed at a year of them, as the board weighs
    /// it, and never adds more a week than <paramref name="wageRoom"/>, which is what the club can
    /// carry and still break even. Whatever does not go to a budget stays in the bank.
    /// </summary>
    /// <param name="amount">The money to share.</param>
    /// <param name="toTransfers">Your share to the transfer budget, in percent.</param>
    /// <param name="toWages">Your share to the wage budget, in percent.</param>
    /// <param name="most">The most, in percent, the board lets go to the budgets together.</param>
    /// <param name="wages">Whether the board lets any of it become wages.</param>
    /// <param name="wageRoom">The most the wage budget may still rise a week.</param>
    public static (long Transfers, long WagesWeekly, long Kept) SplitWindfall(long amount, int toTransfers, int toWages,
                                                                            int most, bool wages, long wageRoom)
    {
        if (amount <= 0) return (0, 0, amount);
        double t = Math.Clamp(toTransfers, 0, 100), w = wages ? Math.Clamp(toWages, 0, 100) : 0;
        var cap = Math.Clamp(most, 0, 100);
        if (t + w > cap)
        {
            var k = cap / (t + w);
            t *= k;
            w *= k;
        }
        var transfers = (long)Math.Round(amount * t / 100);
        var weekly = Math.Min((long)Math.Round(amount * w / 100) / 52, Math.Max(0, wageRoom));
        return (transfers, weekly, amount - transfers - weekly * 52);
    }

    /// <summary>
    /// The most a club's wage budget may be a week and still leave it breaking even on what it is
    /// reckoned to earn: the second line of <see cref="WageBudget"/>, without its savings.
    /// </summary>
    public static long BreakEvenWages(long income) =>
        Math.Max(0, Economy.Round((income - Operating(income)) / (1 + RunningOfWages) / 52.0));

    /// <summary>What one night of a competition pays, from what the clubs in it earn.</summary>
    public static long ContinentalFee(long fieldIncome) => Economy.Round(fieldIncome * ContinentalShare);
}
