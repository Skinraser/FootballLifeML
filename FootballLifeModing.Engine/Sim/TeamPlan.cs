namespace FootballLifeModing.Engine.Sim;

/// <summary>How much of the team goes forward. The middle one is balanced.</summary>
public enum Mentality { VeryDefensive, Defensive, Balanced, Attacking, VeryAttacking }

/// <summary>How hard the team chases the ball: harder wins it back higher, and tires and fouls more.</summary>
public enum Pressing { Low, Standard, High }

/// <summary>Where the defence holds: deep is safe but invites pressure; high squeezes the pitch and can be run in behind.</summary>
public enum DefensiveLine { Deep, Normal, High }

public enum Tempo { Slow, Normal, Fast }

public enum TeamWidth { Narrow, Normal, Wide }

/// <summary>Short keeps the ball, direct gets there faster with fewer but better chances.</summary>
public enum PassingStyle { Short, Mixed, Direct }

/// <summary>
/// A manager's instructions. Each one pulls the match a little: how many chances both sides get,
/// how good they are, who keeps the ball, how quickly the players tire, and how many fouls and
/// cards there are. Nothing here decides a match on its own.
/// </summary>
public sealed record TeamPlan(
    Mentality Mentality = Mentality.Balanced,
    Pressing Pressing = Pressing.Standard,
    DefensiveLine Line = DefensiveLine.Normal,
    Tempo Tempo = Tempo.Normal,
    TeamWidth Width = TeamWidth.Normal,
    PassingStyle Passing = PassingStyle.Mixed,
    bool Counter = false)
{
    public static readonly TeamPlan Default = new();

    /// <summary>-2 (very defensive) to +2 (very attacking).</summary>
    public int Push => (int)Mentality - 2;

    /// <summary>What the instructions add to the attack, in level points.</summary>
    public double AttackBonus =>
        Push * 1.6
        + Passing switch { PassingStyle.Direct => 0.8, PassingStyle.Short => 0.4, _ => 0 }
        + (Tempo == Tempo.Fast ? 0.8 : Tempo == Tempo.Slow ? -0.4 : 0);

    /// <summary>What they add to the defence; going forward leaves gaps, a deep line fills them.</summary>
    public double DefenceBonus =>
        -Push * 1.4
        + Line switch { DefensiveLine.Deep => 1.4, DefensiveLine.High => -1.2, _ => 0 }
        + Pressing switch { Pressing.High => 0.6, Pressing.Low => -0.4, _ => 0 };

    /// <summary>What they add in midfield, which decides who keeps the ball.</summary>
    public double MidfieldBonus =>
        Pressing switch { Pressing.High => 1.8, Pressing.Low => -1.2, _ => 0 }
        + Passing switch { PassingStyle.Short => 1.2, PassingStyle.Direct => -1.0, _ => 0 }
        + Width switch { TeamWidth.Narrow => 0.6, TeamWidth.Wide => -0.3, _ => 0 }
        + (Tempo == Tempo.Slow ? 0.6 : 0);

    /// <summary>How many chances the team tries to make, 1 being normal.</summary>
    public double ChanceRate =>
        (1 + Push * 0.11)
        * Tempo switch { Tempo.Fast => 1.12, Tempo.Slow => 0.9, _ => 1 }
        * Passing switch { PassingStyle.Direct => 0.88, PassingStyle.Short => 1.04, _ => 1 };

    /// <summary>How good its chances are, 1 being normal: direct football makes fewer but better ones.</summary>
    public double ChanceQuality =>
        Passing switch { PassingStyle.Direct => 1.2, PassingStyle.Short => 0.95, _ => 1 }
        * Width switch { TeamWidth.Wide => 1.05, TeamWidth.Narrow => 0.98, _ => 1 };

    /// <summary>How much harder than usual the players work, which is how quickly they tire.</summary>
    public double Effort =>
        Pressing switch { Pressing.High => 1.25, Pressing.Low => 0.85, _ => 1 }
        * Tempo switch { Tempo.Fast => 1.15, Tempo.Slow => 0.9, _ => 1 };

    /// <summary>Chasing the ball high up the pitch means more fouls, and more cards.</summary>
    public double FoulRate => Pressing switch { Pressing.High => 1.35, Pressing.Low => 0.8, _ => 1 };

    /// <summary>A high line lets a direct opponent in behind; a deep one gives nothing away.</summary>
    public double LineRisk => Line switch { DefensiveLine.High => 1.18, DefensiveLine.Deep => 0.88, _ => 1 };

    /// <summary>How much of a lift a break gets against a side that has committed men forward.</summary>
    public double CounterBonus(TeamPlan opponent) => Counter && opponent.Push > 0 ? 1 + opponent.Push * 0.09 : 1;

    /// <summary>A plan for an AI club: most play it straight, some by their own lights.</summary>
    public static TeamPlan Ai(long clubId) => (clubId % 6) switch
    {
        0 => new TeamPlan(Mentality.Attacking, Pressing.High, DefensiveLine.High, Tempo.Normal, TeamWidth.Wide, PassingStyle.Short),
        1 => new TeamPlan(Mentality.Defensive, Pressing.Low, DefensiveLine.Deep, Tempo.Normal, TeamWidth.Narrow, PassingStyle.Direct, Counter: true),
        2 => new TeamPlan(Mentality.Balanced, Pressing.Standard, DefensiveLine.Normal, Tempo.Normal, TeamWidth.Wide, PassingStyle.Mixed),
        3 => new TeamPlan(Mentality.Balanced, Pressing.Standard, DefensiveLine.Normal, Tempo.Fast, TeamWidth.Narrow, PassingStyle.Direct),
        4 => new TeamPlan(Mentality.Balanced, Pressing.High, DefensiveLine.Normal, Tempo.Normal, TeamWidth.Normal, PassingStyle.Short, Counter: true),
        _ => Default,
    };
}

/// <summary>What a team is worth in each third of the pitch, once the instructions are counted in.</summary>
public sealed record TeamRatings(double Attack, double Midfield, double Defence, double Keeper, double Finishing)
{
    /// <summary>
    /// The XI's levels spread over the thirds: every player counts everywhere, by how much his
    /// place on the pitch asks him to. Fitness lost during the match drags the numbers down.
    /// </summary>
    public static TeamRatings Of(IEnumerable<(int Position, double Level, int Finishing)> onPitch, TeamPlan plan)
    {
        double ad = 0, am = 0, aa = 0, wd = 0, wm = 0, wa = 0, keeper = 0, fin = 0, finWeight = 0;
        foreach (var (position, level, finishing) in onPitch)
        {
            var (d, m, a) = Zone(position);
            ad += level * d; wd += d;
            am += level * m; wm += m;
            aa += level * a; wa += a;
            if (position == Positions.GK) keeper = level;
            fin += finishing * a; finWeight += a;
        }
        return new TeamRatings(
            (wa > 0 ? aa / wa : Lineup.Empty) + plan.AttackBonus,
            (wm > 0 ? am / wm : Lineup.Empty) + plan.MidfieldBonus,
            (wd > 0 ? ad / wd : Lineup.Empty) + plan.DefenceBonus,
            keeper > 0 ? keeper : Lineup.Empty,
            finWeight > 0 ? fin / finWeight : 60);
    }

    /// <summary>How much a place on the pitch counts in defence, midfield and attack.</summary>
    static (double Defence, double Midfield, double Attack) Zone(int position) => position switch
    {
        Positions.GK => (1.0, 0.00, 0.00),
        Positions.CB => (1.0, 0.15, 0.03),
        Positions.LB or Positions.RB => (0.85, 0.40, 0.12),
        Positions.DMF => (0.55, 0.95, 0.10),
        Positions.CMF => (0.30, 1.00, 0.30),
        Positions.LMF or Positions.RMF => (0.28, 0.85, 0.45),
        Positions.AMF => (0.10, 0.70, 0.75),
        Positions.LWF or Positions.RWF => (0.06, 0.35, 0.92),
        Positions.SS => (0.03, 0.25, 0.96),
        Positions.CF => (0.02, 0.12, 1.00),
        _ => (0.35, 0.60, 0.35),
    };
}
