namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// The people who pay to be there (docs/fans.md).
///
/// <para>
/// A club's gate was a season's takings divided by nineteen, paid out on the day whatever had
/// happened: the same cheque for a derby in a title race as for a dead rubber in February with
/// four straight defeats behind it. Nobody came or stayed away, because there was nobody to come
/// or stay away — the crowd was a line in a spreadsheet.
/// </para>
///
/// <para>
/// This is the fans' side of it. It is kept for <b>your club only</b>, like morale and like the
/// rest of a player's match: the world's clubs keep the flat seasonal gate they always had, and
/// the one ground somebody actually looks at has people in it.
/// </para>
/// </summary>
public static class Fans
{
    /// <summary>
    /// Where confidence sits when nothing has happened. It is the point at which the crowd is
    /// exactly the size the economy always assumed, so a career already running takes the same
    /// money at the gate until something changes.
    /// </summary>
    public const double Settled = 60;

    public const double Least = 0, Most = 100;

    public static double Clamp(double v) => Math.Clamp(v, Least, Most);

    /// <summary>What the supporters make of you, in the words a local paper would use.</summary>
    public static string Word(double confidence) => confidence switch
    {
        >= 85 => "they would carry you out on their shoulders",
        >= 70 => "behind you",
        >= 52 => "patient",
        >= 35 => "restless",
        >= 18 => "turning",
        _ => "they want you out",
    };

    // ---- what moves them ----

    /// <summary>How much of the gap to where a result leaves them they actually travel.</summary>
    const double Pull = 0.22;

    /// <summary>
    /// Where one result leaves them, before the pull: a win is worth more against a better side,
    /// and a beating hurts more from a worse one. A derby is worth double either way — that is
    /// what a derby is.
    /// </summary>
    /// <param name="points">3, 1 or 0.</param>
    /// <param name="yours">Your standing, 0–100.</param>
    /// <param name="theirs">Theirs.</param>
    public static double After(double confidence, int points, int yours, int theirs, bool derby)
    {
        // beating somebody better than you is worth more than beating somebody worse
        var worth = (theirs - yours) / 50.0;
        var move = points switch
        {
            3 => 14 + worth * 10,
            1 => 2 + worth * 6,
            _ => -16 + worth * 10,
        };
        if (derby) move *= 2;
        return Clamp(confidence + move * Pull);
    }

    /// <summary>
    /// And where the table leaves them, read once a week. Supporters forgive a lot if the club is
    /// where it is meant to be, and forgive nothing if it is not.
    /// </summary>
    /// <param name="place">Where you are.</param>
    /// <param name="expected">Where the board said you should be.</param>
    public static double AfterWeek(double confidence, int place, int expected)
    {
        var out_ = expected - place;
        return Clamp(confidence + Math.Clamp(out_ * 1.2, -6, 6) * Pull);
    }

    /// <summary>
    /// A defeat the supporters were not expecting — at home, to a side below you — on top of what
    /// the result cost anyway. Losing at Madrid is a Tuesday; losing at home to the bottom club is
    /// the thing they are still talking about in August.
    /// </summary>
    public static double AfterShock(double confidence, int yours, int theirs, bool atHome)
    {
        var below = yours - theirs;
        if (below < 12) return confidence;
        var move = -(4 + below * 0.18) * (atHome ? 1.6 : 1.0);
        return Clamp(confidence + move * Pull);
    }

    // ---- what they want, which is not what the board wants ----

    /// <summary>Below this the supporters have stopped giving you the benefit of the doubt.</summary>
    public const double Restless = 35;

    /// <summary>And below this they are actively calling for it.</summary>
    public const double WantYouOut = 18;

    /// <summary>
    /// What a crowd adds to a board already wavering. It does not sack anybody on its own — a
    /// board that still backs you is not moved by a bad afternoon's noise — but a board at the
    /// end of its patience and a ground that has turned is a different thing from a board at the
    /// end of its patience and a ground that has not.
    /// </summary>
    /// <returns>Points off the board's confidence, for the purposes of deciding, never stored.</returns>
    public static int Pressure(double confidence) => confidence switch
    {
        >= Restless => 0,
        >= WantYouOut => 3,
        _ => 7,
    };

    // ---- what it costs to put them off ----

    /// <summary>The most a price rise moves them, at double the going rate.</summary>
    const double PriceBite = 22;

    /// <summary>
    /// What charging more than the going rate does to them. Charging less buys a little goodwill
    /// and not much: they notice being gouged far more than being given a discount.
    /// </summary>
    public static double AfterPrice(double confidence, long asked, long going)
    {
        if (going <= 0) return confidence;
        var over = asked / (double)going - 1;
        var move = over > 0 ? -Math.Min(PriceBite, over * PriceBite) : -over * 4;
        return Clamp(confidence + move * Pull);
    }

    // ---- who comes ----

    /// <summary>How full the ground is at the settled point, which is what the economy assumed.</summary>
    public const double Ordinary = ClubFinance.FillRate;

    /// <summary>
    /// How full the ground is for one match.
    ///
    /// <para>
    /// Four things move it and none of them on its own fills or empties a ground: what the
    /// supporters make of you, who is visiting, what you are charging, and whether it is the one
    /// match of the season they would not miss. A sell-out is a sell-out — the ground cannot hold
    /// more than it holds — and even at their angriest some of them still come.
    /// </para>
    /// </summary>
    /// <param name="confidence">0–100.</param>
    /// <param name="yours">Your standing.</param>
    /// <param name="visitors">Theirs.</param>
    /// <param name="asked">What you are charging a head.</param>
    /// <param name="going">What a ticket is reckoned to be worth here.</param>
    public static double Fill(double confidence, int yours, int visitors, long asked, long going, bool derby)
    {
        var fill = Ordinary;
        // the mood, anchored at the settled point so that it is EXACTLY 1 there: a career already
        // running has to take the same money at the gate until something actually changes, and a
        // factor that happened to come to 1.04 at 60 would have handed every club a raise for
        // nothing the day this shipped
        fill *= Mood(confidence);
        // who is coming: a big name brings people who do not come every week
        fill *= 1 + Math.Clamp((visitors - yours) / 120.0, -0.06, 0.22);
        if (derby) fill *= 1.25;
        // Even at their angriest some of them still come — but that floor is about the MOOD, and
        // the price is applied after it. Floored together, charging a hundred times the going rate
        // cost you 40% of the crowd and made you rich: a ground empties when nobody can afford it.
        fill = Math.Clamp(fill, 0.22, 1.0) * Price(asked, going);
        return Math.Clamp(fill, 0, 1.0);
    }

    /// <summary>
    /// What charging over the going rate does to the crowd. It has no floor: a ticket nobody can
    /// afford is a ground nobody is in, and there is no price at which a club gets rich off an
    /// empty stadium.
    /// </summary>
    public static double Price(long asked, long going)
    {
        if (going <= 0) return 1;
        var over = asked / (double)going - 1;
        // The square term is what makes gouging a mistake rather than merely rude. With a linear
        // fall-off the takings converge instead of dropping, so charging a hundred times the rate
        // was revenue-neutral and cost you only the fans' goodwill. This way the money peaks about
        // 13% over the going rate and falls away after it: there is a right price, and it is near
        // the going one.
        return over > 0 ? 1 / (1 + over * 0.9 + over * over * 0.35) : Math.Min(1.12, 1 - over * 0.2);
    }

    /// <summary>
    /// What the mood alone does to a gate, either side of the settled point: about a third off at
    /// their angriest, a fifth on at their happiest, and exactly nothing at <see cref="Settled"/>.
    /// </summary>
    public static double Mood(double confidence) =>
        1 + (Clamp(confidence) - Settled) / 100.0 * (confidence >= Settled ? 0.5 : 0.62);

    /// <summary>The crowd itself.</summary>
    public static int Crowd(int capacity, double fill) => (int)Math.Round(Math.Max(0, capacity) * fill);

    // ---- the one match of the season ----
    //
    // Who a club's rivals are is NOT decided here any more, and not decided at all unless the
    // data says so: a derby is another club in the same town (Domain.Places), and a club without
    // one has none. There used to be an invented pairing — the division shuffled by the career's
    // seed — and it was mutual, stable and free, and still wrong: it told you a fixture was the
    // one match of the season when it was nothing of the kind, swung the crowd and the mood
    // double on it, and put it in the papers. A made-up rivalry is worse than no rivalry.
}
