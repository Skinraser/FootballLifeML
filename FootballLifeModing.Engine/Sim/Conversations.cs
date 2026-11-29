namespace FootballLifeModing.Engine.Sim;

// What is said to you and what you say back: the press, the board and your own players
// (docs/conversations.md). The rules here are the pure part — how a word lands on a man of a given
// personality, how much a promise is worth from a manager with your record, and the words a
// reaction is told in. Which questions come up, and what each answer does, is read off the career
// itself in CareerGame.Conversations.

/// <summary>Who is asking.</summary>
public static class Speaker
{
    public const string Press = "press", Board = "board", Player = "player";
}

/// <summary>Who hears an answer. The same sentence lands differently in each.</summary>
public static class Audience
{
    public const string Fans = "fans", Board = "board", Squad = "squad", Player = "player";
}

/// <summary>
/// One consequence of something said: who feels it, how much, and why, in words. A move of fan or
/// board confidence is in points of it; a move of a player's or the squad's mood is in points of
/// morale before his temperament has had its say (<see cref="Morale.AfterWord"/>).
/// </summary>
/// <param name="Why">Why they take it that way, said the way an assistant would say it.</param>
/// <param name="PlayerId">The one man it is about, for <see cref="Audience.Player"/>.</param>
/// <param name="Lean">For the squad: the trait that decides how much each man feels it (<see cref="Words.Leaning"/>).</param>
/// <param name="Personal">Read off a man's personality, so only an assistant who knows him can say it in advance.</param>
public sealed record Effect(string Who, double By, string Why, long? PlayerId = null, string? Lean = null, bool Personal = false);

/// <summary>Which trait decides how much of a word to the whole squad each man takes.</summary>
public static class Lean
{
    /// <summary>Felt most by the loyal: the club, its name, being stood up for.</summary>
    public const string Loyalty = "loyalty";

    /// <summary>Felt most by the ambitious: being told the club wants more, or that it does not.</summary>
    public const string Ambition = "ambition";

    /// <summary>Felt most by the professionals: standards, honesty, being told the truth.</summary>
    public const string Pro = "pro";

    /// <summary>
    /// Splits the room by temperament: the level-headed take it one way and the temperamental the
    /// other. Pressure taken off is a relief to a nervous man and a let-down to a fiery one.
    /// </summary>
    public const string Temper = "temper";

    /// <summary>
    /// Splits the room by professionalism: a professional hears a standard being set, anybody else
    /// hears a complaint.
    /// </summary>
    public const string Standard = "standard";
}

public static class Words
{
    /// <summary>
    /// What your word is worth to people who have heard it before: a manager who keeps his promises
    /// is believed a little more each time, and one who breaks them is believed a lot less. It
    /// scales what a promise buys you on the day, never what breaking it costs.
    /// </summary>
    public static double Credit(int kept, int broken) => Math.Clamp(1 + 0.12 * kept - 0.3 * broken, 0.3, 1.4);

    /// <summary>How much of a word to the squad one man takes, from the trait it leans on.</summary>
    public static double Leaning(Personality p, string? lean)
    {
        var temper = 1.5 - p.Swing; // the temperament share, 0 temperamental .. 1 level
        return lean switch
        {
            Lean.Loyalty => 0.3 + 1.4 * p.LoyaltyShare,
            Lean.Ambition => 0.3 + 1.4 * p.AmbitionShare,
            Lean.Pro => 0.3 + 1.4 * p.ProfessionalismShare,
            // −1 for the most temperamental man, +1 for the most level: the sign is the point
            Lean.Temper => 1.4 * (temper * 2 - 1),
            Lean.Standard => 1.4 * (p.ProfessionalismShare * 2 - 1),
            _ => 1,
        };
    }

    /// <summary>
    /// What a man of this personality makes of being told what is expected of him: a
    /// professional hears a standard, a determined man hears a challenge, and anybody else hears
    /// a complaint. In morale before his temperament: from about −6 to about +5.
    /// </summary>
    public static double Challenged(Personality p) =>
        Math.Round(-6 + 6 * p.ProfessionalismShare + 5 * p.DeterminationShare, 1);

    /// <summary>
    /// What being named in public does to a man: it hurts everybody, but a determined
    /// professional turns some of it into wanting to prove you wrong.
    /// </summary>
    public static double Named(Personality p) =>
        Math.Round(-9 + 4 * p.DeterminationShare + 3 * p.ProfessionalismShare, 1);

    /// <summary>What being told he may find another club does to him: the ambitious want out anyway, the loyal are hurt.</summary>
    public static double ShownTheDoor(Personality p) =>
        Math.Round(-7 + 6 * p.AmbitionShare + 4 * (1 - p.LoyaltyShare), 1);

    // ---- the words ----

    /// <summary>How a reaction is told: never a number, only how strongly and which way.</summary>
    public static string Verb(double by, bool would, bool plural) => (by, would) switch
    {
        (>= 4, true) => "would love it",
        (>= 1, true) => "would like it",
        (> -1, true) => "would hardly notice",
        (> -4, true) => "would not like it",
        (_, true) => "would be angry",
        (>= 4, false) => "loved it",
        (>= 1, false) => "liked it",
        (> -1, false) => "hardly noticed",
        (> -4, false) => "did not like it",
        _ => plural ? "were angry" : "was angry",
    };

    /// <summary>Who a reaction belongs to, the way a sentence starts.</summary>
    public static string Who(string audience, string? name = null) => audience switch
    {
        Audience.Fans => "The supporters",
        Audience.Board => "The board",
        Audience.Squad => "The dressing room",
        _ => name ?? "He",
    };

    /// <summary>
    /// How good an assistant has to be to know how a particular man will take something. Below
    /// it he says so rather than guessing, which is honest and is also what a poor one is worth.
    /// </summary>
    public const int KnowsThePlayers = 50;
}
