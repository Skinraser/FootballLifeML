using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The managers of the other clubs. Each has a style of his own — a shape, the instructions he
/// plays it with, and what he looks for in a player — and it is drawn from the career's seed, so
/// he is the same man every time that career looks at his club (CareerGame.Managers).
/// </summary>
public class ManagerStyleTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>One league of twelve clubs, each with a full squad, so every manager has a side to pick.</summary>
    static (TempDir Tmp, WorldDb Db, List<long> Clubs) League(int clubs = 12)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var ids = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            var competition = db.Insert(Schemas.Competition,
                new Dictionary<string, object?> { ["name"] = "Test League", ["nation_id"] = nation, ["source_name"] = "Test League" }, tx);
            for (var c = 0; c < clubs; c++)
            {
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = nation, ["competition_id"] = competition }, tx);
                ids.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"P{c}-{i}", ["birth_date"] = $"{1998 + i % 8}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 60 + i % 5);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            tx.Commit();
        }
        return (tmp, db, ids);
    }

    [Fact]
    public void Every_club_has_a_manager_and_the_league_is_not_all_one_shape()
    {
        var (tmp, db, clubs) = League(24);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: 11);

        var styles = clubs.Skip(1).Select(c => game.StyleOf(c)).ToList();
        Assert.All(styles, s => Assert.Contains(s, ManagerStyles.All));
        // the point of the whole thing: the division is not one formation in three disguises
        Assert.True(styles.Select(s => s.Formation).Distinct().Count() >= 3,
            $"only {string.Join(", ", styles.Select(s => s.Formation).Distinct())} in a league of 24");
        Assert.True(styles.Select(s => s.Name).Distinct().Count() >= 4);

        // your own dugout is yours: the screens are told nothing about a style for your club
        Assert.Null(game.ManagerOf(clubs[0]));
        Assert.NotNull(game.ManagerOf(clubs[1]));
        Assert.Equal(game.StyleOf(clubs[1]).Formation, game.ManagerOf(clubs[1])!.Formation);
    }

    [Fact]
    public void A_club_keeps_its_manager_and_another_career_draws_another()
    {
        var (tmp, db, clubs) = League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: 3);
        var first = clubs.Select(c => game.StyleOf(c).Name).ToList();
        // asked again, in the same career, it is the same man
        Assert.Equal(first, clubs.Select(c => game.StyleOf(c).Name).ToList());

        game.End();
        game.Start("Manager", clubs[0], seed: 4);
        var second = clubs.Select(c => game.StyleOf(c).Name).ToList();
        Assert.NotEqual(first, second);
    }

    /// <summary>
    /// The shape is really played: a manager of a back five puts five defenders out, and the
    /// instructions the engine reads are his and not a default.
    /// </summary>
    [Fact]
    public void The_shape_and_the_instructions_are_the_managers()
    {
        var (tmp, db, clubs) = League(24);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: 11);

        foreach (var club in clubs.Skip(1))
        {
            var style = game.StyleOf(club);
            var dugout = game.ManagerOf(club)!;
            Assert.Equal(style.Formation, dugout.Formation);
            // the instructions are said in full, and they are the style's
            Assert.Contains(InstructionsView.Mentalities[(int)style.Plan.Mentality], dugout.Plan);
            Assert.Contains(InstructionsView.Passings[(int)style.Plan.Passing], dugout.Plan);
            Assert.Equal(style.Plan.Counter, dugout.Plan.Contains("Counter-attacks"));
        }
    }

    /// <summary>
    /// What he goes shopping for follows the shape he plays: a squad that fits 4-4-2 is short of
    /// wingers for a man who wants a front three, and short of a third centre-back for one who
    /// wants a back five.
    /// </summary>
    [Fact]
    public void What_a_club_needs_follows_the_shape_its_manager_plays()
    {
        var (tmp, db, clubs) = League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: 11);
        var squad = game.SquadList(clubs[1]);
        var players = squad.Select(p => new SquadPlayer(p.Id, p.Name, clubs[1],
            Array.IndexOf(Schemas.Positions, p.Position), p.Level, p.Age, 60, [])).ToList();

        var needs = game.Needs(clubs[1], players);
        // he is never short of what he does not play: nothing outside his shape is asked for
        Assert.All(needs.Keys, position => Assert.Contains(position, game.StyleOf(clubs[1]).Wants.Keys));
        // and a position he plays two of, with nobody in it, is two short
        foreach (var (position, wanted) in game.StyleOf(clubs[1]).Wants)
        {
            var have = players.Count(p => p.Position == position);
            var want = position == Positions.GK ? wanted + 1 : wanted * 2;
            Assert.Equal(Math.Max(0, want - have), needs.GetValueOrDefault(position));
        }
    }

    /// <summary>
    /// The eye for a player: of two of the same level, each manager prefers the one who does what
    /// he asks for. These are the styles' own weights, which is what the market ranks by.
    /// </summary>
    [Fact]
    public void Each_manager_prefers_the_player_who_does_what_he_asks()
    {
        PlayerAbilities With(int speed = 50, int lowPass = 50, int defensive = 50, int stamina = 50) =>
            new(50, 50, 50, 50, lowPass, 50, 50, 50, 50, 50, speed, 50, 50, 50, 50, 50, stamina, defensive, 50, 50, 50, 50, 50, 50, 50);

        var quick = With(speed: 95);
        var passer = With(lowPass: 95);
        var stopper = With(defensive: 95);

        var counter = ManagerStyles.All.Single(s => s.Name == "Counter-attack");
        var possession = ManagerStyles.All.Single(s => s.Name == "Possession");
        var block = ManagerStyles.All.Single(s => s.Name == "Low block");

        Assert.True(counter.Fit(70, 26, quick) > counter.Fit(70, 26, passer));
        Assert.True(possession.Fit(70, 26, passer) > possession.Fit(70, 26, quick));
        Assert.True(block.Fit(70, 26, stopper) > block.Fit(70, 26, quick));

        // and age: the youth project wants the 19-year-old, the low block the 32-year-old
        var youth = ManagerStyles.All.Single(s => s.Name == "Youth project");
        Assert.True(youth.Fit(70, 19, null) > youth.Fit(70, 32, null));
        Assert.True(block.Fit(70, 32, null) > block.Fit(70, 19, null));
        // a player nobody knows anything about is judged on his level and his age alone
        Assert.Equal(0, ManagerStyles.All.Single(s => s.Name == "Pragmatist").Fit(70, 27, null), 3);
    }
}
