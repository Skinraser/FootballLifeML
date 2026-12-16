using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A club's own end of season.
//
// 30 June is the end of the season for a club in England: its contracts run out, its loans come
// home, its old men retire, its academy takes in a new year, and it is given next season's money.
// For a club in Argentina or Georgia none of that belongs to 30 June — its season is half played —
// and all of it belongs to 31 December, when its season does end. So the work of a club's season
// end is done for each club on its own country's day: 30 June for the July-to-June world, 31
// December for the calendar-year countries. A contract signed there runs to 31 December, and a loan
// to a club there ends with its season. What belongs to the world as a whole — growth twice a
// year, the free agents nobody signs, the staff market — stays where it was.
public sealed partial class CareerGame
{
    /// <summary>
    /// Whose season is turning while the club work of a season end runs: null for everybody,
    /// true for the calendar-year countries' clubs (31 December), false for the rest (30 June).
    /// </summary>
    bool? _turningCalendarYear;

    List<long>? _calendarYearCompetitions;

    /// <summary>The leagues of the countries that play the calendar year.</summary>
    List<long> CalendarYearCompetitions() => _calendarYearCompetitions ??=
        WorldLeagues().Where(l => WorldCalendar.CalendarYear(l.Country)).Select(l => l.CompetitionId).Distinct().ToList();

    /// <summary>Whether a club plays the calendar year: its league's country does.</summary>
    internal bool OnCalendarYear(long club) =>
        CalendarYearCompetitions() is { Count: > 0 } ids
        && _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is { } competition
        && ids.Contains(competition);

    HashSet<long> CalendarYearClubs() => CalendarYearCompetitions() is { Count: > 0 } ids
        ? _conn.Rows<long>("SELECT id FROM club WHERE competition_id IN @ids", new { ids }).ToHashSet()
        : [];

    HashSet<long>? _turningClubs;

    /// <summary>Whether a club's season is the one turning now.</summary>
    internal bool Turning(long club) =>
        _turningCalendarYear is not { } cy || (_turningClubs ??= CalendarYearClubs()).Contains(club) == cy;

    /// <summary>The same as a condition on a column of club ids, for the statements that work in SQL.</summary>
    string TurningSql(string column)
    {
        if (_turningCalendarYear is not { } cy) return "1 = 1";
        var ids = CalendarYearCompetitions();
        if (ids.Count == 0) return cy ? "1 = 0" : "1 = 1";
        var list = string.Join(", ", ids);
        return $"{column} {(cy ? "IN" : "NOT IN")} (SELECT id FROM club WHERE competition_id IN ({list}))";
    }

    /// <summary>
    /// The club work of a season end, for the clubs whose season ends today: the old retire, the
    /// contracts that run out are let go, the loans come home, the academies take in their year and
    /// the thin squads are filled, and every one of them is given next season's money out of what
    /// it earned over this one.
    /// </summary>
    /// <param name="calendarYear">true on 31 December for the calendar-year countries; false on 30 June for the rest.</param>
    /// <param name="world">Whether the world's own summer work comes with it: the free agents nobody signed.</param>
    void ClubsSeasonEnd(DateOnly d, bool calendarYear, bool world)
    {
        // a world with no calendar-year country has nobody whose season ends on 31 December
        if (calendarYear && CalendarYearCompetitions().Count == 0) return;
        _turningCalendarYear = calendarYear;
        _turningClubs = null;
        try
        {
            Retirements(d);
            WorldRetirements(d);
            Expiries(d);
            // every loan runs to the end of the season, so they all end here and the players go back
            // to the clubs that own them before anything counts a squad
            ReturnLoans(d);
            // men nobody has signed since they were let go stop: at 30 after a window and more, younger
            // after two years (docs/youth.md, part 8). Before the intake, which replaces them.
            if (world) UnsignedRetirements(d);
            // every club's academy: the boys of seventeen and over decided on, and a new year taken in
            // behind them, as many as the world lost this year (docs/youth.md)
            AcademySummer(d);
            // and every country whose clubs' season this is takes in boys of its own for what it is
            // short of, which an academy abroad never makes up (CareerGame.NationIntake)
            NationIntake(d);
            // whoever retired or ran out of contract leaves a gap; a club too thin to field a side
            // brings youth through to fill it — the boys it already has before any that are invented,
            // which is how the world renews itself now that an academy is a squad of its own
            PromoteToFillSquads(d);
            FillThinSquads(d);
            // and, with the squads as they will start the season, each club is given next season's
            // money out of what it earned over the one just gone (docs/economy.md). The season it
            // keeps is the one that ended: 2026/27 on 30 June 2027, 2027 on 31 December 2027.
            // but first the clubs whose owners want out and that somebody wants in change hands, so the
            // new money is in this summer's budgets (CareerGame.Takeovers)
            Takeovers(d, calendarYear ? d.Year : d.Year - 1);
            PlanFinances(d, calendarYear ? d.Year : d.Year - 1);
            // and the world's managers whose contracts end with this season: renewed or let go
            // (CareerGame.ManagerPeople, docs/manager-contracts.md)
            WorldContractsDue(d, calendarYear ? d.Year : d.Year - 1);
        }
        finally
        {
            _turningCalendarYear = null;
            _turningClubs = null;
        }
    }

    /// <summary>
    /// 1 January for the calendar-year countries is what 1 July is for the rest: the yellow cards
    /// of the season gone are wiped. (The season's fixtures were laid out when the country settled.)
    /// </summary>
    void CalendarYearSeasonBegins()
    {
        _turningCalendarYear = true;
        try { _conn.Execute($"UPDATE player_state SET yellows = 0 WHERE player_id IN (SELECT id FROM player WHERE {TurningSql("club_id")})"); }
        finally { _turningCalendarYear = null; }
    }

    /// <summary>
    /// The last day of a contract that runs to the end of a season: 30 June, or for a club of a
    /// calendar-year country the 31 December before it — the end of the season it plays in that
    /// year. Both are the same season to <see cref="SeasonEnding"/>.
    /// </summary>
    DateOnly ClubSeasonEnd(long club, DateOnly juneEnd) =>
        OnCalendarYear(club) ? new DateOnly(juneEnd.Year - 1, 12, 31) : juneEnd;
}
