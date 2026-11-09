using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Managing a country counts toward your reputation, at half the weight of a club season: each
/// campaign is written up on the day it is over (docs/reputation.md, "A country's campaigns").
/// </summary>
public class NationalReputationTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>The little cup's world, with you managing one of its countries beside your club.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Team) Managing(string country, int seed)
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: seed);
        var team = db.Connection.ExecuteScalar<long>(
            "SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = @kind AND n.name = @country",
            new { kind = Schemas.ClubKindNation, country });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@team, NULL, @day, @day, 'between managers', 50, 'nation')
            """, new { team, day = $"{Season}-07-01" });
        var offer = db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note, job)
            VALUES (@team, NULL, 'approach', @day, @day, @day, 'open', 'They want you.', 'nation')
            RETURNING id
            """, new { team, day = $"{Season}-07-01" });
        game.AcceptJob(offer);
        return (tmp, db, game, team);
    }

    /// <summary>Runs the career past the cup's final, playing your club's and your country's matches.</summary>
    static void PastTheFinal(CareerGame game)
    {
        var to = $"{Season + 1}-02-10";
        for (var i = 0; i < 200 && string.CompareOrdinal(game.Info().Date, to) < 0; i++)
        {
            var r = game.SimulateTo(to);
            if (r.Stopped is "season-end" or "season") return;
        }
    }

    static List<(string Tag, long Delta, string Reason, string Detail)> NationMoves(WorldDb db) =>
        db.Connection.Query<(string, long, string, string)>(
            "SELECT tag, delta, reason, detail FROM career_reputation WHERE tag LIKE 'nation:%'").ToList();

    [Fact]
    public void A_finished_tournament_is_written_up_once_at_half_a_club_seasons_weight()
    {
        var (tmp, db, game, _) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;

        PastTheFinal(game);

        var move = Assert.Single(NationMoves(db));
        Assert.Equal("nation:afc/little-cup:" + (Season + 1), move.Tag);
        Assert.Contains("Little Cup", move.Reason);
        // half a club season: four either way, six only for winning a finals tournament
        Assert.InRange(move.Delta, -4, 6);
        Assert.Contains("seeded", move.Detail);
        // and the news says so, so the inbox and the manager screen agree
        Assert.True(db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM message WHERE subject LIKE 'Little Cup%reputation%'") == 1);

        // the day loop runs every day; a campaign already written is never written again
        game.SettleNationalCampaigns(DateOnly.Parse(game.Info().Date!).AddDays(3));
        Assert.Single(NationMoves(db));
    }

    [Fact]
    public void The_strongest_country_comes_out_of_a_tournament_better_than_the_weakest()
    {
        static long Delta(string country)
        {
            var (tmp, db, game, _) = Managing(country, seed: 9);
            using var _t = tmp;
            using var _d = db;
            db.Connection.Execute("UPDATE career SET reputation = 50");
            PastTheFinal(game);
            return Assert.Single(NationMoves(db)).Delta;
        }

        // Country 7's players are the best of the eight by a distance and Country 0's the worst,
        // so the one gets far and the other goes out early: a campaign is worth what it is worth
        var strong = Delta("Country 7");
        var weak = Delta("Country 0");
        Assert.True(strong > weak, $"the strongest side's campaign moved a reputation of 50 by {strong}, the weakest's by {weak}");
    }

    [Fact]
    public void A_country_is_a_job_so_a_national_manager_is_not_out_of_work()
    {
        var (tmp, db, game, _) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;
        // no club any more: a manager with only a country
        game.Resign();
        var c = game.Require();
        Assert.False(game.Managing(c));
        Assert.NotNull(c.NationClubId);

        game.ReputationIdle(c, c.Date, Season);
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE tag = 'idle'"));
    }

    [Fact]
    public void Being_sacked_by_an_association_costs_half_what_a_club_sacking_does()
    {
        var (tmp, db, game, _) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE career SET reputation = 50");
        var c = game.Require();

        game.ReputationSackedByNation(c, c.Date, "Country 3");

        Assert.Equal(47, db.Connection.ExecuteScalar<long>("SELECT reputation FROM career"));
    }
}
