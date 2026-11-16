using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A level played side by side by one league per region: Belgium's third, a Flemish league and a
/// Francophone one, England's sixth, North and South. Which of them a club joins is decided by
/// where it is from and not by where there is room, and the leagues are kept the size their file
/// says by how many each of them sends up.
/// </summary>
public class RegionalLevelTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>
    /// A top flight of six and a level below it split into North and South, four clubs each. The
    /// top flight's bottom two go down to "test-2", which is the level and neither of its leagues.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Top) World(bool regions, int places = 1, int down = 2,
                                                                              string? bottomWing = null)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var top = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            // the top flight's clubs are named for the region each of them is from, worst first,
            // so the two that go down are both northern and the room rule would have to split them
            // worst first, so which of them go down is known: two of them with the bottom two,
            // three northern and one southern when the bottom four go
            string[] topNames = bottomWing != null
                // the whole of the drop zone from one region, to see the limit refuse the last of them
                ? [$"{bottomWing} A", $"{bottomWing} B", $"{bottomWing} C", $"{bottomWing} D",
                   $"{Other(bottomWing)} A", $"{Other(bottomWing)} B"]
                : down == 2
                    ? ["North A", "North B", "South A", "South B", "North C", "North D"]
                    : ["North A", "North B", "North C", "South A", "South B", "North D"];
            foreach (var (league, names) in new (string League, string[] Names)[]
                     {
                         ("Top Flight", topNames),
                         ("North", ["North 1", "North 2", "North 3", "North 4"]),
                         ("South", ["South 1", "South 2", "South 3", "South 4"]),
                     })
            {
                var competition = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = league, ["nation_id"] = nation, ["source_name"] = league }, tx);
                foreach (var (name, c) in names.Select((n, i) => (n, i)))
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["competition_id"] = competition }, tx);
                    if (league == "Top Flight") top.Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{name}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities)
                            values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (league == "Top Flight" ? 56 : 44) + c * 6 + i % 3);
                        db.Insert(Schemas.Player, values, tx);
                    }
                }
            }
            tx.Commit();
        }

        LeagueStructure Half(string id, string name, string region) => new()
        {
            Id = id, Name = name, Source = [name], Level = 2, Clubs = 4, Rounds = 2, Bottom = true,
            Region = regions ? region : null,
            Promotion = [new Movement { To = "test-1", Places = [1, places] }],
            Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
        };

        var structures = tmp.Sub("structures");
        StructureStore.Save(Path.Combine(structures, "testland.json"), new CountryStructure
        {
            Country = 1, Name = "Testland",
            Season = new SeasonDates { Starts = $"{Season}-07-01", Ends = $"{Season + 1}-06-30" },
            Regions = regions
                ?
                [
                    new ClubRegion { Id = "north", Name = "North", Clubs = ["North A", "North B", "North C", "North D", "North 1", "North 2", "North 3", "North 4"] },
                    new ClubRegion { Id = "south", Name = "South", Clubs = ["South A", "South B", "South C", "South D", "South 1", "South 2", "South 3", "South 4"] },
                ]
                : [],
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 6, Rounds = 2,
                    Relegation = [new Movement { To = "test-2", Places = [7 - down, 6] }],
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                },
                Half("test-2a", "North", "north"),
                Half("test-2b", "South", "south"),
            ],
        });
        return (tmp, db, structures, top);
    }

    static string Other(string wing) => wing == "North" ? "South" : "North";

    static List<CareerGame.DivisionMove> PlayASeason(bool regions, out WorldDb db, out TempDir tmp,
                                                     int places = 1, int down = 2, string? bottomWing = null)
    {
        (tmp, db, var structures, var top) = World(regions, places, down, bottomWing);
        var game = new CareerGame(db, structures);
        // a fixed seed, so which clubs finish bottom is the same every run
        game.Start("Manager", top[0], seed: 7);
        SplitSeasonTests.PlayOut(game, top[0]);
        return game.Moves(Season, 1).ToList();
    }

    [Fact]
    public void A_club_goes_down_into_its_own_regions_league_however_much_room_the_other_has()
    {
        var moves = PlayASeason(regions: true, out var db, out var tmp);
        using var _t = tmp;
        using var _d = db;

        var down = moves.Where(m => !m.Up).ToList();
        Assert.Equal(2, down.Count);
        // each of them goes to the league of its own region, whatever room the other one had
        Assert.All(down, m => Assert.Equal(m.Club.StartsWith("North") ? "North" : "South", m.To));
        // and with this seed both of them are northern, so the South takes nobody
        Assert.All(down, m => Assert.Equal("North", m.To));
    }

    [Fact]
    public void Without_regions_the_same_two_clubs_are_split_between_the_leagues()
    {
        var moves = PlayASeason(regions: false, out var db, out var tmp);
        using var _t = tmp;
        using var _d = db;

        // the room rule knows nothing about where a club is from: the two that go down are shared
        // out one each, which is what naming the regions is there to stop
        var down = moves.Where(m => !m.Up).ToList();
        Assert.Equal(2, down.Count);
        Assert.Equal(["North", "South"], down.Select(m => m.To).Order());
    }

    [Fact]
    public void A_league_with_two_places_sends_three_up_and_the_other_sends_one()
    {
        // four go down, three of them northern, which leaves the North a club over the size its
        // file gives it and the South a club short — within the two clubs a league of a split
        // level may stray, so nobody is sent down in another's place. The places move instead:
        // the North gives up three and the South one, and neither loses its champion's place.
        var moves = PlayASeason(regions: true, out var db, out var tmp, places: 2, down: 4);
        using var _t = tmp;
        using var _d = db;

        var down = moves.Where(m => !m.Up).ToList();
        Assert.Equal(3, down.Count(m => m.To == "North"));
        Assert.DoesNotContain(down, m => m.Why.Contains("in place of"));

        var up = moves.Where(m => m.Up).ToList();
        Assert.Equal(4, up.Count);
        Assert.Equal(3, up.Count(m => m.From == "North"));
        Assert.Equal(1, up.Count(m => m.From == "South"));

        long Clubs(string name) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.name = @name", new { name });
        Assert.Equal(4, Clubs("North"));
        Assert.Equal(4, Clubs("South"));
    }

    [Theory]
    [InlineData("North")]
    [InlineData("South")]
    public void A_league_two_clubs_over_its_size_takes_no_more_however_many_of_its_own_go_down(string wing)
    {
        // all four clubs going down belong to one region, which would leave its league three
        // clubs over the size its file gives it — one past the two it may stray. The last of
        // them is spared and the lowest club of the other region goes instead, both ways round.
        var moves = PlayASeason(regions: true, out var db, out var tmp, places: 1, down: 4, bottomWing: wing);
        using var _t = tmp;
        using var _d = db;

        var down = moves.Where(m => !m.Up).ToList();
        Assert.Equal(4, down.Count);
        Assert.Equal(3, down.Count(m => m.To == wing));
        Assert.Equal(1, down.Count(m => m.To == Other(wing)));
        var swapped = Assert.Single(down, m => m.Why.Contains("in place of"));
        Assert.Equal(Other(wing), swapped.To);
        // and the club at the foot of the table is never the one spared: the squads are built
        // weakest first, so "A" finishes last and the place given away is the one above it
        Assert.Contains(down, m => m.Club == $"{wing} A");
        Assert.Equal($"{wing} D", swapped.Why.Split("in place of ")[1].Split(',')[0]);

        long Clubs(string name) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.name = @name", new { name });
        Assert.Equal(6, Clubs(wing));            // its four, plus three down, less its champion
        Assert.Equal(4, Clubs(Other(wing)));
    }

    [Fact]
    public void A_level_whose_leagues_are_already_right_is_left_as_its_file_writes_it()
    {
        // one down each way: nobody is left short and nobody over, so no place moves and each
        // league sends up exactly what its own rule gives it
        var moves = PlayASeason(regions: true, out var db, out var tmp, places: 2, down: 2);
        using var _t = tmp;
        using var _d = db;

        var up = moves.Where(m => m.Up).ToList();
        Assert.Equal(2, up.Count(m => m.From == "North"));
        Assert.Equal(2, up.Count(m => m.From == "South"));
    }

    [Fact]
    public void With_one_place_each_the_champions_still_go_up_and_the_leagues_drift()
    {
        var moves = PlayASeason(regions: true, out var db, out var tmp);
        using var _t = tmp;
        using var _d = db;

        // both clubs came down into the North, but neither league has a second place to give up,
        // and a league's champion goes up whatever that does to its size. So each sends one, and
        // the two leagues come out a club either side of the size their file gives them.
        var up = moves.Where(m => m.Up).ToList();
        Assert.Equal(2, up.Count);
        Assert.All(up, m => Assert.Equal("Top Flight", m.To));
        Assert.Equal(1, up.Count(m => m.From == "North"));
        Assert.Equal(1, up.Count(m => m.From == "South"));

        long Clubs(string name) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.name = @name", new { name });
        Assert.Equal(6, Clubs("Top Flight"));
        Assert.Equal(5, Clubs("North"));
        Assert.Equal(3, Clubs("South"));
    }
}
