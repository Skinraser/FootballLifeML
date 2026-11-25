using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A career's first season hands out its places from how the real season before ended, not from
/// the clubs' strength (CareerGame.RealPast, docs/real-past.md).
/// </summary>
public class RealPastTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    [Fact]
    public void The_first_editions_places_go_to_the_clubs_that_really_earned_them()
    {
        var (tmp, db, structures, first) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // TSA's weakest clubs really finished first and second; its strongest (Club 3) came last
        var file = Path.Combine(structures, "country-TSA.json");
        var country = StructureStore.Load(file);
        country.Before = new PastSeason
        {
            Label = "last season",
            Tables = [new PastTable { League = "tsa-1", Clubs = ["TSA Club 0", "TSA Club 1", "TSA Club 2", "TSA Club 3"] }],
        };
        StructureStore.Save(file, country);
        // and the confederation's cup was really won by TSB's Club 2
        var bodyDir = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(bodyDir);
        body.Competitions[0].PastWinners = [new PastWinner { Edition = Season - 1, Club = "TSB Club 2" }];
        BodyStore.Save(bodyDir, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", first[0]);
        for (var i = 0; i < 200; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(first[0]) is { } f) game.Simulate(f);
            if (DateOnly.Parse(r.Date) > new DateOnly(Season, 9, 20)) break;
        }

        var tsa = db.Connection.Query<long>("""
            SELECT e.club_id FROM career_cont_entry e JOIN club c ON c.id = e.club_id
            WHERE e.competition = 'tcl' AND c.competition_id = (SELECT competition_id FROM club WHERE id = @club)
            """, new { club = first[0] }).Order().ToList();
        Assert.Equal(new[] { first[0], first[1] }.Order().ToList(), tsa);
        var winner = db.Connection.ExecuteScalar<string>("""
            SELECT c.name FROM career_cont_won w JOIN club c ON c.id = w.club_id WHERE w.competition = 'tcl' AND w.edition = @e
            """, new { e = Season - 1 });
        Assert.Equal("TSB Club 2", winner);
    }

    [Fact]
    public void A_competition_already_under_way_when_the_career_begins_is_not_joined_half_way()
    {
        var (tmp, db, structures, first) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // the cup's group stage is played in spring, before a July career begins; its knock-outs
        // come after
        var bodyDir = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(bodyDir);
        var stages = body.Competitions[0].Stages;
        stages[0].Dates = [$"{Season}-04-07", $"{Season}-05-05", $"{Season}-06-02"];
        stages[1].Dates = [$"{Season}-09-08", $"{Season}-09-15"];
        stages[2].Dates = [$"{Season}-10-20"];
        BodyStore.Save(bodyDir, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", first[0]);
        for (var i = 0; i < 300; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(first[0]) is { } f) game.Simulate(f);
            if (DateOnly.Parse(r.Date) > new DateOnly(Season, 11, 1)) break;
        }

        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'tcl' AND edition = @e", new { e = Season }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'tcl' AND edition = @e", new { e = Season }));
    }
}
