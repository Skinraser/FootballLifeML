using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// The structure files are parsed once and kept (StructureCache), because the API builds a new
/// game for every request and used to read all hundred and thirty of them on each one — which is
/// what made every screen take seconds. Keeping them is only safe while an edit still shows up,
/// so that is what these check.
/// </summary>
public class StructureCacheTests
{
    static CountryStructure Country(string name, int id, string league) => new()
    {
        Country = id, Name = name,
        Leagues = [new LeagueStructure { Id = league, Name = league, Source = [league], Level = 1, Clubs = 8, Rounds = 2 }],
    };

    [Fact]
    public void A_folder_read_twice_is_parsed_once()
    {
        using var tmp = new TempDir();
        var dir = tmp.Sub("structures");
        StructureStore.Save(Path.Combine(dir, "testland.json"), Country("Testland", 1, "t-0"));
        var store = new StructureStore(dir);

        var first = store.LoadAllShared();
        var again = new StructureStore(dir).LoadAllShared();
        // the same objects, not merely equal ones: a second store of the same folder is the same
        // folder, and parsing is what we are trying not to do twice
        Assert.Same(first[0].Structure, again[0].Structure);
    }

    [Fact]
    public void An_edited_file_is_read_again()
    {
        using var tmp = new TempDir();
        var dir = tmp.Sub("structures");
        var path = Path.Combine(dir, "testland.json");
        StructureStore.Save(path, Country("Testland", 1, "t-0"));
        var store = new StructureStore(dir);
        Assert.Equal("t-0", store.LoadAllShared().Single().Structure.Leagues[0].Id);

        // a write that lands in the same tick would leave the stamp unchanged, so the file is
        // given a later timestamp — which is what an edit from another process looks like anyway
        StructureStore.Save(path, Country("Testland", 1, "t-9"));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(1));
        Assert.Equal("t-9", store.LoadAllShared().Single().Structure.Leagues[0].Id);

        // and a file added to the folder is seen too
        StructureStore.Save(Path.Combine(dir, "otherland.json"), Country("Otherland", 2, "o-0"));
        Assert.Equal(2, store.LoadAllShared().Count);
    }

    /// <summary>The editor's own path is uncached: it loads a structure, changes it, and saves it.</summary>
    [Fact]
    public void The_uncached_read_gives_a_copy_of_its_own()
    {
        using var tmp = new TempDir();
        var dir = tmp.Sub("structures");
        StructureStore.Save(Path.Combine(dir, "testland.json"), Country("Testland", 1, "t-0"));
        var store = new StructureStore(dir);

        var shared = store.LoadAllShared().Single().Structure;
        var mine = store.LoadAll().Single().Structure;
        Assert.NotSame(shared, mine);
        mine.Leagues[0].Clubs = 20;
        Assert.Equal(8, shared.Leagues[0].Clubs);
    }
}
