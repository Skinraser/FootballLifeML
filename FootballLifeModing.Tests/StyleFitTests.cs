using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Each club gets the manager its squad suits (docs/managers.md).</summary>
public class StyleFitTests
{
    /// <summary>A squad in a 4-4-2's positions, at one level, with the abilities a change makes to them.</summary>
    static List<SquadPlayer> Squad(Func<PlayerAbilities, PlayerAbilities> change, int age = 26)
    {
        var ratings = Enumerable.Repeat(1, Schemas.Positions.Length).ToArray();
        int[] positions = [Positions.GK, Positions.GK, Positions.LB, Positions.CB, Positions.CB, Positions.CB, Positions.RB, Positions.LB,
                           Positions.DMF, Positions.CMF, Positions.CMF, Positions.CMF, Positions.LMF, Positions.RMF, Positions.AMF,
                           Positions.LWF, Positions.RWF, Positions.CF, Positions.CF, Positions.CF];
        return positions.Select((pos, i) => new SquadPlayer(i + 1, $"P{i}", 1, pos, 75, age, 70, ratings,
            Abilities: change(PlayerAbilities.Typical(pos, 75)))).ToList();
    }

    static double Fit(List<SquadPlayer> squad, string style) =>
        CareerGame.StyleFits(squad)[ManagerStyles.All.Select((s, i) => (s, i)).First(x => x.s.Name == style).i];

    [Fact]
    public void A_quick_squad_suits_the_counter_attack_more_than_a_slow_one_does()
    {
        var quick = Squad(a => a with { Speed = 92, Acceleration = 92 });
        var slow = Squad(a => a with { Speed = 55, Acceleration = 55 });
        // against the passing game, which does not care how fast they are
        Assert.True(Fit(quick, "Counter-attack") - Fit(quick, "Possession") > Fit(slow, "Counter-attack") - Fit(slow, "Possession"));
    }

    [Fact]
    public void A_young_squad_suits_the_man_who_builds_with_youth()
    {
        var young = Squad(a => a, age: 21);
        var old = Squad(a => a, age: 32);
        Assert.True(Fit(young, "Youth project") - Fit(young, "Low block") > Fit(old, "Youth project") - Fit(old, "Low block"));
    }

    [Fact]
    public void Every_club_starts_with_a_manager_chosen_for_it()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        var kept = db.Connection.Query<(long Club, string Style)>("SELECT club_id, style FROM career_style").ToDictionary(r => r.Club, r => r.Style);
        foreach (var club in clubs.Where(c => game.SquadList(c).Count >= 11))
        {
            Assert.True(kept.ContainsKey(club), $"club {club} has no manager of its own");
            // and the engine plays the style that was kept, not a draw from the seed
            Assert.Equal(kept[club], game.StyleOf(club).Name);
        }
        // a save from before managers were chosen is given them when it is next opened
        db.Connection.Execute("DELETE FROM career_style");
        var reopened = new CareerGame(db);
        reopened.Info();
        Assert.NotEqual(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_style"));
    }
}
