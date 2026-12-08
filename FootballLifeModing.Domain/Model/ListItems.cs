namespace FootballLifeModing.Domain.Model;

// The rows the database's lists show. Full records are edited through the schema
// (FootballLifeModing.Domain.Schema), so these only carry what a list needs. Flags are longs
// because that's what SQLite stores; the bool properties read them.

public sealed record NationItem(long Id, long GameId, string Name, string? Code, long Confederation, long Clubs, long Players)
{
    public string ConfederationName => Schema.Schemas.Confederations[(int)Confederation];
    public override string ToString() => Name;
}

public sealed record CompetitionItem(long Id, string Name, string SourceName, long NationId, long NationGameId, string Nation, long Clubs, long Players, long ShortSquads, long MadeUp)
{
    /// <summary>Why the league can't be played as it is (<see cref="LeagueCheck"/>); empty when it can.</summary>
    public List<string> Problems => LeagueCheck.Problems(Clubs, ShortSquads, SameClub);

    /// <summary>Teams of one club that play in this league together (<see cref="ReserveTeams.Breaches"/>), set by the caller.</summary>
    public IReadOnlyList<string> SameClub { get; init; } = [];

    /// <summary>The structure league that takes this league's clubs, set by the caller from the structure files.</summary>
    public string? StructureId { get; init; }
    public bool HasStructure => StructureId != null;
    public string Structure => StructureId ?? "missing";
    public override string ToString() => $"{Name} ({Nation})";
}

public sealed record ClubItem(long Id, string Name, string Nation, string? League, long Players, long MadeUp, string? Kit = null)
{
    public override string ToString() => $"{Name} ({Nation})";
}

public sealed record PlayerItem(long Id, string Name, string BirthDate, long PositionIndex, string? Club, string? Nation, long Level, long MadeUpFlag)
{
    public bool MadeUp => MadeUpFlag != 0;
    public string Position => Schema.Schemas.Positions[(int)PositionIndex];
    public int Age => AgeAt(BirthDate, Today);

    /// <summary>The date ages are counted at: the career's date later, today's for now.</summary>
    public static DateOnly Today { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public static int AgeAt(string birthDate, DateOnly at) =>
        DateOnly.TryParseExact(birthDate, "yyyy-MM-dd", out var b)
            ? at.Year - b.Year - (at.Month < b.Month || at.Month == b.Month && at.Day < b.Day ? 1 : 0)
            : 0;
}

public sealed record EditLogItem(long Id, string At, string Origin, string Entity, long EntityId, string? EntityName, string Field, string? OldValue, string? NewValue, long UndoneFlag)
{
    public bool Undone => UndoneFlag != 0;
}

public sealed record ImportIssue(long Id, string Kind, string Entity, long? EntityId, string Message);

public sealed record Counts(long Nations, long Competitions, long Clubs, long Players, long FreeAgents, long Edits);
