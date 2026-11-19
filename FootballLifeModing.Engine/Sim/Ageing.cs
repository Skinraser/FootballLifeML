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
    /// level is, come out about −0.3 a season at 29–30, −0.8 at 31–32, −1.5 at 33–34 and −2.5 at
    /// 35–36: the world file's own men hold their level into their middle thirties far better than
    /// the flat rule let them.
    /// </summary>
    public static double PerSeason(Kind kind, int age) => kind switch
    {
        Kind.Pace => age switch { <= 27 => 0, <= 30 => 0.8, <= 32 => 1.6, <= 34 => 2.4, <= 36 => 3.4, _ => 4.5 },
        Kind.Strength => age switch { <= 29 => 0, <= 31 => 0.3, <= 32 => 0.6, <= 34 => 1.2, <= 36 => 2.2, _ => 3.2 },
        Kind.Touch => age switch { <= 30 => 0, <= 32 => 0.4, <= 34 => 1.0, <= 36 => 2.0, _ => 3.0 },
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

    /// <summary>Nobody plays on past this, however good.</summary>
    public const int Oldest = 42;

    /// <summary>
    /// Whether a man at a club hangs up his boots this summer, and why. No dice: the same man in
    /// the same place gives the same answer. Each of these pulls him towards stopping, and he stops
    /// when they come to half or more:
    /// <list type="bullet">
    /// <item><b>His body.</b> Every year past 31 tells, more each year.</item>
    /// <item><b>Falling off.</b> Well below his own best, and hardly playing: the game is telling him.</item>
    /// <item><b>His drive.</b> Determination and ambition keep a man going towards 40; a man without them stops at 33 while he is still good.</item>
    /// <item><b>Still being good.</b> A man who is still one of the better players anywhere is asked to stay, and mostly does.</item>
    /// <item><b>A long injury.</b> Months out at 33 or more is often the end of it.</item>
    /// </list>
    /// A man nobody wants is not decided here: he is out of contract, and stops when nobody signs
    /// him (<see cref="UnsignedRetires"/>).
    /// </summary>
    /// <param name="peak">The best he has been while the career has watched him.</param>
    /// <param name="playing">His share of the minutes, 0.25 to 1.</param>
    /// <param name="drive">Determination and ambition together, 0 to 1.</param>
    /// <param name="monthsOut">How long the injury he has keeps him out from today, in months; 0 for a fit man.</param>
    public static (bool Retires, string Why) Retires(int age, int level, int peak, double playing, double drive, double monthsOut)
    {
        if (age >= Oldest) return (true, "his age");
        if (age < ThinksFrom) return (false, "");
        // fitted to the world file: of its men of 32, about a fifth have stopped by 33, half by 35,
        // four in five by 37 and all but a few by 40. Because nothing here is rolled, each man in
        // effect has an age he stops at, set by his drive and how good he still is, and the weights
        // spread those ages the way the world's own pyramid thins out.
        var body = 0.32 + (age - 31) * 0.06;
        var fallen = Math.Clamp((peak - level - 2) / 8.0, 0, 1) * Math.Clamp((0.75 - playing) / 0.5, 0, 1) * 0.45;
        var will = (0.5 - Math.Clamp(drive, 0, 1)) * 0.9;
        var good = Math.Clamp((level - 68) / 60.0, -0.3, 0.3);
        var hurt = age >= 33 ? Math.Clamp(monthsOut / 6.0, 0, 1) * 0.35 : 0;
        var pull = body + fallen + will - good + hurt;
        if (pull < 0.5) return (false, "");
        // the reason given is whatever pushed him over most: his years past 31, not the part of the
        // pull every man of 32 carries
        var why = new[] { (body - 0.32, "his age"), (fallen, "he has fallen off and no longer plays"), (will, "he has had enough"), (hurt, "an injury") }
            .MaxBy(x => x.Item1).Item2;
        return (true, why);
    }

    /// <summary>
    /// A free agent who has gone a whole window and more without a club, at 30 or over, stops: nobody
    /// wants him at a level he would play at. A younger man drops out of football after two years of it.
    /// </summary>
    /// <param name="monthsUnsigned">How long since he last had a club.</param>
    public static bool UnsignedRetires(int age, double monthsUnsigned) =>
        age >= 30 ? monthsUnsigned >= 7 : monthsUnsigned >= 24;
}
