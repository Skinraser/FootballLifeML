using FootballLifeModing.Domain.Schema;

namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What a player can learn on the training ground (docs/facilities-plan.md, part 3): a skill that
/// suits him, or a position he does not yet play. How long either takes comes from him — the
/// abilities the skill relies on, how far the position is, his age, his coach and his
/// professionalism — and the training ground only makes it faster or slower than an average one
/// (<see cref="Facilities.Learning"/>). Nothing here is ever blocked by the ground.
/// </summary>
public static class Learning
{
    /// <summary>The position groups a skill suits: G keepers, D defenders, M midfielders, F forwards.</summary>
    [Flags]
    public enum Groups { None = 0, G = 1, D = 2, M = 4, F = 8, Outfield = D | M | F }

    /// <summary>A skill the game knows: how much it asks of a player (1 quick to learn, 2 a season, 3 a long project), who it suits and what it needs.</summary>
    public sealed record Skill(string Name, int Effort, Groups Suits, params (string Ability, int Least)[] Needs)
    {
        public string Column => Schemas.SkillColumn(Name);
    }

    /// <summary>
    /// The skills a player can learn, with what each relies on. Captaincy, Super-Sub and Fighting
    /// Spirit are who a man is, not something a coach teaches, and are left out.
    /// </summary>
    public static readonly Skill[] Skills =
    [
        new("Scissors Feint", 1, Groups.M | Groups.F, ("dribbling", 70)),
        new("Double Touch", 2, Groups.M | Groups.F, ("dribbling", 72), ("ball_control", 70)),
        new("Flip Flap", 3, Groups.M | Groups.F, ("dribbling", 78), ("tight_possession", 75)),
        new("Marseille Turn", 2, Groups.M | Groups.F, ("dribbling", 74), ("balance", 70)),
        new("Sombrero", 3, Groups.M | Groups.F, ("ball_control", 78)),
        new("Cross Over Turn", 1, Groups.M | Groups.F, ("dribbling", 70)),
        new("Cut Behind & Turn", 2, Groups.M | Groups.F, ("dribbling", 72)),
        new("Scotch Move", 2, Groups.M | Groups.F, ("dribbling", 72), ("kicking_power", 70)),
        new("Step On Skill control", 1, Groups.M | Groups.F, ("ball_control", 72)),
        new("Heading (skill)", 1, Groups.Outfield, ("heading", 72), ("jump", 68)),
        new("Long Range Drive", 2, Groups.M | Groups.F, ("kicking_power", 75), ("finishing", 68)),
        new("Chip shot control", 2, Groups.M | Groups.F, ("finishing", 72), ("curl", 65)),
        new("Long Range Shooting", 2, Groups.M | Groups.F, ("kicking_power", 72), ("finishing", 70)),
        new("Knuckle Shot", 3, Groups.M | Groups.F, ("kicking_power", 80), ("place_kicking", 70)),
        new("Dipping Shot", 2, Groups.M | Groups.F, ("kicking_power", 75), ("curl", 70)),
        new("Rising Shots", 2, Groups.M | Groups.F, ("kicking_power", 75)),
        new("Acrobatic Finishing", 3, Groups.F, ("finishing", 78), ("balance", 72)),
        new("Heel Trick", 2, Groups.M | Groups.F, ("ball_control", 74)),
        new("First-time Shot", 2, Groups.M | Groups.F, ("finishing", 74)),
        new("One-touch Pass", 1, Groups.Outfield, ("low_pass", 72)),
        new("Through Passing", 2, Groups.M | Groups.F, ("low_pass", 75), ("offensive_awareness", 70)),
        new("Weighted Pass", 2, Groups.Outfield, ("lofted_pass", 74)),
        new("Pinpoint Crossing", 2, Groups.Outfield, ("lofted_pass", 75), ("curl", 70)),
        new("Outside Curler", 3, Groups.M | Groups.F, ("curl", 80)),
        new("Rabona", 3, Groups.M | Groups.F, ("curl", 75), ("ball_control", 75)),
        new("No Look Pass", 3, Groups.M | Groups.F, ("low_pass", 78), ("offensive_awareness", 75)),
        new("Low Lofted Pass", 1, Groups.D | Groups.M, ("lofted_pass", 72)),
        new("GK Low Punt", 1, Groups.G, ("gk_clearing", 70)),
        new("GK High Punt", 1, Groups.G, ("gk_clearing", 70)),
        new("Long Throw", 1, Groups.D | Groups.M, ("physical_contact", 65)),
        new("GK Long Throw", 1, Groups.G, ("gk_clearing", 72)),
        new("Penalty Specialist", 2, Groups.M | Groups.F, ("finishing", 75), ("place_kicking", 70)),
        new("GK Penalty Saver", 3, Groups.G, ("gk_reflexes", 78)),
        new("Gamesmanship", 1, Groups.Outfield, ("aggression", 65)),
        new("Man Marking", 2, Groups.D | Groups.M, ("defensive_awareness", 74)),
        new("Track Back", 1, Groups.M | Groups.F, ("stamina", 72), ("defensive_awareness", 55)),
        new("Interception", 2, Groups.D | Groups.M, ("defensive_awareness", 75), ("ball_winning", 70)),
        new("Acrobatic Clear", 2, Groups.D, ("defensive_awareness", 72), ("balance", 68)),
        new("Trickster", 2, Groups.M | Groups.F, ("dribbling", 75), ("tight_possession", 72)),
        new("Mazing Run", 3, Groups.M | Groups.F, ("dribbling", 78), ("speed", 75)),
        new("Speeding Bullet", 3, Groups.M | Groups.F, ("speed", 82), ("acceleration", 80)),
        new("Incisive Run", 2, Groups.M | Groups.F, ("offensive_awareness", 75), ("acceleration", 72)),
        new("Long Ball Expert", 2, Groups.D | Groups.M, ("lofted_pass", 76)),
        new("Early Cross", 1, Groups.Outfield, ("lofted_pass", 72)),
        new("Long Ranger", 2, Groups.M | Groups.F, ("kicking_power", 74)),
    ];

    public static Skill? SkillNamed(string name) => Skills.FirstOrDefault(s => s.Name == name);

    /// <summary>A position's group.</summary>
    public static Groups GroupOf(int position) => position switch
    {
        Positions.GK => Groups.G,
        <= Positions.RB => Groups.D,
        <= Positions.AMF => Groups.M,
        _ => Groups.F,
    };

    /// <summary>How a skill's effort is said on screen: never as a fixed number of months.</summary>
    public static string Effort(int effort) => effort switch { 1 => "quick to learn", 2 => "takes a season", _ => "a long project" };

    /// <summary>What a skill would take a player of average everything at an average ground, in months.</summary>
    static double SkillMonths(int effort) => effort switch { 1 => 5, 2 => 9, _ => 14 };

    /// <summary>The age past which a man learns nothing new.</summary>
    public const int TooOld = 31;

    /// <summary>
    /// Whether a skill suits a player, and if not, what is missing: "a skill for forwards",
    /// "needs Finishing 75". Null when it suits him.
    /// </summary>
    public static string? Missing(Skill s, int position, IReadOnlyDictionary<string, int> abilities)
    {
        if ((s.Suits & GroupOf(position)) == 0)
            return "not for " + (GroupOf(position) switch { Groups.G => "a goalkeeper", Groups.D => "a defender", Groups.M => "a midfielder", _ => "a forward" });
        foreach (var (ability, least) in s.Needs)
            if (abilities.GetValueOrDefault(ability) < least)
                return $"needs {AbilityName(ability)} {least}";
        return null;
    }

    static string AbilityName(string column) =>
        Schemas.Abilities.FirstOrDefault(a => Schemas.ColumnOf(a) == column) ?? column;

    /// <summary>
    /// What the man himself does to how long anything takes him: young men learn quickly, past 28
    /// slowly; a good coach and a professional man shorten it. 1 for an ordinary man of 25.
    /// </summary>
    static double HisPace(int age, int coach, double professionalism) =>
        (age <= 22 ? 0.85 : age <= 28 ? 1.0 : 1.4)
        * (1.15 - Math.Clamp(coach, 0, 99) / 100.0 * 0.3)
        * (1.15 - Math.Clamp(professionalism, 0, 1) * 0.3);

    /// <summary>
    /// How long a player would take over a skill, in months: its effort, how far above what it needs
    /// he stands (each five points a little quicker), his age, coach and professionalism, then the
    /// ground's factor. Null if he is past learning.
    /// </summary>
    public static double? SkillTime(Skill s, IReadOnlyDictionary<string, int> abilities, int age, int coach, double professionalism, double ground)
    {
        if (age > TooOld) return null;
        var margin = s.Needs.Length == 0 ? 0 : s.Needs.Min(n => abilities.GetValueOrDefault(n.Ability) - n.Least);
        var fit = Math.Max(0.7, Math.Pow(0.92, Math.Max(0, margin) / 5.0));
        return SkillMonths(s.Effort) * fit * HisPace(age, coach, professionalism) / Math.Max(0.1, ground);
    }

    // ---- positions ----

    static readonly (int A, int B)[] NextDoor =
    [
        (Positions.LB, Positions.RB), (Positions.LMF, Positions.RMF), (Positions.LWF, Positions.RWF),
        (Positions.CB, Positions.DMF), (Positions.DMF, Positions.CMF), (Positions.CMF, Positions.AMF), (Positions.AMF, Positions.SS),
        (Positions.SS, Positions.CF), (Positions.LB, Positions.LMF), (Positions.RB, Positions.RMF), (Positions.LMF, Positions.LWF),
        (Positions.RMF, Positions.RWF), (Positions.LWF, Positions.CF), (Positions.RWF, Positions.CF), (Positions.CB, Positions.LB),
        (Positions.CB, Positions.RB),
    ];

    /// <summary>How many next-door steps apart two positions are; null between a goalkeeper and an outfield position.</summary>
    public static int? Steps(int from, int to)
    {
        if (from == to) return 0;
        if (from == Positions.GK || to == Positions.GK) return null;
        var seen = new Dictionary<int, int> { [from] = 0 };
        var queue = new Queue<int>([from]);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var (a, b) in NextDoor)
            {
                var next = a == at ? b : b == at ? a : -1;
                if (next < 0 || seen.ContainsKey(next)) continue;
                seen[next] = seen[at] + 1;
                if (next == to) return seen[next];
                queue.Enqueue(next);
            }
        }
        return null;
    }

    /// <summary>"next door", "two steps away" or "far".</summary>
    public static string Distance(int steps) => steps <= 1 ? "next door" : steps == 2 ? "two steps away" : "far";

    /// <summary>
    /// How long a player would take to learn a position a grade better, in months: three next door,
    /// six two steps away, a year when it is far; then him, then the ground. Null if he cannot.
    /// </summary>
    public static double? PositionTime(int from, int to, int age, int coach, double professionalism, double ground)
    {
        if (age > TooOld || Steps(from, to) is not { } steps || steps == 0) return null;
        var months = steps <= 1 ? 3 : steps == 2 ? 6 : 12;
        return months * HisPace(age, coach, professionalism) / Math.Max(0.1, ground);
    }
}
