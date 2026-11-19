namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// Which years a competition for countries is played in. Its file is written for one edition —
/// the year of its first date — and <see cref="CompetitionDef.Every"/> says how many years apart
/// the others are: a Euro written for 2028 is played in 2032, 2036 … and never in between.
/// </summary>
public static class Cycle
{
    /// <summary>The year of the competition's first date: the edition its file is written for.</summary>
    public static int? FileYear(CompetitionDef competition)
    {
        int? first = null;
        foreach (var d in competition.Stages.SelectMany(s => s.Dates))
            if (d.Length >= 4 && int.TryParse(d.AsSpan(0, 4), out var y) && (first == null || y < first)) first = y;
        return first;
    }

    /// <summary>
    /// How many calendar years after its first one an edition still has dates in: South American
    /// qualifying begun in 2027 plays its last round in 2029, two years on.
    /// </summary>
    public static int Span(CompetitionDef competition)
    {
        var years = competition.Stages.SelectMany(s => s.Dates)
            .Where(d => d.Length >= 4 && int.TryParse(d.AsSpan(0, 4), out _)).Select(d => int.Parse(d.AsSpan(0, 4))).ToList();
        return years.Count == 0 ? 0 : years.Max() - years.Min();
    }

    /// <summary>How many years apart it is played; 1 when every year.</summary>
    public static int YearsOf(CompetitionDef competition) => Math.Max(1, competition.Every ?? 1);

    /// <summary>Whether the edition of this year is one the competition plays.</summary>
    public static bool Plays(CompetitionDef competition, int edition) =>
        YearsOf(competition) == 1 || FileYear(competition) is not { } year || Mod(edition - year, YearsOf(competition)) == 0;

    /// <summary>The first edition it plays in this year or after.</summary>
    public static int NextFrom(CompetitionDef competition, int year)
    {
        var every = YearsOf(competition);
        if (FileYear(competition) is not { } file) return year;
        return year + Mod(file - year, every);
    }

    /// <summary>
    /// Whether every edition of one competition reads, or sends teams to, an edition the other
    /// actually plays. The edition read is this one's year minus <paramref name="yearsBefore"/>,
    /// or — without it — the one the two files' own years pair it with. Null when they agree, else
    /// what is wrong.
    /// </summary>
    public static string? Mismatch(CompetitionDef competition, CompetitionDef other, int? yearsBefore)
    {
        if (FileYear(competition) is not { } year || FileYear(other) is not { } otherYear) return null;
        int every = YearsOf(competition), otherEvery = YearsOf(other);
        var first = yearsBefore is { } back ? year - back : otherYear;
        if (Mod(first - otherYear, otherEvery) == 0 && every % otherEvery == 0) return null;
        return yearsBefore is { } b
            ? $"{b} year(s) before its {year} edition is {first}, and {other.Name} is played every {otherEvery} year(s) from {otherYear}"
            : $"it is played every {every} year(s) and {other.Name} every {otherEvery}, so most editions have no {other.Name} to go with";
    }

    static int Mod(int a, int m) => ((a % m) + m) % m;
}
