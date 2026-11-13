using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A country's season read in one go: its divisions top to bottom, and what became of each —
/// who was champion, who went up, who went down. A division's own screen says this for itself;
/// promotion and relegation are read together because a club dropping out of one division is the
/// club coming up into the next (CareerGame.CountrySeason).
/// </summary>
public class CountrySeasonTests
{
    /// <summary>Testland: a top flight of eight and two second-tier groups of six.</summary>
    const int Testland = 1;

    [Fact]
    public void A_countrys_divisions_are_read_in_level_order()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);

        var country = game.CountrySeason(Testland);

        Assert.Equal("Testland", country.Name);
        Assert.Equal(["Top Flight", "Second A", "Second B"], country.Divisions.Select(d => d.Name).ToArray());
        Assert.Equal([1, 2, 2], country.Divisions.Select(d => d.Level).ToArray());
        // nothing has been played, so there is nothing to report of any of them yet
        Assert.All(country.Divisions, d => Assert.False(d.Finished));
        Assert.All(country.Divisions, d => Assert.Empty(d.Rows));
    }

    [Fact]
    public void A_played_season_says_who_went_up_and_who_went_down()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        SharedPhaseTests.PlayOut(game, top[0]);

        var country = game.CountrySeason(Testland);
        Assert.All(country.Divisions, d => Assert.True(d.Finished, $"{d.Name} never settled"));

        // somebody comes down out of the top flight, and somebody goes up into it
        var first = country.Divisions[0];
        Assert.True(first.Down > 0, "nobody was relegated from the top flight");
        Assert.Equal(first.Down, first.Rows.Count(r => r.Kind == CareerGame.OutcomeKinds.Relegation));
        // somebody takes the top flight's two places. It is not always a second-tier club: the
        // group that decides them is shared with the clubs that came down (Moldova's Phase II,
        // which this structure is modelled on), and one of them winning it simply stays up — so
        // what is checked is that the places were filled, not where from
        var up = country.Divisions.Skip(1).Sum(d => d.Up);
        Assert.True(up > 0 || first.Down < 2,
            $"nobody filled the places the top flight gave up: {up} up, {first.Down} down");
        // and every division names a champion
        Assert.All(country.Divisions, d => Assert.Contains(d.Rows, r => r.Kind == CareerGame.OutcomeKinds.Champion));

        // read together or one at a time, a division says the same thing: the country's screen
        // works the world's moves out once and hands them to each division, and that shortcut
        // must not change a word of what a division reports on its own
        foreach (var d in country.Divisions)
        {
            var alone = game.SeasonOutcome(d.CompetitionId);
            Assert.Equal(alone.Finished, d.Finished);
            Assert.Equal(alone.Rows.Select(r => (r.ClubId, r.Kind, r.Label)).ToArray(),
                         d.Rows.Select(r => (r.ClubId, r.Kind, r.Label)).ToArray());
        }
    }

    [Fact]
    public void A_country_nothing_describes_has_no_divisions()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);

        var nowhere = game.CountrySeason(Testland + 99);
        Assert.Empty(nowhere.Divisions);
        Assert.Equal("", nowhere.Name);
    }
}
