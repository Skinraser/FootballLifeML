namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// How a club goes about the market (docs/home-and-abroad-plan.md): what it is trying to do, and
/// how well its scouts work. Real clubs differ here far more than their leagues do — Athletic
/// Club and Dynamo Kyiv look to their own, Shakhtar and Benfica buy young abroad to sell on,
/// Chelsea and Real Madrid take the best they can find wherever he is — and no rule by league or by
/// size says that. Each club's way is read from its real squad when the career starts, never
/// shown as a label: you see it in what the club does.
/// </summary>
public static class ClubWay
{
    public enum Purpose { OwnFirst, SellOn, BestThereIs, GetBy }

    public static string Name(Purpose p) => p switch
    {
        Purpose.OwnFirst => "own first",
        Purpose.SellOn => "sell on",
        Purpose.BestThereIs => "best there is",
        _ => "get by",
    };

    public static Purpose Parse(string? s) => s switch
    {
        "own first" => Purpose.OwnFirst,
        "sell on" => Purpose.SellOn,
        "best there is" => Purpose.BestThereIs,
        _ => Purpose.GetBy,
    };

    /// <summary>The age to which a foreigner counts as bought young, to be brought on and sold.</summary>
    public const int YoungForeigner = 24;

    /// <summary>How far under its peers' share of foreigners a club has to be to count as looking to its own: a fifth under.</summary>
    public const double WellUnder = 0.8;

    /// <summary>The share of the world's wage budgets under which a club has to get by: the poorest third.</summary>
    public const double GetsBy = 0.33;

    /// <summary>
    /// A club's purpose from its squad as it stands:
    /// - <b>its own first</b>: as well off as its league's middle club, and well under the share of
    ///   foreigners its league's better-off clubs hold — it could buy abroad as they do, and does
    ///   not (Dynamo Kyiv against Shakhtar, Athletic Club against the rest of La Liga's top half).
    ///   Against the whole league Dynamo looks ordinary, the small Ukrainian clubs being all
    ///   Ukrainian too; against Chelsea's peers Chelsea does;
    /// - <b>sell on</b>: more foreigners than its league, most of them young (Shakhtar, Benfica, Porto);
    /// - <b>get by</b>: among the world's poorest third, buying what it can;
    /// - <b>the best there is</b>: everybody else, whoever is best wherever he is, as far as its
    ///   money and scouts go (Chelsea, Real Madrid).
    /// </summary>
    /// <param name="share">Its seniors from another country, 0–1.</param>
    /// <param name="peersShare">The same for its league's better-off half: the clubs as well off as its middle club, or better.</param>
    /// <param name="leagueShare">The same for its league's clubs together.</param>
    /// <param name="youngForeigners">Of its foreigners, the share no older than <see cref="YoungForeigner"/>.</param>
    /// <param name="stature">Its wage budget against the world's, 0–1 (<see cref="Stature.Of"/>).</param>
    /// <param name="leagueStature">Its league's middle club's stature.</param>
    public static Purpose Of(double share, double peersShare, double leagueShare, double youngForeigners, double stature, double leagueStature)
    {
        if (share < peersShare * WellUnder && stature >= leagueStature && stature >= GetsBy) return Purpose.OwnFirst;
        if (share > leagueShare && youngForeigners >= 0.5) return Purpose.SellOn;
        if (stature < GetsBy) return Purpose.GetBy;
        return Purpose.BestThereIs;
    }

    /// <summary>
    /// How well a club's scouts work, 0–1: what it spends (its stature) and how widely they have
    /// found men (how many countries its foreigners come from). A poor network buys more mistakes,
    /// so a man it found abroad has to look the better for it (<see cref="AwayCost"/>).
    /// </summary>
    public static double Quality(double stature, int countries) =>
        Math.Clamp(0.6 * stature + 0.4 * Math.Min(countries, WideNetwork) / WideNetwork, 0, 1);

    /// <summary>The number of countries past which a network counts as wide as any.</summary>
    public const int WideNetwork = 20;

    /// <summary>
    /// How many levels better than the man at home a man from abroad has to look for a club to take
    /// him:
    /// - by its purpose: its own first asks most; a club getting by is wary of the wage and the
    ///   settling in; selling on asks nothing of a young man and a little of an older one; the best
    ///   there is asks nothing;
    /// - up to a level more for a poor network, whose judgement it trusts less;
    /// - and more as it holds more foreigners than it did when the career began: a club keeps to its
    ///   way, and the further it has strayed the more a foreigner has to bring;
    /// - and more down a thin route: a country it has one man from is a contact, not a network. A
    ///   Brazilian to Shakhtar, which has a dozen, costs it next to nothing; an Argentine to a
    ///   Ukrainian First League side that has one is a gamble. Without it such a side, finding
    ///   nobody at home who would come, bought eleven Argentines in one summer.
    /// </summary>
    /// <param name="drift">Its share of foreigners now less its share at the start, 0–1 (none if under).</param>
    /// <param name="routeMen">How many of its men came from his country when its way was read; 0 for a man
    /// it knows only because the world does (a famous one), who carries no route at all.</param>
    public static double AwayCost(Purpose purpose, double quality, int age, double drift, int routeMen = 0) =>
        purpose switch
        {
            Purpose.OwnFirst => OwnFirstAsks,
            Purpose.GetBy => GetByAsks,
            Purpose.SellOn => age <= YoungForeigner ? 0 : SellOnOlderAsks,
            _ => 0,
        }
        + (1 - Math.Clamp(quality, 0, 1)) * PoorScoutingAsks
        + Math.Max(0, drift) * DriftAsks
        + (routeMen > 0 ? ThinRouteAsks / routeMen : 0);

    public const double OwnFirstAsks = 3, GetByAsks = 2, SellOnOlderAsks = 1.5, PoorScoutingAsks = 1, DriftAsks = 20;

    /// <summary>What a route of one man asks, in levels: half that with two, a fifth with five. Set against the market report with the bar at full cost (docs/home-and-abroad-plan.md).</summary>
    public const double ThinRouteAsks = 1.5;

    /// <summary>
    /// How much of what a man from abroad costs counts against the club's bar for any signing at
    /// all, not only against the men at home: where nobody at home will come, the ranking alone
    /// would take any foreigner in its band.
    /// </summary>
    public const double AtTheBar = 1.0;
}
