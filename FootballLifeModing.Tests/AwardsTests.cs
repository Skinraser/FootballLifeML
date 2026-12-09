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
    }
}
