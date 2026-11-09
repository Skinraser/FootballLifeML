namespace FootballLifeModing.Domain.Structures;

// A league's season as stages, whichever way its file says it. A file can describe the stages
// itself, for a season that needs more than two of them or whose first stage is already groups;
// a "split" season is the same thing said shortly, and reads as two stages here; and a league
// that is one round robin is a season of one stage played as one table. Everything that lays out
// or reads a season goes through this, so there is one shape to work with.

public static class SeasonStages
{
    /// <summary>The stages a league's season is played in, in order.</summary>
    public static List<SeasonStage> Of(LeagueStructure league)
    {
        var phases = league.Phases;
        if (phases is { Kind: PhaseKinds.Stages, Stages.Count: > 0 }) return phases.Stages;
        // a season played in tournaments is not stages: each tournament is a season of its own
        if (phases is { Kind: PhaseKinds.Tournaments }) return [];
        var first = new SeasonStage
        {
            Name = phases is { Kind: PhaseKinds.Split, Groups.Count: > 0 } ? "Regular phase" : "",
            Groups = [new StageGroup { Rounds = Math.Max(1, league.Rounds) }],
        };
        if (phases is not { Kind: PhaseKinds.Split, Groups.Count: > 0 }) return [first];
        return [first, new SeasonStage
        {
            Name = "Second phase",
            Carry = phases.Carry,
            Groups = phases.Groups.Select(Group).ToList(),
        }];
    }

    /// <summary>A group of a split, as a group of a stage: its places of the table before, and any it borrows.</summary>
    static StageGroup Group(PhaseGroup group) => new()
    {
        Name = group.Name,
        Rounds = group.Rounds,
        Among = group.Among,
        Carry = group.Carry,
        From = new List<GroupEntry> { new() { Places = group.Places } }
            .Concat(group.Join.Select(j => new GroupEntry { League = j.League, Places = j.Places }))
            .ToList(),
    };

    /// <summary>Whether a stage is played as one table rather than groups.</summary>
    public static bool OneTable(this SeasonStage stage) =>
        stage.Groups.Count <= 1 && stage.Groups.All(g => g.Name.Trim().Length == 0);

    /// <summary>The name a stage's group is kept under, which is what a fixture carries.</summary>
    /// <remarks>Null for the single table of a first stage, which is what a plain league's matches have.</remarks>
    public static string? PhaseOf(SeasonStage stage, StageGroup group, bool firstStage) =>
        firstStage && stage.OneTable() ? null
        : group.Name.Trim().Length > 0 ? group.Name
        : stage.Name.Trim().Length > 0 ? stage.Name
        : null;
}
