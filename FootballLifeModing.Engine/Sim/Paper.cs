namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// What the paper weighs (docs/news-and-stories.md): which match of the week matters most, and
/// how big a story is against the others it shares an edition with. Nothing here is invented; it
/// only ranks what the career already knows.
/// </summary>
public static class Paper
{
    /// <summary>What is at stake in a match, read from the tables and the draw.</summary>
    /// <param name="TitleRace">Both sides in the top three, three points or less apart, a third of the season or less left.</param>
    /// <param name="Europe">Both within two points of the last continental place, late in the season.</param>
    /// <param name="Drop">Both within three points of the drop line, late in the season.</param>
    /// <param name="LateCup">A knockout tie from the quarter-finals on.</param>
    /// <param name="GiantKilling">A cup tie between a big club and a much smaller one.</param>
    /// <param name="TopOfTable">First against second, whenever in the season.</param>
    public readonly record struct Stakes(bool Derby, bool TitleRace, bool Europe, bool Drop, bool LateCup, bool GiantKilling,
                                         bool TopOfTable = false)
    {
        public bool Any => Derby || TitleRace || Europe || Drop || LateCup || GiantKilling || TopOfTable;
    }

    /// <summary>How much a match has riding on it. A title race outweighs a derby; both together outweigh anything.</summary>
    public static int Weight(Stakes s) =>
        (s.TitleRace ? 45 : s.TopOfTable ? 28 : 0) + (s.Derby ? 30 : 0) + (s.LateCup ? 30 : 0) + (s.Drop ? 25 : 0)
        + (s.Europe ? 20 : 0) + (s.GiantKilling ? 15 : 0);

    /// <summary>The stakes as the paper prints them, biggest first.</summary>
    public static List<string> Words(Stakes s)
    {
        var w = new List<string>();
        if (s.TitleRace) w.Add("Title race");
        else if (s.TopOfTable) w.Add("First against second");
        if (s.Derby) w.Add("Derby");
        if (s.LateCup) w.Add("Cup tie");
        if (s.Drop) w.Add("Relegation fight");
        if (s.Europe) w.Add("A European place");
        if (s.GiantKilling) w.Add("Giant and minnow");
        return w;
    }

    /// <summary>Whether a third of the season or less is left, which is when a race is a race.</summary>
    public static bool Late(int played, int total) => total > 0 && played * 3 >= total * 2;

    /// <summary>Two sides chasing the same thing: the top three, three points apart or less.</summary>
    public static bool Race(int posA, int posB, int ptsA, int ptsB) => posA <= 3 && posB <= 3 && Math.Abs(ptsA - ptsB) <= 3;

    /// <summary>Both sides near a line: <paramref name="margin"/> points or less from it, either side.</summary>
    public static bool NearLine(int ptsA, int ptsB, int linePts, int margin) =>
        Math.Abs(ptsA - linePts) <= margin && Math.Abs(ptsB - linePts) <= margin;

    /// <summary>How big a story one of your matches is: a win is bigger than a draw, a run or a record bigger still.</summary>
    public static int YourMatch(int goalsFor, int goalsAgainst, int newsNotes, bool gameOfTheWeek) =>
        60 + (goalsFor > goalsAgainst ? 10 : goalsFor == goalsAgainst ? 0 : 6) + Math.Min(3, newsNotes) * 12
        + (gameOfTheWeek ? 20 : 0) + Math.Min(4, Math.Abs(goalsFor - goalsAgainst)) * 2;

    /// <summary>The fee that is a record: over everything paid in the country before, and a real sum.</summary>
    public static bool RecordFee(long fee, long countryBest, long floor) => fee > countryBest && fee >= floor;

    /// <summary>The most stories each part of the paper carries.</summary>
    public const int World = 3, Rumours = 3, Stories = 3;

    /// <summary>A story is retold at most once a fortnight unless something about it changed.</summary>
    public const int RetellDays = 14;
}
