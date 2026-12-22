namespace FootballLifeModing.Engine.Sim;

/// <summary>Where a player stands in his squad, which sets his wage, his demands and how much he plays.</summary>
public static class SquadStatus
{
    public const string Key = "key", Regular = "regular", Rotation = "rotation", Backup = "backup", Youth = "youth";
    public static readonly string[] All = [Key, Regular, Rotation, Backup, Youth];

    /// <param name="rank">0 = the squad's best player.</param>
    public static string Of(int rank, int age) => rank switch
    {
        < 3 => Key,
        < 11 => Regular,
        < 18 => Rotation,
        _ when age <= 20 => Youth,
        _ => Backup,
    };

    /// <summary>
    /// How his wage compares with what his value alone would earn.
    ///
    /// The drop past the first eighteen is steep on purpose. A squad in this database is half as
    /// big again as a real one — a League Two club carries forty names where the real one carries
    /// twenty-three — and the men beyond the eighteen are reserves and academy boys, who in real
    /// football are paid a small fraction of a first-teamer rather than four fifths of him. Paying
    /// them four fifths was what made a club's wage bill come out at half what it should be for
    /// the eleven who play and twice what it should be for the squad as a whole (docs/economy.md).
    /// </summary>
    public static double WageFactor(string status) => status switch
    {
        Key => 1.30, Regular => 1.10, Rotation => 0.80, Backup => 0.35, _ => 0.25,
    };

    /// <summary>How much he plays, as far as growth is concerned, until minutes are counted (0–1).</summary>
    public static double Playing(string status) => status switch
    {
        Key => 1.0, Regular => 0.95, Rotation => 0.8, Youth => 0.75, _ => 0.55,
    };
}

/// <summary>What a contract looks like, and what a player asks for one.</summary>
public static class Contracts
{
    /// <summary>
    /// What a club pays him a week: what his value earns, then where he stands in the squad, then
    /// what the club's league can afford. It used to have a floor — €500, then €120 — and every
    /// player below it was paid exactly it: a Moldovan reserve the same as a Championship regular,
    /// and a part-timer in an Australian state league what a full-time professional earns
    /// (docs/economy.md).
    /// </summary>
    /// <param name="scale">What the paying club's league can afford against the rest of the world (CareerGame.PayScale): 1 where money is no object.</param>
    /// The least is the paying club's own (<see cref="Pay"/>): a part-timer in an Australian state
    /// league is still paid a part-timer's money, a reserve at a professional club a professional's.
    public static long Wage(long value, string status, Pay? scale = null)
    {
        var pay = scale ?? Pay.Full;
        return pay.Capped(Math.Max(Economy.Round(Economy.Wage(value) * SquadStatus.WageFactor(status) * pay.Scale), pay.Floor(value)), value);
    }

    /// <summary>The longest contract he'll sign: older players only want short ones.</summary>
    public static int MaxYears(int age) => age >= 33 ? 1 : age >= 30 ? 3 : 5;

    /// <summary>
    /// How long a contract given to him at a club runs, in seasons: a young man the club means to
    /// play is tied down longest, a man in his prime for as long as he is in its plans, and a man
    /// past thirty for a season or two. It used to be drawn at random within those bounds.
    /// </summary>
    public static int Years(int age, string status)
    {
        var plays = status is SquadStatus.Key or SquadStatus.Regular;
        return Math.Min(MaxYears(age), age switch
        {
            <= 23 => plays ? 5 : 4,
            <= 29 => plays ? 4 : 3,
            _ => status == SquadStatus.Key ? 2 : 1,
        });
    }

    /// <summary>
    /// The wage he asks: what he is worth, not the place a club has for him. It is his rating and
    /// age (his value), priced at what men of his level are paid where they play (his market), only
    /// partly at what the club he would sign for pays — and then how long he has been without a
    /// club and how much he has been playing. On top, more than he has now (a little more to stay,
    /// more to move), the more so in his prime (<see cref="Prime"/>), and less of it the less he
    /// has played: a man stuck in the reserves is glad of the same money somewhere he will play.
    ///
    /// <para>
    /// It used to be the club's going rate for the place he would have in its squad, at its own
    /// league's scale. A man worth a first-team wage in Italy asked a Georgian club the Georgian
    /// rate for a reserve — €15 a week for a 66-rated goalkeeper who would be its first choice —
    /// because Georgia pays 3% of the world's rate and the squad's eighteen outfielders were all
    /// rated above him.
    /// </para>
    /// </summary>
    /// <param name="months">For a free agent, how long he has been without a club (<see cref="Unsigned"/>).</param>
    /// <param name="star">A man still at the top past his prime (<see cref="Star"/>): he does not take less to stay.</param>
    /// <param name="scale">What the club he would sign for pays (CareerGame.PayScale): its floor, its most, and its league's scale.</param>
    /// <param name="market">What leagues pay men of his level, where they play (CareerGame.MarketScale); 0 when not known, and then the club's own.</param>
    /// <param name="playing">How much he has been playing, 0–1 (CareerGame.PlayedShare).</param>
    public static long Demand(long value, long currentWage, bool staying, int age, int months = 0, bool star = false,
                              Pay? scale = null, double market = 0, double playing = 1)
    {
        var pay = scale ?? Pay.Full;
        var played = Math.Clamp(playing, 0, 1);
        // to stay, a man in his prime asks a rise on what he has; past it he knows he is not the
        // player he was and asks to keep the top of what a man of his age keeps (PastPrime). To
        // move, he wants something for the upheaval, a little less of it as he gets older. A man
        // who has hardly played asks no rise at all
        var stay = age <= 30 ? 1.05 : age <= 32 ? 1.03 : PastPrime(age, star).Top;
        var move = age switch { <= 30 => 1.15, <= 32 => 1.08, _ => 1.03 };
        var rise = staying ? stay : move;
        if (rise > 1) rise = 1 + (rise - 1) * played;
        var worth = Economy.Wage(value) * Priced(market, pay.Scale) * Prime(age) * Bench(played);
        var asks = Economy.Round(Math.Max(worth, currentWage * rise) * Unsigned(months));
        // never under the least the club pays a senior man, however long he has waited
        asks = Math.Max(asks, pay.Floor(value));
        // nobody in the league is paid more than its most, so a man already paid within it asks no
        // more than that; one paid more elsewhere still asks what he has, and a club there can't meet it
        return pay.Cap > 0 && currentWage <= pay.Cap ? pay.Capped(asks, value) : asks;
    }

    /// <summary>How much the club he would sign for weighs against his own market, going down a league and going up one.</summary>
    public const double DownWeight = 0.3, UpWeight = 0.7;

    /// <summary>
    /// The scale his wage is priced at: his market, pulled towards the paying club's league — a
    /// little when it pays less (he knows what he is worth, and a poorer league has to come some
    /// way to him), most of the way when it pays more (he knows what they can afford).
    /// </summary>
    public static double Priced(double market, double club)
    {
        if (market <= 0 || club <= 0) return Math.Max(club, market) is > 0 and var any ? any : 1.0;
        var w = club < market ? DownWeight : UpWeight;
        return Math.Pow(market, 1 - w) * Math.Pow(club, w);
    }

    /// <summary>The least share of his worth a man who never plays asks; all of it for one who always does.</summary>
    public const double BenchLeast = 0.7;

    /// <summary>What playing this much leaves of his asking: a man in the reserves for a season asks less to get out.</summary>
    public static double Bench(double playing) => BenchLeast + (1 - BenchLeast) * Math.Clamp(playing, 0, 1);

    /// <summary>
    /// The share of what he earns now that a man past his prime keeps on a new deal: a range, not a
    /// cliff, coming down a little at a time as he gets older — all of it at 31 and 32, 85 to 90%
    /// at 33 and 34, 75 to 80% at 35 and 36, and less after that. He asks for the top of the range;
    /// where a club opens in it is how much it needs him (Renewal.Keeps). A star who is still at
    /// the top keeps everything: nobody cuts the pay of a man who is still among the best.
    /// </summary>
    public static (double Floor, double Top) PastPrime(int age, bool star = false) =>
        star ? (1.0, 1.0) : age switch
        {
            <= 30 => (1.0, 1.0),
            <= 32 => (0.95, 1.0),
            <= 34 => (0.85, 0.90),
            <= 36 => (0.75, 0.80),
            _ => (0.65, 0.70),
        };

    /// <summary>The level a man past his prime still has to be at to keep his whole wage, and the one he must have reached.</summary>
    public const int StarStill = 80, StarPeak = 83;

    /// <summary>
    /// Whether a man past thirty is still a star: one who was among the best in the world (83 or
    /// more at his height) and has not fallen below 80. He is paid as one wherever he goes.
    /// </summary>
    public static bool Star(int level, int peak, int age) => age > 30 && level >= StarStill && Math.Max(level, peak) >= StarPeak;

    /// <summary>
    /// How much more than the going rate a man asks for his age: nothing while he is still making
    /// his name, a tenth more from 24 to 30, when he is at his best and knows it, a little at 31 and
    /// 32 as his prime runs out, and nothing after it.
    /// </summary>
    public static double Prime(int age) => age switch { <= 23 => 1.0, <= 30 => 1.1, <= 32 => 1.05, _ => 1.0 };

    /// <summary>
    /// How much of what he would ask a free agent still asks after months without a club: nobody
    /// has come for him at his price, so he comes down — by a twelfth a month, to a little under
    /// half of it, which is the least a man will play for before he would rather stop.
    /// </summary>
    public static double Unsigned(int months) => Math.Max(0.45, 1 - Math.Max(0, months) / 12.0);

    /// <summary>
    /// A release clause, a fee his club can't refuse: what one of a club's key men asks for, so the
    /// club that wants him most can have him at a price set high enough to keep everybody else off.
    /// It used to be a one-in-three chance on any contract, at a random two to four times his value.
    /// </summary>
    public const double ClauseTimes = 3.0;

    public static long? ReleaseClause(long value, string status) =>
        status == SquadStatus.Key ? Economy.Round(value * ClauseTimes) : null;

    /// <summary>The share of his remaining wages a club pays to end his contract early.</summary>
    public const double PayOff = 0.5;
}

/// <summary>
/// How players change: young ones grow towards a hidden potential, the more they play; from
/// about 30 they decline; the oldest retire. A step is half a season.
/// </summary>
public static class Growth
{
    /// <summary>
    /// How high this player could ever go, which is the most important number about a young one
    /// and the one the world is least sure of (docs/youth-and-potential.md).
    ///
    /// It is not a flat roll. Measured over the 164,446 real players in the database who are at
    /// their peak — 24 to 30, so where they ended up IS what they had in them — the world looks
    /// like this: 64% never get past 65, 9% reach 70-74, 4% reach 75-79, under half a percent
    /// reach 80, and sixteen players in the whole world are 85 or better. So the curve is a low
    /// hump with a long thin tail, and a roll that gives every boy the same chance of 22 points
    /// of headroom — which is what this used to do — makes every academy a wonderkid factory.
    ///
    /// The academy he was raised at does not hand out a number; it moves the odds. The same
    /// measurement by league bears that out: of the peak players in the four strongest leagues
    /// 72% are 78 or better, in the next tier 16%, in the middle 1.1%, and in the weakest 0.05% —
    /// each step about ten times rarer than the one above. Never zero, though. There is a 79 in
    /// Malaysia and a 78 in Thailand, and a world where there could not be is a poorer one.
    /// </summary>
    /// <param name="academy">How good the club that raised him is, 0-100 (CareerGame.Standing).</param>
    public static int Potential(int level, int age, int academy, Random rng)
    {
        // the most anyone of this age could still add, which nobody reaches. A man can still come
        // on in his late twenties and even past thirty — a late bloomer, a striker who learns the
        // game, a centre-back who reads it better every year — but less and less, and not after 32
        // (docs/youth.md). The world file bears it out: its men of 80 and better are most numerous
        // at 29 and 30, not at 26.
        var ceiling = AgeRoom(age);
        if (ceiling == 0) return Math.Min(99, level);
        // two parts. What an ordinary man of this age still has in him, read off the world file's
        // own age curve (its men gain about a point a year from 16 to 23, half that to 27, a little
        // more by 30), spread half either way; without it the world's young players hardly grew,
        // every cohort came out a point or two below the one it replaced, and ten seasons on the
        // leagues were weaker (docs/youth.md). And the exceptional part on top, the one that makes a
        // star: u^shape pulls a flat roll down towards nothing, so the bigger the shape, the rarer
        // the top of the band. A good academy is not generous, it is merely less brutal.
        var shape = TopShape + (BottomShape - TopShape) * (1 - Math.Clamp(academy, 0, 100) / 100.0);
        var room = Ordinary(age) * (0.5 + rng.NextDouble()) + ceiling * (age <= 16 ? BoysExceptional : Exceptional) * Math.Pow(rng.NextDouble(), shape);
        var reach = Math.Min(99, level + (int)Math.Round(room));
        // and the very top is thinner still, whoever you are and wherever you started. The first
        // roll says how much of his age's headroom he has; this one says that the last stretch of
        // it — the part that separates a very good player from one of the best in the world — is
        // not simply more of the same. Without it a boy who is already 78 walks into 85, and the
        // world ends up with ten times as many of them as it has.
        // It squeezes only what is above both 76 and where he already is: squeezing from 76 put
        // half the young men already at 79 to 81 under their own level, so they never grew again
        // and the world's 80s were not replaced (docs/youth.md).
        var floor = Math.Max(RarefiedFrom, level);
        if (reach > floor)
            // and the higher he already is, the harder each further point: an 83 has less of the
            // room above him than a 77 (the first run with the squeeze fixed doubled the world's 85s)
            reach = floor + (int)Math.Round((reach - floor) * Math.Pow(rng.NextDouble(), RarefiedShape + (floor - RarefiedFrom) * 0.12));
        // and 85 and better is the world's few dozen best. A second squeeze above 84 (and above
        // where he already is, as before) keeps them that: with only the first, the 32 of the
        // world file were 65 five seasons on and still rising (docs/youth.md).
        // The further below it he still is, the less sure that is: a boy of 58 with the room to be
        // 88 is a guess about ten years away, a man of 79 is not (docs/youth.md).
        var elite = Math.Max(EliteFrom, level);
        if (reach > elite)
            reach = elite + (int)Math.Round((reach - elite) * Math.Pow(rng.NextDouble(), EliteShape + Math.Max(0, FarBelow - level) * FarShape));
        return reach;
    }

    /// <summary>How the headroom roll is skewed at the best academy in the world, and at the worst.</summary>
    const double TopShape = 2.6, BottomShape = 11;

    /// <summary>How much of an age's headroom the exceptional roll can reach.</summary>
    const double Exceptional = 0.5;

    /// <summary>
    /// The same for a boy of 15 or 16, which in a career means a boy the academy intake made. With
    /// <see cref="Exceptional"/> they came out well short of the men they replaced: ten seasons on,
    /// at 25 they were 75 or better 6% of the time and 80 or better 0.3%, against 10% and 0.9% for
    /// the world file's own men of 25, and the world's 80+ fell from 1,294 to 966 (docs/youth.md).
    /// The file's curve was read over every player it has, its 256,000 free agents among them,
    /// and an academy boy is made for a club.
    /// </summary>
    const double BoysExceptional = 0.9;

    /// <summary>Below this level the elite squeeze grows steeper, <see cref="FarShape"/> a point.</summary>
    const int FarBelow = 70;

    const double FarShape = 1.0;

    /// <summary>
    /// What an ordinary man still has to come at this age, on average: the world file's age curve
    /// from here to his peak, with what his legs will lose by then put back, over the share of it
    /// growth gets to before the years run out.
    /// </summary>
    static double Ordinary(int age) => age switch
    {
        <= 16 => 8,
        <= 19 => 7,
        <= 20 => 6.5,
        <= 21 => 6,
        <= 22 => 5.5,
        <= 23 => 5,
        <= 24 => 4.5,
        <= 25 => 4,
        <= 26 => 3.5,
        <= 27 => 3,
        <= 28 => 2.4,
        <= 29 => 1,
        <= 30 => 0.6,
        <= 31 => 0.3,
        _ => 0,
    };

    /// <summary>Above this, every further point is rarer again.</summary>
    const int RarefiedFrom = 76;

    const double RarefiedShape = 1.6;

    const int EliteFrom = 84;

    const double EliteShape = 0.5;

    /// <summary>
    /// Level points gained in half a season: a share of the room he has left below his ceiling,
    /// more the younger he is and the more he plays. It is only the climb. Growing old is the
    /// abilities' own business, each on its clock (<see cref="Ageing"/>), so from 28 to 32 a man can
    /// still be climbing what room he has while his legs go.
    /// </summary>
    /// <param name="drive">His professionalism and determination together, 0 to 1 (Personality); an
    /// ordinary man is a half. A driven one climbs up to a third faster, a man who coasts a third slower.</param>
    public static double Step(int level, int potential, int age, double playing, Random rng, double drive = 0.5)
    {
        var room = Math.Max(0, potential - level);
        if (room == 0) return 0;
        var rate = age switch
        {
            <= 23 => 0.15,
            <= 27 => 0.13,
            <= 30 => 0.12,
            <= 32 => 0.08,
            _ => 0,
        };
        if (rate == 0) return 0;
        return room * rate * playing * (0.7 + 0.6 * Math.Clamp(drive, 0, 1)) + (rng.NextDouble() - 0.5) * 0.8;
    }

    /// <summary>
    /// What a half-season out of the side costs a young player permanently.
    ///
    /// Potential is a ceiling, not a promise. A boy who does not play does not simply pause: the
    /// years when he could have learnt are the years he is losing, and at some point the club
    /// stops thinking of him as a prospect at all. So an unplayed half-season takes a bite out of
    /// the room he had left — he can still reach what is above him, but there is less of it than
    /// there was. It is why an 85 can retire at 74, and why giving a wonderkid minutes is a
    /// decision rather than a formality.
    ///
    /// Only the growing years count. A man of 28 who does not play is not wasting potential; he
    /// has none left to waste, and his decline is <see cref="Step"/>'s business.
    /// </summary>
    /// <param name="playing">His share of the minutes, 0 to 1.</param>
    /// <returns>Points of ceiling lost; 0 for a player who is playing enough, or too old to care.</returns>
    public static double Wasted(int level, int potential, int age, double playing)
    {
        if (age > 23) return 0;
        var room = Math.Max(0, potential - level);
        if (room == 0) return 0;
        var idle = Math.Max(0, Enough - playing) / Enough;
        return room * Wastage * idle * idle;
    }

    /// <summary>The share of the minutes a young player needs before none of his ceiling is lost.</summary>
    public const double Enough = 0.45;

    /// <summary>The most of his remaining room a wholly unplayed half-season can take.</summary>
    const double Wastage = 0.18;

    /// <summary>
    /// The most a man of this age could still add, which nobody reaches (see <see cref="Potential"/>):
    /// a lot at sixteen, about five points through the late twenties, a point at 32, nothing after.
    /// </summary>
    public static int AgeRoom(int age) => age switch
    {
        <= 16 => 26,
        <= 18 => 23,
        <= 20 => 17,
        <= 23 => 12,
        <= 26 => 8,
        <= 29 => 5,
        <= 31 => 3,
        <= 32 => 1,
        _ => 0,
    };

    /// <summary>
    /// What a player could still become, now. A ceiling rolled when he was young stays where it was
    /// while the years go by and, past his peak, while his level comes down — so a man of 36 who was
    /// once a 73 and is now a 69 would still read as "could reach 73", which no man of 36 does. What
    /// he could become is never more than his level and what his age still allows.
    /// </summary>
    public static int Reachable(int potential, int level, int age) => Math.Min(potential, level + AgeRoom(age));

    /// <summary>
    /// A potential as the staff would put it: a range around the hidden number, as wide as the
    /// club's judgement of a player is poor (TrainingRules.PotentialSpread).
    /// </summary>
    public static string Range(int potential, int level, int spread = 3) =>
        potential <= level + 1 ? $"{level}" : $"{Math.Max(level, potential - spread)}–{Math.Min(99, potential + spread)}";
}

/// <summary>Seeded randomness that's the same from one run to the next (HashCode isn't: it's seeded per process).</summary>
public static class Seeded
{
    public static Random Rng(long seed, long a, long b = 0) => new((int)(Mix(Mix(Mix((ulong)seed) ^ (ulong)a) ^ (ulong)b) & 0x7fffffff));

    /// <summary>SplitMix64's finaliser.</summary>
    static ulong Mix(ulong z)
    {
        z += 0x9e3779b97f4a7c15;
        z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9;
        z = (z ^ (z >> 27)) * 0x94d049bb133111eb;
        return z ^ (z >> 31);
    }
}
