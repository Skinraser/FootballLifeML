using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Germany's fourth tier: two regional leagues played side by side, whose champions meet over two
/// legs for a place in the division above (the Regionalliga Nord and Bayern in 2026/27). The
/// play-off is written on one of them and the other's champion joins it; the second league ends a
/// week later, so the draw has to wait for it.
/// </summary>
public class ChampionsPlayoffTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Top) World()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var top = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            foreach (var (name, level, clubs) in new[] { ("Top Flight", 1, 8), ("North", 2, 6), ("South", 2, 6) })
            {
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
                for (var c = 0; c < clubs; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    if (level == 1) top.Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{name}{c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities)
                            values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (level == 1 ? 58 : 50) + c * 3 + i % 3);
                        db.Insert(Schemas.Player, values, tx);
                    }
                }
            }
            tx.Commit();
        }

        var structures = tmp.Sub("structures");
        StructureStore.Save(Path.Combine(structures, "testland.json"), new CountryStructure
        {
            Country = 1,
            Name = "Testland",
            Season = new SeasonDates { Starts = $"{Season}-07-01", Ends = $"{Season + 1}-06-30" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "t-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 8, Rounds = 2,
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                    Relegation = [new Movement { To = "t-2", Places = [8, 8] }],
                },
                new LeagueStructure
                {
                    Id = "t-2n", Name = "North", Source = ["North"], Level = 2, Clubs = 6, Rounds = 2, Bottom = true,
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                    Playoffs =
                    [
                        new Playoff
                        {
                            For = "promotion", To = "t-1", Places = [1, 1], Format = "final2", Final = $"{Season + 1}-05-30",
                            Join = [new GroupEntry { League = "t-2s", Places = [1, 1] }],
                        },
                    ],
                },
                new LeagueStructure
                {
                    // a week longer than the North: its champion is not known when the North ends
                    Id = "t-2s", Name = "South", Source = ["South"], Level = 2, Clubs = 6, Rounds = 2, Bottom = true,
                    Dates = new MatchDates { First = $"{Season}-08-15", Last = $"{Season + 1}-05-22" },
                },
            ],
            Groups = [new LeagueGroup { Id = "t-2", Level = 2, Leagues = ["t-2n", "t-2s"], KeepSizes = true }],
        });
        return (tmp, db, structures, top);
    }

    static long Id(WorldDb db, string name) =>
        db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = @name", new { name });

    [Fact]
    public void Two_regional_champions_play_each_other_for_the_place_up()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var problems = StructureCheck.Problems(StructureStore.Load(Path.Combine(structures, "testland.json")),
            new Dictionary<string, long> { ["Top Flight"] = 8, ["North"] = 6, ["South"] = 6 });
        Assert.DoesNotContain(problems, p => p.Message.Contains("movement rows") || p.Message.Contains("promotes nobody")
                                             || p.Message.Contains("change size"));

        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        SharedPhaseTests.PlayOut(game, top[0]);

        var north = game.Table(Id(db, "North"))[0].ClubId;
        var south = game.Table(Id(db, "South"))[0].ClubId;
        // the two champions, as their leagues finished, and nobody else
        var played = db.Connection.Query<(long Home, long? Away)>(
                "SELECT home_club_id, away_club_id FROM career_cup_tie WHERE season = @Season", new { Season })
            .SelectMany(t => new[] { t.Home, t.Away ?? 0 }).Where(c => c != 0).ToHashSet();
        Assert.Equal(new HashSet<long> { north, south }, played);
        // and it was drawn once the South had finished, not on the North's last day
        var southEnds = db.Connection.ExecuteScalar<string>(
            "SELECT max(date) FROM fixture WHERE season = @Season AND competition_id = @c", new { Season, c = Id(db, "South") });
        var drawnFor = db.Connection.ExecuteScalar<string>(
            "SELECT min(date) FROM career_cup_tie WHERE season = @Season", new { Season });
        Assert.True(string.CompareOrdinal(drawnFor, southEnds) > 0, $"first leg {drawnFor}, but the South played until {southEnds}");

        // one of them goes up from its own league, and the other stays where it is
        var moves = game.Moves(Season);
        var up = Assert.Single(moves, m => m.Up);
        Assert.Contains(up.ClubId, new[] { north, south });
        Assert.Equal("Top Flight", up.To);
        Assert.Equal(up.ClubId == north ? "North" : "South", up.From);
        Assert.Single(moves, m => !m.Up);
    }
}
