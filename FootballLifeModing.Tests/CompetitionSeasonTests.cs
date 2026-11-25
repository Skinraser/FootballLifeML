using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A competition's own season. The windows of the world do not agree — England plays July to June,
/// Brazil and Sweden a calendar year — so each league keeps the season it really plays, and ends
/// it on the day it plays its last match.
/// </summary>
public class CompetitionSeasonTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>One league of four clubs in a country whose season runs over the dates given.</summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Clubs) World(string starts, string ends, string first, string last,
                                                                                bool twoDivisions = false, bool splitBelow = false,
                                                                                bool playoffWithoutFinal = false)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L }, tx);
            var divisions = splitBelow ? new[] { ("Top Flight", 1), ("Second Flight North", 2), ("Second Flight South", 2) }
                : twoDivisions ? [("Top Flight", 1), ("Second Flight", 2)] : [("Top Flight", 1)];
            foreach (var (name, level) in divisions)
            {
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
                for (var c = 0; c < 4; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    if (level == 1) clubs.Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{name} {c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities)
                            values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (level == 1 ? 60 : 45) + c * 5 + i % 3);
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
            Season = new SeasonDates { Starts = starts, Ends = ends },
            Leagues = splitBelow
                ?
                [
                    // the second flight is two groups, and the rule sends the top flight's bottom two
                    // to the level, not to one of them: which group each joins is the career's to decide
                    new LeagueStructure
                    {
                        Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = first, Last = last },
                        Relegation = [new Movement { Places = [3, 4], To = "test-2" }],
                    },
                    new LeagueStructure
                    {
                        Id = "test-2a", Name = "Second Flight North", Source = ["Second Flight North"], Level = 2, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = first, Last = last },
                        Promotion = [new Movement { Places = [1], To = "test-1" }],
                    },
                    new LeagueStructure
                    {
                        Id = "test-2b", Name = "Second Flight South", Source = ["Second Flight South"], Level = 2, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = first, Last = last },
                        Promotion = [new Movement { Places = [1], To = "test-1" }],
                    },
                ]
                : twoDivisions
                ?
                [
                    new LeagueStructure
                    {
                        Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = first, Last = last },
                        Relegation = [new Movement { Places = playoffWithoutFinal ? [3, 4] : [4], To = "test-2" }],
                    },
                    new LeagueStructure
                    {
                        Id = "test-2", Name = "Second Flight", Source = ["Second Flight"], Level = 2, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = first, Last = last },
                        Promotion = [new Movement { Places = [1], To = "test-1" }],
                        // the second place up is played for by the next two, on no date the file
                        // gives (Serie B's and the National League's files have none)
                        Playoffs = playoffWithoutFinal
                            ? [new Playoff { For = "promotion", To = "test-1", Places = [2, 3], Format = "knockout" }]
                            : [],
                    },
                ]
                :
                [
                    new LeagueStructure
                    {
                        Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = first, Last = last },
                    },
                ],
        });
        return (tmp, db, structures, clubs);
    }

    /// <summary>A two-division country for other tests to borrow.</summary>
    internal static (TempDir Tmp, WorldDb Db, string Structures, List<long> Clubs) TwoDivisionWorld(int season) =>
        World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season + 1}-05-16", twoDivisions: true);

    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    [Fact]
    public void A_league_keeps_the_season_window_its_own_country_gives_it()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season + 1}-05-16");
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var mine = Assert.Single(game.CompetitionSeasons(season));
        Assert.Equal($"{season}-07-01", mine.Starts);
        Assert.Equal($"{season + 1}-06-30", mine.Ends);
        Assert.Equal(CareerGame.SeasonPlaying, mine.State);
        Assert.Null(mine.SettledOn);
    }

    /// <summary>
    /// A country that plays a calendar year says so in its own file, and that is the window its
    /// league keeps — not the career's July-to-June year.
    /// </summary>
    [Fact]
    public void A_calendar_year_country_keeps_a_calendar_year_season()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-01-15", $"{season}-12-10", $"{season}-02-07", $"{season}-11-28");
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var mine = Assert.Single(game.CompetitionSeasons(season));
        Assert.Equal($"{season}-01-15", mine.Starts);
        Assert.Equal($"{season}-12-10", mine.Ends);
    }

    /// <summary>
    /// The league's season ends on the day of its last match, while the career's own year still
    /// has months to run: a season end is a league's own event, not a date in the calendar.
    /// </summary>
    [Fact]
    public void A_league_settles_on_the_day_it_plays_its_last_match()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season}-10-17");
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var last = db.Connection.ExecuteScalar<string>("SELECT max(date) FROM fixture WHERE season = @s", new { s = season });
        for (var i = 0; i < 80; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
            if (string.CompareOrdinal(r.Date, last) > 0) break;
        }

        var mine = Assert.Single(game.CompetitionSeasons(season));
        Assert.Equal(CareerGame.SeasonSettled, mine.State);
        Assert.Equal(last, mine.SettledOn);
        // and the career's own year is nowhere near over
        Assert.True(string.CompareOrdinal(mine.SettledOn, $"{season + 1}-06-30") < 0);
    }

    /// <summary>
    /// A country's clubs change division on the day its own season ends, months before the
    /// career's year runs out — promotion is a thing that happens to a league, not a date.
    /// </summary>
    [Fact]
    public void A_country_moves_its_clubs_when_its_own_season_ends()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season}-10-17",
                                                 twoDivisions: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var last = db.Connection.ExecuteScalar<string>("SELECT max(date) FROM fixture WHERE season = @s", new { s = season });
        for (var i = 0; i < 120; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
            if (string.CompareOrdinal(r.Date, last) > 0) break;
        }

        var settledOn = db.Connection.ExecuteScalar<string?>(
            "SELECT settled_on FROM career_country_season WHERE season = @s", new { s = season });
        Assert.Equal(last, settledOn);
        // the second flight's champion is in the top flight now, and it is written down as a move
        var moves = game.Moves(season);
        Assert.Contains(moves, m => m.Up && m.To == "Top Flight");
        Assert.Contains(moves, m => !m.Up && m.To == "Second Flight");
        var up = moves.First(m => m.Up);
        Assert.Equal(up.ToId, db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @id", new { id = up.ClubId }));
    }

    /// <summary>
    /// A league that relegates into a level split into groups (Ukraine's Second League is Group A
    /// and Group B, and the First League's rule names the level) sends its clubs one to each
    /// group, so every group stays its size after each has sent its champion up.
    /// </summary>
    [Fact]
    public void Clubs_relegated_into_a_split_level_are_shared_between_its_groups()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season}-10-17",
                                                 splitBelow: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var last = db.Connection.ExecuteScalar<string>("SELECT max(date) FROM fixture WHERE season = @s", new { s = season });
        for (var i = 0; i < 120; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
            if (string.CompareOrdinal(r.Date, last) > 0) break;
        }

        var moves = game.Moves(season);
        var down = moves.Where(m => !m.Up).ToList();
        Assert.Equal(2, down.Count);
        Assert.Equal(["Second Flight North", "Second Flight South"], down.Select(m => m.To).Order());
        Assert.Equal(2, moves.Count(m => m.Up));
        var sizes = db.Connection.Rows<(string Name, long Clubs)>("""
            SELECT co.name, count(*) FROM club c JOIN competition co ON co.id = c.competition_id GROUP BY co.name
            """);
        Assert.All(sizes, s => Assert.Equal(4, s.Clubs));
    }

    /// <summary>
    /// A play-off its file gives no final date for is still played, in the weeks after the
    /// league's last match, and its winner goes up: the league above is not left a club short.
    /// </summary>
    [Fact]
    public void A_play_off_with_no_date_of_its_own_is_played_after_the_season_and_its_winner_goes_up()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season}-10-17",
                                                 twoDivisions: true, playoffWithoutFinal: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        for (var i = 0; i < 200; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
            // your season ending is a stop on the way, and the play-off comes after it
            if (string.CompareOrdinal(r.Date, $"{season + 1}-01-31") > 0) break;
        }

        var winner = db.Connection.ExecuteScalar<long?>("""
            SELECT winner_club_id FROM career_cup_tie WHERE cup = 'test-2-po1' AND season = @season ORDER BY round_no DESC LIMIT 1
            """, new { season });
        Assert.NotNull(winner);
        var moves = game.Moves(season);
        Assert.Contains(moves, m => m.ClubId == winner && m.Up && m.To == "Top Flight");
        Assert.Equal(2, moves.Count(m => m.Up));
        Assert.Equal(2, moves.Count(m => !m.Up));
    }

    /// <summary>
    /// Your league being over is not your career's year being over: a cup run or a European night
    /// can still be ahead of you, so the season does not close on your last league match.
    /// </summary>
    [Fact]
    public void Your_league_settling_writes_your_season_without_closing_the_year()
    {
        var season = Season;
        var (tmp, db, structures, clubs) = World($"{season}-07-01", $"{season + 1}-06-30", $"{season}-08-08", $"{season}-10-17");
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var last = db.Connection.ExecuteScalar<string>("SELECT max(date) FROM fixture WHERE season = @s", new { s = season });
        for (var i = 0; i < 80; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
            if (string.CompareOrdinal(r.Date, last) >= 0) break;
        }

        var row = db.Connection.QuerySingle<(long Position, string? Summary, string? ClosedOn)>(
            "SELECT position, summary, closed_on FROM career_season WHERE season = @s", new { s = season });
        Assert.InRange(row.Position, 1, 4);
        Assert.NotNull(row.Summary);
        Assert.Null(row.ClosedOn);
    }
}
