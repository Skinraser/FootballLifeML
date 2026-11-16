using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A knockout that follows a knockout keeps the board the round before drew: the winner of the
/// first tie meets the winner of the second. Drawn afresh each round, a club on the left of the
/// quarter-finals turns up on the right of the semis and the bracket on screen means nothing.
/// </summary>
public class BracketOrderTests
{
    [Fact]
    public void The_semi_finals_pair_the_quarter_finals_in_the_order_they_were_drawn()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, _) = ContinentalTests.Continent(season);
        using var _t = tmp;
        using var _d = db;

        // the whole group stage goes on, so the quarters hold eight and the semis four
        var file = Path.Combine(structures, "confederations", "test.json");
        var body = BodyStore.Load(file);
        var cup = body.Competitions[0];
        cup.Stages[0].Out = [new Flow { Who = "places", Places = [1, 4], To = "tcl-qf" }];
        cup.Stages.Insert(1, new StageDef
        {
            Id = "tcl-qf", Name = "Quarter-finals", Kind = "knockout", Legs = 2, Clubs = 8,
            Dates = [$"{season + 1}-03-10", $"{season + 1}-03-17"],
            Out = [new Flow { Who = "winners", To = "tcl-sf" }],
        });
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        var mine = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        game.Start("Manager", mine);
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") break;
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(mine)!.Value);
        }

        var qf = Ties("tcl-qf");
        var sf = Ties("tcl-sf");
        Assert.Equal(4, qf.Count);
        Assert.Equal(2, sf.Count);
        for (var i = 0; i < sf.Count; i++)
        {
            var from = new[] { qf[i * 2].Winner!.Value, qf[i * 2 + 1].Winner!.Value }.Order().ToList();
            Assert.Equal(from, new[] { sf[i].Home, sf[i].Away }.Order().ToList());
        }

        List<(long Home, long Away, long? Winner)> Ties(string stage) => db.Connection.Rows<(long, long, long?)>("""
            SELECT home_club_id, away_club_id, winner_club_id FROM career_cont_match
            WHERE competition = 'tcl' AND stage = @stage AND leg = 1 ORDER BY tie
            """, new { stage }).ToList();
    }
}
