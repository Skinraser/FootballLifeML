using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>The world's updates reaching a career already under way (CareerGame.WorldSync).</summary>
public class WorldSyncTests
{
    const int Season = 2026;

    /// <summary>
    /// A world whose every row knows where it came from, as the real one's do, and a save cut from
    /// it with a career begun in it.
    /// </summary>
    static (TempDir Tmp, WorldDb World, WorldDb Save, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, world, structures, clubs) = ContinentalTests.Continent(Season);
        foreach (var table in new[] { "competition", "club", "player" })
            world.Connection.Execute($"INSERT INTO source_link (entity, entity_id, source, source_id) SELECT '{table}', id, 'test', id FROM {table}");
        var path = Path.Combine(tmp.Path, "save.fl26db");
        world.Connection.Execute("VACUUM INTO @path", new { path });
        var save = WorldDb.Open(path);
        var game = new CareerGame(save, structures).FromWorld(world.Path);
        game.Start("Manager", clubs[0], seed: 3);
        return (tmp, world, save, game, clubs);
    }

    static long Add(WorldDb db, EntitySchema schema, Dictionary<string, object?> values, string? link)
    {
        using var tx = db.Connection.BeginTransaction();
        var id = db.Insert(schema, values, tx);
        if (link != null)
            db.Connection.Execute("INSERT INTO source_link (entity, entity_id, source, source_id) VALUES (@entity, @id, 'test', @link)",
                new { entity = schema.Table, id, link }, tx);
        tx.Commit();
        return id;
    }

    static Dictionary<string, object?> Man(string name, long nation, long? club) => new()
    {
        ["name"] = name, ["birth_date"] = "2000-03-01", ["nation_id"] = nation, ["club_id"] = club,
        ["registered_position"] = 12L, ["height"] = 180L, ["weight"] = 75L,
    };

    [Fact]
    public void A_season_end_brings_in_what_the_world_has_gained_and_leaves_the_careers_own_alone()
    {
        var (tmp, world, save, game, clubs) = Career();
        using var _t = tmp;
        using var _w = world;
        using var _s = save;

        // the world gains a country with a league of two clubs, a real player at a club the
        // career already has, and a new name for one of its clubs
        var nation = Add(world, Schemas.Nation, new() { ["name"] = "Country TSE", ["game_id"] = 99L, ["code"] = "TSE" }, null);
        var league = Add(world, Schemas.Competition, new() { ["name"] = "TSE League", ["nation_id"] = nation, ["source_name"] = "TSE League" }, "new-league");
        var first = Add(world, Schemas.Club, new() { ["name"] = "TSE Club 0", ["nation_id"] = nation, ["competition_id"] = league }, "new-club-0");
        var reserve = Add(world, Schemas.Club, new() { ["name"] = "TSE Club 0 B", ["nation_id"] = nation, ["competition_id"] = league, ["parent_club_id"] = first }, "new-club-1");
        Add(world, Schemas.Player, Man("New Striker", nation, first), "new-player-0");
        Add(world, Schemas.Player, Man("Unknown Keeper", nation, reserve), null);
        var home = world.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @club", new { club = clubs[1] });
        Add(world, Schemas.Player, Man("Real Signing", home, clubs[1]), "new-player-1");
        world.Connection.Execute("UPDATE club SET name = 'TSA Club One', city = 'Townsville' WHERE id = @club", new { club = clubs[1] });
        // and a man the career already has is a year older and at another club in the world
        var known = save.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @club LIMIT 1", new { club = clubs[2] });
        var before = save.Connection.QuerySingle<(long? Club, string Birth)>("SELECT club_id, birth_date FROM player WHERE id = @known", new { known });
        world.Connection.Execute("UPDATE player SET club_id = @club, birth_date = '1980-01-01' WHERE id = @known", new { club = clubs[3], known });

        // the turn of the year brings the country the career has never had, with its league, clubs
        // and men — and nothing of a country it has, which waits for that country's own season end
        var year = game.SyncWithWorld(new DateOnly(Season + 1, 7, 1), country: null)!;
        Assert.Equal((1, 1, 2, 2, 0), (year.Nations, year.Leagues, year.Clubs, year.Players, year.ClubsRenamed));
        var s = save.Connection;
        Assert.Equal(1, s.ExecuteScalar<long>("SELECT count(*) FROM nation WHERE game_id = 99"));
        var newFirst = s.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'TSE Club 0'");
        Assert.Equal(newFirst, s.ExecuteScalar<long>("SELECT parent_club_id FROM club WHERE name = 'TSE Club 0 B'"));
        Assert.Equal("TSE League", s.ExecuteScalar<string>("SELECT co.name FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @newFirst", new { newFirst }));
        // the men of a new club come with it, linked to a source or not
        Assert.Equal(newFirst, s.ExecuteScalar<long>("SELECT club_id FROM player WHERE name = 'New Striker'"));
        Assert.Equal(1, s.ExecuteScalar<long>("SELECT count(*) FROM player WHERE name = 'Unknown Keeper'"));
        Assert.Equal(0, s.ExecuteScalar<long>("SELECT count(*) FROM player WHERE name = 'Real Signing'"));

        // the first country settles its season: its new man joins his club, its club takes its new name
        var settled = game.SyncWithWorld(new DateOnly(Season + 1, 5, 30), country: 1)!;
        Assert.Equal((0, 0, 0, 1, 1), (settled.Nations, settled.Leagues, settled.Clubs, settled.Players, settled.ClubsRenamed));
        Assert.Equal(clubs[1], s.ExecuteScalar<long>("SELECT club_id FROM player WHERE name = 'Real Signing'"));
        Assert.Equal(("TSA Club One", "Townsville"), s.QuerySingle<(string, string)>("SELECT name, city FROM club WHERE id = @club", new { club = clubs[1] }));
        // a man the career has is the career's: his club and his age stay as it has them
        Assert.Equal(before, s.QuerySingle<(long? Club, string Birth)>("SELECT club_id, birth_date FROM player WHERE id = @known", new { known }));
        // and each new row is known by its source from now on
        Assert.Equal(1, s.ExecuteScalar<long>("SELECT count(*) FROM source_link WHERE source_id = 'new-player-0'"));

        // so nothing comes twice
        var again = game.SyncWithWorld(new DateOnly(Season + 2, 7, 1), country: null)!;
        var againHere = game.SyncWithWorld(new DateOnly(Season + 2, 5, 30), country: 1)!;
        Assert.Equal((0, 0, 0, 0), (again.Nations + againHere.Nations, again.Leagues + againHere.Leagues,
                                    again.Clubs + againHere.Clubs, again.Players + againHere.Players));
    }

    [Fact]
    public void A_new_club_waits_while_its_league_is_full()
    {
        var (tmp, world, save, game, clubs) = Career();
        using var _t = tmp;
        using var _w = world;
        using var _s = save;
        // the first country's league is four clubs, as its structure says, and the world adds a fifth
        var (nation, league) = world.Connection.QuerySingle<(long, long)>("SELECT nation_id, competition_id FROM club WHERE id = @club", new { club = clubs[0] });
        Add(world, Schemas.Club, new() { ["name"] = "TSA Club 4", ["nation_id"] = nation, ["competition_id"] = league }, "fifth");

        var result = game.SyncWithWorld(new DateOnly(Season + 1, 5, 30), country: 1)!;

        Assert.Equal((0, 1), (result.Clubs, result.LeftOut));
        Assert.Equal(0, save.Connection.ExecuteScalar<long>("SELECT count(*) FROM club WHERE name = 'TSA Club 4'"));
    }

    [Fact]
    public void A_career_without_its_world_or_in_the_world_itself_takes_nothing()
    {
        var (tmp, world, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _w = world;
        var game = new CareerGame(world, structures).FromWorld(world.Path);
        game.Start("Manager", clubs[0], seed: 3);
        Assert.Null(game.SyncWithWorld(new DateOnly(Season + 1, 6, 30), country: null));
        Assert.Null(new CareerGame(world, structures).SyncWithWorld(new DateOnly(Season + 1, 6, 30), country: null));
    }
}
