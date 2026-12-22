using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.GameLink;

namespace FootballLifeModing.Tests;

public class KitTests
{
    static readonly KitFolder[] Library =
    [
        new("Ukrainian Premier League", "Chornomorets Odesa"), new("Ukrainian Premier League", "Veres Rivne"),
        new("Polish Ekstraklasa", "Lech Poznan"), new("Danish Superliga", "Herfølge Boldklub Køge"),
        new("Ukrainian Premier League", "Dynamo Kyiv"), new("Second Division", "Dynamo Kyiv"),
    ];

    [Theory]
    [InlineData("Chornomorets Odesa", "Ukrainian Premier League", "Ukraine", "Ukrainian Premier League|Chornomorets Odesa")]
    [InlineData("NC Veres Rivne", "Ukrainian Premier League", "Ukraine", "Ukrainian Premier League|Veres Rivne")]     // the library leaves the prefix off
    [InlineData("KKS Lech Poznań", "Ekstraklasa", "Poland", "Polish Ekstraklasa|Lech Poznan")]                          // accents; the folder is the start of the name
    [InlineData("Herfolge Boldklub Koge", "Superliga", "Denmark", "Danish Superliga|Herfølge Boldklub Køge")]
    [InlineData("Nobody United", "Ukrainian Premier League", "Ukraine", null)]
    public void A_club_gets_the_folder_named_like_it(string club, string league, string nation, string? expected) =>
        Assert.Equal(expected?.Replace('|', '\\'), KitLibrary.Choose(club, league, nation, Library, out _)?.Ref);

    [Fact]
    public void Two_folders_of_one_name_are_told_apart_by_the_league_or_left_unchosen()
    {
        Assert.Equal(new KitFolder("Ukrainian Premier League", "Dynamo Kyiv").Ref, KitLibrary.Choose("Dynamo Kyiv", "Premier League", "Ukraine", Library, out var tie)?.Ref);
        Assert.False(tie);
        Assert.Null(KitLibrary.Choose("Dynamo Kyiv", null, "Georgia", Library, out tie));
        Assert.True(tie);
    }

    [Fact]
    public void Assign_fills_empty_kits_keeps_chosen_ones_and_logs_the_change()
    {
        using var tmp = new TempDir();
        var lib = tmp.Sub("lib");
        foreach (var f in Library.Where(f => f.League != "Second Division"))
        {
            var dir = Path.Combine(lib, f.League, f.Club, "p1");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "config.txt"), "x");
        }
        string Ref(string league, string club) => new KitFolder(league, club).Ref;
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        long chornomorets, veres, nobody;
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Ukraine", ["game_id"] = 1L, ["code"] = "UKR" }, tx);
            var league = db.Insert(Schemas.Competition, new Dictionary<string, object?> { ["name"] = "Premier League", ["nation_id"] = nation, ["source_name"] = "Premier League" }, tx);
            long Club(string name, string? kit = null) => db.Insert(Schemas.Club,
                new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["competition_id"] = league, ["kit_folder"] = kit }, tx);
            chornomorets = Club("Chornomorets Odesa");
            veres = Club("Veres Rivne", Ref("Ukrainian Premier League", "Dynamo Kyiv"));   // chosen by hand, and in the library
            nobody = Club("Nobody United");
            tx.Commit();
        }

        var report = KitLibrary.Assign(db, lib);
        Assert.Equal((5, 3, 1, 1, 1), (report.Folders, report.Clubs, report.Assigned, report.Kept, report.Unmatched));
        Assert.Equal(Ref("Ukrainian Premier League", "Chornomorets Odesa"), db.Row(Schemas.Club, chornomorets)["kit_folder"]);
        Assert.Equal(Ref("Ukrainian Premier League", "Dynamo Kyiv"), db.Row(Schemas.Club, veres)["kit_folder"]);
        Assert.Null(db.Row(Schemas.Club, nobody)["kit_folder"]);

        // a second run changes nothing; overwrite takes the hand-chosen one back to the name match
        Assert.Equal(0, KitLibrary.Assign(db, lib).Assigned);
        Assert.Equal(1, KitLibrary.Assign(db, lib, overwrite: true).Assigned);
        Assert.Equal(Ref("Ukrainian Premier League", "Veres Rivne"), db.Row(Schemas.Club, veres)["kit_folder"]);
    }

    [Fact]
    public void Extract_copies_complete_kit_folders_whole_and_a_second_run_copies_nothing()
    {
        using var tmp = new TempDir();
        var lib = tmp.Sub("lib");
        var copy = Path.Combine(tmp.Path, "world", KitLibrary.PackName);
        foreach (var kit in new[] { "g1", "p1", "p2", "p3" })
        {
            var dir = Path.Combine(lib, "Ukrainian Premier League", "Chornomorets Odesa", kit);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "config.txt"), "x");
            File.WriteAllBytes(Path.Combine(dir, "shirt.ftex"), [1, 2, 3]);
        }
        // a folder with no home kit is not a kit and is left behind
        Directory.CreateDirectory(Path.Combine(lib, "Ukrainian Premier League", "Half Done", "g1"));
        File.WriteAllText(Path.Combine(lib, "Ukrainian Premier League", "Half Done", "g1", "config.txt"), "x");

        var first = KitLibrary.Extract(lib, copy);
        Assert.Equal((1, 8, 0, 4 * (1 + 3L)), (first.Folders, first.FilesCopied, first.FilesUnchanged, first.BytesCopied));
        Assert.True(File.Exists(Path.Combine(copy, "Ukrainian Premier League", "Chornomorets Odesa", "p3", "shirt.ftex")));
        Assert.False(Directory.Exists(Path.Combine(copy, "Ukrainian Premier League", "Half Done")));
        // the copy reads like the library itself
        Assert.Equal(["Ukrainian Premier League\\Chornomorets Odesa"], KitLibrary.Scan(copy).Select(k => k.Ref));
        Assert.Equal(copy, KitLibrary.Find(copy));

        var second = KitLibrary.Extract(lib, copy);
        Assert.Equal((0, 8), (second.FilesCopied, second.FilesUnchanged));

        // a changed file is copied again, and a folder is never copied onto itself
        File.WriteAllBytes(Path.Combine(lib, "Ukrainian Premier League", "Chornomorets Odesa", "p1", "shirt.ftex"), [1, 2, 3, 4]);
        Assert.Equal(1, KitLibrary.Extract(lib, copy).FilesCopied);
        Assert.Throws<InvalidOperationException>(() => KitLibrary.Extract(lib, lib));
    }
}
