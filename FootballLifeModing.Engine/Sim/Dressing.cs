namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// Who a player is, under the abilities (docs/dressing-room.md).
/// <para>
/// None of this is in the database. A personality is a pure function of the career's seed and the
/// player's id, so every one of a hundred thousand players has one, it is the same every time it
/// is asked for, and nothing had to be written, migrated or generated to give him it. It is the
/// same reasoning the staff use: a man is only made real where somebody will look at him, and a
/// personality nobody has looked at costs nothing to have.
/// </para>
/// </summary>
/// <param name="Ambition">How much he wants to play, and to play higher. Decides how hard being left out bites.</param>
/// <param name="Loyalty">How much the club itself is worth to him, against playing time and money.</param>
/// <param name="Professionalism">How he trains and keeps himself. Lifts how fast he grows, and steadies his morale.</param>
/// <param name="Temperament">How level he is. A low one swings hard either way; a high one barely moves.</param>
/// <param name="Determination">Whether he plays through a bad spell or sinks into it.</param>
public sealed record Personality(int Ambition, int Loyalty, int Professionalism, int Temperament, int Determination)
{
    /// <summary>Every trait is 1 to 20, as the game's own hidden attributes are.</summary>
    public const int Most = 20;

    /// <summary>
    /// His personality, which never changes. The salt is this file's own, so adding a trait here
    /// cannot move anything else that reads the career's seed.
    /// </summary>
    public static Personality Of(long seed, long playerId)
    {
        var rng = Seeded.Rng(seed, 77, playerId);
        // a bell rather than a flat draw: most players are ordinary, a few are difficult and a
        // few are models. Three dice over the range and the middle comes up far more often.
        int Trait() => Math.Clamp((rng.Next(1, 8) + rng.Next(1, 8) + rng.Next(1, 8)) - 1, 1, Most);
        return new Personality(Trait(), Trait(), Trait(), Trait(), Trait());
    }

    /// <summary>A trait as a share of the scale, 0 to 1, which is how the rules weigh one.</summary>
    static double Share(int trait) => (trait - 1) / (double)(Most - 1);

    public double AmbitionShare => Share(Ambition);
    public double LoyaltyShare => Share(Loyalty);
    public double ProfessionalismShare => Share(Professionalism);
    public double DeterminationShare => Share(Determination);

    /// <summary>
    /// How hard a change of mood hits him: a level head halves what an edgy one feels. It
    /// multiplies every move of morale, up or down, so a difficult player is the one whose mood
    /// you spend the season managing.
    /// </summary>
    public double Swing => 1.5 - Share(Temperament);

    /// <summary>
    /// What the staff would say about him, which is all a manager ever sees of a personality: the
    /// trait that stands out most, in the words a coach would use. A player with nothing
    /// remarkable about him is "level-headed", because that is what having no edges looks like.
    /// </summary>
    public string Read()
    {
        var traits = new (int Value, string High, string Low)[]
        {
            (Ambition, "ambitious", "unambitious"),
            (Loyalty, "loyal", "mercenary"),
            (Professionalism, "a model professional", "unprofessional"),
            (Temperament, "level-headed", "temperamental"),
            (Determination, "determined", "faint-hearted"),
        };
        var (value, high, low) = traits.OrderByDescending(t => Math.Abs(t.Value - 10.5)).First();
        return Math.Abs(value - 10.5) < 4 ? "level-headed" : value > 10.5 ? high : low;
    }
}

/// <summary>
/// What a player feels about being here, 0 to 100 (docs/dressing-room.md). It is moved by the
/// things he can see — whether he is playing as much as a man of his standing expects to, how the
/// side is doing, and whether what he was told came true — and it is felt back on the pitch,
/// because a player who has stopped caring plays below himself.
/// </summary>
public static class Morale
{
    /// <summary>
    /// Where a player sits when nothing has happened to him. It is the point at which morale
    /// changes nothing on the pitch, so every club in the world plays exactly as it would have
    /// before any of this existed until somebody starts looking at it.
    /// </summary>
    public const double Settled = 65;

    public const double Least = 0, Most = 100;

    /// <summary>Morale in the words the squad list shows.</summary>
    public static string Word(double morale) => morale switch
    {
        >= 85 => "delighted",
        >= 72 => "happy",
        >= 58 => "settled",
        >= 44 => "restless",
        >= 28 => "unhappy",
        _ => "furious",
    };

    /// <summary>Whether a player this unhappy will say so — ask to leave, or down tools.</summary>
    public const double Unrest = 30;

    /// <summary>
    /// The share of his club's minutes a player of this standing expects. A key player who plays
    /// two games in five is being told something, and a youth player who plays none is not.
    /// </summary>
    public static double Expected(string status) => status switch
    {
        SquadStatus.Key => 0.80,
        SquadStatus.Regular => 0.60,
        SquadStatus.Rotation => 0.35,
        SquadStatus.Backup => 0.15,
        _ => 0.05,
    };

    /// <summary>
    /// A week's worth of being played, or not. <paramref name="share"/> is the share of the club's
    /// minutes he has had this season; the gap between that and what his standing expects is what
    /// moves him, the more so the more ambitious he is. It is deliberately slow: a fortnight on
    /// the bench is a grumble, half a season of it is a problem.
    /// </summary>
    public static double AfterWeek(double morale, Personality who, double share, string status)
    {
        var gap = share - Expected(status);
        // being played more than your standing expects is worth less than being played less is
        // worth against you: nobody is delighted to be picked, they are only upset to be dropped
        var move = gap >= 0 ? gap * 4 : gap * 9 * (0.5 + who.AmbitionShare);
        // a professional turns up whatever he thinks of it, and drifts back toward settled
        var drift = (Settled - morale) * (0.04 + 0.08 * who.ProfessionalismShare);
        return Clamp(morale + move * who.Swing + drift);
    }

    /// <summary>
    /// What a result does to him. Winning lifts the whole squad and losing drags on it, but it
    /// counts for more for a man who was on the pitch; a determined player takes a beating
    /// better than a faint-hearted one.
    /// </summary>
    /// <param name="points">3, 1 or 0, as the club took them.</param>
    public static double AfterMatch(double morale, Personality who, bool played, int points)
    {
        var move = points switch { 3 => 2.2, 1 => 0.3, _ => -2.0 };
        if (!played) move *= 0.45;
        if (move < 0) move *= 1.3 - 0.6 * who.DeterminationShare;
        return Clamp(morale + move * who.Swing);
    }

    /// <summary>
    /// Something said to him that turned out to be true, or not: a promise kept or broken, a
    /// transfer request granted or refused. These are the hard knocks, felt at once.
    /// </summary>
    public static double AfterWord(double morale, Personality who, double move) => Clamp(morale + move * who.Swing);

    public static double Clamp(double morale) => Math.Clamp(morale, Least, Most);
}

/// <summary>
/// What you say to them before kick-off (docs/dressing-room.md). A talk is not worth much on its
/// own — a point or two of mood either way — but it is worth it to the right man, and the wrong
/// word to the wrong man costs you. It reaches the pitch through morale, which is the channel the
/// duels already read, rather than through a number of its own.
/// </summary>
public static class Talks
{
    /// <summary>Say nothing and let them get on with it. Never wrong, never worth anything.</summary>
    public const string Calm = "calm";

    /// <summary>Tell them they are good enough. The young and the faint-hearted need to hear it.</summary>
    public const string Encourage = "encourage";

    /// <summary>Tell them what you expect. It lands on a professional and grates on everyone else.</summary>
    public const string Demand = "demand";

    /// <summary>Tear into them. A determined squad answers it; a brittle one folds.</summary>
    public const string Blast = "blast";

    public static readonly string[] All = [Calm, Encourage, Demand, Blast];

    public static string Title(string tone) => tone switch
    {
        Encourage => "Tell them they can win it",
        Demand => "Tell them what you expect",
        Blast => "Tear into them",
        _ => "Say nothing much",
    };

    /// <summary>
    /// What one player makes of it, as a move of his morale. Everything here is small; the point
    /// is which way it goes for whom, not how far.
    /// </summary>
    /// <param name="who">His personality, which is the whole of why it lands or does not.</param>
    /// <param name="underdog">Whether the side is the weaker one today, when being told it can win means something.</param>
    public static double Reaction(string tone, Personality who, bool underdog) => tone switch
    {
        Encourage =>
            // it is worth most to a man who doubts himself, and nothing to one who does not
            (1.0 - who.DeterminationShare) * 3.5 + (underdog ? 1.5 : 0) - 0.5,
        Demand =>
            // a professional hears a standard; anybody else hears a complaint
            who.ProfessionalismShare * 4.0 - 1.8,
        Blast =>
            // the hard one: it works, but only on a squad built to take it
            who.DeterminationShare * 7.0 - 4.5 - (1.0 - who.Swing) * 2.0,
        _ => 0.2,
    };
}
