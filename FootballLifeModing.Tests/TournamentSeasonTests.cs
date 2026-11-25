using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A league played in tournaments: an Apertura and a Clausura over the same clubs, each its own
/// round robin with its own table, and one table over the season for promotion and relegation.
/// </summary>
public class TournamentSeasonTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>A top flight of eight and a second tier of eight, with whatever phases the test wants.</summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> TopClubs) World(
        int season, SeasonPhases? top, SeasonPhases? second = null, int topRounds = 2,
        List<Movement>? relegation = null, List<Movement>? promotion = null, List<Playoff>? playoffs = null)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var topClubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            foreach (var (name, level) in new[] { ("Top Flight", 1), ("Second Flight", 2) })
            {
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
                for (var c = 0; c < 8; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    if (level == 1) topClubs.Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{name}{c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities)
                            values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (level == 1 ? 60 : 48) + c * 3 + i % 3);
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
            Season = new SeasonDates { Starts = $"{season}-07-01", Ends = $"{season + 1}-06-30" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 8, Rounds = topRounds,
                    Phases = top, Relegation = relegation ?? [],
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                },
                new LeagueStructure
                {
                    Id = "test-2", Name = "Second Flight", Source = ["Second Flight"], Level = 2, Clubs = 8, Rounds = 2,
                    Phases = second, Promotion = promotion ?? [], Playoffs = playoffs ?? [], Bottom = true,
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                },
            ],
        });
        return (tmp, db, structures, topClubs);
    }

    static void PlayOut(CareerGame game, long club)
    {
        for (var i = 0; i < 500; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    static SeasonPhases Split(string carry, params (string Name, int From, int To, int Rounds)[] groups) => new()
    {
        Kind = PhaseKinds.Split,
        Carry = carry,
        Groups = groups.Select(g => new PhaseGroup { Name = g.Name, Places = [g.From, g.To], Rounds = g.Rounds }).ToList(),
    };

    static SeasonPhases Tournaments(int season, int rounds = 1) => new()
    {
        Kind = PhaseKinds.Tournaments,
        Table = PhaseTables.Aggregate,
        Tournaments =
        [
            new SeasonTournament
            {
                Name = "Apertura", Rounds = rounds,
                Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season}-12-12" },
            },
            new SeasonTournament
            {
                Name = "Clausura", Rounds = rounds,
                Dates = new MatchDates { First = $"{season + 1}-01-16", Last = $"{season + 1}-05-16" },
            },
        ],
    };

    [Fact]
    public void Each_tournament_is_its_own_round_robin_on_its_own_dates()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var top = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        var byPhase = db.Connection.Query<(string Phase, long Count, string First, string Last)>("""
            SELECT phase, count(*), min(date), max(date) FROM fixture WHERE competition_id = @c GROUP BY phase
            """, new { c = top }).ToDictionary(x => x.Phase, x => x);
        // eight clubs meeting once is 28 matches, in each of the two tournaments
        Assert.Equal(28, byPhase["Apertura"].Count);
        Assert.Equal(28, byPhase["Clausura"].Count);
        // and the Clausura is played after the Apertura, in the new year
        Assert.True(string.CompareOrdinal(byPhase["Clausura"].First, byPhase["Apertura"].Last) > 0);
        Assert.StartsWith($"{Season}-", byPhase["Apertura"].First);
        Assert.StartsWith($"{Season + 1}-", byPhase["Clausura"].First);
    }

    [Fact]
    public void Each_tournament_has_its_own_table_and_the_season_has_one_over_both()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var apertura = game.WorldTable("test-1", "Apertura");
        var clausura = game.WorldTable("test-1", "Clausura");
        var season = game.WorldTable("test-1");

        Assert.All(apertura, r => Assert.Equal(7, r.Played));
        Assert.All(clausura, r => Assert.Equal(7, r.Played));
        Assert.All(season, r => Assert.Equal(14, r.Played));
        // the season's table is the two added together, club by club
        foreach (var row in season)
        {
            var a = apertura.Single(r => r.ClubId == row.ClubId);
            var c = clausura.Single(r => r.ClubId == row.ClubId);
            Assert.Equal(a.Points + c.Points, row.Points);
            Assert.Equal(a.GoalsFor + c.GoalsFor, row.GoalsFor);
        }
        // each tournament has a champion of its own, and nothing is carried between them
        Assert.All([apertura, clausura], t => Assert.Equal(8, t.Count));
        Assert.All(apertura, r => Assert.Equal(r.Won * 3 + r.Drawn, r.Points));
    }

    [Fact]
    public void The_league_knows_the_tournaments_it_is_made_of()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        Assert.Equal(["Apertura", "Clausura"], game.WorldLeagueOf("test-1")!.Tournaments);
        // a league that is one table has none
        Assert.Empty(game.WorldLeagueOf("test-2")!.Tournaments);
    }

    [Fact]
    public void Relegation_reads_the_season_table_over_both_tournaments()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season),
            relegation: [new Movement { To = "test-2", Places = [8, 8] }],
            promotion: [new Movement { To = "test-1", Places = [1, 1] }]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var top = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        var last = game.Table(top).Last().ClubId;
        var moves = game.Moves(Season);
        Assert.Contains(moves, m => m.ClubId == last && !m.Up);
    }
}
