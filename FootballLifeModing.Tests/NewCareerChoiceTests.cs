using Dapper;
using FootballLifeModing.Api;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Choosing a country, a league and a club for a new career. A career is the world copied
/// (SaveStore.Create), so the chooser has to read the world and not whichever database happens
/// to be open: a save is a world as it was when that career began, and what you pick from must be
/// what you get.
/// </summary>
public class NewCareerChoiceTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>A world of one playable league: eight clubs with a squad each (LeagueCheck).</summary>
    static (TempDir Tmp, string Path) World()
    {
        var tmp = new TempDir();
        var path = System.IO.Path.Combine(tmp.Path, "world.fl26db");
        using (var db = WorldDb.Open(path)) AddLeague(db, "Top Flight");
        return (tmp, path);
    }

    static void AddLeague(WorldDb db, string name)
    {
        using var tx = db.Connection.BeginTransaction();
        var nation = db.Connection.ExecuteScalar<long?>("SELECT id FROM nation WHERE name = 'Testland'", transaction: tx)
                     ?? db.Insert(Schemas.Nation,
                         new Dictionary<string, object?> { ["name"] = "Testland", ["code"] = "TST", ["game_id"] = 1L }, tx);
        var league = db.Insert(Schemas.Competition,
            new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
        for (var c = 0; c < 8; c++)
        {
            var club = db.Insert(Schemas.Club,
                new Dictionary<string, object?> { ["name"] = $"{name} Club {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
            for (var i = 0; i < SquadPositions.Length; i++)
            {
                var values = new Dictionary<string, object?>
                {
                    ["name"] = $"Player {name[0]}{c}-{i}", ["birth_date"] = "1998-03-01", ["nation_id"] = nation, ["club_id"] = club,
                    ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                };
                foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 60L;
                db.Insert(Schemas.Player, values, tx);
            }
        }
        tx.Commit();
    }

    static Api.World Open(TempDir tmp, string db) =>
        new(db, tmp.Sub("structures"), tmp.Sub("snapshots"));

    [Fact]
    public async Task The_chooser_reads_the_world_while_a_save_is_the_open_database()
    {
        var (tmp, worldPath) = World();
        using var _t = tmp;
        var saves = new SaveStore(System.IO.Path.Combine(tmp.Path, "saves"), worldPath);

        // a career begun before the world gained its second division
        var save = saves.Create("An older career");
        using (var db = WorldDb.Open(worldPath)) AddLeague(db, "Second Flight");

        using var world = Open(tmp, save);
        var fromSave = await world.Run(db => new CareerGame(db).Leagues());
        var fromWorld = await world.RunOn(worldPath, db => new CareerGame(db).Leagues());

        // the save is the world as it was: one league. The world has two, and that is what a new
        // career would actually be started in.
        Assert.Equal(["Top Flight"], fromSave.Select(l => l.Name));
        Assert.Equal(["Second Flight", "Top Flight"], fromWorld.Select(l => l.Name).Order());
        // and its clubs come from the world too, so a club of a league the save never had can be picked
        var second = fromWorld.Single(l => l.Name == "Second Flight");
        var clubs = await world.RunOn(worldPath, db => new CareerGame(db).Clubs(second.Id));
        Assert.Equal(8, clubs.Count);
        Assert.All(clubs, c => Assert.StartsWith("Second Flight Club", c.Name));
    }

    [Fact]
    public async Task Reading_the_world_leaves_it_exactly_as_it_was()
    {
        var (tmp, worldPath) = World();
        using var _t = tmp;
        var saves = new SaveStore(System.IO.Path.Combine(tmp.Path, "saves"), worldPath);
        var save = saves.Create("A career");
        using (var db = WorldDb.Open(save)) new CareerGame(db).Start("Manager", ClubIn(save));

        using var world = Open(tmp, save);
        await world.RunOn(worldPath, db => new CareerGame(db).PlayableNations());

        // the world is a template the database app owns: showing it must not start a career in it,
        // nor migrate it, nor write anything at all
        using var template = WorldDb.OpenToRead(worldPath);
        Assert.Equal(0, template.Connection.ExecuteScalar<long>("SELECT count(*) FROM career"));
        Assert.Equal(0, template.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_club"));
    }

    [Fact]
    public async Task With_no_world_to_read_it_says_so_rather_than_reading_the_open_save()
    {
        var (tmp, worldPath) = World();
        using var _t = tmp;
        using var world = Open(tmp, worldPath);
        var missing = System.IO.Path.Combine(tmp.Path, "nothing-here.fl26db");

        // the open database is a save, seasons on from the world: answering from it is how a new
        // career's club lists once showed promotions and relegations that had not happened yet
        await Assert.ThrowsAsync<InvalidOperationException>(() => world.RunOn(missing, db => new CareerGame(db).Leagues()));
    }

    [Fact]
    public async Task A_world_older_than_the_code_is_read_through_an_upgraded_copy_and_left_as_it_was()
    {
        var (tmp, worldPath) = World();
        using var _t = tmp;
        var saves = new SaveStore(System.IO.Path.Combine(tmp.Path, "saves"), worldPath);
        var save = saves.Create("A career");
        using (var db = WorldDb.Open(save)) new CareerGame(db).Start("Manager", ClubIn(save));
        // the world as the database app last left it: a schema the code has since moved past
        using (var old = WorldDb.Open(worldPath))
            old.Connection.Execute("UPDATE meta SET value = '25' WHERE key = 'schema_version'");

        using var world = Open(tmp, save);
        var leagues = await world.RunOn(worldPath, db => new CareerGame(db).Leagues());
        var clubs = await world.RunOn(worldPath, db => new CareerGame(db).Clubs(leagues[0].Id));

        Assert.NotEmpty(clubs);
        // read, not written: the database app owns the world and upgrades it itself
        using var template = WorldDb.OpenToRead(worldPath);
        Assert.Equal("25", template.GetMeta("schema_version"));
    }

    [Fact]
    public void The_chooser_promises_word_for_word_what_the_board_then_asks()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @id", new { id = clubs[3] });
        var game = new CareerGame(db);
        var promised = game.Clubs(competition).Single(c => c.Id == clubs[3]).Expectation;
        game.Start("Manager", clubs[3], season: 2026, seed: 7);
        var asked = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League).Text;
        Assert.Equal(promised, asked);
    }

    static long ClubIn(string save)
    {
        using var db = WorldDb.OpenToRead(save);
        return db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
    }
}
