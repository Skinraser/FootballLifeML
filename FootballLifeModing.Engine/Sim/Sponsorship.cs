namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// Who pays to have their name on a club, and what they pay for it (docs/sponsorship.md).
///
/// A club's commercial income used to be one number — 22% of what its squad was worth, paid in
/// twelfths and never thought about again. It is the sum of its signed deals now. The money comes
/// out at much the same place, so the economy it feeds is unchanged, but it arrives as four deals
/// a club has actually signed, each of which ran out one summer and was argued over.
///
/// What a sponsor will pay turns on how big a name the club is, not only on what its players are
/// worth: a club of no standing with an expensive squad is a worse advertisement than a famous one
/// that has fallen on hard times, and a club in Europe is seen by people who have never heard of
/// its league.
/// </summary>
public static class Sponsorship
{
    /// <summary>
    /// The places a sponsor's name can go, and what share of the money each is worth. Three at
    /// most, all of them on the kit — and so on the shirts the players wear and, later, on the
    /// boards round the pitch. Stadium naming rights were a fourth until 2026-11-12; their share
    /// went to the other three, so a club's commercial money is what it was.
    /// </summary>
    public static readonly (string Slot, string Name, double Share)[] Slots =
    [
        ("shirt", "Shirt sponsor", 0.55),
        ("kit", "Kit supplier", 0.30),
        ("sleeve", "Sleeve sponsor", 0.15),
    ];

    /// <summary>How the money of a deal signed under the old four slots moves to the three.</summary>
    public static readonly (string Slot, double Factor)[] FromFourSlots =
        [("shirt", 0.55 / 0.45), ("kit", 0.30 / 0.25), ("sleeve", 0.15 / 0.10)];

    public static class Kinds
    {
        /// <summary>The whole of it, guaranteed, for four years.</summary>
        public const string Flat = "flat";

        /// <summary>Less up front and a great deal more for winning things, for three.</summary>
        public const string Bonus = "bonus";

        /// <summary>Nearly the whole of it, for one year, and then you are back at the table.</summary>
        public const string Short = "short";
    }

    /// <param name="Guaranteed">What this shape pays, as a share of what the slot is worth.</param>
    /// <param name="BonusPc">What winning everything adds, as a percentage of the guaranteed money.</param>
    /// <param name="Down">What a division down does to the rate, as a percentage of it, low to high.</param>
    /// <param name="Up">And what a division up does.</param>
    /// <param name="Review">
    /// What ONE PLACE in the league is worth at the summer review, as a tenth of a percent of the
    /// rate, low to high; (0, 0) for a deal that cannot be changed at all.
    /// </param>
    /// <param name="ReviewBoth">Whether that review can take money away as well as add it.</param>
    public sealed record Shape(string Kind, string Name, double Guaranteed, int BonusPc, int Years, string Pitch,
                               (int Low, int High) Down, (int Low, int High) Up,
                               (int Low, int High) Review, bool ReviewBoth);

    // The three run from "nothing about this can change" to "everything about this moves with
    // you". That is the decision: what you give up for knowing where you stand.
    public static readonly Shape[] Shapes =
    [
        new(Kinds.Flat, "The safe one", 1.00, 0, 4,
            "The whole of it, every year, whatever happens on the pitch. Four years of knowing exactly where you stand.",
            Down: (100, 100), Up: (100, 100), Review: (0, 0), ReviewBoth: false),
        new(Kinds.Bonus, "The gamble", 0.75, 80, 3,
            "Less up front, and a great deal more if you win something. Three years, and they are betting on you — "
            + "and taking it back if you fall away.",
            Down: (45, 60), Up: (130, 150), Review: (18, 32), ReviewBoth: true),
        new(Kinds.Short, "The short one", 0.95, 0, 1,
            "Almost the full rate, but only for a season — and then you are back at the table, bigger, you hope. "
            + "They will pay more if you climb and never less if you do not.",
            Down: (70, 85), Up: (110, 125), Review: (10, 20), ReviewBoth: false),
    ];

    /// <summary>
    /// What the summer review does to the rate: the places the club finished above or below the
    /// one the deal was measured against, at so much a place.
    ///
    /// This is the part that is not about divisions at all. A club that goes from fifteenth to
    /// fifth has not been promoted and has not won anything, but it is a bigger name in May than
    /// it was in August, and a deal with a review in it says so. A deal without one does not
    /// move, which is what the club gave up its headline rate for.
    /// </summary>
    /// <param name="places">Places finished ABOVE what the deal measures against; negative below.</param>
    /// <param name="perPlace">Tenths of a percent of the rate, a place.</param>
    public static double Reviewed(int places, int perPlace, bool both)
    {
        if (perPlace <= 0) return 1.0;
        if (places < 0 && !both) places = 0;
        return Math.Clamp(1 + places * perPlace / 1000.0, 0.6, 1.8);
    }

    /// <summary>
    /// What a sponsor writes into the review. A club on the way up is offered more a place,
    /// because the company wants the upside of being on it when it arrives.
    /// </summary>
    public static int Review(Random rng, Shape shape, int standing)
    {
        if (shape.Review == (0, 0)) return 0;
        var keen = Math.Clamp(standing, 0, 100) / 100.0;
        return (int)Math.Round(shape.Review.Low + (shape.Review.High - shape.Review.Low) * (keen * 0.5 + rng.NextDouble() * 0.5));
    }

    /// <summary>
    /// What a deal is worth in the division the club is in NOW, against the one it was signed in.
    ///
    /// A sponsor is buying an audience, and a club that goes down takes a smaller one with it, so
    /// most deals say in writing what happens: the rate falls by so much a division, and rises by
    /// so much if the club goes the other way. It is read off the club's division each season
    /// rather than written into the deal when it moves, so a club that goes down and comes back
    /// up is paid what it was promised rather than what it was cut to.
    /// </summary>
    public static long Payable(long annual, int signedTier, int nowTier, int downPc, int upPc)
    {
        var moved = Math.Clamp(nowTier - signedTier, -MostDivisions, MostDivisions);
        if (moved == 0) return annual;
        var step = moved > 0 ? downPc / 100.0 : upPc / 100.0;
        return Economy.Round(Math.Max(1, annual * Math.Pow(step, Math.Abs(moved))));
    }

    /// <summary>
    /// What a deal is actually worth this season: the rate it was signed at, through its division
    /// clause and then through its summer review. The two are different questions — one is which
    /// league the club is in, the other is how it did in it — and a deal can carry either, both
    /// or neither.
    /// </summary>
    public static long Worth(long annual, int signedTier, int nowTier, int downPc, int upPc,
                             int places, int perPlace, bool reviewBoth) =>
        Economy.Round(Math.Max(1, Payable(annual, signedTier, nowTier, downPc, upPc)
                                  * Reviewed(places, perPlace, reviewBoth)));

    // ---- leaving a deal early (docs/sponsorship.md, "Exit fees") ----

    /// <summary>
    /// What it costs to leave a deal early, as a share of the guaranteed money still to come. Both
    /// ways: what you pay to buy a sponsor out, and what a sponsor pays to walk away from you. A
    /// safe deal is dearest to leave — the company paid for certainty — and a one-year deal costs
    /// nothing. A sponsor that has watched the club grow since it signed wants more to let go,
    /// up to ten points more.
    /// </summary>
    public static int ExitPc(string kind, int standingNow, int? standingThen)
    {
        var basePc = kind switch { Kinds.Flat => 40, Kinds.Bonus => 25, _ => 0 };
        if (basePc == 0 || standingThen is not { } then) return basePc;
        return basePc + Math.Clamp(standingNow - then, 0, 10);
    }

    /// <summary>The exit fee: the share of the guaranteed money the deal still has to pay.</summary>
    /// <param name="yearsLeft">Seasons still to come, the rest of this one as a fraction.</param>
    public static long ExitFee(long payable, double yearsLeft, int exitPc) =>
        Economy.Round(Math.Max(0, payable * yearsLeft * exitPc / 100.0));

    /// <summary>
    /// Whether a sponsor walks out: when what the deal still has to pay is more than half as much
    /// again as the slot is worth today, plus the fee for leaving. A club that has fallen two
    /// divisions, or lost its name, is that; an ordinary bad season is not. No chance in it.
    /// </summary>
    public static bool Walks(long payable, long slotToday, double yearsLeft, long fee) =>
        yearsLeft > 0 && payable * yearsLeft > WalkFactor * slotToday * yearsLeft + fee;

    /// <summary>How far over the slot's worth today a deal has to be before staying costs a sponsor more than leaving.</summary>
    public const double WalkFactor = 1.5;

    /// <summary>A clause stops counting past this many divisions; nobody writes them deeper.</summary>
    public const int MostDivisions = 2;

    /// <summary>
    /// What a sponsor asks for in the way of a relegation clause, which is harder on a club that
    /// looks like going down. A side near the bottom of the world's scale is a worse bet, and the
    /// company covering itself is the price of the rate on the front of the deal.
    /// </summary>
    public static (int Down, int Up) Clause(Random rng, Shape shape, int standing)
    {
        if (shape.Down == (100, 100) && shape.Up == (100, 100)) return (100, 100);
        // the stronger the club, the gentler the cut it is offered, and the smaller the rise
        var safety = Math.Clamp(standing, 0, 100) / 100.0;
        var down = (int)Math.Round(shape.Down.Low + (shape.Down.High - shape.Down.Low) * (safety * 0.7 + rng.NextDouble() * 0.3));
        var up = (int)Math.Round(shape.Up.High - (shape.Up.High - shape.Up.Low) * (safety * 0.6 + rng.NextDouble() * 0.4));
        return (down, up);
    }

    /// <summary>
    /// How big a name a club is to somebody buying advertising, where 1.0 is an ordinary club of
    /// the world. It leans on the club's standing — the same 0-100 the manager market reads — so
    /// that going up a division or two is worth money off the pitch as well as on it.
    /// </summary>
    public static double Appeal(int standing, bool inEurope) =>
        (0.76 + 0.006 * Math.Clamp(standing, 0, 100)) * (inEurope ? 1.15 : 1.0);

    /// <summary>
    /// What a slot is worth to a club a season, before the shape of the deal is applied. The
    /// anchor is the same share of what the squad trades on that the commercial income is, so the
    /// world's money lands where the economy was calibrated for (docs/economy.md).
    /// </summary>
    public static long SlotValue(long squadValue, double share, double appeal) =>
        Economy.Round(ClubFinance.Trading(squadValue) * ClubFinance.CommercialOfTrading * share * appeal);

    /// <summary>What a shape of deal pays a season, from what the slot is worth.</summary>
    public static long Annual(long slotValue, Shape shape, double jitter) =>
        Economy.Round(Math.Max(1, slotValue * shape.Guaranteed * jitter));

    /// <summary>
    /// What a season on the pitch adds to a deal that bet on it, as a share of the most it could:
    /// everything for the title, most of it for a place in Europe, a little for the right half of
    /// the table, nothing for the rest.
    /// </summary>
    public static double Earned(int position, int clubs, bool inEurope) => position switch
    {
        1 => 1.0,
        _ when inEurope => 0.6,
        _ when clubs > 1 && position <= clubs / 2 => 0.3,
        _ => 0.0,
    };

    // ---- who the sponsors are ----

    /// <summary>
    /// There is no sponsor data for twelve thousand clubs and there never will be, so the names
    /// are made up — and deliberately made up rather than borrowed, because a database of real
    /// clubs carrying real companies' names in invented deals is not something to ship.
    /// </summary>
    static readonly (string Trade, string[] Names)[] Trades =
    [
        ("Airline", ["Meridian Air", "Skylark", "Northwind", "Azur Air", "Condorline", "Vela Airways"]),
        ("Insurance", ["Keystone Mutual", "Ironbridge", "Falcon Assurance", "Hearthstone", "Bastion Cover"]),
        ("Energy", ["Volta Energy", "Brightfield", "Helios Power", "Northflow", "Emberline"]),
        ("Bank", ["Marchbank", "Stonegate", "Albion Trust", "Riverhead Bank", "Castellan"]),
        ("Car maker", ["Taurus Motors", "Verano", "Kestrel Autos", "Lindgren", "Ortega Motors"]),
        ("Telecoms", ["Pinecast", "Lumen Mobile", "Tallgrass", "Orbit Telecom", "Wavelength"]),
        ("Brewer", ["Oakbarrel", "Saltmarsh Brewing", "Three Rivers", "Hopfield", "Granary"]),
        ("Sportswear", ["Apex Athletic", "Vantage", "Strideworks", "Harrier", "Clayfoot"]),
        ("Technology", ["Northgate Systems", "Quillon", "Perihelion", "Brightloom", "Axiom Labs"]),
        ("Supermarket", ["Marketgate", "Fieldfare", "Greenbasket", "Larder & Co", "Fiveoaks"]),
    ];

    /// <summary>
    /// Which shape a board that is not being asked takes. It is not simply the most money: a big
    /// club backs itself and takes the deal that bets on the season, a small one takes the money
    /// it is sure of, and some take the short one to be back at the table a year bigger. Picking
    /// by expected value alone made every club in the world sign the same safe deal, and the
    /// other two shapes might as well not have existed.
    /// </summary>
    public static string Preferred(Random rng, int standing)
    {
        var roll = rng.NextDouble();
        var gamble = 0.15 + Math.Clamp(standing, 0, 100) / 250.0;
        return roll < gamble ? Kinds.Bonus : roll < gamble + 0.2 ? Kinds.Short : Kinds.Flat;
    }

    /// <summary>A sponsor for a slot, settled by the career's own dice so it never moves.</summary>
    public static (string Name, string Trade) Sponsor(Random rng, string slot)
    {
        // a kit supplier is a sportswear company and nothing else; the rest can be anybody
        if (slot == "kit")
        {
            var kit = Trades.First(t => t.Trade == "Sportswear");
            return (kit.Names[rng.Next(kit.Names.Length)], kit.Trade);
        }
        var trade = Trades[rng.Next(Trades.Length)];
        return (trade.Names[rng.Next(trade.Names.Length)], trade.Trade);
    }
}
