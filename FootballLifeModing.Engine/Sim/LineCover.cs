namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// Whether a squad has men good enough for every line of the shape it plays (docs/managers.md).
/// A head count was not enough: City once sold their keeper and let the next two go on frees,
/// kept two academy keepers rated 40, let in a hundred and one and went down. The same can happen
/// to any line — a side that sells its two centre-backs plays a midfielder there — so every line
/// is counted the same way: as many men within <see cref="StarterBelow"/> of the side's eleven as
/// the shape puts in it.
/// </summary>
public static class LineCover
{
    /// <summary>How far below a side's eleven a man can be and still be one to start in it.</summary>
    public const int StarterBelow = 6;

    public const int Keeper = 0, CentreBack = 1, FullBack = 2, Holding = 3, Central = 4, Wide = 5, Attacking = 6, Forward = 7;

    /// <summary>The line a position belongs to: a left-back covers the right, a winger the wide midfield.</summary>
    public static int Of(int position) => position switch
    {
        Positions.GK => Keeper,
        Positions.CB => CentreBack,
        Positions.LB or Positions.RB => FullBack,
        Positions.DMF => Holding,
        Positions.CMF => Central,
        Positions.LMF or Positions.RMF or Positions.LWF or Positions.RWF => Wide,
        Positions.AMF or Positions.SS => Attacking,
        _ => Forward,
    };

    /// <summary>The positions of a line, for a club that goes looking for one.</summary>
    public static int[] PositionsOf(int line) => line switch
    {
        Keeper => [Positions.GK],
        CentreBack => [Positions.CB],
        FullBack => [Positions.LB, Positions.RB],
        Holding => [Positions.DMF, Positions.CMF],
        Central => [Positions.CMF, Positions.DMF],
        Wide => [Positions.LMF, Positions.RMF, Positions.LWF, Positions.RWF],
        Attacking => [Positions.AMF, Positions.SS],
        _ => [Positions.CF, Positions.SS],
    };

    /// <summary>The positions of a line that a shape actually plays: a 4-3-3 short of wide men wants wingers, not wide midfielders.</summary>
    public static int[] PositionsOf(int line, Formation shape)
    {
        var played = shape.Slots.Select(x => x.Position).Where(x => Of(x) == line).Distinct().ToArray();
        return played.Length > 0 ? played : PositionsOf(line);
    }

    /// <summary>How many men a shape puts in each line.</summary>
    public static Dictionary<int, int> Wanted(Formation shape) =>
        shape.Slots.GroupBy(s => Of(s.Position)).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>The level of a squad's best eleven.</summary>
    public static double Eleven(IEnumerable<int> levels)
    {
        var top = levels.OrderDescending().Take(11).ToList();
        return top.Count == 0 ? 0 : top.Average();
    }

    /// <summary>The men good enough to start, by line.</summary>
    public static Dictionary<int, int> Starters(IReadOnlyCollection<(int Position, int Level)> squad)
    {
        var floor = Eleven(squad.Select(p => p.Level)) - StarterBelow;
        return squad.Where(p => p.Level >= floor).GroupBy(p => Of(p.Position)).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>The lines a squad is short of for its shape, the shortest first.</summary>
    public static List<int> Short(IReadOnlyCollection<(int Position, int Level)> squad, Formation shape)
    {
        var have = Starters(squad);
        return Wanted(shape).Select(w => (Line: w.Key, Short: w.Value - have.GetValueOrDefault(w.Key)))
            .Where(x => x.Short > 0).OrderByDescending(x => x.Short).ThenBy(x => x.Line).Select(x => x.Line).ToList();
    }

    /// <summary>
    /// Whether a squad can let this man go and still have its lines covered: a man who is not one
    /// to start can always go; one who is goes only if his line keeps as many starters as the shape
    /// needs there.
    /// </summary>
    public static bool CanSpare(IReadOnlyCollection<(int Position, int Level)> squad, Formation shape, int position, int level)
    {
        var floor = Eleven(squad.Select(p => p.Level)) - StarterBelow;
        if (level < floor) return true;
        var line = Of(position);
        var starters = squad.Count(p => Of(p.Position) == line && p.Level >= floor);
        return starters - 1 >= Wanted(shape).GetValueOrDefault(line);
    }
}
