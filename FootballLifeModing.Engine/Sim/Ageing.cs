namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// Growing old, the way footballers do (docs/youth.md, part 6). It used to be one number for
/// everybody of an age — every ability down by the same points at 31, the same chance of stopping
/// at 34, certain at 38 — so a playmaker aged like a sprinter, a professional like a man who never
/// trained, and the world's 38-year-olds all retired in the same summer.
/// <para>
/// Now each ability ages on its own clock: legs first, then strength, then touch, and the reading
/// of the game last; a keeper's hands last longest of all. A man's level is read off his best
/// abilities (PlayerLevel), so his position takes care of itself — a winger who lives on pace drops
/// faster than a centre-back who reads the game. How fast the clock runs is his own: a man who
/// plays every week stays sharp, a professional looks after himself.
/// </para>
/// </summary>
public static class Ageing
{
    /// <summary>The groups abilities age in, by column.</summary>
    public enum Kind { Pace, Strength, Touch, Reading, Goalkeeping }

    static readonly Dictionary<string, Kind> Kinds = new()
    {
        ["speed"] = Kind.Pace, ["acceleration"] = Kind.Pace, ["stamina"] = Kind.Pace, ["jump"] = Kind.Pace,
        ["physical_contact"] = Kind.Strength, ["balance"] = Kind.Strength, ["kicking_power"] = Kind.Strength,
        ["ball_control"] = Kind.Touch, ["dribbling"] = Kind.Touch, ["tight_possession"] = Kind.Touch,
        ["low_pass"] = Kind.Touch, ["lofted_pass"] = Kind.Touch, ["finishing"] = Kind.Touch,
        ["heading"] = Kind.Touch, ["place_kicking"] = Kind.Touch, ["curl"] = Kind.Touch,
        ["offensive_awareness"] = Kind.Reading, ["defensive_awareness"] = Kind.Reading,
        ["ball_winning"] = Kind.Reading, ["aggression"] = Kind.Reading,
        ["gk_awareness"] = Kind.Goalkeeping, ["gk_catching"] = Kind.Goalkeeping, ["gk_clearing"] = Kind.Goalkeeping,
        ["gk_reflexes"] = Kind.Goalkeeping, ["gk_reach"] = Kind.Goalkeeping,
    };

    /// <summary>Which clock an ability ages on; one not listed ages as touch does.</summary>
    public static Kind KindOf(string column) => Kinds.GetValueOrDefault(column, Kind.Touch);

    /// <summary>
    /// Points a season an ordinary man loses from an ability of this kind at this age — playing
    /// half the time, as professional as most. The best ten of an outfielder's abilities, which his
    /// level is, come out about −0.3 a season at 29–30, −0.6 at 31–32, −1.1 at 33–34 and −2.2 at
    /// 35–36: the world file's own men hold their level into their middle thirties far better than
    /// the flat rule let them, and the first ten-season run still lost its 80s of 32 to 35 at
    /// twice the rate the world file's ages say (docs/youth.md).
    /// </summary>
    public static double PerSeason(Kind kind, int age) => kind switch
    {
        Kind.Pace => age switch { <= 27 => 0, <= 30 => 0.8, <= 32 => 1.3, <= 34 => 1.9, <= 36 => 3.0, _ => 4.5 },
        Kind.Strength => age switch { <= 29 => 0, <= 31 => 0.3, <= 32 => 0.5, <= 34 => 0.9, <= 36 => 2.0, _ => 3.2 },
        Kind.Touch => age switch { <= 30 => 0, <= 32 => 0.3, <= 34 => 0.7, <= 36 => 1.7, _ => 3.0 },
        Kind.Reading => age switch { <= 32 => 0, <= 34 => 0.5, <= 36 => 1.4, _ => 2.4 },
        Kind.Goalkeeping => age switch { <= 31 => 0, <= 33 => 0.3, <= 35 => 0.9, <= 37 => 1.8, _ => 3.0 },
        _ => 0,
    };

    /// <summary>
    /// How fast his clock runs against an ordinary man's. Playing every week keeps a man sharp, and
    /// sitting on the bench makes him old (0.75 to 1.2); looking after himself is worth as much again
    /// (0.75 for a model professional, 1.25 for a careless one). Good coaching slows it further, and
    /// is applied where the coaching is known.
    /// </summary>
    /// <param name="playing">His share of the minutes as growth reads it, 0.25 (never) to 1 (every minute).</param>
    /// <param name="professionalism">His professionalism as a share of the scale, 0 to 1 (Personality).</param>
    public static double Pace(double playing, double professionalism) =>
        (1.35 - 0.6 * Math.Clamp(playing, 0, 1)) * (1.25 - 0.5 * Math.Clamp(professionalism, 0, 1));

    /// <summary>
    /// What one ability loses in half a season, in whole points: the half-season's share of the
    /// season's loss, with the part of a point left over taken or not by the roll given — so over a
    /// few seasons he loses exactly what the rate says, and not in lockstep with everybody else.
    /// </summary>
    public static int Loss(string column, int age, double pace, double u) =>
        (int)Math.Floor(PerSeason(KindOf(column), age) / 2 * pace + u);

    /// <summary>The youngest a man thinks about stopping.</summary>
    public const int ThinksFrom = 32;

    /// <summary>Nobody plays on past this, however good: an outfielder, and a goalkeeper.</summary>
    public const int Oldest = 42, OldestKeeper = 45;

    /// <summary>How many years longer a goalkeeper's body lasts than an outfielder's.</summary>
    public const int KeeperYears = 3;

    /// <summary>
    /// Whether a man at a club hangs up his boots this summer, and why. No dice: the same man in
    /// the same place gives the same answer. Each of these pulls him towards stopping, and he stops
    /// when they come to half or more:
    /// <list type="bullet">
    /// <item><b>His body.</b> Every year past 32 tells; a goalkeeper's body lasts three years longer.</item>
    /// <item><b>Falling off.</b> Well below his own best, and hardly playing: the game is telling him.</item>
    /// <item><b>His drive.</b> Determination and ambition: a man without them stops at 35, one full of them plays to 41.</item>
    /// <item><b>Still being good.</b> A man who is still one of the better players anywhere is asked to stay, and mostly does.</item>
    /// <item><b>A long injury.</b> Months out at 33 or more is often the end of it.</item>
    /// </list>
    /// An ordinary outfielder, fit and as driven as most, stops at 38; most stop between 35 and 39,
    /// the driven and the good play past 40, goalkeepers most of all, and only a man who has fallen
    /// off, lost his drive and his place, or been badly hurt stops at 32 to 34 (docs/youth.md).
    /// A man nobody wants is not decided here: he is out of contract, and stops when nobody signs
    /// him (<see cref="UnsignedRetires"/>).
    /// </summary>
    /// <param name="peak">The best he has been while the career has watched him.</param>
    /// <param name="playing">His share of the minutes, 0.25 to 1.</param>
    /// <param name="drive">Determination and ambition together, 0 to 1.</param>
    /// <param name="monthsOut">How long the injury he has keeps him out from today, in months; 0 for a fit man.</param>
    /// <param name="keeper">Whether he is a goalkeeper.</param>
    public static (bool Retires, string Why) Retires(int age, int level, int peak, double playing, double drive, double monthsOut,
                                                     bool keeper = false)
    {
        if (age >= (keeper ? OldestKeeper : Oldest)) return (true, "his age");
        if (age < ThinksFrom) return (false, "");
        // the body's pull reaches half on its own at 38 (41 for a keeper); the rest moves that age
        // a few years either way. Nothing here is rolled, so each man in effect has an age he stops
        // at, set by his drive, how good he still is and what has happened to him.
        var body = Math.Max(0, age - 32 - (keeper ? KeeperYears : 0)) * 0.09;
        var fallen = Math.Clamp((peak - level - 2) / 8.0, 0, 1) * Math.Clamp((0.75 - playing) / 0.5, 0, 1) * 0.6;
        var will = (0.5 - Math.Clamp(drive, 0, 1)) * 0.6;
        var good = Math.Clamp((level - 68) / 80.0, -0.3, 0.15);
        var hurt = age >= 33 ? Math.Clamp(monthsOut / 6.0, 0, 1) * 0.45 : 0;
        var pull = body + fallen + will - good + hurt;
        if (pull < 0.5) return (false, "");
        // the reason given is whatever pushed him over most
        var why = new[] { (body, "his age"), (fallen, "he has fallen off and no longer plays"), (will, "he has had enough"), (hurt, "an injury") }
            .MaxBy(x => x.Item1).Item2;
        return (true, why);
    }

    /// <summary>
    /// A free agent nobody signs stops: at 34 or over after a whole window and more without a club,
    /// at 30 to 33 after a year of it, and a younger man drops out of football after two years.
    /// </summary>
    /// <param name="monthsUnsigned">How long since he last had a club.</param>
    public static bool UnsignedRetires(int age, double monthsUnsigned) =>
        age >= 34 ? monthsUnsigned >= 7 : age >= 30 ? monthsUnsigned >= 12 : monthsUnsigned >= 24;
}
