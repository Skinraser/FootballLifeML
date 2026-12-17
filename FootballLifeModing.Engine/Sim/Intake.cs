namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// The yearly intake of boys into every club's academy, and what becomes of them (docs/youth.md,
/// parts 1, 2 and 4). The rules only: CareerGame.Intake reads the world and writes the boys.
/// <para>
/// Before this the world had no intake. The only new players were boys made up for a club that had
/// dropped below sixteen men (CareerGame.FillThinSquads), so the clubs that carry fifty names never
/// brought anybody through, and ten seasons on the world was the 2026 world grown old.
/// </para>
/// </summary>
public static class Intake
{
    /// <summary>
    /// How long a footballer's career at a club is, from the academy at fifteen or sixteen to
    /// stopping at 35 to 38: about twenty years. The world's yearly intake is its size over this.
    /// </summary>
    public const double CareerYears = 20;

    /// <summary>
    /// How many boys the whole world takes in this year (docs/youth.md, parts 6 and 8): as many as
    /// a world of its size loses in an ordinary year, its club players over <see cref="CareerYears"/>.
    /// It was the men who stopped that year, but the world file has few men past 33, so the first
    /// summers lost only 2,500 each and brought in year-groups a fifth the size of the file's. Ten
    /// seasons on, those thin years were 22 to 24 just when they should have been at their best, and
    /// the world's 80+ fell from 1,294 to 922. Sized from the world, every year-group is alike; the
    /// world grows a little while the file's old men are few, and gives it back as they stop.
    /// </summary>
    /// <param name="clubPlayers">Every player at a club in the world, boys included.</param>
    public static double WorldIntake(int clubPlayers) => Math.Max(0, clubPlayers) / CareerYears;

    /// <summary>
    /// A club's share of this year's intake (docs/youth.md, part 8). Half of it goes where the men
    /// stopped — a club that lost three takes more than one that lost none — and half by how good
    /// each academy is, so every club still brings somebody through now and then and the best bring
    /// through the most. In a year nobody stopped, all of it goes by academy.
    /// </summary>
    /// <param name="ownRetired">The men who last played for this club and stopped this year.</param>
    /// <param name="academy">How good its academy is, 0-100.</param>
    /// <param name="worldRetired">The men the whole world lost this year.</param>
    /// <param name="academies">Every club's academy rating added up.</param>
    /// <param name="intake">The world's intake this year (<see cref="WorldIntake"/>).</param>
    public static double Share(int ownRetired, int academy, int worldRetired, double academies, double intake)
    {
        var byAcademy = academies <= 0 ? 0 : Math.Clamp(academy, 0, 100) / academies;
        var byStopped = worldRetired > 0 ? (double)ownRetired / worldRetired : byAcademy;
        return intake * (0.5 * byStopped + 0.5 * byAcademy);
    }

    /// <summary>The boys a club takes in from its share: the whole of it, and the part of one decided by the roll.</summary>
    /// <param name="u">A seeded number in 0-1.</param>
    public static int Count(double share, double u) => (int)Math.Floor(Math.Max(0, share) + u);

    /// <summary>The age a boy joins at: fifteen or sixteen.</summary>
    public static int Age(double u) => u < 0.5 ? 15 : 16;

    /// <summary>
    /// What a boy is the day he joins. It is read off the world's own boys of his age (the world
    /// file's sixteen-year-olds at clubs sit around 59, most of them between 57 and 62) and not off
    /// his club's level: a sixteen-year-old at Lens and one at Arsenal are within a few points of
    /// each other. What separates them is what they can become (<see cref="Odds"/>) and who coaches
    /// them. A good academy and a good head of youth lift him a point or two, no more.
    /// </summary>
    /// <param name="academy">The club's academy, 0-100.</param>
    /// <param name="headOfYouth">Its head of youth, 0-100 (the standing-based figure for a club whose staff the career does not keep).</param>
    public static int StartLevel(int age, int academy, int headOfYouth, Random rng)
    {
        var mean = age <= 15 ? 57.0 : 59.0;
        mean += (academy - 50) / 25.0 + (headOfYouth - 50) / 25.0;
        return (int)Math.Round(Math.Clamp(mean + Normal(rng) * 2.5, 48, 68));
    }

    /// <summary>
    /// The odds a boy's ceiling is rolled with (<see cref="Growth.Potential"/>'s academy, 0-100):
    /// half his country's talent and half the academy that raised him. Talent is born in a country
    /// — a boy from Brazil or France is likelier to have it than one from Malta — and a good academy
    /// is less brutal with it, not generous.
    /// </summary>
    public static int Odds(int nationTalent, int academy) =>
        (int)Math.Round(Math.Clamp(0.5 * nationTalent + 0.5 * academy, 0, 100));

    /// <summary>
    /// A country's football talent on 0-100, from its own players at their peak: the share of its
    /// men of 24 to 30 who are 75 or better, against the world's share. Smoothed towards the world
    /// for a country with few players, so one good Maltese does not make Malta a nursery. Every
    /// halving or doubling of the world's share moves it twenty points; a country with nobody that
    /// good is not zero, because a world where Malaysia could never produce a 79 is a poorer one.
    /// </summary>
    /// <param name="players">The country's players aged 24 to 30.</param>
    /// <param name="good">Of them, those at 75 or better.</param>
    /// <param name="worldShare">The same share over the whole world.</param>
    public static int NationTalent(int players, int good, double worldShare)
    {
        if (worldShare <= 0) return 50;
        const double weight = 40;
        var share = (good + worldShare * weight) / (players + weight);
        return (int)Math.Round(Math.Clamp(50 + 20 * Math.Log2(share / worldShare), 0, 100));
    }

    /// <summary>The oldest a boy may stay in an academy: at nineteen his club decides on him for good.</summary>
    public const int OldestBoy = 19;

    /// <summary>The youngest a boy is decided on: younger ones simply stay and grow.</summary>
    public const int YoungestDecided = 17;

    /// <summary>
    /// What a club does with an academy boy this summer. He is weighed as if he were in the senior
    /// squad (<see cref="SquadPlan"/>): a boy who would start, cover or be kept as a prospect — his
    /// ceiling reaches a starter's level here, less the allowance a club makes for youth — is given
    /// his first contract. Anybody else stays another year while he is young enough, and is let go
    /// at nineteen. No dice: the same boy at the same club gets the same answer.
    /// </summary>
    public static AcademyDecision Decide(int age, SquadRole asSenior) =>
        age < YoungestDecided ? AcademyDecision.Keep
        : SquadPlan.Needed(asSenior) ? AcademyDecision.Promote
        : age >= OldestBoy ? AcademyDecision.Release
        : AcademyDecision.Keep;

    /// <summary>The furthest an academy can stand above its club: a League Two club cannot buy La Masia.</summary>
    public const int AboveStanding = 15;

    /// <summary>The most an academy moves in a season, up or down.</summary>
    public const double MostAYear = 3;

    /// <summary>
    /// An academy a season on (docs/youth.md, part 3). It drifts a fifth of the way towards what the
    /// club can hold it at: its standing, plus what money and a head of youth bring, never more than
    /// <see cref="AboveStanding"/> above it, and no more than <see cref="MostAYear"/> points in a
    /// season. With no money put in it sinks back to the club's standing. So a club that rises builds
    /// a better academy, slowly, and ten seasons do not end with every academy perfect.
    /// </summary>
    /// <param name="standing">The club's standing, 0-100.</param>
    /// <param name="money">What spending brings, from <see cref="MoneyLift"/>: −5 to +5, nothing for an ordinary year's spending.</param>
    /// <param name="headLift">What a head of youth brings over the one a club of its standing would have; nothing for a club whose staff the career does not keep.</param>
    /// <param name="room">How far above its club the youth facilities let an academy be held (CareerGame.AcademyRoom); fifteen at an average one.</param>
    public static double Move(double rating, int standing, double money, double headLift, double room = AboveStanding)
    {
        var target = Math.Clamp(standing + money + headLift, 0, Math.Min(100, standing + room));
        return Math.Clamp(rating + Math.Clamp((target - rating) * 0.2, -MostAYear, MostAYear), 0, 100);
    }

    /// <summary>
    /// What money does for an academy: a season's spending against what the club costs to run in a
    /// year, with each euro worth less than the one before. An ordinary year — a tenth of the running
    /// costs, which is what an AI club with money puts in (<see cref="AiSpend"/>) — keeps it where it
    /// is; nothing at all lets it sink five points below the club; and no amount lifts it more than
    /// five above. So the world's academies stay where the world's clubs put them, and a club that
    /// spends beyond its means on youth gets a little more for it, not a great deal.
    /// </summary>
    /// <param name="spend">What is put into the academy this season, over and above running it.</param>
    /// <param name="runningCosts">What the club costs to run in a season.</param>
    /// <param name="inDebt">Whether its balance is below nothing.</param>
    public static double MoneyLift(long spend, long runningCosts, bool inDebt)
    {
        if (inDebt && spend <= 0) return -5;
        var reference = Math.Max(1, runningCosts / 10.0);
        return 10 * spend / (spend + reference) - 5;
    }

    /// <summary>
    /// What an AI club puts into its academy: a tenth of its running costs when it has money in the
    /// bank, nothing when it has not. Your own club spends what you set.
    /// </summary>
    public static long AiSpend(long runningCosts, long balance) => balance > 0 ? runningCosts / 10 : 0;

    /// <summary>A standard normal number, from two uniform ones.</summary>
    static double Normal(Random rng) =>
        Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
}

/// <summary>What becomes of an academy boy this summer.</summary>
public enum AcademyDecision
{
    /// <summary>He stays in the academy another year.</summary>
    Keep,
    /// <summary>He is given his first professional contract and joins the senior squad.</summary>
    Promote,
    /// <summary>He is let go, a free agent.</summary>
    Release,
}
