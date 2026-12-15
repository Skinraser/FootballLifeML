using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How a spell ends when its contract runs out (docs/manager-standing.md, step 7).
//
// Besides a sacking and a bigger job (CareerGame.Contest), three things end a long spell, each from
// the club, the country or the man and never from a tenure rule:
//
//   a fresh start  The spell has nothing in it — no title, no promotion, no season or campaign
//                  better than expected, no finals — and has lasted longer than the board's or
//                  association's temper allows: four, six or eight years.
//   outgrown       His record is well above the job: at the end of his contract he does not sign
//                  again, and waits, free, for a bigger one.
//   steps away     His age, the spell's length and his drive: he stops for a while. He comes back
//                  when a job passes his own answer (CareerGame.Contest.WouldTake), or retires.
public sealed partial class CareerGame
{
    /// <summary>How far above a job the biggest of his labels has to be before he has outgrown it.</summary>
    const int OutgrownBy = 15;

    /// <summary>The years a board or association gives a spell with nothing in it: four, six or eight, by its temper.</summary>
    internal int FreshStartYears(Row c, long club, string kind) =>
        4 + 2 * Math.Min(2, Temper(c, club, kind == "nation" ? 3 : 4));

    /// <summary>
    /// Whether a spell has nothing in it and has gone on longer than the board's or association's
    /// temper allows: then it wants somebody new, however steady the work.
    /// </summary>
    internal bool FreshStart(Row c, long club, string kind, string started, DateOnly day)
    {
        var years = (day.DayNumber - OnDay(started).DayNumber) / 365.25;
        if (years < FreshStartYears(c, club, kind)) return false;
        return !SomethingIn(club, kind, started, day);
    }

    /// <summary>Whether a spell had anything in it: a title, a promotion, a season or campaign better than expected, a finals.</summary>
    internal bool SomethingIn(long club, string kind, string started, DateOnly day)
    {
        var from = OnDay(started);
        if (kind == "nation")
            return _conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_nation_ask
                WHERE team = @club AND closed_on > @from AND closed_on <= @day
                  AND (kind = 'finals' OR (outcome = 'met' AND points < 0))
                """, new { club, from = started, day = Iso(day) }) > 0;
        var seasons = _conn.Rows<(long Season, long Position, long? Expected)>(
            "SELECT season, position, expected FROM career_league_final WHERE club_id = @club AND season >= @first",
            new { club, first = from.Year }).Where(s => SeasonOver((int)s.Season, null, null) > from).ToList();
        if (seasons.Any(s => s.Position == 1 || (s.Expected is { } e && e > 0 && s.Position < e))) return true;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_division_move WHERE club_id = @club AND up = 1 AND season >= @first",
                new { club, first = from.Year }) > 0) return true;
        return _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_won WHERE club_id = @club AND season >= @first",
            new { club, first = from.Year }) > 0;
    }

    /// <summary>
    /// Whether a man stops for a while at the end of his contract: older, longer in the job and with
    /// less drive, the more likely. Fixed per man, as <see cref="Stops"/> is.
    /// </summary>
    internal static bool StepsAway(Row c, WorldManager m, double years, DateOnly day)
    {
        var age = m.AgeIn(day.Year);
        var who = Personality.Of(c.Seed, -m.Id);
        var drive = (who.DeterminationShare + who.AmbitionShare) / 2;
        var pull = Math.Max(0, age - 58) * 0.1 + (0.5 - drive) * 0.6 + Math.Max(0, years - 6) * 0.05;
        return pull >= 0.6;
    }

    /// <summary>
    /// How a world manager's spell ends when his contract runs out, if it does: let run out on what
    /// is held against him, a fresh start, outgrown, or stepping away. Null when it is renewed.
    /// </summary>
    internal (string? How, string Reason) SpellEnds(Row c, WorldManager m, long club, string kind, double held, DateOnly from, DateOnly day)
    {
        var years = (day.DayNumber - from.DayNumber) / 365.25;
        if (kind == "nation" ? LetsItRunOut(held, NationPatience(c, club)) : held >= WorldLetGoBehind)
            return ("not renewed", kind == "nation" ? "The association has not renewed the manager's contract" : "His contract was not renewed");
        if (FreshStart(c, club, kind, Iso(from), day))
            return ("not renewed", $"After {Counted((int)Math.Floor(years))} years with nothing to show, {(kind == "nation" ? "the association wants" : "the club wants")} a fresh start");
        var k = ManagerCaseFor(m, day);
        var standing = StandingOf(club, kind);
        if (k.Labels.Where(l => l.Tone == "good").Select(l => l.Size).DefaultIfEmpty(0).Max() >= standing + OutgrownBy)
            return ("left", $"{m.Name} has not signed again: he wants a bigger job");
        if (StepsAway(c, m, years, day))
            return ("left", $"{m.Name} is taking a break from the game");
        return (null, "");
    }
}
