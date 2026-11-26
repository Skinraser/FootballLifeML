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
        // the cup's group stage is played in the autumn before the world's first day (1 January);
        // its knock-outs come in the spring after it, before a July career begins
        var bodyDir = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(bodyDir);
        var stages = body.Competitions[0].Stages;
        stages[0].Dates = [$"{Season - 1}-10-07", $"{Season - 1}-11-04", $"{Season - 1}-12-02"];
        stages[1].Dates = [$"{Season}-03-10", $"{Season}-03-17"];
        stages[2].Dates = [$"{Season}-05-20"];
        BodyStore.Save(bodyDir, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", first[0]);
        for (var i = 0; i < 300; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(first[0]) is { } f) game.Simulate(f);
            if (DateOnly.Parse(r.Date) > new DateOnly(Season, 8, 1)) break;
        }

        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'tcl' AND edition = @e", new { e = Season - 1 }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'tcl' AND edition = @e", new { e = Season - 1 }));
    }

    [Fact]
    public void An_edition_whose_qualifying_is_over_is_played_by_the_teams_that_really_qualified()
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        // the cup's next edition was really qualified for by these four, who go straight to the
        // semi-finals; any other edition is the ranking's eight in the groups
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        body.Competitions[0].Entry.Rows.Add(new AccessRow
        {
            Edition = Season + 1, Members = ["N1", "N3", "N5", "N7"], Places = [new SlotPlace { Slot = "qualified", Stage = "lc-sf", Count = 1 }],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } f) game.Simulate(f);
            if (DateOnly.Parse(r.Date) > new DateOnly(Season + 1, 2, 6) || r.Stopped == "season-end") break;
        }

        var named = db.Connection.Query<string>("""
            SELECT n.code FROM career_cont_entry e JOIN club c ON c.id = e.club_id JOIN nation n ON n.id = c.nation_id
            WHERE e.competition = 'little-cup' AND e.edition = @e AND e.stage = 'lc-sf'
            """, new { e = Season + 1 }).Order().ToList();
        Assert.Equal(["N1", "N3", "N5", "N7"], named);
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND edition = @e AND stage = 'lc-gs'", new { e = Season + 1 }));
        // the edition of the career's first year, which the file names nothing for, is the ranking's
        Assert.Equal(8, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND edition = @e AND stage = 'lc-gs'", new { e = Season }));
    }

    [Fact]
    public void A_club_competitions_first_edition_is_entered_by_the_clubs_it_names()
    {
        var (tmp, db, structures, first) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // the real field: no league's champion and runner-up, and one club the database doesn't
        // have, whose place goes to the best of its country that isn't in
        var bodyDir = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(bodyDir);
        AccessRow Named(string code, params string[] clubs) => new()
        {
            Edition = Season, Members = [code], Clubs = [..clubs], Places = [new SlotPlace { Slot = "named", Stage = "tcl-grp" }],
        };
        body.Competitions[0].Entry.Rows.AddRange([
            Named("TSA", "TSA Club 0", "TSA Club 1"), Named("TSB", "TSB Club 0", "Nobody FC"),
            Named("TSC", "TSC Club 1", "TSC Club 0"), Named("TSD", "TSD Club 2", "TSD Club 1"),
        ]);
        BodyStore.Save(bodyDir, body);
        Assert.DoesNotContain(BodyCheck.Problems(body, [body]), p => p.Message.Contains("names"));

        var game = new CareerGame(db, structures);
        game.Start("Manager", first[0]);
        for (var i = 0; i < 200; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(first[0]) is { } f) game.Simulate(f);
            if (DateOnly.Parse(r.Date) > new DateOnly(Season, 9, 20)) break;
        }

        var entered = db.Connection.Query<string>("""
            SELECT c.name FROM career_cont_entry e JOIN club c ON c.id = e.club_id
            WHERE e.competition = 'tcl' AND e.edition = @e AND e.stage = 'tcl-grp' ORDER BY c.name
            """, new { e = Season }).ToList();
        Assert.Equal(["TSA Club 0", "TSA Club 1", "TSB Club 0", "TSB Club 3", "TSC Club 0", "TSC Club 1", "TSD Club 1", "TSD Club 2"], entered);
    }
}
