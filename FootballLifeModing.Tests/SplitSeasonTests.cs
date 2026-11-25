using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A league played in two phases: everyone plays everyone, then the table splits into groups that
/// play themselves again, carrying in what the first phase gave them.
/// </summary>
public class SplitSeasonTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    internal static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>A top flight of eight and a second tier of eight, with whatever phases the test wants.</summary>
    internal static (TempDir Tmp, WorldDb Db, string Structures, List<long> TopClubs) World(
        int season, SeasonPhases? top, SeasonPhases? second = null, int topRounds = 2,
        List<Movement>? relegation = null, List<Movement>? promotion = null, List<Playoff>? playoffs = null,
        string? lastDate = null, List<Playoff>? topPlayoffs = null)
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
                    Phases = top, Relegation = relegation ?? [], Playoffs = topPlayoffs ?? [],
                    Dates = new MatchDates { First = $"{season}-08-08", Last = lastDate ?? $"{season + 1}-05-16" },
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

    internal static void PlayOut(CareerGame game, long club)
    {
        for (var i = 0; i < 500; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    internal static SeasonPhases Split(string carry, params (string Name, int From, int To, int Rounds)[] groups) => new()
    {
        Kind = PhaseKinds.Split,
        Carry = carry,
        Groups = groups.Select(g => new PhaseGroup { Name = g.Name, Places = [g.From, g.To], Rounds = g.Rounds }).ToList(),
    };

    [Fact]
    public void The_league_plays_everyone_then_splits_into_its_groups()
    {
        var phases = Split(PhaseCarry.Full, ("Championship group", 1, 4, 1), ("Relegation group", 5, 8, 1));
        var (tmp, db, structures, clubs) = World(Season, phases);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // the first phase is laid out at once; the groups only once it is over
        var competition = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        Assert.Equal(56, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE competition_id = @c AND phase IS NULL", new { c = competition }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE competition_id = @c AND phase IS NOT NULL", new { c = competition }));

        PlayOut(game, clubs[0]);

        // four clubs meeting once is six matches, in each of the two groups
        var byPhase = db.Connection.Query<(string Phase, long Count)>("""
            SELECT phase, count(*) FROM fixture WHERE competition_id = @c AND phase IS NOT NULL GROUP BY phase
            """, new { c = competition }).ToDictionary(x => x.Phase, x => x.Count);
        Assert.Equal(6, byPhase["Championship group"]);
        Assert.Equal(6, byPhase["Relegation group"]);
        // the groups are played after the regular phase, never before
        // the next season is laid out as soon as this one settles, so these ask about this one
        var regularEnd = db.Connection.ExecuteScalar<string>(
            "SELECT max(date) FROM fixture WHERE competition_id = @c AND season = @s AND phase IS NULL",
            new { c = competition, s = Season });
        var groupStart = db.Connection.ExecuteScalar<string>(
            "SELECT min(date) FROM fixture WHERE competition_id = @c AND season = @s AND phase IS NOT NULL",
            new { c = competition, s = Season });
        Assert.True(string.CompareOrdinal(groupStart, regularEnd) > 0, $"{groupStart} is not after {regularEnd}");
    }

    [Fact]
    public void The_table_shows_each_group_in_turn_with_what_it_carried_in()
    {
        var phases = Split(PhaseCarry.Full, ("Championship group", 1, 4, 1), ("Relegation group", 5, 8, 1));
        var (tmp, db, structures, clubs) = World(Season, phases);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var table = game.WorldTable("test-1");
        Assert.Equal(8, table.Count);
        // the championship group takes the first four places, whatever its clubs scored
        Assert.All(table.Take(4), r => Assert.Equal("Championship group", r.Group));
        Assert.All(table.Skip(4), r => Assert.Equal("Relegation group", r.Group));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], table.Select(r => r.Position).ToArray());
        // only the points come over: the matches counted are the group's own three, and the
        // points are what the club brought plus what it took in them
        Assert.All(table, r => Assert.Equal(3, r.Played));
        Assert.All(table, r => Assert.True(r.Points >= r.Won * 3 + r.Drawn, "it carried nothing in"));
        var brought = game.Table(db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'"),
                                 regularOnly: true).ToDictionary(r => r.ClubId, r => r.Points);
        Assert.All(table, r => Assert.Equal(brought[r.ClubId] + r.Won * 3 + r.Drawn, r.Points));
        // each group is in its own order
        foreach (var group in table.GroupBy(r => r.Group))
            Assert.Equal(group.Select(r => r.Points).OrderByDescending(p => p), group.Select(r => r.Points));
    }

    [Fact]
    public void Halved_carry_takes_half_the_points_in_and_none_takes_nothing()
    {
        foreach (var (carry, expected) in new[] { (PhaseCarry.Halved, "halved"), (PhaseCarry.None, "none") })
        {
            var phases = Split(carry, ("Championship group", 1, 4, 1), ("Relegation group", 5, 8, 1));
            var (tmp, db, structures, clubs) = World(Season, phases);
            using var _t = tmp;
            using var _d = db;
            var game = new CareerGame(db, structures);
            game.Start("Manager", clubs[0]);

            // the regular phase's points, taken just before the split
            PlayOut(game, clubs[0]);
            var carried = db.Connection.Query<(long Club, long Points)>(
                "SELECT club_id, points FROM career_phase_carry").ToDictionary(x => x.Club, x => x.Points);
            var regular = game.Table(db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'"), regularOnly: true);

            foreach (var row in regular)
                Assert.Equal(expected == "none" ? 0 : row.Points / 2, carried[row.ClubId]);
            // whatever the rule, the matches themselves never come over: the group's table counts
            // the group's own three
            Assert.All(game.WorldTable("test-1"), r => Assert.Equal(3, r.Played));
        }
    }

    [Fact]
    public void A_group_that_counts_only_its_own_clubs_strikes_out_the_rest_before_halving()
    {
        // Moldova's championship group: what the six took off the two who went down is struck
        // out, and what they took off each other is halved
        var phases = Split(PhaseCarry.Halved, ("Championship group", 1, 6, 1));
        phases.Groups[0].Among = true;
        var (tmp, db, structures, clubs) = World(Season, phases);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var competition = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        var regular = game.Table(competition, regularOnly: true);
        var six = regular.Take(6).Select(r => r.ClubId).ToHashSet();
        var carried = db.Connection.Query<(long Club, long Points, long Played)>(
            "SELECT club_id, points, played FROM career_phase_carry").ToDictionary(x => x.Club, x => (x.Points, x.Played));
        Assert.Equal(six, carried.Keys.ToHashSet());

        // counted by hand off the regular phase's own results, group clubs only
        var among = db.Connection.Query<(long Home, long Away, long Hg, long Ag)>(
            "SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture " +
            "WHERE competition_id = @c AND season = @s AND phase IS NULL", new { c = competition, s = Season })
            .Where(f => six.Contains(f.Home) && six.Contains(f.Away)).ToList();
        foreach (var club in six)
        {
            var mine = among.Where(f => f.Home == club || f.Away == club).ToList();
            var points = mine.Sum(f =>
            {
                var (me, them) = f.Home == club ? (f.Hg, f.Ag) : (f.Ag, f.Hg);
                return me > them ? 3 : me == them ? 1 : 0;
            });
            Assert.Equal(points / 2, carried[club].Points);
            // the matches are not carried, only what they were worth
            Assert.Equal(0, carried[club].Played);
            // and the points really are less than halving the whole phase would have given
            Assert.True(points < regular.First(r => r.ClubId == club).Points,
                "the matches against the clubs that went down were not struck out");
        }
    }

    [Fact]
    public void A_group_can_say_what_it_takes_in_where_the_stage_says_otherwise()
    {
        // Moldova: the championship group carries half of what the six took off each other, the
        // relegation group starts everyone at nothing
        var phases = Split(PhaseCarry.Halved, ("Championship group", 1, 6, 1), ("Relegation group", 7, 8, 1));
        phases.Groups[0].Among = true;
        phases.Groups[1].Carry = PhaseCarry.None;
        var (tmp, db, structures, clubs) = World(Season, phases);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var competition = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        var regular = game.Table(competition, regularOnly: true);
        var carried = db.Connection.Query<(long Club, string Phase, long Points, long Played)>(
            "SELECT club_id, phase, points, played FROM career_phase_carry").ToList();
        // the two who went down bring nothing, however many points they had
        var down = carried.Where(x => x.Phase == "Relegation group").ToList();
        Assert.Equal(2, down.Count);
        Assert.All(down, x => Assert.Equal(0, x.Points));
        Assert.All(down, x => Assert.Equal(0, x.Played));
        // and they really did have something to lose (a bottom club can finish on nothing)
        Assert.Contains(down, x => regular.First(r => r.ClubId == x.Club).Points > 0);
        // and the six above still carry what they took off each other: five opponents twice over,
        // out of the seven the regular phase gave them
        var up = carried.Where(x => x.Phase == "Championship group").ToList();
        Assert.Equal(6, up.Count);
        Assert.All(up, x => Assert.Equal(0, x.Played));
        Assert.Contains(up, x => x.Points > 0);
    }

    [Fact]
    public void A_group_can_take_clubs_from_the_league_below()
    {
        // Moldova's promotion/relegation group: the top flight's bottom two against four of the
        // division below, owned by the lower league
        var top = Split(PhaseCarry.Halved, ("Championship group", 1, 6, 1));
        var second = new SeasonPhases
        {
            Kind = PhaseKinds.Split,
            Carry = PhaseCarry.None,
            Groups =
            [
                new PhaseGroup
                {
                    Name = "Promotion group", Places = [1, 4], Rounds = 1,
                    Join = [new PhaseJoin { League = "test-1", Places = [7, 8] }],
                },
                new PhaseGroup { Name = "Lower group", Places = [5, 8], Rounds = 1 },
            ],
        };
        var (tmp, db, structures, clubs) = World(Season, top, second);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var second_ = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Second Flight'");
        var promotion = db.Connection.Query<(long Home, long Away)>("""
            SELECT home_club_id, away_club_id FROM fixture WHERE competition_id = @c AND phase = 'Promotion group'
            """, new { c = second_ }).ToList();
        // six clubs meeting once is fifteen matches
        Assert.Equal(15, promotion.Count);
        var inGroup = promotion.SelectMany(p => new[] { p.Home, p.Away }).Distinct().ToList();
        Assert.Equal(6, inGroup.Count);
        // two of them are the top flight's bottom two
        var fromTop = inGroup.Where(c => clubs.Contains(c)).ToList();
        Assert.Equal(2, fromTop.Count);
        var topRegular = game.Table(db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'"), regularOnly: true);
        Assert.Equal(topRegular.Skip(6).Select(r => r.ClubId).ToHashSet(), fromTop.ToHashSet());

        // and those two play no group of their own league
        Assert.All(fromTop, c => Assert.Equal(0, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM career_phase_carry WHERE club_id = @c AND competition_id <> @second
            """, new { c, second = second_ })));

        // in the top flight's own table they keep the record the regular phase left them with,
        // below the six that played the championship group
        var topTable = game.WorldTable("test-1");
        Assert.Equal(8, topTable.Count);
        Assert.All(topTable.Take(6), r => Assert.Equal("Championship group", r.Group));
        Assert.All(topTable.Skip(6), r => Assert.Null(r.Group));
        Assert.All(topTable.Skip(6), r => Assert.Equal(14, r.Played));
        Assert.Equal(fromTop.ToHashSet(), topTable.Skip(6).Select(r => r.ClubId).ToHashSet());
    }

    [Fact]
    public void A_league_without_phases_is_one_table_as_before()
    {
        var (tmp, db, structures, clubs) = World(Season, null);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var table = game.WorldTable("test-1");
        Assert.All(table, r => Assert.Null(r.Group));
        Assert.All(table, r => Assert.Equal(14, r.Played));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_phase_carry"));
    }

    [Fact]
    public void The_table_sends_clubs_up_and_down_at_the_turn_of_the_season()
    {
        var (tmp, db, structures, clubs) = World(Season, null,
            relegation: [new Movement { To = "test-2", Places = [7, 8] }],
            promotion: [new Movement { To = "test-1", Places = [1, 2] }]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var top = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Top Flight'");
        var second = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Second Flight'");
        var down = game.Table(top).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        var up = game.Table(second).Take(2).Select(r => r.ClubId).ToHashSet();

        var moves = game.Moves(Season);
        Assert.Equal(4, moves.Count);
        Assert.Equal(up, moves.Where(m => m.Up).Select(m => m.ClubId).ToHashSet());
        Assert.Equal(down, moves.Where(m => !m.Up).Select(m => m.ClubId).ToHashSet());

        game.NextSeason();
        // the leagues keep their size, and everyone is where the table put them
        Assert.Equal(8, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM club WHERE competition_id = @c", new { c = top }));
        Assert.Equal(8, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM club WHERE competition_id = @c", new { c = second }));
        Assert.All(up, c => Assert.Equal(top, db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c", new { c })));
        Assert.All(down, c => Assert.Equal(second, db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c", new { c })));
    }

    [Fact]
    public void A_play_off_decides_the_last_place_up()
    {
        // the second flight's 2nd to 5th play a knockout; the winner goes up
        var playoff = new Playoff
        {
            For = "promotion", To = "test-1", Places = [2, 5], Format = "semis1-final1", Final = $"{Season + 1}-06-02",
        };
        var (tmp, db, structures, clubs) = World(Season, null,
            relegation: [new Movement { To = "test-2", Places = [8, 8] }],
            promotion: [new Movement { To = "test-1", Places = [1, 1] }],
            playoffs: [playoff]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        // four clubs, so two semi-finals and a final
        var ties = db.Connection.Query<(string Round, long Count)>("""
            SELECT round, count(*) FROM career_cup_tie WHERE cup = 'test-2-po1' GROUP BY round
            """).ToDictionary(x => x.Round, x => x.Count);
        Assert.Equal(2, ties["po-semi"]);
        Assert.Equal(1, ties["po-final"]);

        var second = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Second Flight'");
        var table = game.Table(second).Select(r => r.ClubId).ToList();
        // the semi-finals are seeded by place: 2nd v 5th and 3rd v 4th
        var semis = db.Connection.Query<(long Home, long Away)>("""
            SELECT home_club_id, away_club_id FROM career_cup_tie WHERE cup = 'test-2-po1' AND round = 'po-semi' ORDER BY slot
            """).ToList();
        Assert.Equal((table[1], table[4]), semis[0]);
        Assert.Equal((table[2], table[3]), semis[1]);

        var winner = db.Connection.ExecuteScalar<long>("""
            SELECT winner_club_id FROM career_cup_tie WHERE cup = 'test-2-po1' AND round = 'po-final'
            """);
        var moves = game.Moves(Season);
        Assert.Contains(moves, m => m.ClubId == winner && m.Up && m.Why.Contains("play-off"));
        // the champion goes up as well, and only those two
        Assert.Equal(2, moves.Count(m => m.Up));
        Assert.Contains(moves, m => m.ClubId == table[0] && m.Up);
    }

    /// <summary>
    /// A league that splits still finishes inside its own season. The groups used to be given a
    /// fresh ten weeks starting after the last match played, which put them past the end of the
    /// season when the first phase had used the year up.
    /// </summary>
    [Fact]
    public void The_groups_it_splits_into_are_played_inside_its_own_season()
    {
        var phases = Split(PhaseCarry.Full, ("Championship group", 1, 4, 1), ("Relegation group", 5, 8, 1));
        // the league plays right up to the end of its own season, leaving the split no room after
        // it: the groups have to be fitted inside the season, not given fresh weeks beyond it
        var (tmp, db, structures, clubs) = World(Season, phases, lastDate: $"{Season + 1}-06-26");
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var past = db.Connection.Query<(string Name, string Date, string Ends)>("""
            SELECT co.name, f.date, cs.ends FROM fixture f
            JOIN career_competition_season cs ON cs.competition_id = f.competition_id AND cs.season = f.season
            JOIN competition co ON co.id = f.competition_id
            WHERE f.date > cs.ends
            """).ToList();
        Assert.True(past.Count == 0,
            $"these are played after their own season ends: {string.Join(", ", past.Take(3).Select(x => $"{x.Name} {x.Date} > {x.Ends}"))}");
    }
}
