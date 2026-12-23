namespace FootballLifeModing.Engine.Sim;

/// <summary>What a contract offers beside the wage and the seasons (docs/transfer-deals-plan.md, 1.4 and 1.5).</summary>
/// <param name="Role">The place you promise him (<see cref="SquadStatus"/>); null for the one his level gives him.</param>
/// <param name="Clause">The fee any club can have him for; null for none.</param>
public sealed record ContractExtras(string? Role = null, long? Clause = null)
{
    public void Check()
    {
        if (Role != null && !SquadStatus.All.Contains(Role)) throw new ArgumentException($"there is no such role as {Role}");
        if (Clause is <= 0) throw new ArgumentException("a release clause is a fee above nothing");
    }
}

/// <summary>
/// What a role and a release clause do to the wage he asks. Both follow from who he is and where he
/// stands: a bigger place than his level gives him is worth money to anybody, and most to an ambitious
/// man; a clause is worth something only to an ambitious man better than the side, who means to use it.
/// Nothing here is a roll.
/// </summary>
public static class ContractAsk
{
    /// <summary>The most a clause ever takes off what he asks: as far as he would come down anyway.</summary>
    public const double MostForClause = 0.18;

    /// <summary>What a step up in place takes off what he asks, a step down adds, and the most of each.</summary>
    const double StepUpOff = 0.06, MostOff = 0.12, StepDownOn = 0.08, MostOn = 0.25;

    static double Trait(int value) => (value - 10.5) / 9.5;

    /// <summary>How many places better the role promised is than the one he sees himself in; below nothing, worse.</summary>
    public static int Steps(string natural, string promised) => Place(natural) - Place(promised);

    // a boy and a backup are the same place, near enough: neither is in the side
    static int Place(string role) => role switch
    {
        SquadStatus.Key => 0, SquadStatus.Regular => 1, SquadStatus.Rotation => 2, _ => 3,
    };

    /// <summary>What the role promised changes in what he asks, as a share of it: below nothing, he asks less.</summary>
    public static double ForRole(Personality who, string natural, string promised)
    {
        var steps = Steps(natural, promised);
        var minds = 1 + 0.4 * Trait(who.Ambition);
        return steps >= 0 ? -Math.Min(MostOff, steps * StepUpOff * minds) : Math.Min(MostOn, -steps * StepDownOn * minds);
    }

    /// <summary>What a clause changes in what he asks, as a share of it: nothing, or less.</summary>
    /// <param name="value">What he is worth.</param>
    /// <param name="aboveClub">How many levels he is above the club's eleven.</param>
    public static double ForClause(Personality who, long value, long? clause, double aboveClub)
    {
        if (clause is not { } fee || value <= 0) return 0;
        var pull = Math.Clamp(Trait(who.Ambition) + 0.3, 0, 1) * Math.Clamp(aboveClub / 5, 0, 1);
        // at what he is worth it is a door left open; at three times that nobody will ever come through it
        var cheap = Math.Clamp((Contracts.ClauseTimes - (double)fee / value) / (Contracts.ClauseTimes - 1), 0, 1);
        return -MostForClause * pull * cheap;
    }

    /// <summary>
    /// The clause an ambitious man better than his side would sign with, where a plain contract he
    /// would turn down: well over what he is worth, and nearer it the more he wants to go.
    /// </summary>
    public static long HisClause(Personality who, long value) => Economy.Round(value * (1.75 - 0.35 * Math.Max(0, Trait(who.Ambition))));
}
