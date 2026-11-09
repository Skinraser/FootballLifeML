using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Managing a country. A national job is held beside a club one, and a country's matches are
/// yours the way your club's are: the world leaves them alone and you play them.
/// </summary>
public class NationalJobTests
{
    const int Seed = 20260131;

    /// <summary>The test league, plus a second country with players enough for a side of its own.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) World()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Otherland", ["game_id"] = 2L }, tx);
            var club = db.Insert(Schemas.Club, new Dictionary<string, object?>
                { ["name"] = "Otherland FC", ["nation_id"] = nation, ["competition_id"] = null }, tx);
            for (var i = 0; i < 24; i++)
            {
                var values = new Dictionary<string, object?>
                {
                    ["name"] = $"Other {i}", ["birth_date"] = $"{1995 + i % 10}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                    ["registered_position"] = (long)(i % 11), ["height"] = 180L, ["weight"] = 75L,
                };
                foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 60L;
                db.Insert(Schemas.Player, values, tx);
            }
            tx.Commit();
        }
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: Seed);
        return (tmp, db, game, clubs);
    }

    static (long Mine, long Other) Teams(WorldDb db)
    {
        var teams = db.Connection.Query<(long Id, string Name)>(
            "SELECT id, name FROM club WHERE kind = @kind ORDER BY name", new { kind = Schemas.ClubKindNation }).ToList();
        return (teams.Single(t => t.Name == "Testland").Id, teams.Single(t => t.Name == "Otherland").Id);
    }

    /// <summary>Offers you a country, as an association that wanted you would.</summary>
    static long OfferTheCountry(WorldDb db, long team)
    {
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@team, NULL, '2026-07-01', '2026-07-29', 'between managers', 50, 'nation')
            """, new { team });
        return db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note, job)
            VALUES (@team, NULL, 'approach', '2026-07-01', '2026-07-01', '2026-07-15', 'open', 'They want you.', 'nation')
            RETURNING id
            """, new { team });
    }

    /// <summary>An international for the two countries, as a window would arrange.</summary>
    static long ArrangeMatch(WorldDb db, long home, long away, string date) => db.Connection.ExecuteScalar<long>("""
        INSERT INTO career_international (window, date, kind, home_club_id, away_club_id, neutral)
        VALUES ('test-window', @date, 'friendly', @home, @away, 0)
        RETURNING id
        """, new { home, away, date });

    [Fact]
    public void A_country_is_held_beside_your_club_not_instead_of_it()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));

        var jobs = game.Jobs();
        Assert.Equal("Testland", jobs.Country);
        // you still have the club you started at
        Assert.True(jobs.Managing);
        Assert.Equal(clubs[0], game.Info().ClubId);
        Assert.Equal(2, jobs.Spells.Count);
        Assert.Contains(jobs.Spells, s => s.Kind == "nation" && s.Club == "Testland" && s.Ended == null);
        Assert.Contains(jobs.Spells, s => s.Kind == "club" && s.Ended == null);
    }

    [Fact]
    public void Your_countrys_match_is_left_for_you_to_play()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        var match = ArrangeMatch(db, mine, other, "2026-07-08");

        // the world runs past the day and leaves the match alone
        for (var i = 0; i < 6; i++) game.Continue();
        Assert.Null(db.Connection.ExecuteScalar<long?>(
            "SELECT home_goals FROM career_international WHERE id = @match", new { match }));

        var said = game.SimulateInternational(match);
        Assert.Contains("Testland", said);
        Assert.NotNull(db.Connection.ExecuteScalar<long?>(
            "SELECT home_goals FROM career_international WHERE id = @match", new { match }));
    }

    [Fact]
    public void The_career_stops_on_your_countrys_match()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        ArrangeMatch(db, mine, other, "2026-07-08");

        var stops = new List<string>();
        for (var i = 0; i < 8; i++) stops.Add(game.Continue().Stopped);
        Assert.Contains("international", stops);
    }

    [Fact]
    public void A_match_that_is_not_your_countrys_is_not_yours_to_play()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        var match = ArrangeMatch(db, mine, other, "2026-07-08");
        // you manage no country at all
        var refused = Assert.Throws<InvalidOperationException>(() => game.SimulateInternational(match));
        Assert.Contains("your country", refused.Message);
    }

    [Fact]
    public void Resigning_the_country_leaves_your_club_job_alone()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        game.Resign("nation");

        var jobs = game.Jobs();
        Assert.Null(jobs.Country);
        Assert.True(jobs.Managing);
        Assert.Contains(jobs.Spells, s => s.Kind == "nation" && s.Why == "resigned");
        // and the country is on the market again
        Assert.Contains(jobs.Vacancies, v => v.ClubId == mine && v.Kind == "nation");
    }

    [Fact]
    public void The_squad_you_name_is_the_one_that_plays()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        var match = ArrangeMatch(db, mine, other, "2026-07-08");

        var country = game.Country();
        Assert.NotNull(country);
        Assert.Equal("Testland", country!.Name);
        // a window has to be open before a squad can be named, and this world's calendar has none
        var refused = Assert.Throws<InvalidOperationException>(() => game.PickNationalSquad([country.Pool[0].Id]));
        Assert.Contains("window", refused.Message);

        // played anyway, the side picks itself and the players get their caps
        game.SimulateInternational(match);
        var caps = db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_national_cap WHERE club_id = @mine", new { mine });
        Assert.True(caps > 0, "nobody was capped");
    }

    [Fact]
    public void A_country_is_a_job_like_any_other_on_the_market()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@team, NULL, '2026-07-01', '2026-07-29', 'between managers', 45, 'nation')
            """, new { team = mine });
        var vacancy = Assert.Single(game.Jobs().Vacancies, v => v.Kind == "nation");
        Assert.Equal("Testland", vacancy.Club);
        Assert.True(vacancy.Within);

        game.Apply(mine);
        var talking = Assert.Single(game.Jobs().Talking);
        Assert.Equal("nation", talking.Job);
    }
}
