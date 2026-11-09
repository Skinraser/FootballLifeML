using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

public class ReserveTeamsTests
{
    [Theory]
    [InlineData("Spartak-2 Moscow", "Spartak Moscow")]
    [InlineData("FC Orenburg-2", "FC Orenburg")]
    [InlineData("Rodina-3 Moscow", "Rodina-2 Moscow|Rodina Moscow")]
    [InlineData("FC Sheriff Tiraspol 2", "FC Sheriff Tiraspol")]
    [InlineData("Bayern München II", "Bayern München")]
    [InlineData("FC Barcelona B", "FC Barcelona")]
    [InlineData("Ajax U21", "Ajax")]
    [InlineData("Jong Almere City FC", "Almere City FC")]
    [InlineData("Chayka-M Peschanokopskoye", "Chayka Peschanokopskoye")]
    [InlineData("Real Madrid", "")]
    [InlineData("Club Brugge KV", "")]
    public void Reserve_names_point_to_the_team_above(string name, string expected) =>
        Assert.Equal(expected, string.Join("|", ReserveTeams.ParentNames(name)));

    [Fact]
    public void Names_compare_without_accents_case_or_club_prefixes() =>
        Assert.Equal(ReserveTeams.Key("FC Rostov"), ReserveTeams.Key("Rostov"));

    static readonly ClubTeam Spartak = new(1, "Spartak", null), Spartak2 = new(2, "Spartak-2", 1), Spartak3 = new(3, "Spartak-3", 2);
    static readonly Dictionary<long, long?> Parents = new() { [1] = null, [2] = 1, [3] = 2 };

    [Fact]
    public void A_lower_team_may_not_share_its_upper_teams_level_or_play_above_it()
    {
        Assert.Empty(ReserveTeams.Breaches([(Spartak, 1), (Spartak2, 3), (Spartak3, 4)], Parents));

        var same = ReserveTeams.Breaches([(Spartak, 1), (Spartak2, 1)], Parents);
        Assert.Equal(2, Assert.Single(same).LowerId);
        Assert.Contains("same level as Spartak", same[0].Message);

        // Spartak-3 above Spartak-2, and the chain still counts with Spartak-2 missing from the list
        Assert.Contains("plays above Spartak-2", Assert.Single(ReserveTeams.Breaches([(Spartak2, 3), (Spartak3, 2)], Parents)).Message);
        Assert.Single(ReserveTeams.Breaches([(Spartak, 2), (Spartak3, 2)], Parents));
    }

    [Fact]
    public void Next_season_a_lower_team_is_held_below_every_team_above_it()
    {
        // promotion into the first team's level doesn't happen
        Assert.Equal(new Dictionary<long, int> { [2] = 3 }, ReserveTeams.Settle(new Dictionary<long, int> { [1] = 2, [2] = 2 }, Parents, 5));
        // the first team relegated onto its reserve side's level sends the reserve side down, and the one below it too
        Assert.Equal(new Dictionary<long, int> { [2] = 4, [3] = 5 },
            ReserveTeams.Settle(new Dictionary<long, int> { [1] = 3, [2] = 3, [3] = 4 }, Parents, 5));
        // pushed below the lowest level: out of the pyramid
        Assert.Equal(new Dictionary<long, int> { [2] = 6 }, ReserveTeams.Settle(new Dictionary<long, int> { [1] = 5, [2] = 5 }, Parents, 5));
        Assert.Empty(ReserveTeams.Settle(new Dictionary<long, int> { [1] = 1, [2] = 3, [3] = 4 }, Parents, 5));
    }

    static (TempDir Tmp, WorldDb Db) Imported()
    {
        var tmp = new TempDir();
        var src = tmp.Sub("NewLife");
        NewLifeFixture.Write(src, "Europe",
            [new("1", "FC Spartak Moscow", 225, "Premier"), new("2", "Spartak-2 Moscow", 225, "Premier"), new("3", "Spartak-3 Moscow", 225, "Third"),
             new("4", "Zenit", 225, "Third"), new("5", "Zenit-2", 225, "Third"), new("6", "Zenit", 225, "Third")],
            Enumerable.Range(0, 6).Select(i => new Player($"{100 + i}", $"Player {i}", "2000-01-01", $"{i + 1}")));
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        NewLifeImporter.Import(db, src);
        return (tmp, db);
    }

    [Fact]
    public void Reserve_sides_are_linked_by_name_and_a_shared_league_turns_red()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var (linked, unmatched) = db.LinkReserveTeams();
            // Spartak-3 goes to Spartak-2 first; Zenit-2 has two clubs named Zenit to choose from
            Assert.Equal(["Spartak-2 Moscow → FC Spartak Moscow", "Spartak-3 Moscow → Spartak-2 Moscow"], linked.Order());
            Assert.Equal(["Zenit-2"], unmatched);
            Assert.All(db.EditLog(), e => Assert.Equal("parent_club_id", e.Field));

            var premier = db.Competitions().Single(c => c.SourceName == "Premier");
            Assert.Contains(premier.Problems, p => p.Contains("Spartak-2 Moscow plays at the same level as FC Spartak Moscow"));
            Assert.DoesNotContain(db.Competitions().Single(c => c.SourceName == "Third").Problems, p => p.Contains("same level"));

            // a loop is refused
            var spartak = db.Clubs("FC Spartak Moscow").Single().Id;
            var spartak3 = db.Clubs("Spartak-3").Single().Id;
            Assert.Throws<ArgumentException>(() => db.Update(Schemas.Club, spartak, new Dictionary<string, object?> { ["parent_club_id"] = spartak3 }));

            // in a structure the levels count, even across different leagues
            var s = new CountryStructure
            {
                Country = 225, Name = "Russia",
                Leagues = [new LeagueStructure { Id = "a", Name = "Top", Level = 1, Source = ["Premier"] }, new LeagueStructure { Id = "b", Name = "Third", Level = 1, Source = ["Third"] }],
            };
            var problems = StructureCheck.Problems(s, db.ClubsBySourceLeague(225), db.ClubTeams(225), db.ParentLinks());
            Assert.Contains(problems, p => p.LeagueId == "b" && p.Message.Contains("Spartak-3 Moscow plays at the same level as"));
        }
    }
}
