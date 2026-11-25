using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Moldova's shape as the file really says it: one second tier of twelve whose season is written
/// out in stages — two groups of six, then a promotion group taking the best two of each with the
/// top flight's bottom two, and a second group for everyone else. The data keeps those first-phase
/// groups as two competitions; the career brings them together into the one league they are.
/// </summary>
public class StagedLeagueTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    const string Group1 = "Phase II Group 1";
    const string Group2 = "Phase II Group 2";

    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Top) World()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var top = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            foreach (var (name, level, clubs) in new[] { ("Top Flight", 1, 8), ("Second A", 2, 6), ("Second B", 2, 6) })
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
                    Phases = new SeasonPhases
                    {
                        Kind = PhaseKinds.Split, Carry = PhaseCarry.Halved,
                        Groups = [new PhaseGroup { Name = "Championship group", Places = [1, 6], Rounds = 1 }],
                    },
                    Relegation = [new Movement { To = "t-2", Places = [1, 6], Group = Group1, In = "t-2" }],
                },
                new LeagueStructure
                {
                    Id = "t-2", Name = "Second Division", Source = ["Second A", "Second B"], Level = 2, Clubs = 12,
                    Rounds = 2, Bottom = true,
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                    Promotion = [new Movement { To = "t-1", Places = [1, 1], Group = Group1 }],
                    Phases = new SeasonPhases
                    {
                        Kind = PhaseKinds.Stages,
                        Stages =
                        [
                            new SeasonStage
                            {
                                Name = "First phase", Carry = PhaseCarry.None,
                                Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season}-12-06" },
                                Groups =
                                [
                                    new StageGroup { Name = "Group A", Rounds = 2 },
                                    new StageGroup { Name = "Group B", Rounds = 2 },
                                ],
                            },
                            new SeasonStage
                            {
                                Name = "Second phase", Carry = PhaseCarry.None,
                                Dates = new MatchDates { First = $"{Season + 1}-02-27", Last = $"{Season + 1}-05-16" },
                                Groups =
                                [
                                    new StageGroup
                                    {
                                        Name = Group1, Rounds = 1,
                                        From =
                                        [
                                            new GroupEntry { Group = "Group A", Places = [1, 2] },
                                            new GroupEntry { Group = "Group B", Places = [1, 2] },
                                            new GroupEntry { League = "t-1", Places = [7, 8] },
                                        ],
                                    },
                                    new StageGroup
                                    {
                                        Name = Group2, Rounds = 1,
                                        From =
                                        [
                                            new GroupEntry { Group = "Group A", Places = [3, 6] },
                                            new GroupEntry { Group = "Group B", Places = [3, 6] },
                                        ],
                                    },
                                ],
                            },
                        ],
                    },
                },
            ],
        });
        return (tmp, db, structures, top);
    }

    static void PlayOut(CareerGame game, long club)
    {
        for (var i = 0; i < 800; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    static long Id(WorldDb db, string name) =>
        db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = @name", new { name });

    [Fact]
    public void Every_group_of_the_first_phase_says_where_its_own_places_lead()
    {
        // Liga 1 opens in two groups and each sends its own places on — the best into the group
        // the division above owns, the rest into its own second phase. Each group's table has to
        // say so for itself: marking them all on the first group left the second looking as
        // though its season simply stopped.
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);

        var marks = game.TablePlaces("t-2").Where(m => m.Kind == CareerGame.PlaceKinds.Group).ToList();
        Assert.Contains("Group A", marks.Select(m => m.Group));
        Assert.Contains("Group B", marks.Select(m => m.Group));
        // every place of both groups leads somewhere, and says where
        foreach (var group in new[] { "Group A", "Group B" })
        {
            var its = marks.Where(m => m.Group == group).ToList();
            Assert.Equal([1, 2, 3, 4, 5, 6], its.Select(m => m.Position).Distinct().Order());
            Assert.All(its, m => Assert.False(string.IsNullOrWhiteSpace(m.Short)));
        }
    }

    [Fact]
    public void The_two_competitions_of_the_data_become_the_one_league_the_file_describes()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);

        // the first of its source competitions takes the league's name and all twelve clubs
        var second = Id(db, "Second Division");
        Assert.Equal(12, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM club WHERE competition_id = @second", new { second }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.source_name = 'Second B'"));
        // and the world knows it as one league, under the name the file gives it
        var view = game.WorldLeagueOf("t-2")!;
        Assert.Equal(("Second Division", second), (view.Name, view.CompetitionId));
    }

    [Fact]
    public void The_first_phase_is_two_groups_of_six_that_feed_the_second()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);
        var second = Id(db, "Second Division");

        // six clubs each, meeting twice: ten matches apiece, and nobody is in both
        var a = game.Table(second, phase: "Group A");
        var b = game.Table(second, phase: "Group B");
        Assert.Equal(6, a.Count);
        Assert.Equal(6, b.Count);
        Assert.Empty(a.Select(r => r.ClubId).Intersect(b.Select(r => r.ClubId)));
        Assert.All(a.Concat(b), r => Assert.Equal(10, r.Played));

        // the second phase takes the best two of each group, with the top flight's bottom two
        var group1 = game.Table(second, phase: Group1);
        var fromTop = game.Table(Id(db, "Top Flight"), regularOnly: true).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        Assert.Equal(6, group1.Count);
        Assert.Equal(2, group1.Count(r => fromTop.Contains(r.ClubId)));
        Assert.Equal(a.Take(2).Select(r => r.ClubId).OrderBy(x => x),
            group1.Select(r => r.ClubId).Where(c => a.Take(2).Any(x => x.ClubId == c)).OrderBy(x => x));

        // and everyone else of both groups plays the other, eight of them once each
        var group2 = game.Table(second, phase: Group2);
        Assert.Equal(8, group2.Count);
        Assert.All(group2, r => Assert.Equal(7, r.Played));
        // the second phase starts from nothing, so nobody carries the first phase's matches in
        Assert.All(group1, r => Assert.Equal(5, r.Played));
    }

    /// <summary>
    /// Between the phases, the league is still the two groups it opened in. The second phase has
    /// been drawn but starts from nothing and has not kicked off, so a club is read on the group
    /// it has just played: before this, the eight drawn into a second-phase group were shown
    /// their first phase's record while the four who had left it showed nothing at all.
    /// </summary>
    [Fact]
    public void Between_the_phases_every_club_is_read_on_the_group_it_has_just_played()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        var second = Id(db, "Second Division");

        for (var i = 0; i < 800; i++)
        {
            var left = db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM fixture WHERE competition_id = @second
                  AND phase IN ('Group A', 'Group B') AND home_goals IS NULL
                """, new { second });
            if (left == 0) break;
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(top[0])!.Value);
        }
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE competition_id = @second
              AND phase NOT IN ('Group A', 'Group B') AND home_goals IS NOT NULL
            """, new { second }));

        var table = game.Table(second);
        Assert.Equal(12, table.Count);
        // all twelve played their ten, and none of them is on a table that has not begun
        Assert.All(table, r => Assert.Equal(10, r.Played));
        Assert.Equal(["Group A", "Group B"], table.Select(r => r.Group).Distinct().Order());
        Assert.All(new[] { "Group A", "Group B" }, g => Assert.Equal(6, table.Count(r => r.Group == g)));
        // and each group's rows stand together, so the table reads as the two it is
        Assert.Equal(table.Select(r => r.Group).ToList(), table.Select(r => r.Group).Distinct()
            .SelectMany(g => Enumerable.Repeat(g, table.Count(r => r.Group == g))).ToList());
    }

    [Fact]
    public void The_clubs_borrowed_from_the_division_above_take_the_field_with_a_team()
    {
        var (tmp, db, structures, _) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // managed from inside the second division, so its matchdays are the ones your own league
        // plays: the path that gathers the squads of your competition and no others
        var mine = db.Connection.Query<long>(
            "SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.source_name = 'Second A' ORDER BY c.id").First();
        game.Start("Manager", mine);
        PlayOut(game, mine);

        // the two that came down from the top flight belong to its competition, not this one, so
        // a matchday that only gathers your own league's squads fields them with nobody
        var second = Id(db, "Second Division");
        var fromTop = game.Table(Id(db, "Top Flight"), regularOnly: true).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        var group = game.Table(second, phase: Group1).Where(r => fromTop.Contains(r.ClubId)).ToList();
        Assert.Equal(2, group.Count);
        // a club with no team concedes ten a match to stand-ins; this world's weakest top-flight side,
        // with its real squad, concedes three or four a match to the second division (10 to 26 in five
        // over 75 seeded runs), so the line is drawn well clear of that
        Assert.All(group, r => Assert.True(r.GoalsAgainst < 7 * r.Played,
            $"{r.Club} conceded {r.GoalsAgainst} in {r.Played}: it played with no team"));
        Assert.Contains(group, r => r.GoalsFor > 0);
    }

    [Fact]
    public void Its_season_reads_as_the_four_tables_it_was_played_in()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        // one league, and the screen for it offers a table for each part of its season
        var second = Id(db, "Second Division");
        Assert.Equal("Second Division", game.LeagueFamilyName(second));
        Assert.Equal([("Group A", 6), ("Group B", 6), (Group1, 6), (Group2, 8)],
            game.LeaguePhases(second).Select(p => (p.Name, p.Clubs)));
        Assert.All(game.LeaguePhases(second), p => Assert.Equal(second, p.CompetitionId));
    }
}
