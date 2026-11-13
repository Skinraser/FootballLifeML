using FootballLifeModing.Api;

namespace FootballLifeModing.Tests;

/// <summary>
/// Crests put on by hand (docs/data-model.md). The fetcher finds most of them, but a few thousand
/// clubs have no logo anywhere in the world — a third-tier side nobody has photographed, a
/// reserve team — and for those the picture has to come from the person playing.
/// </summary>
public class BadgeUploadTests
{
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01, 0x02];

    static (TempDir Tmp, BadgeStore Store) Store()
    {
        var tmp = new TempDir();
        // its own folder, never the checkout's data/badges: a test must not leave crests for
        // made-up clubs lying in the repository
        return (tmp, new BadgeStore(tmp.Sub("badges")));
    }

    [Fact]
    public void A_crest_put_on_by_hand_is_filed_under_the_club_it_belongs_to()
    {
        var (tmp, store) = Store();
        using (tmp)
        {
            store.Save(new BadgeEntry("clubs", 145, "Abia Comets", null, "comets.png", "by hand", null, "2026-11-13"), Png);
            // the picture is read back by the club's own id, which is all the screens ever ask for
            Assert.True(store.Has("clubs", 145));
            Assert.Equal(Png, File.ReadAllBytes(store.FileOf("clubs", 145)));
            // and the index remembers where it came from, so a later run can tell it apart from a
            // downloaded one and leave it alone
            var entry = store.Index[BadgeStore.Key("clubs", 145)];
            Assert.Equal("by hand", entry.Provider);
            Assert.Equal("Abia Comets", entry.Name);
        }
    }

    [Fact]
    public void A_crest_somebody_put_on_is_not_fetched_over_or_pruned_away()
    {
        var (tmp, store) = Store();
        using (tmp)
        {
            store.Save(new BadgeEntry("clubs", 145, "Abia Comets", null, "comets.png", "by hand", null, "2026-11-13"), Png);
            // the fetcher asks this before it downloads anything, and must leave a hand-made one alone
            Assert.True(store.HasFor("clubs", 145, "Abia Comets"));
            // a re-import that leaves the club where it was keeps its crest
            Assert.Equal(0, store.Prune((_, _) => "Abia Comets"));
            Assert.True(store.Has("clubs", 145));
            // but an id that has come to mean another club loses it, which is the whole point of
            // filing it under the name: the wrong crest is worse than none
            Assert.Equal(1, store.Prune((_, _) => "Somebody Else"));
            Assert.False(store.Has("clubs", 145));
        }
    }

    [Fact]
    public void Taking_a_crest_off_leaves_nothing_behind()
    {
        var (tmp, store) = Store();
        using (tmp)
        {
            store.Save(new BadgeEntry("clubs", 145, "Abia Comets", null, "comets.png", "by hand", null, "2026-11-13"), Png);
            Assert.True(store.Forget("clubs", 145));
            // file and index entry both, so the club falls back to its initials and the next run
            // is free to go looking for it again
            Assert.False(store.Has("clubs", 145));
            Assert.False(store.Index.ContainsKey(BadgeStore.Key("clubs", 145)));
            // asking twice is not an error worth shouting about; it simply says there was nothing there
            Assert.False(store.Forget("clubs", 145));
        }
    }

    [Fact]
    public void Only_a_png_is_kept()
    {
        // the store is PNGs by name and the browser is told so when it reads one back, so a JPEG
        // saved under a .png would be a lie that works until something else opens it
        Assert.True(BadgeEndpoints.IsPng(Png));
        Assert.False(BadgeEndpoints.IsPng([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0]));   // JPEG
        Assert.False(BadgeEndpoints.IsPng("<svg xmlns=\"http://www.w3.org/2000/svg\">"u8));
        Assert.False(BadgeEndpoints.IsPng([]));
        // the header alone is not a picture either
        Assert.False(BadgeEndpoints.IsPng(Png.AsSpan(0, 8)));
    }
}
