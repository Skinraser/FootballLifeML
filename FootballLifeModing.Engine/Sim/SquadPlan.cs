namespace FootballLifeModing.Engine.Sim;

/// <summary>What a club makes of a player when it plans its squad (docs/contracts.md, part 1).</summary>
public enum SquadRole
{
    /// <summary>He is in the side: one of the eleven its manager's shape would pick.</summary>
    Starter,
    /// <summary>He is the man behind a starter: the shape's second eleven, so every place is two deep, and a third keeper.</summary>
    Cover,
    /// <summary>Young, not in either eleven, but with the ceiling to become one of its starters.</summary>
    Prospect,
    /// <summary>Nobody the club needs: not in the side, not the cover, not going to be either.</summary>
    Surplus,
}

/// <summary>
/// Who a club still needs, and who it does not (docs/contracts.md, part 1). It is what a club's
/// renewals and its transfer list are read from: a man it needs is offered a new deal, a man it does
/// not is put up for sale. The same rule for every club in the world, read off its squad and the
/// shape its manager plays, and nothing else.
///
/// It used to be squad status alone — key, regular, rotation, backup, ranked over every name a club
/// holds — and the source data lists whole clubs with their youth and reserves: Liverpool carry 64
/// names, so a player who started every week could rank as a backup and be let go on a free.
/// </summary>
public static class SquadPlan
{
    /// <summary>The oldest a man can be and still be kept for what he will become rather than what he is.</summary>
    public const int ProspectAge = 23;

    /// <summary>
    /// Every player's role. The eleven is picked as the club's manager would pick it for next
    /// season — everybody fit and available, nobody in or out of form — because a club does not
    /// plan its squad around who happens to be injured this week. A man out of position counts at
    /// the level he plays there (<see cref="SquadPlayer.Penalty"/>), so a central midfielder who can
    /// play on the left is a candidate for a 4-4-2's wide place, and a centre-back who cannot is not.
    /// </summary>
    /// <param name="shape">The shape the club's manager plays.</param>
    /// <param name="squad">The club's senior players: its academy is planned apart.</param>
    /// <param name="potential">How good a player can become: his ceiling as the career keeps it.</param>
    public static Dictionary<long, SquadRole> Of(Formation shape, IReadOnlyList<SquadPlayer> squad, Func<SquadPlayer, int> potential)
    {
        var plain = squad.Select(p => p with { Available = true, Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList();
        var first = Selection.BestEleven(shape, plain);
        var starters = first.Players.OfType<SquadPlayer>().Select(p => p.Id).ToHashSet();
        var second = Selection.BestEleven(shape, plain.Where(p => !starters.Contains(p.Id)).ToList());
        var cover = second.Players.OfType<SquadPlayer>().Select(p => p.Id).ToHashSet();
        // and a third keeper: a keeper is the one place nobody else can fill, and a side that loses
        // two in a season plays a centre-back in goal (Werder Bremen did, docs/managers.md)
        if (plain.Where(p => p.Position == Positions.GK && !starters.Contains(p.Id) && !cover.Contains(p.Id))
                .OrderByDescending(p => p.Level).FirstOrDefault() is { } third)
            cover.Add(third.Id);
        // a prospect is a boy who may become a starter: his ceiling reaches where a man has to be to
        // start in this side (LineCover.StarterBelow), less the allowance a club makes for youth when
        // it buys (SquadAges.Allowance) — six levels at nineteen, none from twenty-four. It is his
        // ceiling and not what he is likely to reach (Economy.Upside): that discount is for what a
        // club pays for him, and a club keeps a boy for what he could become. Read with the discount,
        // Liverpool let Ngumoha go at 17 and 78, and Real Madrid Carlos Espí at 20 and 78. A ceiling is
        // never below what he already is: one kept from before he improved can be.
        var bar = first.Strength - LineCover.StarterBelow;
        return squad.ToDictionary(p => p.Id, p =>
            starters.Contains(p.Id) ? SquadRole.Starter
            : cover.Contains(p.Id) ? SquadRole.Cover
            : p.Age <= ProspectAge && Math.Max(potential(p), p.Level) >= bar - SquadAges.Allowance(p.Age) ? SquadRole.Prospect
            : SquadRole.Surplus);
    }

    /// <summary>Whether a club still needs a man in this role: everybody but its surplus.</summary>
    public static bool Needed(SquadRole role) => role != SquadRole.Surplus;
}
