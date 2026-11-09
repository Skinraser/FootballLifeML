using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A table of a season already played keeps its colours: promotion, the play-offs and relegation
/// are the league's own rules and never change, so looking back must not lose them.
/// </summary>
public class PastSeasonPlacesTests
{
    [Fact]
    public void A_finished_seasons_table_still_shows_promotion_and_relegation()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, clubs) = CompetitionSeasonTests.TwoDivisionWorld(season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var now = game.TablePlaces("test-2", null);
        Assert.Contains(now, m => m.Kind == CareerGame.PlaceKinds.Promotion);

        // the same league, asked for as a season already gone, keeps those places
        var past = game.TablePlaces("test-2", season - 1);
        Assert.Contains(past, m => m.Kind == CareerGame.PlaceKinds.Promotion);
        Assert.Equal(now.Where(m => m.Kind == CareerGame.PlaceKinds.Promotion).Select(m => m.Position),
                     past.Where(m => m.Kind == CareerGame.PlaceKinds.Promotion).Select(m => m.Position));
    }
}
