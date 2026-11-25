using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The AFC Champions League Elite's league stage: a 4×4 grid, one pot per row, each club hosting
/// the column to its right and visiting the one to its left.
/// </summary>
public class ColumnLeagueTests
{
    static readonly List<DateOnly> Dates = Enumerable.Range(0, 8).Select(i => new DateOnly(2026, 9, 14).AddDays(14 * i)).ToList();

    /// <summary>The 2026/27 West pots, by country, seeded as the AFC seeded them.</summary>
    static List<(long Club, string? Country)> WestSeeding() =>
        new[] { "KSA", "UAE", "QAT", "IRN", "UZB", "IRQ", "KSA", "UAE", "QAT", "IRN", "KSA", "UAE", "QAT", "KSA", "KSA", "UZB" }
            .Select((code, i) => ((long)(i + 1), (string?)code)).ToList();

    [Fact]
    public void A_grid_plays_two_of_every_pot_four_at_home_and_four_away()
    {
        // column c, row r holds club 10 * c + r + 1
        var grid = Enumerable.Range(0, 4).Select(c => Enumerable.Range(0, 4).Select(r => (long?)(10 * c + r + 1)).ToList()).ToList();
        var matches = CareerGame.GridMatches(grid, Dates, new Random(7));
        int Column(long club) => (int)(club - 1) / 10;
        int Pot(long club) => (int)(club - 1) % 10;

        Assert.Equal(64, matches.Count);
        Assert.Equal(Enumerable.Range(1, 8), matches.Select(m => m.Matchday).Distinct().Order());
        // every club once on every matchday
        foreach (var day in matches.GroupBy(m => m.Matchday))
            Assert.Equal(16, day.SelectMany(m => new[] { m.Home, m.Away }).Distinct().Count());
        foreach (var club in grid.SelectMany(c => c).OfType<long>())
        {
            var mine = matches.Where(m => m.Home == club || m.Away == club).OrderBy(m => m.Matchday).ToList();
            Assert.Equal(4, mine.Count(m => m.Home == club));
            // at home to the column on its right, away at the one on its left
            Assert.All(mine.Where(m => m.Home == club), m => Assert.Equal((Column(club) + 1) % 4, Column(m.Away)));
            Assert.All(mine.Where(m => m.Away == club), m => Assert.Equal((Column(club) + 3) % 4, Column(m.Home)));
            // two of every pot, eight different clubs, home and away by turns
            var opponents = mine.Select(m => m.Home == club ? m.Away : m.Home).ToList();
            Assert.Equal(8, opponents.Distinct().Count());
            Assert.All(opponents.GroupBy(Pot), g => Assert.Equal(2, g.Count()));
            for (var i = 1; i < mine.Count; i++) Assert.NotEqual(mine[i - 1].Home == club, mine[i].Home == club);
        }
    }

    [Fact]
    public void The_draw_keeps_one_association_out_of_neighbouring_columns()
    {
        var seeded = WestSeeding();
        var country = seeded.ToDictionary(s => s.Club, s => s.Country);
        for (var seed = 0; seed < 50; seed++)
        {
            var grid = CareerGame.DrawGrid(seeded, 4, 4, apart: true, new Random(seed));
            // one club of each pot in every column
            for (var r = 0; r < 4; r++)
                Assert.Equal(seeded.Skip(4 * r).Take(4).Select(s => s.Club).Order(), grid.Select(c => c[r]!.Value).Order());
            for (var c = 0; c < 4; c++)
            {
                var here = grid[c].Select(x => country[x!.Value]).ToList();
                var next = grid[(c + 1) % 4].Select(x => country[x!.Value]).ToList();
                Assert.Empty(here.Intersect(next));
                Assert.All(here.GroupBy(x => x), g => Assert.True(g.Count() <= 3));
            }
        }
    }
}
