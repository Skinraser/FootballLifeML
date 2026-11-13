using Dapper;
using FootballLifeModing.Api;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The saved careers: a save is a database of its own, copied from the world when the career
/// begins, so careers do not tread on each other and the world stays a clean template.
/// </summary>
public class SaveStoreTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>A world of one league and four clubs, and nothing of any career in it.</summary>
    static (TempDir Tmp, string World, List<long> Clubs) World()
    {
        var tmp = new TempDir();
        var path = Path.Combine(tmp.Path, "world.fl26db");
        var clubs = new List<long>();
        using (var db = WorldDb.Open(path))
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["code"] = "TST", ["game_id"] = 1L }, tx);
            var league = db.Insert(Schemas.Competition,
                new Dictionary<string, object?> { ["name"] = "Top Flight", ["nation_id"] = nation, ["source_name"] = "Top Flight" }, tx);
            for (var c = 0; c < 4; c++)
            {
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                clubs.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"Player {c}-{i}", ["birth_date"] = "1998-03-01", ["nation_id"] = nation, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 60L;
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            tx.Commit();
        }
        return (tmp, path, clubs);
    }

    static SaveStore StoreIn(TempDir tmp, string world) => new(Path.Combine(tmp.Path, "saves"), world);

    [Fact]
    public void A_new_save_is_the_world_copied_under_a_name()
    {
        var (tmp, world, clubs) = World();
        using var _t = tmp;
        var saves = StoreIn(tmp, world);

        var path = saves.Create("My first go");
        Assert.True(File.Exists(path));
        Assert.EndsWith("My first go.fl26db", path);

        // the career is started in the copy, and the world knows nothing about it
        using (var db = WorldDb.Open(path)) new CareerGame(db).Start("Manager", clubs[0]);
        using (var db = WorldDb.Open(world))
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career"));

        var listed = saves.All().Single();
        Assert.Equal("My first go", listed.Name);
        Assert.Equal("Manager", listed.Manager);
        Assert.Equal("Club 0", listed.Club);
        Assert.NotNull(listed.Date);
        Assert.False(listed.Open);
    }

    [Fact]
    public void Two_careers_run_side_by_side_without_touching_each_other()
    {
        var (tmp, world, clubs) = World();
        using var _t = tmp;
        var saves = StoreIn(tmp, world);

        var first = saves.Create("First");
        using (var db = WorldDb.Open(first)) new CareerGame(db).Start("Ada", clubs[0]);
        var second = saves.Create("Second");
        using (var db = WorldDb.Open(second)) new CareerGame(db).Start("Grace", clubs[1]);

        var all = saves.All();
        Assert.Equal(2, all.Count);
        Assert.Equal(["Ada", "Grace"], all.Select(s => s.Manager).Order());
        Assert.Equal(["Club 0", "Club 1"], all.Select(s => s.Club).Order());

        // ending one leaves the other exactly as it was
        using (var db = WorldDb.Open(first)) new CareerGame(db).End();
        var after = saves.All();
        Assert.Null(after.Single(s => s.Name == "First").Manager);
        Assert.Equal("Grace", after.Single(s => s.Name == "Second").Manager);
    }

    [Fact]
    public void A_save_can_be_renamed_and_deleted()
    {
        var (tmp, world, clubs) = World();
        using var _t = tmp;
        var saves = StoreIn(tmp, world);
        using (var db = WorldDb.Open(saves.Create("Old name"))) new CareerGame(db).Start("Manager", clubs[0]);

        saves.Rename("Old name.fl26db", "New name");
        Assert.Equal("New name", saves.All().Single().Name);
        // the career inside is untouched by the rename
        Assert.Equal("Manager", saves.All().Single().Manager);

        saves.Delete("New name.fl26db");
        Assert.Empty(saves.All());
    }

    [Fact]
    public async Task The_save_being_played_can_be_renamed_without_losing_what_is_in_it()
    {
        var (tmp, world, clubs) = World();
        using var _t = tmp;
        var saves = StoreIn(tmp, world);
        var path = saves.Create("Playing");
        using var open = new FootballLifeModing.Api.World(path, Path.Combine(tmp.Path, "structures"), Path.Combine(tmp.Path, "snapshots"));
        // a career written into the open save and not yet folded back out of its log
        await open.Run(db => new CareerGame(db).Start("Manager", clubs[0]));

        var to = await open.RenameOpen(() => saves.Rename("Playing.fl26db", "Renamed"));

        Assert.Equal(to, open.Db.Path);
        Assert.False(File.Exists(path + "-wal"), "the log must not be left behind under the old name");
        Assert.Equal("Manager", await open.Run(db => new CareerGame(db).Info().Manager));
        open.Db.Dispose();
        Assert.Equal("Manager", saves.All().Single().Manager);
    }

    [Fact]
    public void A_name_that_cannot_be_a_file_is_refused_or_cleaned_up()
    {
        var (tmp, world, _) = World();
        using var _t = tmp;
        var saves = StoreIn(tmp, world);

        Assert.Equal("Sheriff 2026", SaveStore.Slug("Sheriff/2026"));
        Assert.Equal("", SaveStore.Slug("  ../.. "));
        Assert.Throws<ArgumentException>(() => saves.Create("   "));
        saves.Create("Taken");
        Assert.Throws<ArgumentException>(() => saves.Create("Taken"));
    }

    /// <summary>
    /// A career begun before saves existed lives in the world file itself. The first time a
    /// career app opens such a database it is moved into a save of its own, and the world is left
    /// as the template it should be.
    /// </summary>
    [Fact]
    public void A_career_kept_in_the_world_is_moved_into_a_save_of_its_own()
    {
        var (tmp, world, clubs) = World();
        using var _t = tmp;
        using (var db = WorldDb.Open(world))
        {
            var game = new CareerGame(db);
            game.Start("Old hand", clubs[2]);
            game.Continue();
        }
        var saves = StoreIn(tmp, world);

        var moved = saves.MoveCareerOutOfTheWorld();
        Assert.NotNull(moved);
        var listed = saves.All().Single();
        Assert.Equal("Club 2", listed.Name);
        Assert.Equal("Old hand", listed.Manager);
        Assert.Equal("Club 2", listed.Club);

        // the world gave the career up, and the fixtures went with it
        using (var db = WorldDb.Open(world))
        {
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career"));
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture"));
            // but the world itself is all still there
            Assert.Equal(4, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM club WHERE kind = 0"));
            Assert.Equal(80, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player"));
        }
        using (var db = WorldDb.Open(moved!))
            Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture") > 0);

        // and it only happens once
        Assert.Null(saves.MoveCareerOutOfTheWorld());
    }
}
