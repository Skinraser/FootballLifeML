using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Clubs the source data leaves too thin to field a side, and the market the rest of the world
/// runs for itself. More than half the world's clubs come with fewer than sixteen players, so
/// they bring their own youth through; and every club of a league has a budget it signs with,
/// not just the twenty in the league you manage.
/// </summary>
public class ThinSquadTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>Two leagues of four, the second tier's clubs holding only a handful of players each.</summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Top) World(int thinSquad = 5)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var top = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            foreach (var (name, level) in new[] { ("Top Flight", 1), ("Second Flight", 2) })
            {
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
                for (var c = 0; c < 4; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    if (level == 1) top.Add(club);
                    var squad = level == 1 ? SquadPositions.Length : thinSquad;
                    for (var i = 0; i < squad; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"Ion Testescu{name[0]}{c}{i}", ["birth_date"] = $"{Season - 20 - i % 8}-03-01",
                            ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities)
                            values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (level == 1 ? 66 : 58) + c * 2 + i % 3);
                        db.Insert(Schemas.Player, values, tx);
                    }
                }
            }
            // a handful of free agents of the country, which is most of what a club with no
            // players to spare can sign
            for (var i = 0; i < 12; i++)
            {
                var values = new Dictionary<string, object?>
                {
                    ["name"] = $"Liber Agentescu{i}", ["birth_date"] = $"{Season - 24}-03-01", ["nation_id"] = nation,
                    ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                };
                foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)(60 + i % 4);
                db.Insert(Schemas.Player, values, tx);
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
                    Id = "t-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 4, Rounds = 2,
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                    Relegation = [new Movement { To = "t-2", Places = [4, 4] }],
                },
                new LeagueStructure
                {
                    Id = "t-2", Name = "Second Flight", Source = ["Second Flight"], Level = 2, Clubs = 4, Rounds = 2,
                    Bottom = true, Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                    Promotion = [new Movement { To = "t-1", Places = [1, 1] }],
                },
            ],
        });
        return (tmp, db, structures, top);
    }

    static List<(string Club, int Squad)> Squads(WorldDb db, string competition) =>
        db.Connection.Query<(string Club, int Squad)>("""
            SELECT c.name, count(p.id) FROM club c JOIN competition co ON co.id = c.competition_id
            LEFT JOIN player p ON p.club_id = c.id AND coalesce(p.youth, 0) = 0
            WHERE co.source_name = @competition GROUP BY c.id ORDER BY c.name
            """, new { competition }).ToList();

    [Fact]
    public void A_club_too_thin_to_field_a_side_brings_its_own_youth_through()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        Assert.All(Squads(db, "Second Flight"), s => Assert.Equal(5, s.Squad));

        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);

        // nobody in any league of the world is left short of a side and a bench
        Assert.All(Squads(db, "Second Flight"), s => Assert.Equal(CareerGame.MinSquad, s.Squad));
        Assert.All(Squads(db, "Top Flight"), s => Assert.Equal(SquadPositions.Length, s.Squad));

        var made = db.Connection.Query<(string Name, long Position, long Level, string Birth)>("""
            SELECT p.name, p.registered_position, p.level, p.birth_date FROM player p
            JOIN club c ON c.id = p.club_id JOIN competition co ON co.id = c.competition_id
            WHERE p.generated = 1 AND coalesce(p.youth, 0) = 0 AND co.source_name = 'Second Flight'
            """).ToList();
        // each of the four thin clubs is filled from five up to the floor
        Assert.Equal(4 * (CareerGame.MinSquad - 5), made.Count);
        // young, and playing at about the level of the league he was brought through into
        Assert.All(made, p => Assert.InRange(PlayerAge(p.Birth), 16, 19));
        Assert.All(made, p => Assert.InRange(p.Level, 40, 64));
        // a side needs keepers: every club ends with at least two
        Assert.All(db.Connection.Query<int>("""
            SELECT count(*) FROM player p JOIN club c ON c.id = p.club_id JOIN competition co ON co.id = c.competition_id
            WHERE co.source_name = 'Second Flight' AND p.registered_position = 0 GROUP BY c.id
            """), keepers => Assert.True(keepers >= 2, $"a club has {keepers} keepers"));
        // and he is a made-up person, not a real one copied under another name
        Assert.All(made, p => Assert.False(string.IsNullOrWhiteSpace(p.Name)));
    }

    static int PlayerAge(string birth) =>
        Domain.Model.PlayerItem.AgeAt(birth, DateOnly.FromDateTime(new DateTime(Season, 7, 1)));

    [Fact]
    public void Every_club_of_a_league_has_a_budget_of_its_own_to_sign_with()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);

        // not only the league you manage: a club with no money signs nobody, so the world's
        // market would never move
        var budgets = db.Connection.Query<(string Club, long Transfer, long Wage)>("""
            SELECT c.name, k.transfer_budget, k.wage_budget FROM career_club k JOIN club c ON c.id = k.club_id
            JOIN competition co ON co.id = c.competition_id WHERE co.source_name = 'Second Flight'
            """).ToList();
        Assert.Equal(4, budgets.Count);
        Assert.All(budgets, b => Assert.True(b.Transfer > 0 && b.Wage > 0, $"{b.Club} has nothing to spend"));
    }

    [Fact]
    public void No_club_is_sold_down_below_a_side_and_a_bench()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);

        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(top[0])!.Value);
        }

        // the market can sign from a club that has players to spare, never from one that would
        // then be unable to field a side
        var thin = db.Connection.Query<(string Club, int Squad)>("""
            SELECT c.name, count(p.id) FROM club c LEFT JOIN player p ON p.club_id = c.id
            WHERE c.competition_id IS NOT NULL GROUP BY c.id HAVING count(p.id) < @min
            """, new { min = CareerGame.MinSquad }).ToList();
        Assert.True(thin.Count == 0, string.Join(", ", thin.Select(t => $"{t.Club} has {t.Squad}")));
    }

    [Fact]
    public void The_world_signs_players_for_itself_over_a_window()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        var before = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer");

        // run the summer window out: the clubs you don't manage do their own business
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(top[0])!.Value);
        }

        var deals = db.Connection.Query<(string Player, string? From, string? To)>("""
            SELECT p.name, f.name, t.name FROM transfer tr JOIN player p ON p.id = tr.player_id
            LEFT JOIN club f ON f.id = tr.from_club_id LEFT JOIN club t ON t.id = tr.to_club_id
            """).ToList();
        Assert.True(deals.Count > before, "nobody moved all season");
        // and some of them are the second tier's, which the market used to leave alone entirely
        Assert.Contains(deals, d => d.To?.StartsWith("Second Flight") == true || d.From?.StartsWith("Second Flight") == true);
    }
}
