using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The play-offs that decide a champion: the liguilla a tournament ends in, and the final the
/// season's tournament winners meet in (CareerGame.Champions).
/// </summary>
public class ChampionPlayoffTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>A top flight of eight and a second tier of eight, with whatever phases the test wants.</summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> TopClubs) World(
        int season, SeasonPhases? top, SeasonPhases? second = null, int topRounds = 2,
        List<Movement>? relegation = null, List<Movement>? promotion = null, List<Playoff>? playoffs = null,
        ChampionPlayoff? champion = null)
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
                    Phases = top, Relegation = relegation ?? [], Champion = champion,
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

    [Fact]
    public void A_tournament_ends_in_a_play_off_its_best_four_enter()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Tournaments(Season, apertura: Liguilla($"{Season + 1}-01-09")));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var ties = Ties(db, "test-1-ch1");
        // four clubs: two semi-finals and a final
        Assert.Equal(2, ties.Count(t => t.Round == 0));
        Assert.Single(ties, t => t.Round == 1);
        var four = game.WorldTable("test-1", "Apertura").Take(4).Select(r => r.ClubId).ToHashSet();
        Assert.All(ties.Where(t => t.Round == 0), t => Assert.Contains(t.Home!.Value, four));
        Assert.All(ties.Where(t => t.Round == 0), t => Assert.Contains(t.Away!.Value, four));
        // and the club left at the end is the champion
        var champion = game.ChampionOf("test-1", "Apertura");
        Assert.Equal(ties.Single(t => t.Round == 1).Winner, champion);
        Assert.Contains(champion!.Value, four);
        // the Clausura has no play-off of its own, so nothing is drawn for it
        Assert.Null(game.ChampionOf("test-1", "Clausura"));
    }

    [Fact]
    public void A_champion_play_off_is_two_legs_a_round_where_the_file_says_so()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Tournaments(Season, apertura: Liguilla($"{Season + 1}-01-09")));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var legs = db.Connection.Query<(string Date, string? Second)>("""
            SELECT date, second_date FROM career_cup_tie WHERE cup = 'test-1-ch1'
            """).ToList();
        Assert.All(legs, t => Assert.NotNull(t.Second));
        // the final's second leg is the day the file names, and nothing is played after it
        Assert.Equal($"{Season + 1}-01-09", legs.Max(t => t.Second));
    }

    [Fact]
    public void The_best_placed_clubs_take_the_byes()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Tournaments(Season, apertura: Liguilla($"{Season + 1}-01-09", to: 6)));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var ties = Ties(db, "test-1-ch1");
        var byes = ties.Where(t => t.Round == 0 && t.Away == null).Select(t => t.Home!.Value).ToList();
        var top = game.WorldTable("test-1", "Apertura").Select(r => r.ClubId).ToList();
        // six clubs over three rounds: the first two are through to the semi-finals
        Assert.Equal(2, byes.Count);
        Assert.Equal(top.Take(2).ToHashSet(), byes.ToHashSet());
        Assert.Equal(2, ties.Count(t => t.Round == 0 && t.Away != null));
    }

    /// <summary>
    /// What each table of a season played in tournaments is marked with. A tournament's table
    /// leads into its own knockout and nothing else; the season's table settles relegation, and
    /// says so only once every tournament has been played and every knockout won.
    /// </summary>
    [Fact]
    public void Each_table_marks_what_it_decides_and_the_season_waits_until_it_is_decided()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Tournaments(Season, apertura: Liguilla($"{Season + 1}-01-09")),
            relegation: [new Movement { To = "test-2", Places = [8, 8] }]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // the Apertura's best four go into the Liguilla; the Clausura has no knockout of its own
        var apertura = game.TableMarks("test-1", "Apertura", null);
        Assert.Equal([1, 2, 3, 4], apertura.Select(m => m.Position));
        Assert.All(apertura, m => { Assert.Equal(CareerGame.PlaceKinds.Playoff, m.Kind); Assert.Null(m.Group); });
        Assert.Empty(game.TableMarks("test-1", "Clausura", null));
        // nothing on the season's table is decided yet
        Assert.Empty(game.TableMarks("test-1", null, null));

        PlayOut(game, clubs[0]);
        Assert.NotNull(game.ChampionOf("test-1", "Apertura"));
        Assert.Contains(game.TableMarks("test-1", null, null), m => m.Kind == CareerGame.PlaceKinds.Relegation && m.Position == 8);
        // and a tournament's table still leads only into its knockout
        Assert.DoesNotContain(game.TableMarks("test-1", "Apertura", null), m => m.Kind == CareerGame.PlaceKinds.Relegation);
    }

    /// <summary>Where the tournaments' winners meet for the title, each tournament's first place leads there.</summary>
    [Fact]
    public void A_tournaments_first_place_leads_into_the_final_between_the_winners()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season),
            champion: new ChampionPlayoff
            {
                Name = "Championship final", From = ChampionEntry.Winners, Format = "final2",
                Final = $"{Season + 1}-06-13",
            });
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        foreach (var t in new[] { "Apertura", "Clausura" })
        {
            var mark = Assert.Single(game.TableMarks("test-1", t, null));
            Assert.Equal((1, "Championship final"), (mark.Position, mark.Competition));
        }
    }

    [Fact]
    public void The_season_ends_with_the_tournament_winners_meeting()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season),
            champion: new ChampionPlayoff
            {
                Name = "Championship final", From = ChampionEntry.Winners, Format = "final2",
                Final = $"{Season + 1}-06-13",
            });
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var winners = new[] { "Apertura", "Clausura" }
            .Select(t => game.WorldTable("test-1", t)[0].ClubId).Distinct().ToList();
        var ties = Ties(db, "test-1-ch");
        var final = ties.Single(t => t.Round == 0);
        if (winners.Count == 2)
        {
            Assert.Equal(winners.ToHashSet(), new[] { final.Home!.Value, final.Away!.Value }.ToHashSet());
            Assert.Contains(final.Winner!.Value, winners);
        }
        // one club winning both tournaments is champion with nobody to play
        else Assert.Equal(winners[0], final.Winner);
        Assert.Equal(final.Winner, game.ChampionOf("test-1"));
    }

    [Fact]
    public void The_season_table_leader_waits_at_the_final()
    {
        var (tmp, db, structures, clubs) = World(Season, Tournaments(Season),
            champion: new ChampionPlayoff
            {
                Name = "Championship play-off", From = ChampionEntry.Winners, Annual = 1, Format = "final2",
                Final = $"{Season + 1}-06-13",
            });
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var ties = Ties(db, "test-1-ch");
        var best = game.WorldTable("test-1")[0].ClubId;
        var winners = new[] { "Apertura", "Clausura" }
            .Select(t => game.WorldTable("test-1", t)[0].ClubId).Distinct().ToHashSet();
        // the two tournament winners settle between them who goes up against the season's best record
        var semi = ties.Single(t => t.Round == 0);
        Assert.Equal(winners, new[] { semi.Home, semi.Away }.OfType<long>().ToHashSet());
        var final = ties.Single(t => t.Round == 1);
        // which is where that club comes in, at home in the first leg — unless it won a tournament
        // itself and is already through, and then there is nobody left for it to play
        var expected = new[] { best, semi.Winner!.Value }.Distinct().ToList();
        Assert.Equal(best, final.Home);
        Assert.Equal(expected.Count == 2 ? semi.Winner : null, final.Away);
        Assert.Equal(final.Winner, game.ChampionOf("test-1"));
    }

    [Fact]
    public void A_champion_play_off_of_yours_is_a_match_you_play()
    {
        var (tmp, db, structures, clubs) = World(Season,
            Tournaments(Season, apertura: Liguilla($"{Season + 1}-01-09", to: 8)));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the strongest club of the test world is the last one, so it will reach the liguilla
        game.Start("Manager", clubs[^1]);
        PlayOut(game, clubs[^1]);

        var yours = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE cup = 'test-1-ch1' AND (home_club_id = @club OR away_club_id = @club)
            """, new { club = clubs[^1] });
        Assert.True(yours > 0, "a club that reaches the liguilla plays its ties as fixtures of its own");
    }

    [Fact]
    public void A_promotion_play_off_waits_for_the_last_league_match_even_when_it_is_yours()
    {
        // the semi-finals fall on the league's own last day: final − 7 days
        var playoff = new Playoff { For = "promotion", Places = [3, 6], Final = $"{Season + 1}-05-22" };
        var (tmp, db, structures, _) = World(Season, null, playoffs: [playoff]);
        using var _t = tmp;
        using var _d = db;
        var club = db.Connection.ExecuteScalar<long>(
            "SELECT c.id FROM club c JOIN competition k ON k.id = c.competition_id WHERE k.name = 'Second Flight' LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);

        var ties = Ties(db, "test-2-po1");
        Assert.Equal(2, ties.Count(t => t.Round == 0));
        Assert.Single(ties, t => t.Round == 1);

        // the field is the table as it finished, not as it stood with your last match still to play
        var four = game.WorldTable("test-2").Where(r => r.Position is >= 3 and <= 6).Select(r => r.ClubId).ToHashSet();
        Assert.All(ties.Where(t => t.Round == 0), t => Assert.Contains(t.Home!.Value, four));
        Assert.All(ties.Where(t => t.Round == 0), t => Assert.Contains(t.Away!.Value, four));
        // the final is between the two clubs that came through, never a bye for whichever semi
        // happened to be settled first
        var final = ties.Single(t => t.Round == 1);
        Assert.NotNull(final.Home);
        Assert.NotNull(final.Away);
        Assert.NotNull(final.Winner);
        Assert.Equal(ties.Where(t => t.Round == 0).Select(t => t.Winner).ToHashSet(),
                     new[] { final.Home, final.Away }.ToHashSet());

        // and nothing was drawn before the league had finished playing
        // the next season is laid out as soon as this one settles, so this asks about this one
        var lastLeagueDay = db.Connection.ExecuteScalar<string>("""
            SELECT max(date) FROM fixture f JOIN competition k ON k.id = f.competition_id
            WHERE k.name = 'Second Flight' AND f.season = @s
            """, new { s = Season });
        var drawn = db.Connection.ExecuteScalar<string>(
            "SELECT min(date) FROM career_cup_tie WHERE cup = 'test-2-po1' AND round_no = 0");
        // the file would have drawn it on the league's last day, with that match of yours still to
        // play. It moves a whole week instead, so it keeps the day of the week it is played on.
        Assert.True(string.CompareOrdinal(drawn, lastLeagueDay) > 0,
            $"the play-off was drawn on {drawn}, before the league had finished playing on {lastLeagueDay}");
        Assert.Equal(DateOnly.Parse(lastLeagueDay).AddDays(7), DateOnly.Parse(drawn));
    }
}
