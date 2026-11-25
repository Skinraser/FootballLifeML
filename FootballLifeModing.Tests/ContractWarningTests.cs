using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A player running out of contract is told about, week by week, through his last month — and
/// the career stops on the day it tells you, so it can be acted on rather than read afterwards.
/// </summary>
public class ContractWarningTests
{
    /// <summary>Carries the career to a day, collecting every stop and why it stopped.</summary>
    static List<(string Date, string Stopped, string Text)> RunTo(CareerGame game, long club, string until)
    {
        var stops = new List<(string, string, string)>();
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            stops.Add((r.Date, r.Stopped, r.Text));
            if (string.CompareOrdinal(r.Date, until) >= 0) break;
            if (r.Stopped == "match" && game.NextToPlay(club) is { } f) game.Simulate(f);
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
        }
        return stops;
    }

    [Fact]
    public void A_contract_running_out_stops_the_career_every_week_of_its_last_month()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        // one player of yours is out of contract in the spring, so his last month falls well
        // inside the season rather than at its very end
        var player = game.SquadList().OrderByDescending(p => p.Level).First().Id;
        db.Connection.Execute("UPDATE contract SET ends = '2027-03-31' WHERE player_id = @player", new { player });
        var name = db.Connection.ExecuteScalar<string>("SELECT name FROM player WHERE id = @player", new { player })!;

        var stops = RunTo(game, clubs[2], "2027-04-01");
        // his contract's own warning, not any other news that happens to name him: the dressing
        // room talks about him too now, and a man unhappy at being left out is a different
        // message from a man whose deal is running out (docs/dressing-room.md)
        var warned = stops.Where(s => s.Stopped == "news" && s.Text.Contains($"{name}'s contract runs out")).ToList();

        // four weeks out, then every week, then the eve of the day he can leave
        Assert.Equal(["2027-03-03", "2027-03-10", "2027-03-17", "2027-03-24", "2027-03-30"],
                     warned.Select(w => w.Date).ToArray());
        Assert.Contains("leaves on a free", warned[0].Text + db.Connection.ExecuteScalar<string>(
            "SELECT body FROM message WHERE kind = 'contract' ORDER BY id DESC LIMIT 1"));
    }

    [Fact]
    public void A_renewed_contract_stops_warning_you()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        var player = game.SquadList().OrderByDescending(p => p.Level).First().Id;
        db.Connection.Execute("UPDATE contract SET ends = '2027-03-31' WHERE player_id = @player", new { player });
        var name = db.Connection.ExecuteScalar<string>("SELECT name FROM player WHERE id = @player", new { player })!;

        // the first warning comes, you give him a new deal, and he is not mentioned again
        var before = RunTo(game, clubs[2], "2027-03-04");
        Assert.Contains(before, s => s.Stopped == "news" && s.Text.Contains(name));
        var terms = game.Player(player).Terms!;
        game.Renew(player, terms.Wage, terms.MaxYears);

        var after = RunTo(game, clubs[2], "2027-04-01");
        Assert.DoesNotContain(after, s => s.Stopped == "news" && s.Text.Contains(name));
    }
}
