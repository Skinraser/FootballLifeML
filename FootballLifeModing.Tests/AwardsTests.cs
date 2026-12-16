using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>A league's awards in a world with more clubs than your league has.</summary>
public class AwardsTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    [Fact]
    public void A_season_hands_out_its_monthly_and_season_awards_with_the_winners_own_season()
    {
        // a top flight of eight in a world of twenty clubs: the player of the month used to count
        // every club in the world, so nobody ever played enough of the month to win it
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // a fixed seed: with some the board sacks you mid-season, and between jobs there is no
        // season of yours to write up, nor its awards
        game.Start("Manager", top[0], seed: 7);
        SharedPhaseTests.PlayOut(game, top[0], keepTheJob: db);

        var awards = game.Awards();
        var months = awards.Where(a => a.Award.StartsWith("Player of the month")).ToList();
        Assert.True(months.Count >= 5, $"only {months.Count} players of the month in a season");
        // every month of the season is filed under that season, June's included
        Assert.All(months, m => Assert.Equal(Season, m.Year));

        var best = Assert.Single(awards, a => a.Award == CareerGame.PlayerOfTheSeason);
        // a rating kept with a point, whatever the computer's own number format
        Assert.Matches(@"^\d+\.\d\d$", best.Value!);
        Assert.Equal(Season, best.Year);
        Assert.NotNull(best.ClubId);
        Assert.NotEqual("", best.Position);
        Assert.True(best.Apps > 0, "the player of the season came without his season");
        Assert.Equal(best.Value, best.Rating!.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));

        var team = awards.Where(a => a.Award == CareerGame.TeamOfTheSeason).ToList();
        Assert.Equal(11, team.Count);
        // a 4-3-3 by the line each played most of his minutes in, whatever his registered position
        string Line(string p) => p switch
        {
            "GK" => "GK", "CB" or "LB" or "RB" => "DEF", "DMF" or "CMF" or "LMF" or "RMF" or "AMF" => "MID", _ => "FWD",
        };
        Assert.Equal(new[] { 1, 4, 3, 3 }, new[] { "GK", "DEF", "MID", "FWD" }.Select(l => team.Count(a => Line(a.Position) == l)));
        foreach (var a in team)
            Assert.True(db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM player_match m JOIN fixture f ON f.id = m.fixture_id
                WHERE m.player_id = @player AND f.season = @Season AND m.position = @position
                """, new { player = a.PlayerId, Season, position = Array.IndexOf(FootballLifeModing.Domain.Schema.Schemas.Positions, a.Position) }) > 0,
                $"{a.Player} is stood at {a.Position}, where he never played");
        Assert.All(team, a => Assert.True(a.Rating != null, $"{a.Player} has no season beside his place in the team"));
        // judged on the same season as the team: the best of the season is the best of his own line
        Assert.Contains(team, a => a.PlayerId == best.PlayerId);

        // and the statistics of a season gone by can still be read once the next one has begun
        Assert.NotEmpty(game.Leaders(season: Season));

        // a player of the month keeps his month beside his rating, and it is read back as such
        Assert.All(months, m => Assert.Matches(@"^\d+\.\d\d$", m.Value!));
        Assert.All(months, m => Assert.True(m.Apps > 0, $"{m.Award} came without the month that won it"));

        // a team of the week for every round played, eleven at most, each a man who played an hour of it
        var weeks = awards.Where(a => a.Award.StartsWith("Team of the week: ")).GroupBy(a => a.Award).ToList();
        var rounds = db.Connection.ExecuteScalar<long>(
            "SELECT count(DISTINCT round) FROM fixture WHERE competition_id = @c AND season = @Season AND cup IS NULL",
            new { c = SharedPhaseTests.Id(db, "Top Flight"), Season });
        Assert.Equal(rounds, weeks.Count);
        Assert.All(weeks, w => Assert.InRange(w.Count(), 1, 11));
        Assert.All(weeks.SelectMany(w => w), a => Assert.NotNull(a.Rating));
        Assert.All(weeks.SelectMany(w => w), a => Assert.Matches(@"^\d+\.\d\d$", a.Value!));

        // the manager of the season and his shortlist, the case for each said in words
        var managers = game.ManagerAwards();
        var shortlist = managers.Where(m => m.Year == Season).OrderBy(m => m.Place).ToList();
        Assert.InRange(shortlist.Count, 1, 3);
        Assert.Equal(1, shortlist[0].Place);
        Assert.All(shortlist, m => Assert.NotEqual("", m.Why));
        // the champion is always on it
        var champion = db.Connection.ExecuteScalar<long>("""
            SELECT club_id FROM career_league_final WHERE season = @Season AND competition_id = @c AND position = 1
            """, new { Season, c = SharedPhaseTests.Id(db, "Top Flight") });
        Assert.Contains(shortlist, m => m.ClubId == champion);
        Assert.Contains(db.Connection.Query<string>("SELECT body FROM message WHERE kind = 'award'"), b => b.Contains("Manager of the season"));
    }

    [Fact]
    public void A_league_beyond_yours_has_its_players_of_the_month_and_its_manager_of_the_season()
    {
        // managing in the second tier, the country's top flight is a league you would have heard of
        var (tmp, db, structures, _) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Second A 5'");
        game.Start("Manager", club, seed: 7);
        SharedPhaseTests.PlayOut(game, club, keepTheJob: db);

        var top = SharedPhaseTests.Id(db, "Top Flight");
        Assert.Contains(top, game.AwardCompetitions());
        var months = game.Awards(top).Where(a => a.Award.StartsWith("Player of the month")).ToList();
        // the first month only marks where the players stood; every one after names a man
        Assert.True(months.Count >= 4, $"only {months.Count} players of the month in the top flight");
        Assert.All(months, m => Assert.True(m.Apps > 0 && m.Value is { Length: > 0 }, $"{m.Award} came without its month"));
        Assert.All(months, m => Assert.Equal(top, db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @id", new { id = m.ClubId })));
        // none of them is filed under your own league
        Assert.DoesNotContain(game.Awards(game.Info().CompetitionId), a => months.Any(m => m.PlayerId == a.PlayerId && m.Award == a.Award));
        Assert.NotEmpty(game.ManagerAwards(top));
        // the winner's profile carries it, for the season and the league he won it in
        var winner = db.Connection.Query<(long? Manager, long Season)>(
            "SELECT manager_id, season FROM career_manager_award WHERE competition_id = @top AND place = 1 AND yours = 0", new { top }).Single();
        Assert.NotNull(winner.Manager);
        var honours = game.ManagerProfile(winner.Manager!.Value)!.Awards!;
        Assert.Contains(honours, h => h.Award == CareerGame.ManagerOfTheSeasonAward && h.Year == winner.Season && h.League != null);
        // and nobody else's: your own profile has none of his
        Assert.DoesNotContain(game.Manager().Awards ?? [], h => h.League == honours[0].League && h.Year == winner.Season);
        // and told in the month's message beside your own league's
        Assert.Contains(db.Connection.Query<string>("SELECT body FROM message WHERE kind = 'award'"), b => b.Contains("Around the world"));
    }
}

/// <summary>The manager of the season: judged on the lines of the table crossed, then on what was won.</summary>
public class SeasonManagersTests
{
    static FootballLifeModing.Engine.Sim.SeasonManagers.Season Club(long id, int expected, int finished,
        FootballLifeModing.Engine.Sim.SeasonManagers.Band from, FootballLifeModing.Engine.Sim.SeasonManagers.Band to,
        bool relegated = false, int cups = 0, int continental = 0) =>
        new(id, 10, expected, finished, from, to, relegated, cups, continental);

    [Fact]
    public void An_underdog_that_crossed_two_lines_beats_the_favourites_who_won_the_league()
    {
        var list = FootballLifeModing.Engine.Sim.SeasonManagers.Shortlist(
        [
            Club(1, 1, 1, Engine.Sim.SeasonManagers.Band.Title, Engine.Sim.SeasonManagers.Band.Title),
            Club(2, 9, 3, Engine.Sim.SeasonManagers.Band.Drop, Engine.Sim.SeasonManagers.Band.Up),
            Club(3, 6, 5, Engine.Sim.SeasonManagers.Band.Middle, Engine.Sim.SeasonManagers.Band.Middle),
            Club(4, 5, 4, Engine.Sim.SeasonManagers.Band.Middle, Engine.Sim.SeasonManagers.Band.Middle),
        ]);
        Assert.Equal(2, list[0].Club.ClubId);
        Assert.StartsWith("Expected to go down (9th of 10), finished 3rd", list[0].Case);
        // the champion is on the shortlist even with less to show than the others
        Assert.Contains(list, j => j.Club.ClubId == 1);
        Assert.Equal(3, list.Count);
    }

    [Fact]
    public void Nine_places_up_inside_the_middle_counts_less_than_staying_up_from_the_drop()
    {
        var climbed = Engine.Sim.SeasonManagers.Score(Club(1, 8, 5, Engine.Sim.SeasonManagers.Band.Middle, Engine.Sim.SeasonManagers.Band.Middle));
        var survived = Engine.Sim.SeasonManagers.Score(Club(2, 10, 7, Engine.Sim.SeasonManagers.Band.Drop, Engine.Sim.SeasonManagers.Band.Middle));
        Assert.True(survived > climbed, $"surviving {survived} did not beat three places in the middle {climbed}");
        // the title from fourth beats the favourites keeping it, and a cup adds to a season
        var fromFourth = Engine.Sim.SeasonManagers.Score(Club(3, 4, 1, Engine.Sim.SeasonManagers.Band.Middle, Engine.Sim.SeasonManagers.Band.Title));
        var kept = Engine.Sim.SeasonManagers.Score(Club(4, 1, 1, Engine.Sim.SeasonManagers.Band.Title, Engine.Sim.SeasonManagers.Band.Title));
        Assert.True(fromFourth > kept);
        Assert.True(Engine.Sim.SeasonManagers.Score(Club(5, 6, 6, Engine.Sim.SeasonManagers.Band.Middle, Engine.Sim.SeasonManagers.Band.Middle, cups: 1))
                    > Engine.Sim.SeasonManagers.Score(Club(6, 6, 6, Engine.Sim.SeasonManagers.Band.Middle, Engine.Sim.SeasonManagers.Band.Middle)));
    }

    [Fact]
    public void A_side_that_went_down_or_fell_a_band_cannot_win_it()
    {
        Assert.False(Engine.Sim.SeasonManagers.Eligible(Club(1, 10, 10, Engine.Sim.SeasonManagers.Band.Drop, Engine.Sim.SeasonManagers.Band.Drop, relegated: true, cups: 2)));
        Assert.False(Engine.Sim.SeasonManagers.Eligible(Club(2, 2, 6, Engine.Sim.SeasonManagers.Band.Up, Engine.Sim.SeasonManagers.Band.Middle, cups: 1)));
        Assert.True(Engine.Sim.SeasonManagers.Eligible(Club(3, 3, 3, Engine.Sim.SeasonManagers.Band.Up, Engine.Sim.SeasonManagers.Band.Up)));
    }
}
