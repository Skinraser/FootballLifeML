using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>A country's football pays what its players really earn, not what their worth on the world's scale would buy.</summary>
public class CountryMoneyTests
{
    static double SeniorWage(FootballLifeModing.Data.WorldDb db, string league) => db.Connection.ExecuteScalar<double>("""
        SELECT sum(k.wage_bill) * 1.0 / (SELECT count(*) FROM player p JOIN club c2 ON c2.id = p.club_id
                                         JOIN competition co2 ON co2.id = c2.competition_id WHERE co2.name = @league AND p.youth = 0)
        FROM career_club k JOIN club c ON c.id = k.club_id JOIN competition co ON co.id = c.competition_id WHERE co.name = @league
        """, new { league });

    [Fact]
    public void A_country_whose_players_earn_little_has_its_money_brought_down_to_it()
    {
        var season = WorldSeasonTests.Season;
        var (tmp, db, structures, _, top) = WorldSeasonTests.World(season);
        using var _t = tmp;
        using var _d = db;
        var file = Path.Combine(structures, "testland.json");
        var s = StructureStore.Load(file);
        s.AverageWage = 300;
        StructureStore.Save(file, s);

        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);

        var money = game.MoneyOf(top[0]);
        Assert.InRange(money, 0.02, 0.99);
        // its top flight pays about what its file says its players earn
        Assert.InRange(SeniorWage(db, "Top Flight"), 300 * 0.5, 300 * 1.5);
        // and its income came down with it, sponsors and all
        var f = game.Finance(top[0]);
        Assert.True(f.WageBudget >= f.WageBill * 0.8, $"a budget of {f.WageBudget} for a bill of {f.WageBill}");

        // opening the career changes nothing, and writes nothing: a screen asks for it on a
        // read-only connection, which would refuse the write (Start's own Info settled it all)
        var before = db.Connection.ExecuteScalar<long>("SELECT sum(wage) FROM contract");
        using (var reader = FootballLifeModing.Data.WorldDb.OpenToRead(db.Path))
            new CareerGame(reader, structures).Info();
        game.Info();
        Assert.Equal(before, db.Connection.ExecuteScalar<long>("SELECT sum(wage) FROM contract"));
    }

    [Fact]
    public void What_a_league_pays_follows_its_strength_and_never_falls_below_a_professional_wage()
    {
        // the fit runs through Georgia's €258 and Armenia's €600 near 70, and LaLiga and the
        // Premier League's €44–92k near 81–82; below the leagues it was fitted to, it stops
        Assert.Equal(ClubFinance.LeastWage, ClubFinance.TargetWage(40));
        Assert.InRange(ClubFinance.TargetWage(70.0), 450, 750);
        Assert.InRange(ClubFinance.TargetWage(81.7), 40_000, 70_000);
    }
}
