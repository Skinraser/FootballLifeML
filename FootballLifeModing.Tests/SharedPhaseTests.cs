using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Moldova's shape: a top flight of eight whose bottom two drop into a phase played with four
/// clubs of the division below, which is itself two groups of six. Who comes up and who goes down
/// is settled in that shared group, not on either league's own table.
/// </summary>
public class SharedPhaseTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    const string Group1 = "Phase II Group 1";

    /// <summary>A top flight of eight and two second-tier groups of six, wired as Moldova's are.</summary>
    internal static (TempDir Tmp, WorldDb Db, string Structures, List<long> Top) World(bool playoff = false, bool reserve = false)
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

        // the strongest club of the second tier is the top flight's own reserve side, so it can
        // never take a place in the league its first team plays in
        if (reserve)
            db.Connection.Execute(
                "UPDATE club SET parent_club_id = (SELECT id FROM club WHERE name = 'Top Flight 0') WHERE name = 'Second B 5'");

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
                    // the top six play on for the title; the bottom two go into the shared group
                    Phases = new SeasonPhases
                    {
                        Kind = PhaseKinds.Split, Carry = PhaseCarry.Halved,
                        Groups = [new PhaseGroup { Name = "Championship group", Places = [1, 6], Rounds = 1 }],
                    },
                    // whoever of that group does not take one of the two top-flight places goes down
                    Relegation = [new Movement { To = "t-2a", Places = [1, 6], Group = Group1, In = "t-2a" }],
                },
                new LeagueStructure
                {
                    Id = "t-2a", Name = "Second A", Source = ["Second A"], Level = 2, Clubs = 6, Rounds = 2, Bottom = true,
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                    Phases = new SeasonPhases
                    {
                        Kind = PhaseKinds.Split, Carry = PhaseCarry.None,
                        Groups =
                        [
                            new PhaseGroup
                            {
                                Name = Group1, Places = [1, 2], Rounds = 1,
                                Join = [new PhaseJoin { League = "t-2b", Places = [1, 2] }, new PhaseJoin { League = "t-1", Places = [7, 8] }],
                            },
                            new PhaseGroup
                            {
                                Name = "Phase II Group 2", Places = [3, 6], Rounds = 1,
                                Join = [new PhaseJoin { League = "t-2b", Places = [3, 6] }],
                            },
                        ],
                    },
                    Promotion = [new Movement { To = "t-1", Places = [1, 1], Group = Group1 }],
                    // the second place up is played for by the five of the shared group that did
                    // not win it together with the five best of the other group: Moldova's Phase III
                    Playoffs = playoff
                        ?
                        [
                            new Playoff
                            {
                                For = "promotion", To = "t-1", Places = [2, 6], Group = Group1, Format = "knockout",
                                Final = $"{Season + 1}-05-27",
                                Join = [new GroupEntry { Group = "Phase II Group 2", Places = [1, 5] }],
                            },
                        ]
                        : [],
                },
                new LeagueStructure
                {
                    Id = "t-2b", Name = "Second B", Source = ["Second B"], Level = 2, Clubs = 6, Rounds = 2, Bottom = true,
                    Dates = new MatchDates { First = $"{Season}-08-08", Last = $"{Season + 1}-05-16" },
                },
            ],
            // the two second-tier leagues are halves of one competition of twelve, dealt again
            // each season rather than leagues a club belongs to
            Groups = [new LeagueGroup { Id = "t-2", Level = 2, Leagues = ["t-2a", "t-2b"], KeepSizes = true }],
        });
        return (tmp, db, structures, top);
    }

    /// <summary>
    /// Plays your season to its end. A test about the season itself passes <paramref name="keepTheJob"/>:
    /// a board's patience is its own (CareerGame.Patience), and an auto-picked weak side can run
    /// out of it, so the board is held at half confidence and you see the season out.
    /// </summary>
    internal static void PlayOut(CareerGame game, long club, WorldDb? keepTheJob = null)
    {
        // a day at a time when holding the board, or confidence would fall inside one long run
        for (var i = 0; i < (keepTheJob == null ? 800 : 1200); i++)
        {
            // held at half: a single bad day cannot take it from there past any board's patience
            keepTheJob?.Connection.Execute("UPDATE career SET board_confidence = max(board_confidence, 50)");
            var r = keepTheJob == null ? game.Continue() : game.ContinueStep();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    internal static long Id(WorldDb db, string name) =>
        db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = @name", new { name });

    [Fact]
    public void The_shared_group_holds_both_divisions_and_settles_who_belongs_where()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        var secondA = Id(db, "Second A");
        var topFlight = Id(db, "Top Flight");
        var group = game.Table(secondA, phase: Group1);

        // six clubs: two from each second-tier group and the top flight's bottom two
        Assert.Equal(6, group.Count);
        var fromTop = game.Table(topFlight, regularOnly: true).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        Assert.Equal(2, group.Count(r => fromTop.Contains(r.ClubId)));
        Assert.All(group, r => Assert.True(r.Played > 0, $"{r.Club} played none of the shared group"));

        // the champion of that group takes a top-flight place, and everyone else of it goes down
        var moves = game.Moves(Season);
        var champion = group[0].ClubId;
        if (fromTop.Contains(champion))
            Assert.DoesNotContain(moves, m => m.ClubId == champion);     // a top-flight club simply stays up
        else
            Assert.Contains(moves, m => m.ClubId == champion && m.Up && m.To == "Top Flight");
        // nobody of the group is sent somewhere they already are
        Assert.All(moves, m => Assert.NotEqual(m.FromId, m.ToId));
    }

    [Fact]
    public void The_main_season_of_the_division_owning_the_shared_group_is_its_own_clubs_only()
    {
        // the borrowed clubs play their first match of this competition in the shared group, so
        // reading the opening phase off the clubs made that group part of the main season: its
        // visitors joined the table and its matches were added to the records of the hosts
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        var secondA = Id(db, "Second A");
        var fromTop = game.Table(Id(db, "Top Flight"), regularOnly: true).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        var main = game.Table(secondA, regularOnly: true);
        Assert.DoesNotContain(main, r => fromTop.Contains(r.ClubId));
        Assert.DoesNotContain(main, r => r.Group == Group1);
    }

    [Fact]
    public void A_club_playing_a_group_the_division_above_owns_still_sees_it_on_its_calendar()
    {
        // Moldova's second phase belongs to the Super Liga's competition, and a Liga 1 club sent
        // into it would see nothing on its calendar for half a season while its matches were
        // played for it. A club's fixtures are its own, whichever league's competition they are
        // filed under.
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        var secondA = Id(db, "Second A");
        // the group belongs to the second tier here, and the top flight's bottom two come down
        // into it — the same borrowing as Moldova's, the other way round
        var fromTop = game.Table(Id(db, "Top Flight"), regularOnly: true).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        var shared = game.Table(secondA, phase: Group1).First(r => fromTop.Contains(r.ClubId));

        var calendar = game.Fixtures(shared.ClubId);
        var itsOwn = calendar.Count(f => f.Competition == "Top Flight");
        var borrowed = calendar.Count(f => f.Competition == "Second A");
        Assert.True(itsOwn > 0, "its own league's matches are missing from its calendar");
        Assert.True(borrowed > 0, "the group the other division owns is missing from its calendar");
        // and every one of them really is a match of this club
        Assert.All(calendar, f => Assert.True(f.HomeId == shared.ClubId || f.AwayId == shared.ClubId,
            $"{f.Home} v {f.Away} is not a match of this club"));
    }

    [Fact]
    public void The_group_the_other_division_owns_is_listed_among_its_competitions()
    {
        // the league screen is built from this list, so a club whose season is being decided in
        // a group another league owns has to find that group here, or it cannot look at the
        // table it is being judged on
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the weakest club of the top flight, so it is the one that falls into the shared group
        var fell = top[0];
        game.Start("Manager", fell, seed: 7);
        PlayOut(game, fell, keepTheJob: db);

        var shared = game.Table(Id(db, "Second A"), phase: Group1).Select(r => r.ClubId).ToHashSet();
        Assert.Contains(fell, shared);             // or the test would prove nothing

        var listed = game.MyCompetitions().Where(x => x.Kind == "league").ToList();
        Assert.Contains(listed, x => x.Name == "Top Flight");   // its own league
        Assert.Contains(listed, x => x.Name == "Second A");     // and the group it is really playing in

        // and picking that one reads its stages, not your own league's: the screen asks by id,
        // so the group it is playing in is there to be looked at
        var other = listed.First(x => x.Name == "Second A");
        var theirs = game.LeaguePhases(long.Parse(other.Id)).Select(p => p.Name).ToList();
        var ours = game.LeaguePhases(Id(db, "Top Flight")).Select(p => p.Name).ToList();
        Assert.Contains(Group1, theirs);
        Assert.DoesNotContain(Group1, ours);
        // and its table is the group's own, with the clubs that played it
        var table = game.Table(long.Parse(other.Id), phase: Group1);
        Assert.Contains(table, r => r.ClubId == fell);

        // those matches are yours to play, not the world's to simulate for you. The world skips
        // your own league; a group another league owns has to be skipped too, or the career never
        // stops to ask you and the match is over before you see it.
        var simulated = db.Connection.Query<(string Date, string Home, string Away)>("""
            SELECT f.date, h.name, a.name FROM fixture f
            JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE f.played_by = 'world' AND (f.home_club_id = @club OR f.away_club_id = @club)
            """, new { club = fell })
            .Select(x => $"{x.Date} {x.Home} v {x.Away}").ToList();
        Assert.True(simulated.Count == 0, $"the world played your matches: {string.Join("; ", simulated)}");
    }

    [Fact]
    public void A_play_off_is_read_like_any_other_knockout_so_its_ties_can_be_looked_at()
    {
        // the world screen shows a play-off's schedule from the calendar; its football comes from
        // the same place a cup's does, so asking for it by id has to give the rounds and the ties
        var (tmp, db, structures, top) = World(playoff: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        PlayOut(game, top[0]);

        var view = game.Cup("t-2a-po1");
        Assert.NotNull(view);
        Assert.NotEmpty(view!.Rounds);
        Assert.Contains(view.Rounds, r => r.Ties.Count > 0);
    }

    [Fact]
    public void Winning_a_bracket_the_division_above_owns_is_a_promotion_not_a_relegation()
    {
        // Moldova's bracket belongs to the Super Liga, and its stages send winners to the Super
        // Liga and losers to Liga 1. Whether that is up or down is the club's own business: the
        // same move keeps a Super Liga club where it is and takes a Liga 1 club up.
        var (tmp, db, structures, top) = World(playoff: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        PlayOut(game, top[0]);

        var topFlight = Id(db, "Top Flight");
        foreach (var m in game.Moves(Season).Where(m => m.Why.Contains("play-off") || m.Why.Contains("won the")))
            Assert.Equal(m.ToId == topFlight, m.Up);
    }

    [Fact]
    public void The_board_judges_the_group_you_ended_in_and_what_became_of_you()
    {
        // a club that ends in a group is judged in it, not against the whole league; and whatever
        // the table says, going up or down is what the board really answers to
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        PlayOut(game, top[0], keepTheJob: db);

        var season = game.Seasons().First();
        var row = db.Connection.QuerySingle<(long Position, string Summary)>(
            "SELECT position, summary FROM career_season WHERE season = @s", new { s = season });
        var moved = game.Moves(Season).FirstOrDefault(m => m.ClubId == top[0]);
        var table = game.Table(Id(db, "Top Flight"));
        var mine = table.First(r => r.ClubId == top[0]);

        if (mine.Group is { Length: > 0 } g)
        {
            // the place written down is the place in that group, and the group is named
            var inGroup = table.Where(r => r.Group == g).ToList();
            Assert.Equal(inGroup.FindIndex(r => r.ClubId == top[0]) + 1, (int)row.Position);
            Assert.Contains(g, row.Summary);
        }
        if (moved != null)
            Assert.Contains(moved.Up ? "you went up" : "you went down", row.Summary);
    }

    [Fact]
    public void A_top_flight_club_that_wins_the_shared_group_stays_up_and_the_others_go_down()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        var secondA = Id(db, "Second A");
        var topFlight = Id(db, "Top Flight");
        var group = game.Table(secondA, phase: Group1).Select(r => r.ClubId).ToList();
        var fromTop = game.Table(topFlight, regularOnly: true).TakeLast(2).Select(r => r.ClubId).ToHashSet();
        var moves = game.Moves(Season);

        // every top-flight club of the group that didn't take the one place on offer drops
        foreach (var club in fromTop.Where(c => c != group[0]))
            Assert.Contains(moves, m => m.ClubId == club && !m.Up && m.To == "Second A");
        // and the top six, who played the championship group, are not touched by any of it
        var six = game.Table(topFlight, phase: "Championship group").Select(r => r.ClubId).ToHashSet();
        Assert.All(moves.Where(m => six.Contains(m.ClubId)), m => Assert.True(m.Up, "a championship-group club went down"));
    }

    [Fact]
    public void The_second_tiers_own_table_sends_nobody_up_on_its_own()
    {
        var (tmp, db, structures, top) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        // promotion is read off the shared group, so topping Second A's own table is not enough
        var secondA = Id(db, "Second A");
        var ownTable = game.Table(secondA).Select(r => r.ClubId).ToList();
        var group = game.Table(secondA, phase: Group1).Select(r => r.ClubId).ToList();
        var up = game.Moves(Season).Where(m => m.Up && m.To == "Top Flight").Select(m => m.ClubId).ToList();
        Assert.All(up, club => Assert.Contains(club, group));
        Assert.True(up.Count <= 1, "only one place is taken straight from the group");
        Assert.NotEmpty(ownTable);
    }

    /// <summary>
    /// The country settles on the day its play-off is decided, even when its leagues all settled
    /// before it and nothing else of the play-off was played that day: its winner goes up and the
    /// season's moves are made. Seed 13 is a season where that is how it fell out.
    /// </summary>
    [Fact]
    public void A_country_settles_once_its_play_off_is_won_whatever_else_was_played_that_day()
    {
        var (tmp, db, structures, top) = World(playoff: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 13);
        PlayOut(game, top[0]);

        Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_country_season") > 0, "the country never settled");
        var winner = db.Connection.ExecuteScalar<long?>("""
            SELECT winner_club_id FROM career_cup_tie WHERE cup = 't-2a-po1' ORDER BY round_no DESC LIMIT 1
            """);
        Assert.NotNull(winner);
        // the winner plays in the top flight next season: a club from below goes up, and a top-flight
        // club that came through the play-off stays where it is. Which of the two it is depends on how
        // the season's matches fell, so both are checked — on the moves, since by now a promoted
        // club already belongs to the league it went up to
        var moved = game.Moves(Season).FirstOrDefault(m => m.ClubId == winner);
        if (moved != null)
            Assert.True(moved.Up && moved.To == "Top Flight", $"the play-off winner went {moved.From} -> {moved.To}");
        else
            Assert.Contains(game.Table(Id(db, "Top Flight"), regularOnly: true), r => r.ClubId == winner);
    }

    [Fact]
    public void The_play_off_for_the_second_place_up_is_drawn_from_both_phase_two_groups()
    {
        var (tmp, db, structures, top) = World(playoff: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        var secondA = Id(db, "Second A");
        var one = game.Table(secondA, phase: Group1).Select(r => r.ClubId).ToList();
        var two = game.Table(secondA, phase: "Phase II Group 2").Select(r => r.ClubId).ToList();

        // ten clubs enter it: the five of Group 1 that did not go up, and the best five of Group 2
        // a bye has no away club, so the away side of a first-round row can be null
        var entered = db.Connection.Query<long?>(
            "SELECT home_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup AND round_no = 0 " +
            "UNION SELECT away_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup AND round_no = 0",
            new { season = Season, cup = "t-2a-po1" }).Where(c => c is > 0).Select(c => c!.Value).ToList();
        Assert.Equal(10, entered.Distinct().Count());
        Assert.Equal(one.Skip(1).Take(5).OrderBy(x => x), entered.Where(one.Contains).OrderBy(x => x));
        Assert.Equal(two.Take(5).OrderBy(x => x), entered.Where(two.Contains).OrderBy(x => x));

        // and its winner takes the second place up — unless it is one of the top flight's own
        // clubs defending its place in the group, which simply stays where it is. The country
        // settles during the season, so what the clubs did is kept in career_division_move
        // rather than recomputed from tables that no longer say it.
        var topId = Id(db, "Top Flight");
        var winner = db.Connection.ExecuteScalar<long>(
            "SELECT winner_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup " +
            "ORDER BY round_no DESC LIMIT 1", new { season = Season, cup = "t-2a-po1" });
        var moves = db.Connection.Query<(long Club, long From, long To, long Up, string Why)>(
            "SELECT club_id, from_id, to_id, up, why FROM career_division_move WHERE season = @season",
            new { season = Season }).ToList();
        // whoever won it is in the top flight when the season turns: either it went up, or it
        // was one of the top flight's own clubs defending its place in the group and simply
        // stayed. Where it started cannot be read off a table any more, so ask where it is.
        Assert.Equal(topId, db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @winner", new { winner }));
        var theirs = moves.FirstOrDefault(m => m.Club == winner);
        if (theirs.Club != 0) Assert.Contains("play-off", theirs.Why);
        // however it fell out, the top flight is the same size next season
        Assert.Equal(moves.Count(m => m.To == topId), moves.Count(m => m.From == topId));
    }

    [Fact]
    public void The_two_halves_of_the_second_tier_are_dealt_again_and_stay_the_same_size()
    {
        var (tmp, db, structures, top) = World(playoff: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        // clubs cross between the halves all season — the shared group is owned by one of them,
        // and the top flight relegates into it — so without a re-deal they drift apart in size
        long Clubs(string name) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM club WHERE competition_id = @id", new { id = Id(db, name) });
        Assert.Equal(6, Clubs("Second A"));
        Assert.Equal(6, Clubs("Second B"));
        Assert.Equal(8, Clubs("Top Flight"));
    }

    [Fact]
    public void A_reserve_side_never_takes_a_place_in_its_first_teams_league()
    {
        var (tmp, db, structures, top) = World(playoff: true, reserve: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        PlayOut(game, top[0]);

        var reserve = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Second B 5'");
        var topId = Id(db, "Top Flight");

        // not in the group that promotes its winner, however well it played
        Assert.DoesNotContain(reserve, game.Table(Id(db, "Second A"), phase: Group1).Select(r => r.ClubId));
        // not in the play-off for the other place up either, so it cannot win its way there
        var entered = db.Connection.Query<long?>(
            "SELECT home_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup " +
            "UNION SELECT away_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup",
            new { season = Season, cup = "t-2a-po1" }).Where(c => c is > 0).Select(c => c!.Value).ToList();
        Assert.DoesNotContain(reserve, entered);
        // and so it is not in the top flight when the season turns
        Assert.NotEqual(topId, db.Connection.ExecuteScalar<long>(
            "SELECT competition_id FROM club WHERE id = @reserve", new { reserve }));
        // the place it stood down from was taken by somebody, not left empty
        Assert.Equal(6, game.Table(Id(db, "Second A"), phase: Group1).Count);
    }
}
