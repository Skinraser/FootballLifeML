namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What you know about a player, and what you only think you know (docs/scouting.md).
///
/// <para>
/// The transfer search used to hand you every player alive with his true level on it, and a
/// potential range for your own men. There was nothing to find out, so there was nothing to
/// decide: the market was a database query with a sort on it, and the right signing was whoever
/// had the biggest number you could afford.
/// </para>
///
/// <para>
/// Knowledge is one number, 0 to 100. It has a floor you get for nothing — you know your own
/// players, you know the league you play in, you half know the country, you have heard of the
/// continent — and scouts raise it above that floor for the men they actually go and watch.
/// Everything you are shown about a player you do not know is read through it.
/// </para>
///
/// <para>
/// <b>Nothing in the simulation uses any of this.</b> The world buys, sells and picks sides on
/// true levels, exactly as it did; only what <em>you</em> are shown is uncertain. That is what
/// makes it safe: a wrong guess costs you a signing, it cannot corrupt a season.
/// </para>
/// </summary>
public static class Scouting
{
    // ---- what you know for nothing ----

    /// <summary>Your own players. You see them every day; there is nothing to find out.</summary>
    public const int Yours = 100;

    /// <summary>A man in your own division. You have played against him twice a season.</summary>
    public const int OwnLeague = 55;

    /// <summary>Elsewhere in your own country: you know the name and roughly the player.</summary>
    public const int OwnCountry = 32;

    /// <summary>Your own continent. You have heard of the good ones.</summary>
    public const int OwnContinent = 16;

    /// <summary>And the rest of the world, where a name is all you have.</summary>
    public const int Abroad = 5;

    /// <summary>
    /// What being famous is worth on its own, wherever he plays.
    /// <para>
    /// Proximity alone made the best player alive read "87–99" to a manager in Ukraine, which is
    /// not a thing anybody in football has ever not known. You do not need a scouting network to
    /// have an opinion on Mbappé; you need one to have an opinion on a nineteen-year-old at
    /// Defensor Sporting. So the floor rises with how good he is, and the players scouting is
    /// actually <em>for</em> are the ones it leaves in the dark.
    /// </para>
    /// </summary>
    public static int Fame(int level) => level switch
    {
        >= 85 => 72,
        >= 80 => 52,
        >= 76 => 34,
        >= 72 => 18,
        _ => 0,
    };

    // ---- how wrong you are ----

    /// <summary>The most a level can be out when nobody has looked at him at all.</summary>
    const double MostWrong = 7;

    /// <summary>And the widest the range you are shown ever gets, either side of your guess.</summary>
    const double WidestRange = 9;

    /// <summary>Over this you are told a number instead of a range: close enough is close enough.</summary>
    public const int Sure = 92;

    /// <summary>
    /// How a level reads for a man no scout of yours has watched: nothing. You can only judge him
    /// from what the market makes of him — his value, his fee, his wage — which is how a manager
    /// without a report on a player actually judges him.
    /// </summary>
    public const string Unseen = "?";

    /// <summary>Under this you are not told what he might become at all.</summary>
    public const int EnoughForPotential = 50;

    /// <summary>How much of him you are still missing, 0 to 1.</summary>
    public static double Unknown(int knowledge) => 1 - Math.Clamp(knowledge, 0, 100) / 100.0;

    /// <summary>
    /// How this career misreads this player: a <em>bias</em>, not noise. The same career always
    /// gets the same man wrong in the same direction, which is what makes a scouting report
    /// something you can be systematically fooled by rather than a number that flickers every
    /// time you open his card.
    /// </summary>
    /// <param name="of">Which thing about him is being misread, so his level and each of his
    /// abilities are wrong independently rather than all wrong by the same amount.</param>
    public static double Bias(long seed, long playerId, int of = 0) =>
        (Seeded.Rng(seed, 47, playerId * 64 + of).NextDouble() - 0.5) * 2 * MostWrong;

    /// <summary>What you think he is, which is not what he is until you have watched him.</summary>
    public static int Reckon(int truth, long seed, long playerId, int knowledge, int of = 0) =>
        Math.Clamp((int)Math.Round(truth + Bias(seed, playerId, of) * Unknown(knowledge)), 1, 99);

    /// <summary>How wide a range your guess carries. It closes on nothing as you come to know him.</summary>
    public static int Spread(int knowledge) => (int)Math.Round(WidestRange * Unknown(knowledge));

    /// <summary>
    /// How he reads on the screen: <c>68</c> for a man you know, <c>61–75</c> for one you do not.
    /// The range is drawn around your guess, so it can sit entirely on the wrong side of the
    /// truth — which is the point. A scout can be wrong.
    /// </summary>
    public static string Read(int truth, long seed, long playerId, int knowledge, int of = 0)
    {
        var think = Reckon(truth, seed, playerId, knowledge, of);
        var spread = Spread(knowledge);
        return knowledge >= Sure || spread == 0
            ? think.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : $"{Math.Max(1, think - spread)}–{Math.Min(99, think + spread)}";
    }

    /// <summary>What the staff would say about how well they know him.</summary>
    public static string Word(int knowledge) => knowledge switch
    {
        >= Sure => "known",
        >= 70 => "well watched",
        >= 45 => "watched",
        >= 20 => "seen once or twice",
        _ => "a name on a list",
    };

    // ---- sending somebody to look ----

    /// <summary>What watching one player gets you, before his scout's quality is counted.</summary>
    const int FromOnePlayer = 55;

    /// <summary>And what sweeping a whole competition gets you on everybody in it.</summary>
    const int FromOneCompetition = 22;

    /// <summary>How many days each takes a scout who is at home with it.</summary>
    public const int DaysOnAPlayer = 10, DaysOnACompetition = 28;

    /// <summary>A scout out of his own country is slower, and comes back with less.</summary>
    public const double AwayDays = 1.5, AwayLearns = 0.7;

    /// <summary>
    /// What an assignment adds to what you know. A better scout sees more, and the same man
    /// watched twice tells you less the second time — the gap to certainty is what closes, so
    /// knowledge creeps towards the truth and never jumps to it.
    /// </summary>
    /// <param name="had">What you knew before he went.</param>
    /// <param name="quality">The scout, 0–100.</param>
    /// <param name="home">Whether it is his own country.</param>
    public static int Learned(int had, int quality, bool home, bool onePlayer)
    {
        // a man you already know — one of your own, swept up in his league — has nothing left to
        // tell you, and asking for a ceiling below the floor is how that used to end the career
        if (had >= Most) return had;
        var worth = (onePlayer ? FromOnePlayer : FromOneCompetition)
                  * (0.45 + quality / 100.0 * 0.8)
                  * (home ? 1 : AwayLearns);
        // what he adds is a share of what you did not know, so going back a fourth time is barely
        // worth the trip — which is what stops one scout and one player being the whole system
        return (int)Math.Round(Math.Clamp(had + worth * Unknown(had) * 1.6, had, Most));
    }

    /// <summary>The most watching anybody ever gets you. Certainty is for your own players.</summary>
    public const int Most = 99;

    /// <summary>How long he is away.</summary>
    public static int Days(bool onePlayer, bool home) =>
        (int)Math.Round((onePlayer ? DaysOnAPlayer : DaysOnACompetition) * (home ? 1 : AwayDays));
}
