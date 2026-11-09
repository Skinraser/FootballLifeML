using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// When a play-off is played: the rounds walked back from the final, and a tie whose legs land in
/// a FIFA international window moved off it as a pair (CareerGame.Playoffs). The rule a single day
/// follows is MatchCalendar's, and tested there.
/// </summary>
public class PlayoffDatesTests
{
    static HashSet<string> Window(string from, int days) =>
        Enumerable.Range(0, days).Select(i => DateOnly.Parse(from).AddDays(i).ToString("yyyy-MM-dd")).ToHashSet();

    [Fact]
    public void A_final_in_a_window_moves_and_takes_its_first_leg_with_it()
    {
        // a two-legged final on 30 May, inside a window that covers it
        var closed = Window("2027-05-24", 10);
        var rounds = CareerGame.KnockoutRounds(new DateOnly(2027, 5, 30), 1, "final2", closed);
        var final = rounds[^1];
        Assert.DoesNotContain(final.SecondDate!, closed);
        Assert.DoesNotContain(final.Date, closed);
        // the first leg is still before the second, and the two have not collapsed onto one day
        Assert.True(string.CompareOrdinal(final.Date, final.SecondDate) < 0);
    }

    [Fact]
    public void The_rounds_stay_in_order_once_they_have_moved()
    {
        var closed = Window("2027-05-10", 9);
        var rounds = CareerGame.KnockoutRounds(new DateOnly(2027, 5, 30), 3, "legs2", closed);
        Assert.Equal(3, rounds.Count);
        var days = rounds.SelectMany(r => new[] { r.Date, r.SecondDate! }).ToList();
        // every leg of every round comes after the one before it, and none is in the window
        Assert.Equal(days.OrderBy(d => d, StringComparer.Ordinal).ToList(), days);
        Assert.Distinct(days);
        Assert.All(days, d => Assert.DoesNotContain(d, closed));
    }

    [Fact]
    public void Without_a_calendar_the_rounds_are_where_the_file_puts_them()
    {
        var rounds = CareerGame.KnockoutRounds(new DateOnly(2027, 5, 30), 2, "legs2");
        // the final's second leg is the day the file names, the first four days before it
        Assert.Equal("2027-05-30", rounds[^1].SecondDate);
        Assert.Equal("2027-05-26", rounds[^1].Date);
        // and the semi-final a week before that
        Assert.Equal("2027-05-19", rounds[0].SecondDate);
    }
}
