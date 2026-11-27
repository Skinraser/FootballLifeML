using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// What a league's places are worth on its table: promotion, the play-offs, relegation, and the
/// group a split season carries each run of places into (CareerGame.TablePlaces).
/// </summary>
public class TablePlacesTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>A top flight of eight and a second tier of eight, with whatever phases the test wants.</summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> TopClubs) World(
        int season, SeasonPhases? top, SeasonPhases? second = null, int topRounds = 2,
        List<Movement>? relegation = null, List<Movement>? promotion = null, List<Playoff>? playoffs = null,
        ChampionPlayoff? champion = null, string? placesGroup = null)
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
                    Phases = top, Relegation = relegation ?? [], Champion = champion, PlacesGroup = placesGroup,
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

    static SeasonPhases Tournaments(int season, int rounds = 1,
                                    ChampionPlayoff? apertura = null, ChampionPlayoff? clausura = null) => new()
    {
        Kind = PhaseKinds.Tournaments,
        Table = PhaseTables.Aggregate,
        Tournaments =
        [
            new SeasonTournament
            {
                Name = "Apertura", Rounds = rounds, Playoff = apertura,
                Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season}-12-12" },
            },
            new SeasonTournament
            {
                Name = "Clausura", Rounds = rounds, Playoff = clausura,
                Dates = new MatchDates { First = $"{season + 1}-01-16", Last = $"{season + 1}-05-16" },
            },
        ],
    };


    static ChampionPlayoff Liguilla(string final, int to = 4, string format = "legs2") =>
        new() { Name = "Liguilla", Places = [1, to], Format = format, Final = final };

    static List<(long? Home, long? Away, long? Winner, long Round)> Ties(WorldDb db, string cup) =>
        db.Connection.Query<(long? Home, long? Away, long? Winner, long Round)>("""
            SELECT home_club_id, away_club_id, winner_club_id, round_no FROM career_cup_tie WHERE cup = @cup ORDER BY round_no, slot
            """, new { cup }).ToList();


    static SeasonPhases Split(string carry, params (string Name, int From, int To, int Rounds)[] groups) => new()
    {
        Kind = PhaseKinds.Split,
        Carry = carry,
        Groups = groups.Select(g => new PhaseGroup { Name = g.Name, Places = [g.From, g.To], Rounds = g.Rounds }).ToList(),
    };

    static CareerGame Started(WorldDb db, string structures, long club)
    {
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        return game;
    }

    [Fact]
    public void The_places_that_go_down_and_the_ones_that_come_up_are_marked()
    {
        var (tmp, db, structures, clubs) = World(Season, null,
            relegation: [new Movement { To = "test-2", Places = [7, 8] }],
            promotion: [new Movement { To = "test-1", Places = [1, 2] }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var top = game.TablePlaces("test-1");
        Assert.Equal([7, 8], top.Where(p => p.Kind == CareerGame.PlaceKinds.Relegation).Select(p => p.Position));
        Assert.All(top.Where(p => p.Kind == CareerGame.PlaceKinds.Relegation),
            p => Assert.Equal("Relegation to Second Flight", p.Label));
        // and the league below has the places that come up
        var second = game.TablePlaces("test-2");
        Assert.Equal([1, 2], second.Where(p => p.Kind == CareerGame.PlaceKinds.Promotion).Select(p => p.Position));
        Assert.All(second.Where(p => p.Kind == CareerGame.PlaceKinds.Promotion),
            p => Assert.Equal("Promotion to Top Flight", p.Label));
    }

    [Fact]
    public void A_play_off_place_says_what_it_is_played_for()
    {
        var (tmp, db, structures, clubs) = World(Season, null,
            promotion: [new Movement { To = "test-1", Places = [1, 1] }],
            playoffs: [new Playoff { For = "promotion", To = "test-1", Places = [2, 5], Format = "knockout", Final = $"{Season + 1}-05-30" }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var marks = game.TablePlaces("test-2").Where(p => p.Kind == CareerGame.PlaceKinds.Playoff).ToList();
        Assert.Equal([2, 3, 4, 5], marks.Select(p => p.Position));
        Assert.All(marks, p => Assert.Equal("Promotion play-off for a place in Top Flight", p.Label));
        Assert.All(marks, p => Assert.Equal("Play-off", p.Short));
        Assert.All(marks, p => Assert.Equal(CareerGame.PlayoffWays.Up, p.Way));
    }

    /// <summary>
    /// The 2. Bundesliga's promotion play-off is written in the lower league's file, and the
    /// Bundesliga's 16th joins it. For the 16th it is a relegation play-off — played to keep its
    /// place — and its table says so, while the 3rd below plays it to go up.
    /// </summary>
    [Fact]
    public void A_higher_leagues_club_in_a_promotion_play_off_is_marked_as_playing_off_against_relegation()
    {
        var (tmp, db, structures, clubs) = World(Season, null,
            relegation: [new Movement { To = "test-2", Places = [7, 8] }],
            promotion: [new Movement { To = "test-1", Places = [1, 1] }],
            playoffs: [new Playoff { For = "promotion", To = "test-1", Places = [2, 2], Format = "final1", Final = $"{Season + 1}-05-30",
                                     Join = [new GroupEntry { League = "test-1", Places = [6, 6] }] }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var stay = Assert.Single(game.TablePlaces("test-1"), p => p.Kind == CareerGame.PlaceKinds.Playoff);
        Assert.Equal((6, CareerGame.PlayoffWays.Down), (stay.Position, stay.Way));
        Assert.Equal("Relegation play-off to keep its place in Top Flight, against Second Flight's 2nd", stay.Label);
        var up = Assert.Single(game.TablePlaces("test-2"), p => p.Kind == CareerGame.PlaceKinds.Playoff);
        Assert.Equal((2, CareerGame.PlayoffWays.Up), (up.Position, up.Way));
        Assert.Equal("Promotion play-off for a place in Top Flight, against Top Flight's 6th", up.Label);
    }

    /// <summary>
    /// Moldova's Liga 1 and Liga 2: the Relegation Group's 8th goes down, and its 7th plays the
    /// division below's runner-up for the place. The marks belong to that group's table, and the
    /// play-off shows on both sides of it.
    /// </summary>
    [Fact]
    public void A_groups_own_rows_and_a_play_off_against_it_are_marked_on_that_groups_table()
    {
        var (tmp, db, structures, clubs) = World(Season, null,
            relegation: [new Movement { To = "test-2", Places = [8, 8], Group = "Relegation Group" }],
            promotion: [new Movement { To = "test-1", Places = [1, 1] }],
            playoffs: [new Playoff { For = "promotion", To = "test-1", Places = [2, 2], Format = "final1", Final = $"{Season + 1}-05-30",
                                     Against = new PlayoffOpponent { League = "test-1", Place = 7, Group = "Relegation Group" } }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var top = game.TablePlaces("test-1");
        var down = Assert.Single(top, p => p.Kind == CareerGame.PlaceKinds.Relegation);
        Assert.Equal((8, "Relegation Group", "Second Flight"), (down.Position, down.Group, down.Competition));
        var stay = Assert.Single(top, p => p.Kind == CareerGame.PlaceKinds.Playoff);
        Assert.Equal((7, "Relegation Group"), (stay.Position, stay.Group));
        Assert.Equal("Relegation play-off to keep its place, against Second Flight's 2nd", stay.Label);
        Assert.Equal(CareerGame.PlayoffWays.Down, stay.Way);

        var up = Assert.Single(game.TablePlaces("test-2"), p => p.Kind == CareerGame.PlaceKinds.Playoff);
        Assert.Equal((2, null), (up.Position, up.Group));
        Assert.Equal("Promotion play-off for a place in Top Flight, against Top Flight's Relegation Group 7th", up.Label);
        Assert.Equal(CareerGame.PlayoffWays.Up, up.Way);
    }

    /// <summary>
    /// Moldova's real shape: Liga 1 goes up as the first of the Super Liga's relegation group, a
    /// group the two divisions play together. The rule is written in Liga 1's file, but the table
    /// it is read off is the Super Liga's, so that is where the mark belongs — and nowhere on
    /// Liga 1's own table, which has a relegation group of its own named almost the same.
    /// </summary>
    [Fact]
    public void A_place_in_another_leagues_group_is_marked_on_that_leagues_table_only()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Split(PhaseCarry.Halved, ("Championship group", 1, 4, 2), ("Relegation group", 5, 8, 2)),
            promotion: [new Movement { To = "test-1", Places = [1, 1], Group = "Relegation group", In = "test-1" }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var up = Assert.Single(game.TablePlaces("test-1"), p => p.Kind == CareerGame.PlaceKinds.Promotion);
        Assert.Equal((1, "Relegation group"), (up.Position, up.Group));
        Assert.DoesNotContain(game.TablePlaces("test-2"), p => p.Kind == CareerGame.PlaceKinds.Promotion);
    }

    [Fact]
    public void The_opening_phases_table_says_which_group_each_place_carries_into_all_season()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Split(PhaseCarry.Halved, ("Championship group", 1, 4, 2), ("Relegation group", 5, 8, 2)),
            relegation: [new Movement { To = "test-2", Places = [8, 8] }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        // what the regular phase's own table says, which is the group each place carries into. It
        // is still a table you can open once the split has happened, so it goes on saying it.
        static List<string> Carried(IEnumerable<CareerGame.PlaceMark> marks) => marks
            .Where(p => p.Kind == CareerGame.PlaceKinds.Group).OrderBy(p => p.Position).Select(p => p.Short).ToList();
        var expected = new[]
        {
            "Championship group", "Championship group", "Championship group", "Championship group",
            "Relegation group", "Relegation group", "Relegation group", "Relegation group",
        };
        Assert.Equal(expected, Carried(game.TablePlaces("test-1")));
        Assert.All(game.TablePlaces("test-1").Where(p => p.Kind == CareerGame.PlaceKinds.Group),
            p => Assert.Null(p.Group));

        PlayOut(game, clubs[0]);
        Assert.Equal(expected, Carried(game.TablePlaces("test-1")));
    }

    [Fact]
    public void A_place_played_for_by_the_league_below_is_marked_on_the_table_that_settles_it()
    {
        // Albania's shape: only the top four play on, and the division below's play-off winner
        // meets the 7th for its place. The championship round never reaches 7th, so that place is
        // settled by the table it was last played on — the regular phase's own, at all times.
        var (tmp, db, structures, clubs) = World(Season,
            Split(PhaseCarry.Full, ("Championship round", 1, 4, 2)),
            relegation: [new Movement { To = "test-2", Places = [8, 8] }],
            playoffs: [new Playoff { For = "promotion", To = "test-1", Places = [2, 3], Format = "final1", Final = $"{Season + 1}-05-30",
                                     Against = new PlayoffOpponent { League = "test-1", Place = 7 } }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        static CareerGame.PlaceMark Stay(IEnumerable<CareerGame.PlaceMark> marks) =>
            Assert.Single(marks, p => p.Kind == CareerGame.PlaceKinds.Playoff);
        var before = Stay(game.TablePlaces("test-1"));
        Assert.Equal((7, null), (before.Position, before.Group));
        Assert.Equal("Relegation play-off to keep its place, against Second Flight's 2nd to 3rd", before.Label);

        // and it says the same thing once the four have played their round
        PlayOut(game, clubs[0]);
        var after = Stay(game.TablePlaces("test-1"));
        Assert.Equal((7, null), (after.Position, after.Group));
        Assert.Equal(before.Label, after.Label);
    }

    [Fact]
    public void A_league_that_names_the_group_deciding_it_marks_each_table_with_what_it_decides()
    {
        // Moldova's Super Liga: Europe and the drop are settled in the championship group, so
        // they belong to that table — while the regular season's own table goes on saying the one
        // thing it decides, which group each place carries into.
        var (tmp, db, structures, clubs) = World(Season,
            Split(PhaseCarry.Halved, ("Championship group", 1, 4, 2), ("Relegation group", 5, 8, 2)),
            relegation: [new Movement { To = "test-2", Places = [8, 8] }],
            placesGroup: "Championship group");
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);
        PlayOut(game, clubs[0]);

        var marks = game.TablePlaces("test-1");
        // the regular season's table: which group you carry into, and nothing that is decided later
        var opening = marks.Where(m => m.Group == null).ToList();
        Assert.All(opening, m => Assert.Equal(CareerGame.PlaceKinds.Group, m.Kind));
        Assert.Equal(["Championship group", "Championship group", "Championship group", "Championship group",
                      "Relegation group", "Relegation group", "Relegation group", "Relegation group"],
            opening.OrderBy(m => m.Position).Select(m => m.Short));

        // the championship group's table carries what is won there, and nothing it does not decide
        var final = marks.Where(m => m.Group == "Championship group").ToList();
        Assert.DoesNotContain(final, m => m.Kind == CareerGame.PlaceKinds.Group);
        Assert.DoesNotContain(final, m => m.Kind == CareerGame.PlaceKinds.Relegation);
        // and the drop is marked on the group that settles it, counted as that table counts
        Assert.Contains(marks, m => m.Kind == CareerGame.PlaceKinds.Relegation
                                    && m.Group == "Relegation group" && m.Position == 4);
    }

    [Fact]
    public void Every_place_is_marked_on_the_group_that_settles_it_and_counted_as_it_counts()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Split(PhaseCarry.Halved, ("Championship group", 1, 4, 2), ("Relegation group", 5, 8, 2)),
            relegation: [new Movement { To = "test-2", Places = [8, 8] }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var marks = game.TablePlaces("test-1");
        // 8th of the league is the 4th of the relegation group, which holds 5th to 8th: that is
        // the table it is settled on, and it is counted the way that table counts
        var down = Assert.Single(marks, p => p.Kind == CareerGame.PlaceKinds.Relegation);
        Assert.Equal((4, "Relegation group"), (down.Position, down.Group));
        // and the opening table still says which group each place carries into
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8],
            marks.Where(p => p.Kind == CareerGame.PlaceKinds.Group).Select(p => p.Position));

        // and none of it moves once the groups have been played
        PlayOut(game, clubs[0]);
        Assert.Equal(marks, game.TablePlaces("test-1"));
    }

    [Fact]
    public void A_place_of_a_split_league_can_also_lead_into_the_division_below()
    {
        // Moldova's shape: before the split, the bottom two carry into Liga 1's first phase group
        var second = new SeasonPhases
        {
            Kind = PhaseKinds.Split,
            Carry = PhaseCarry.None,
            Groups =
            [
                new PhaseGroup
                {
                    Name = "Promotion group", Places = [1, 4], Rounds = 2,
                    Join = [new PhaseJoin { League = "test-1", Places = [7, 8] }],
                },
            ],
        };
        var (tmp, db, structures, clubs) = World(Season,
            Split(PhaseCarry.Halved, ("Championship group", 1, 6, 2)), second,
            relegation: [new Movement { To = "test-2", Places = [7, 8] }]);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);

        var at7 = game.TablePlaces("test-1").Where(p => p.Position == 7).ToList();
        Assert.Contains(at7, p => p.Kind == CareerGame.PlaceKinds.Group && p.Label == "Promotion group of Second Flight");
        // it goes down as well, and that is settled on this table: the championship group reaches
        // only to 6th, so 7th plays no further round of its own league
        var down = Assert.Single(at7, p => p.Kind == CareerGame.PlaceKinds.Relegation);
        Assert.Null(down.Group);
    }

    [Fact]
    public void A_league_joined_into_another_leagues_group_leaves_room_for_it()
    {
        // Moldova's Liga 1 Group B plays no second phase of its own, but its clubs carry into
        // Group A's, so its own season has to end in time for them to be there
        var joined = new SeasonPhases
        {
            Kind = PhaseKinds.Split,
            Carry = PhaseCarry.None,
            Groups =
            [
                new PhaseGroup
                {
                    Name = "Promotion group", Places = [1, 4], Rounds = 2,
                    Join = [new PhaseJoin { League = "test-1", Places = [1, 4] }],
                },
            ],
        };
        var ends = new List<string>();
        foreach (var second in new[] { joined, null })
        {
            var (tmp, db, structures, clubs) = World(Season, null, second);
            using var _t = tmp;
            using var _d = db;
            var game = Started(db, structures, clubs[0]);
            var top = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
            ends.Add(db.Connection.ExecuteScalar<string>(
                "SELECT max(date) FROM fixture WHERE competition_id = @top AND phase IS NULL", new { top }));
        }
        // with the group to come it finishes earlier than it otherwise would
        Assert.True(string.CompareOrdinal(ends[0], ends[1]) < 0,
            $"a joined league ended on {ends[0]}, no earlier than {ends[1]} without the join");
    }

    [Fact]
    public void A_league_whose_places_lead_nowhere_is_marked_nowhere()
    {
        var (tmp, db, structures, clubs) = World(Season, null);
        using var _t = tmp;
        using var _d = db;
        var game = Started(db, structures, clubs[0]);
        Assert.Empty(game.TablePlaces("test-1"));
    }
}
