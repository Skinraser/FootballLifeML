using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The FIFA International Match Calendar as the repository has it, and what the schedulers make
/// of it: no club match day falls in an international window (docs/national-teams.md).
/// </summary>
public class MatchCalendarTests
{
    static string RepoFile(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine([dir!, .. parts]);
    }

    static MatchCalendar Real() => MatchCalendar.In(RepoFile("data", "structures"));

    [Fact]
    public void The_calendar_file_holds_every_window_of_the_cycle()
    {
        var calendar = Real();
        // the published cycle runs to 2030, with a November window every year and the merged
        // September-October period from 2026
        Assert.True(calendar.Windows.Count >= 18);
        foreach (var year in new[] { 2026, 2027, 2028, 2029, 2030 })
            Assert.Contains(calendar.Windows, w => w.From.StartsWith($"{year}-11"));
        Assert.Contains(calendar.Windows, w => w is { From: "2026-09-21", To: "2026-10-06", Matches: 4 });
        Assert.All(calendar.Windows, w => Assert.True(DateOnly.Parse(w.To) >= DateOnly.Parse(w.From), w.Id));
        Assert.All(calendar.Windows, w => Assert.InRange(w.Matches, 1, 4));
        // the tournaments are carried as data, each in its own confederation
        Assert.Contains(calendar.Tournaments, t => t.Id == "euro-2028" && t.Confederation == "uefa");
        Assert.Contains(calendar.Tournaments, t => t.Id == "world-cup-2030" && t.Confederation == null);
    }

    [Fact]
    public void A_window_closes_every_one_of_its_days()
    {
        var closed = Real().ClosedDays();
        // 9 to 17 November 2026 is nine days, ends included
        foreach (var day in Enumerable.Range(9, 9)) Assert.Contains($"2026-11-{day:00}", closed);
        Assert.DoesNotContain("2026-11-08", closed);
        Assert.DoesNotContain("2026-11-18", closed);
    }

    /// <summary>
    /// The helper the play-off brackets date their rounds with: it leaves a day alone unless the
    /// players are away, and then moves it as little as it can.
    /// </summary>
    [Fact]
    public void A_day_only_moves_if_the_players_are_away()
    {
        var closed = Real().ClosedDays();
        // a day outside a window is not touched at all
        foreach (var day in new[] { new DateOnly(2027, 5, 22), new DateOnly(2026, 11, 7), new DateOnly(2026, 11, 18) })
            Assert.Equal(day, MatchCalendar.NotInAWindow(day, closed));
        // nothing to keep clear of means nothing moves either
        Assert.Equal(new DateOnly(2026, 11, 14), MatchCalendar.NotInAWindow(new DateOnly(2026, 11, 14), null));
    }

    [Fact]
    public void A_final_inside_a_window_stays_on_its_own_day_of_the_week()
    {
        var closed = Real().ClosedDays();
        // Saturday 14 November 2026 is in the window of 9 to 17 November
        var moved = MatchCalendar.NotInAWindow(new DateOnly(2026, 11, 14), closed);
        Assert.Equal(DayOfWeek.Saturday, moved.DayOfWeek);
        Assert.DoesNotContain(moved.ToString("yyyy-MM-dd"), closed);
        Assert.Equal(new DateOnly(2026, 11, 21), moved);
        // a midweek leg keeps its own day too
        var leg = MatchCalendar.NotInAWindow(new DateOnly(2027, 3, 24), closed);
        Assert.Equal(DayOfWeek.Wednesday, leg.DayOfWeek);
        Assert.DoesNotContain(leg.ToString("yyyy-MM-dd"), closed);
    }

    [Fact]
    public void A_day_with_nowhere_to_go_comes_back_as_it_was()
    {
        // a window of a whole year: there is no open day within reach, and the match is still played
        var year = new HashSet<string>(Enumerable.Range(0, 400)
            .Select(i => new DateOnly(2027, 1, 1).AddDays(i).ToString("yyyy-MM-dd")));
        var day = new DateOnly(2027, 6, 5);
        Assert.Equal(day, MatchCalendar.NotInAWindow(day, year));
    }

    [Fact]
    public void A_season_of_match_days_keeps_off_the_windows()
    {
        var closed = Real().ClosedDays();
        // a twenty-club league: 38 rounds, more than there are free Saturdays, so it takes
        // midweeks too — and still none of its days is one the players are away on
        var days = FixtureGenerator.MatchDates(2026, 38, closed);
        Assert.Equal(38, days.Count);
        Assert.All(days, d => Assert.DoesNotContain(d.ToString("yyyy-MM-dd"), closed));
        // and the season still runs from August to May, not squeezed into what is left
        Assert.True(days[0] < new DateOnly(2026, 9, 21));
        Assert.True(days[^1] > new DateOnly(2027, 4, 1));
    }
}
