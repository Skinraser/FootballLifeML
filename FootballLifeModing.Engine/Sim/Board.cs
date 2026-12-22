namespace FootballLifeModing.Engine.Sim;

/// <summary>What the board expects from the squad it has, and how a result changes its confidence.</summary>
public static class Board
{
    public const int StartConfidence = 60;
    public const int WarningBelow = 25;

    /// <summary>The target from where the squad's strength ranks in the league (1 = strongest).</summary>
    public static (int Position, string Text) Expectation(int strengthRank, int clubs)
    {
        if (strengthRank == 1) return (1, "Win the league");
        if (strengthRank <= Math.Max(2, clubs / 5)) return (Math.Max(2, clubs / 5), $"Finish in the top {Math.Max(2, clubs / 5)}");
        if (strengthRank <= clubs / 2) return (clubs / 2, "Finish in the top half");
        if (strengthRank >= clubs - 3) return (clubs - 3, "Avoid relegation");
        return (clubs - 4, "A safe mid-table finish");
    }

    /// <summary>Points a club of this rank is expected to take per match.</summary>
    public static double ExpectedPoints(int strengthRank, int clubs) =>
        1.35 + (clubs / 2.0 - strengthRank) / clubs * 1.6;

    public static int AfterMatch(int confidence, int points, int strengthRank, int clubs) =>
        Math.Clamp((int)Math.Round(confidence + (points - ExpectedPoints(strengthRank, clubs)) * 3), 0, 100);

    public static string Mood(int confidence) => confidence switch
    {
        >= 80 => "Delighted",
        >= 60 => "Pleased",
        >= 40 => "Satisfied",
        >= WarningBelow => "Concerned",
        _ => "Losing patience",
    };
}

/// <summary>The career's year: transfer windows and the season's end.</summary>
public static class SeasonCalendar
{
    public static DateOnly Start(int season) => new(season, 7, 1);
    public static DateOnly End(int season) => new(season + 1, 6, 30);
    public static string Label(int season) => $"{season}/{(season + 1) % 100:00}";

    /// <summary>The last day of the window open on this date, or null when none is open.</summary>
    public static DateOnly? WindowEnds(DateOnly d) => Window(d) switch
    {
        "Summer window" => new DateOnly(d.Year, 9, 1),
        "January window" => new DateOnly(d.Year, 1, 31),
        _ => null,
    };

    /// <summary>The first day of the window open on this date, or null when none is open.</summary>
    /// <summary>The day the next window opens, seen from a day out of one: 1 June, or 1 January.</summary>
    public static DateOnly NextWindowOpens(DateOnly d) => d.Month is >= 2 and <= 5 ? new DateOnly(d.Year, 6, 1) : new DateOnly(d.Year + 1, 1, 1);

    /// <summary>The day the window open now shuts, or, out of one, the day the next one will.</summary>
    public static DateOnly ShutsNext(DateOnly d) => WindowEnds(d) ?? WindowEnds(NextWindowOpens(d))!.Value;

    public static DateOnly? WindowOpened(DateOnly d) => Window(d) switch
    {
        "Summer window" => new DateOnly(d.Year, 6, 1),
        "January window" => new DateOnly(d.Year, 1, 1),
        _ => null,
    };

    /// <summary>The open window on a date, if any: summer (to 1 September) or January.</summary>
    public static string? Window(DateOnly d) => d.Month switch
    {
        6 or 7 or 8 => "Summer window",
        9 when d.Day == 1 => "Summer window",
        1 => "January window",
        _ => null,
    };
}
