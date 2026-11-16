using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// A season is named the way the country that plays it names it: Norway and Brazil play 2026,
/// England plays 2026/27, and the same number stands for both.
/// </summary>
public class SeasonLabelTests
{
    static CountryStructure Playing(string starts, string ends) =>
        new() { Season = new SeasonDates { Starts = starts, Ends = ends } };

    [Fact]
    public void A_country_playing_inside_one_year_names_its_season_by_that_year()
    {
        var norway = Playing("2026-04-03", "2026-11-27");
        Assert.True(WorldCalendar.CalendarYear(norway));
        Assert.Equal("2026", WorldCalendar.SeasonLabel(norway, 2026));
        Assert.Equal("2031", WorldCalendar.SeasonLabel(norway, 2031));
    }

    [Fact]
    public void A_country_playing_over_the_turn_of_the_year_names_it_with_both()
    {
        var england = Playing("2026-07-01", "2027-06-30");
        Assert.False(WorldCalendar.CalendarYear(england));
        Assert.Equal("2026/27", WorldCalendar.SeasonLabel(england, 2026));
        // the short half of the year keeps its leading zero: 2099/00, not 2099/0
        Assert.Equal("2099/00", WorldCalendar.SeasonLabel(england, 2099));
    }
}
