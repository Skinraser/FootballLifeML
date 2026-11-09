namespace FootballLifeModing.Domain.Schema;

/// <summary>
/// A rough single number for sorting and comparing players until the career has its own
/// position ratings: the mean of an outfield player's ten best outfield abilities (a striker
/// isn't marked down for his tackling), or a keeper's mean goalkeeping ability minus
/// <see cref="KeeperOffset"/>.
/// </summary>
public static class PlayerLevel
{
    public const int BestOutfield = 10;

    /// <summary>
    /// Goalkeeping abilities run higher than outfield ones for players of the same overall. NewLife
    /// 1.5b7's own overalls give Alisson 85 and Salah 89; here Alisson's goalkeeping mean is 91
    /// and Salah's best-ten mean is 86, so a keeper's mean sits about 8 above the outfield scale.
    /// </summary>
    public const int KeeperOffset = 8;

    static readonly string[] Gk = Schemas.Abilities.Skip(20).Select(Schemas.ColumnOf).ToArray();
    static readonly string[] Outfield = Schemas.OutfieldAbilities.Select(Schemas.ColumnOf).ToArray();

    public static readonly IReadOnlySet<string> Inputs = Gk.Concat(Outfield).Append("registered_position").ToHashSet();

    public static long Of(Func<string, long> value)
    {
        if (value("registered_position") == 0) return Math.Max(40, (long)Math.Round(Gk.Average(value)) - KeeperOffset);
        return (long)Math.Round(Outfield.Select(value).OrderDescending().Take(BestOutfield).Average());
    }
}
