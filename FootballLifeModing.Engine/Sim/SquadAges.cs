namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// How old a squad is, and what that makes it go shopping for (docs/youth-and-potential.md).
///
/// A club that only ever asks "which position am I short of?" will sign the best player it can
/// afford in that position, every time, for ever — and the best player available is almost always
/// a man at his peak or just past it, because he is as good as he will ever be and the only thing
/// anybody is paying for is what he does on Saturday. Left alone, that market bought nobody under
/// twenty-eight in four seasons of England. No club in the world runs itself that way: a side
/// whose first eleven is all thirty is a side with a cliff two years out, and its manager knows
/// it in August rather than finding out in May.
///
/// So a squad has a shape in years as well as in positions, and being short at one end of it is a
/// need like any other.
/// </summary>
public static class SquadAges
{
    /// <summary>The four ages of a squad, and what share of it each ought to be.</summary>
    public static readonly (string Name, int Upto, double Share)[] Bands =
    [
        ("coming through", 21, 0.20),
        ("rising", 25, 0.30),
        ("at his peak", 29, 0.30),
        ("going on", 99, 0.20),
    ];

    public static int BandOf(int age)
    {
        for (var i = 0; i < Bands.Length; i++)
            if (age <= Bands[i].Upto) return i;
        return Bands.Length - 1;
    }

    /// <summary>
    /// How badly a club wants another man of this age, from -1 (it has far too many already) to
    /// +1 (it has next to none). A squad that is already the right shape answers 0 to everything,
    /// and the signing is decided on football alone, which is as it should be.
    /// </summary>
    public static double Appetite(IReadOnlyList<SquadPlayer> squad, int age)
    {
        var side = FirstTeam(squad);
        if (side.Count == 0) return 0;
        var band = BandOf(age);
        var have = side.Count(p => BandOf(p.Age) == band) / (double)side.Count;
        return Math.Clamp((Bands[band].Share - have) / Bands[band].Share, -1.0, 1.0);
    }

    /// <summary>
    /// The men who actually play, best first. It matters which players are counted: the squad
    /// lists in this database are not real squads. A club here carries forty names where the real
    /// one carries twenty-three, and over half of the English ones are under twenty-one, because
    /// the academy is on the list too. Read whole, every club in the country looks desperately
    /// young and would never sign another boy again — which is the opposite of the truth. Read as
    /// the eighteen who would be on the teamsheet, the same clubs come out 13% under twenty-one,
    /// 33% rising, 31% at their peak and 22% going on, which is a real football squad, slightly
    /// short of youth.
    /// </summary>
    public static IReadOnlyList<SquadPlayer> FirstTeam(IReadOnlyList<SquadPlayer> squad) =>
        squad.Count <= Eighteen ? squad : squad.OrderByDescending(p => p.Level).Take(Eighteen).ToList();

    const int Eighteen = 18;

    /// <summary>
    /// What that appetite is worth when a club weighs one player against another, in the same
    /// points its ability is measured in.
    ///
    /// It is deliberately not large. A club short of youth does not sign a boy over a far better
    /// player; it signs the boy when the two are close, which over a few seasons is the whole
    /// difference between a squad that renews itself and one that ages out.
    /// </summary>
    public static double Lean(IReadOnlyList<SquadPlayer> squad, int age) => Appetite(squad, age) * LeanPoints;

    const double LeanPoints = 5.0;

    /// <summary>
    /// How far below its own eleven a club will look at a man of this age. Nobody signs a worse
    /// player than he has, except when the player is young — and then everybody does, because
    /// what he is now is not what he is being bought for.
    /// </summary>
    public static double Allowance(int age) => age switch
    {
        <= 19 => 6.0,
        <= 21 => 4.0,
        <= 23 => 2.0,
        _ => 0.0,
    };
}
