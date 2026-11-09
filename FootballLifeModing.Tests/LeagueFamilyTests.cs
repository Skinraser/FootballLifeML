using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// Which leagues of a level are one division played side by side, and what that division is
/// called. Read over the real files, because the answer is the files' to give.
/// </summary>
public class LeagueFamilyTests
{
    static CountryStructure Country(string file) =>
        StructureStore.Load(StructureTests.RepoFile("data", "structures", file));

    static string NameOf(string file, string leagueId)
    {
        var country = Country(file);
        var league = country.Leagues.Single(l => l.Id == leagueId);
        return LeagueFamilies.Name(LeagueFamilies.Of(country, league).Select(l => l.Name).ToList());
    }

    [Fact]
    public void A_level_the_file_declares_as_one_division_is_one_division()
    {
        var england = Country("england.json");
        var north = england.Leagues.Single(l => l.Id == "eng-6n");
        Assert.Equal(["eng-6n", "eng-6s"], LeagueFamilies.Of(england, north).Select(l => l.Id).Order());
    }

    [Fact]
    public void A_level_the_file_declares_nothing_about_is_read_from_the_ids()
    {
        // Serie C is one division of three gironi: ita-3a, ita-3b, ita-3c
        var italy = Country("italy.json");
        var a = italy.Leagues.Single(l => l.Id == "ita-3a");
        Assert.Equal(["ita-3a", "ita-3b", "ita-3c"], LeagueFamilies.Of(italy, a).Select(l => l.Id).Order());
    }

    [Fact]
    public void Two_leagues_that_only_share_a_level_are_two_leagues()
    {
        // MLS and the USL Championship are both level 1 in the files and are not one division:
        // their ids are usa-1 and usa-2, with no letter to tell groups of one level apart
        var usa = Country("united-states.json");
        var mls = usa.Leagues.Single(l => l.Id == "usa-1");
        Assert.Equal(["usa-1"], LeagueFamilies.Of(usa, mls).Select(l => l.Id));
        Assert.Equal("Major League Soccer", NameOf("united-states.json", "usa-1"));
    }

    [Theory]
    // the word that only labels the groups goes; the one the league is called by stays
    [InlineData("italy.json", "ita-3a", "Serie C")]
    [InlineData("netherlands.json", "net-4a", "Dutch Derde Divisie")]
    [InlineData("england.json", "eng-6n", "National League")]
    [InlineData("germany.json", "ger-4n", "Regionalliga")]
    [InlineData("sweden.json", "swe-3n", "Ettan")]
    [InlineData("türkiye.json", "tür-3r", "Turkish 2. League")]
    // a dash or a colon left hanging where the groups were named goes too
    [InlineData("france.json", "fra-4a", "National 1")]
    [InlineData("portugal.json", "por-4a", "Portugal Championship")]
    [InlineData("belgium.json", "bel-3a", "Belgian First National Division")]
    [InlineData("ukraine.json", "ukr-3a", "Ukrainian Second League")]
    // "Group I" is a prefix of "Group II", and the division is neither
    [InlineData("indonesia.json", "ind-2a", "Indonesian Championship")]
    [InlineData("nigeria.json", "nig-2", "Nigeria National League")]
    public void A_division_is_called_what_its_groups_share(string file, string league, string expected) =>
        Assert.Equal(expected, NameOf(file, league));

    [Theory]
    // names that share a word by chance, or nothing at all: better to say nothing than to call
    // the division after one of its leagues
    [InlineData("argentina.json", "arg-3a")]
    [InlineData("bosnia-and-herzegovina.json", "bos-2f")]
    [InlineData("new-zealand.json", "nzl-1n")]
    public void A_division_whose_leagues_share_no_name_is_left_unnamed(string file, string league) =>
        Assert.Equal("", NameOf(file, league));

    [Fact]
    public void Every_division_of_every_country_is_named_after_all_of_its_leagues()
    {
        var dir = StructureTests.RepoFile("data", "structures");
        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            var country = StructureStore.Load(file);
            foreach (var league in country.Leagues)
            {
                var family = LeagueFamilies.Of(country, league);
                Assert.Contains(family, l => l.Id == league.Id);
                var name = LeagueFamilies.Name(family.Select(l => l.Name).ToList());
                if (family.Count == 1 || name.Length == 0) continue;
                // the division's name is a part of each of its leagues' names, never one of them
                foreach (var l in family)
                    Assert.StartsWith(name, l.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(family, l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
            }
        }
    }
}
