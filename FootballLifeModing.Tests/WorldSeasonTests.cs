using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The world outside your own league: its fixtures come from the structure files, and its matches
/// are played by the match engine, with the clubs' own players, as the career's days go by.
/// </summary>
public class WorldSeasonTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>Two leagues of four clubs in one country, and the structure file that describes them.</summary>
    internal static (TempDir Tmp, WorldDb Db, string Structures, long TopCompetition, List<long> TopClubs) World(int season)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        long top = 0;
        var topClubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L }, tx);
            foreach (var (name, level) in new[] { ("Top Flight", 1), ("Second Flight", 2) })
            {
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
                if (level == 1) top = league;
                for (var c = 0; c < 4; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    if (level == 1) topClubs.Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{name} {c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        // the second flight is weaker, and inside a league club 3 is the strongest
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
            Season = new SeasonDates { Starts = $"{season}-07-01", Ends = $"{season + 1}-06-30" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 4, Rounds = 2,
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                },
                new LeagueStructure
                {
                    Id = "test-2", Name = "Second Flight", Source = ["Second Flight"], Level = 2, Clubs = 4, Rounds = 2,
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                },
            ],
            Cups =
            [
                new CupStructure
                {
                    Id = "test-cup", Name = "Testland Cup", Kind = CupKinds.Knockout,
                    Rounds =
                    [
                        // deliberately the leagues' own first match day, which the cup has to move off
                        new CupRound { Id = "qf", Name = "Quarter-finals", Date = $"{season}-08-08", Legs = 1 },
                        new CupRound { Id = "sf", Name = "Semi-finals", Date = $"{season}-11-14", Legs = 2, SecondDate = $"{season}-12-05" },
                        new CupRound { Id = "final", Name = "Final", Date = $"{season + 1}-05-22", Legs = 1 },
                    ],
                    Entries =
                    [
                        new CupEntry { Round = "qf", League = "test-1", Selection = CupSelections.All },
                        new CupEntry { Round = "qf", League = "test-2", Selection = CupSelections.All },
                    ],
                },
                // one match between last season's champions and last season's cup winners, before
                // the league has started (CareerGame.SuperCups)
                new CupStructure
                {
                    Id = "test-shield", Name = "Testland Shield", Kind = CupKinds.SingleMatch,
                    Rounds =
                    [
                        new CupRound
                        {
                            Id = "f", Name = "Testland Shield", Date = $"{season}-08-01", Legs = 1,
                            IfLevel = CupLevelRules.Penalties, Venue = "neutral",
                        },
                    ],
                    Participants =
                    [
                        new CupSlot { Kind = "league_place", League = "test-1", Place = 1 },
                        new CupSlot { Kind = "cup_winner", Cup = "test-cup" },
                    ],
                    Fallback = new CupSlot { Kind = "league_place", League = "test-1", Place = 2 },
                },
            ],
        });
        return (tmp, db, structures, top, topClubs);
    }

    internal static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    [Fact]
    public void The_other_leagues_get_a_season_of_fixtures_too()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // four clubs meeting twice is twelve matches, six rounds, in each league
        var second = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture f JOIN competition c ON c.id = f.competition_id WHERE c.name = 'Second Flight'
            """);
        Assert.Equal(12, second);
        Assert.Equal(6, db.Connection.ExecuteScalar<long>("""
            SELECT max(round) FROM fixture f JOIN competition c ON c.id = f.competition_id WHERE c.name = 'Second Flight'
            """));
        // every club plays every round once
        Assert.Equal(2, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture f JOIN competition c ON c.id = f.competition_id
            WHERE c.name = 'Second Flight' AND f.round = 1
            """));
    }

    [Fact]
    public void The_world_plays_as_the_career_moves_on_and_its_table_adds_up()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // move on until the other league has played some of its season
        for (var i = 0; i < 8; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
        }

        var played = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture f JOIN competition c ON c.id = f.competition_id
            WHERE c.name = 'Second Flight' AND f.home_goals IS NOT NULL
            """);
        Assert.True(played > 0, "the second flight has played nothing");
        Assert.Equal(played, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture WHERE played_by = 'world'"));

        var table = game.WorldTable("test-2");
        Assert.Equal(4, table.Count);
        Assert.Equal(played * 2, table.Sum(r => r.Played));
        Assert.Equal(table.Sum(r => r.GoalsFor), table.Sum(r => r.GoalsAgainst));
        Assert.All(table, r => Assert.Equal(r.Won * 3 + r.Drawn, r.Points));
        // the table is in order, and nobody in it is your club
        Assert.Equal(table.Select(r => r.Points).OrderByDescending(p => p), table.Select(r => r.Points));
        Assert.All(table, r => Assert.False(r.Yours));

        // The world's matches are played like yours, by the players — but outside your own
        // division only the lines that record something are KEPT (docs/match-detail.md). So what
        // has to be true is not that everybody has a line, it is that nothing that happened was
        // lost: every line says something, and every goal still has its scorer.
        var worldLines = db.Connection.Rows<(long Goals, long Assists, long Yellow, long Red, long Injured)>("""
            SELECT m.goals, m.assists, m.yellow, m.red, m.injured
            FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            JOIN club cl ON cl.id = m.club_id
            WHERE f.played_by = 'world' AND cl.competition_id <> (SELECT competition_id FROM career WHERE id = 1)
            """);
        Assert.All(worldLines, l =>
            Assert.True(l.Goals > 0 || l.Assists > 0 || l.Yellow > 0 || l.Red > 0 || l.Injured > 0,
                "a line was kept for a player who did nothing"));
        Assert.Equal(
            db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM fixture_goal g JOIN fixture f ON f.id = g.fixture_id
                WHERE f.played_by = 'world' AND g.player_id IS NOT NULL
                """),
            db.Connection.ExecuteScalar<long>("""
                SELECT coalesce(sum(m.goals), 0) FROM player_match m JOIN fixture f ON f.id = m.fixture_id
                WHERE f.played_by = 'world'
                """));
        Assert.Equal(table.Sum(r => r.GoalsFor), db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture_goal g JOIN fixture f ON f.id = g.fixture_id JOIN competition c ON c.id = f.competition_id
            WHERE c.name = 'Second Flight'
            """));
        Assert.Equal(played, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM match_stats s JOIN fixture f ON f.id = s.fixture_id WHERE f.played_by = 'world'
            """));
    }

    [Fact]
    public void A_world_league_knows_its_own_fixtures_and_where_it_has_got_to()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var league = game.WorldLeagueOf("test-2");
        Assert.NotNull(league);
        Assert.Equal("Second Flight", league.Name);
        Assert.Equal("Testland", league.Country);
        Assert.Equal(2, league.Level);
        Assert.Equal(6, league.Rounds);
        Assert.Equal(12, league.Matches);
        Assert.False(league.Yours);
        Assert.True(game.WorldLeagueOf("test-1")!.Yours);

        var round1 = game.WorldFixtures("test-2", 1);
        Assert.Equal(2, round1.Count);
        Assert.All(round1, f => Assert.Equal(1, f.Round));
        Assert.Equal(12, game.WorldFixtures("test-2").Count);
        Assert.Null(game.WorldLeagueOf("no-such-league"));
    }

    [Fact]
    public void Without_the_structure_files_only_your_own_league_is_played()
    {
        var (tmp, db, _, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0]);
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture f JOIN competition c ON c.id = f.competition_id WHERE c.name = 'Second Flight'
            """));
    }

    /// <summary>Moves the career on to the end of the season, simulating your own matches.</summary>
    static void PlayOut(CareerGame game, long club)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match")
                game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    [Fact]
    public void The_competitions_your_club_is_in_are_its_league_and_its_cups()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var mine = game.MyCompetitions();
        var league = Assert.Single(mine, c => c.Kind == "league");
        Assert.Equal("Top Flight", league.Name);
        Assert.Equal("competitions", league.BadgeKind);

        var cup = Assert.Single(mine, c => c.Kind == "cup");
        Assert.Equal("Testland Cup", cup.Name);
        Assert.Equal("test-cup", cup.Id);
        // the cup's own badge folder, since a cup has no row in the database
        Assert.Equal(CupBadge.Kind, cup.BadgeKind);
    }

    [Fact]
    public void A_cup_is_drawn_and_played_round_by_round_until_someone_wins_it()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // before its first round comes round, the first round is drawn — who meets whom is known
        // ahead of the day — but nothing is played, and the later rounds wait for it to be decided
        var early = game.Cup("test-cup");
        Assert.NotNull(early);
        Assert.Equal("Testland Cup", early.Name);
        Assert.Equal(3, early.Rounds.Count);
        Assert.Equal(4, early.Rounds[0].Ties.Count);
        Assert.All(early.Rounds[0].Ties, t => Assert.True(t.HomeGoals == null && t.WinnerId == null));
        Assert.All(early.Rounds.Skip(1), r => Assert.Empty(r.Ties));
        Assert.Equal(8, early.Rounds[0].Entering);
        Assert.Null(early.Winner);

        PlayOut(game, clubs[0]);

        var cup = game.Cup("test-cup")!;
        Assert.Equal(4, cup.Rounds[0].Ties.Count);
        Assert.Equal(2, cup.Rounds[1].Ties.Count);
        Assert.Single(cup.Rounds[2].Ties);
        Assert.NotNull(cup.Winner);

        // every tie has a winner, and the winners of one round are the clubs of the next
        Assert.All(cup.Rounds.SelectMany(r => r.Ties), t => Assert.NotNull(t.WinnerId));
        foreach (var (before, after) in cup.Rounds.Zip(cup.Rounds.Skip(1)))
        {
            var through = before.Ties.Select(t => t.WinnerId!.Value).ToHashSet();
            var next = after.Ties.SelectMany(t => t.AwayId == null ? new[] { t.HomeId } : [t.HomeId, t.AwayId.Value]).ToHashSet();
            Assert.Equal(through, next);
        }
        // the final's winner is the cup's winner
        var final = cup.Rounds[^1].Ties[0];
        Assert.Equal(final.WinnerId == final.HomeId ? final.Home : final.Away, cup.Winner);
    }

    [Fact]
    public void Your_cup_ties_entered_as_scores_are_decided_and_the_loser_is_out_of_the_next_round()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // every match of yours is a score put in by hand: a win now and then, a level one the rest of the time
        var n = 0;
        var wiped = false;
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") break;
            if (r.Stopped != "match") continue;
            var id = game.NextToPlay(clubs[0])!.Value;
            var (h, a) = n++ % 2 == 0 ? (3, 3) : (1, 0);
            game.EnterResult(id, h, a);
            // the first cup tie loses its winner, as one did in a real career: the next draw must settle it again
            if (!wiped && db.Connection.ExecuteScalar<long?>("SELECT cup_tie_id FROM fixture WHERE id = @id", new { id }) is { } tie)
            {
                db.Connection.Execute("UPDATE career_cup_tie SET winner_club_id = NULL WHERE id = @tie", new { tie });
                wiped = true;
            }
        }
        var cup = game.Cup("test-cup")!;
        Assert.All(cup.Rounds.SelectMany(r => r.Ties).Where(t => t.AwayId != null && t.HomeGoals != null), t => Assert.NotNull(t.WinnerId));
        foreach (var (before, after) in cup.Rounds.Zip(cup.Rounds.Skip(1)))
        {
            var through = before.Ties.Where(t => t.WinnerId != null).Select(t => t.WinnerId!.Value).ToHashSet();
            var next = after.Ties.SelectMany(t => t.AwayId == null ? new[] { t.HomeId } : [t.HomeId, t.AwayId.Value]).ToHashSet();
            Assert.Subset(through, next);
        }
    }

    /// <summary>
    /// A round is drawn as soon as the one before it is decided, not on the morning it is played:
    /// the day after the quarter-finals the semi-finals are known, with their own day still ahead
    /// and nothing of them played.
    /// </summary>
    [Fact]
    public void The_next_round_is_drawn_once_the_last_is_decided()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 5);

        var quarters = DateOnly.Parse(game.Cup("test-cup")!.Rounds[0].Date);
        var after = quarters.AddDays(1).ToString("yyyy-MM-dd");
        for (var i = 0; i < 200 && string.CompareOrdinal(game.Info().Date!, after) < 0; i++) game.SimulateTo(after);

        var cup = game.Cup("test-cup")!;
        Assert.All(cup.Rounds[0].Ties, t => Assert.NotNull(t.WinnerId));
        var semis = cup.Rounds[1];
        Assert.Equal(2, semis.Ties.Count);
        Assert.All(semis.Ties, t =>
        {
            Assert.Null(t.HomeGoals);
            Assert.True(string.CompareOrdinal(t.Date, after) > 0, $"the semi-final is dated {t.Date}, not ahead of {after}");
        });
        // and they are the quarter-finals' winners
        Assert.Equal(cup.Rounds[0].Ties.Select(t => t.WinnerId!.Value).Order(),
                     semis.Ties.SelectMany(t => new[] { t.HomeId, t.AwayId!.Value }).Order());
        // the final waits for them
        Assert.Empty(cup.Rounds[2].Ties);
    }

    [Fact]
    public void The_leagues_play_at_the_weekend()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // your own league and the rest of the world's, both on Saturdays
        foreach (var date in game.Fixtures(null, null).Select(f => f.Date).Concat(game.WorldFixtures("test-2").Select(f => f.Date)))
            Assert.Equal(DayOfWeek.Saturday, DateOnly.Parse(date).DayOfWeek);
    }

    [Fact]
    public void A_cup_round_is_moved_off_the_days_the_leagues_are_playing()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        // the country's league days, whichever league they belong to
        var league = game.Fixtures(null, null).Select(f => f.Date)
            .Concat(game.WorldFixtures("test-2").Select(f => f.Date)).ToHashSet();
        var cup = game.Cup("test-cup")!;
        var days = cup.Rounds.Select(r => r.Date).Concat(cup.Rounds.Select(r => r.SecondDate).OfType<string>()).ToList();
        Assert.NotEmpty(days);
        // a cup round is played midweek, and never within two days of a league match
        Assert.All(days, d => Assert.Contains(DateOnly.Parse(d).DayOfWeek, new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday }));
        Assert.All(days, d => Assert.All(Enumerable.Range(-2, 5),
            i => Assert.DoesNotContain(DateOnly.Parse(d).AddDays(i).ToString("yyyy-MM-dd"), league)));
        // the quarter-finals were written for the leagues' own first day, so they moved
        Assert.NotEqual($"{Season}-08-08", cup.Rounds[0].Date);
        Assert.Contains($"{Season}-08-08", league);
        // and the ties are played on the day the round says, not the file's
        Assert.All(cup.Rounds.SelectMany(r => r.Ties.Select(t => (r, t))),
            x => Assert.Equal(x.r.Date, x.t.Date));
    }

    /// <summary>
    /// An international window takes the players away from their clubs, so no club match — league
    /// or cup — is played on one (docs/national-teams.md). The test's cup has its semi-final on
    /// 14 November, in the middle of the window, so it has to move.
    /// </summary>
    [Fact]
    public void Club_football_stops_while_the_players_are_away_with_their_countries()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        File.WriteAllText(Path.Combine(structures, "calendar.json"),
            $$"""{"windows": [{"id": "nov", "from": "{{Season}}-11-09", "to": "{{Season}}-11-17", "matches": 2}]}""");
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var window = Enumerable.Range(0, 9).Select(i => new DateOnly(Season, 11, 9).AddDays(i).ToString("yyyy-MM-dd")).ToHashSet();
        var league = game.Fixtures(null, null).Select(f => f.Date)
            .Concat(game.WorldFixtures("test-2").Select(f => f.Date)).ToList();
        Assert.NotEmpty(league);
        Assert.All(league, d => Assert.DoesNotContain(d, window));

        var cup = game.Cup("test-cup")!;
        var days = cup.Rounds.Select(r => r.Date).Concat(cup.Rounds.Select(r => r.SecondDate).OfType<string>()).ToList();
        Assert.NotEmpty(days);
        Assert.All(days, d => Assert.DoesNotContain(d, window));
        // the file put the semi-final on 14 November, inside the window, and it did not stay there
        Assert.NotEqual($"{Season}-11-14", cup.Rounds[1].Date);
    }

    [Fact]
    public void A_clubs_cup_ties_are_matches_of_its_own_season()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var cup = game.YourCupFixtures(clubs[0]);
        Assert.NotEmpty(cup);
        // a cup tie belongs to its cup, not to a league, and says which round it is
        Assert.All(cup, f => Assert.Equal("cup", f.Kind));
        Assert.All(cup, f => Assert.Equal("Testland Cup", f.Competition));
        Assert.All(cup, f => Assert.Null(f.CompetitionId));
        Assert.All(cup, f => Assert.False(string.IsNullOrEmpty(f.Stage)));
        Assert.All(cup, f => Assert.True(f.Yours));
        // a tie of yours is a match you played: it has a report behind it
        Assert.All(cup, f => Assert.True(f.Id > 0));
        Assert.All(cup, f => Assert.NotNull(game.Match(f.Id).Fixture.Competition));
        Assert.Equal(cup.Select(f => f.Date).Order(StringComparer.Ordinal), cup.Select(f => f.Date));

        // a two-legged round is two matches, on their own days, the second one the other way
        // round — taken from a club the draw put in the semi-final, whoever that turned out to be
        var tie = game.Cup("test-cup")!.Rounds[1].Ties[0];
        var semi = game.CupFixtures(tie.HomeId).Concat(game.YourCupFixtures(tie.HomeId))
            .Where(f => f.Stage!.StartsWith("Semi-finals", StringComparison.Ordinal)).OrderBy(f => f.Date, StringComparer.Ordinal).ToList();
        Assert.Equal(2, semi.Count);
        Assert.Equal(semi[0].HomeId, semi[1].AwayId);
        Assert.Equal(semi[0].AwayId, semi[1].HomeId);
        Assert.NotEqual(semi[0].Date, semi[1].Date);

        // and a league match still knows the league it was played in
        var league = game.Fixtures(clubs[0]);
        Assert.All(league, f => Assert.Equal("league", f.Kind));
        Assert.All(league, f => Assert.NotNull(f.CompetitionId));
    }

    [Fact]
    public void A_cup_tie_that_is_level_is_played_out_rather_than_passed_through()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var ties = game.Cup("test-cup")!.Rounds.SelectMany(r => r.Ties).Where(t => !t.Bye).ToList();
        Assert.NotEmpty(ties);
        var level = 0;
        foreach (var t in ties)
        {
            var home = t.HomeGoals!.Value + (t.SecondAwayGoals ?? 0) + (t.ExtraHomeGoals ?? 0);
            var away = t.AwayGoals!.Value + (t.SecondHomeGoals ?? 0) + (t.ExtraAwayGoals ?? 0);
            // a tie is never left level with somebody going through anyway: it is won on the
            // pitch, in extra time, or in a shoot-out
            Assert.NotNull(t.WinnerId);
            if (home != away)
            {
                Assert.Equal(home > away ? t.HomeId : t.AwayId, t.WinnerId);
                continue;
            }
            level++;
            Assert.Equal("penalties", t.DecidedBy);
            Assert.NotNull(t.PensHome);
            Assert.NotEqual(t.PensHome, t.PensAway);
            Assert.Equal(t.PensHome > t.PensAway ? t.HomeId : t.AwayId, t.WinnerId);
        }
        // a shoot-out is never a draw, and extra time never leaves one level without one
        Assert.All(ties.Where(t => t.DecidedBy == "extra time"), t =>
        {
            Assert.True((t.ExtraHomeGoals ?? 0) != (t.ExtraAwayGoals ?? 0));
            Assert.Equal(0, t.PensHome ?? 0);
        });
        Assert.True(level <= ties.Count);
    }

    [Fact]
    public void A_two_legged_round_is_decided_only_once_the_second_leg_is_played()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var semis = game.Cup("test-cup")!.Rounds[1];
        Assert.Equal(2, semis.Legs);
        Assert.NotNull(semis.SecondDate);
        Assert.All(semis.Ties, t =>
        {
            Assert.NotNull(t.HomeGoals);
            Assert.NotNull(t.SecondHomeGoals);
            Assert.NotNull(t.WinnerId);
            // the winner is the club with more over the two legs, unless it was level
            var home = t.HomeGoals!.Value + t.SecondAwayGoals!.Value;
            var away = t.AwayGoals!.Value + t.SecondHomeGoals!.Value;
            if (home != away) Assert.Equal(home > away ? t.HomeId : t.AwayId, t.WinnerId);
            else Assert.NotNull(t.DecidedBy);
        });
    }

    [Fact]
    public void Every_club_of_the_country_enters_the_cup_once()
    {
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        Assert.Equal(8, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_cup_entry WHERE cup = 'test-cup'"));
        Assert.Equal(8, db.Connection.ExecuteScalar<long>("SELECT count(DISTINCT club_id) FROM career_cup_entry WHERE cup = 'test-cup'"));
        Assert.Null(game.Cup("no-such-cup"));
    }

    [Fact]
    public void A_cup_whose_pyramid_is_missing_skips_the_rounds_it_cannot_fill()
    {
        // the file wants a cup big enough for five rounds (32 clubs); the database has eight,
        // so the early rounds have nobody to pair up and are not played at all
        var (tmp, db, structures, _, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "testland.json");
        var country = StructureStore.Load(path);
        country.Cups[0].Rounds =
        [
            new CupRound { Id = "r1", Name = "First round", Date = $"{Season}-08-15", Legs = 1 },
            new CupRound { Id = "r2", Name = "Second round", Date = $"{Season}-09-12", Legs = 1 },
            new CupRound { Id = "qf", Name = "Quarter-finals", Date = $"{Season}-11-14", Legs = 1 },
            new CupRound { Id = "sf", Name = "Semi-finals", Date = $"{Season + 1}-03-06", Legs = 1 },
            new CupRound { Id = "final", Name = "Final", Date = $"{Season + 1}-05-22", Legs = 1 },
        ];
        country.Cups[0].Entries = [new CupEntry { Round = "r1", League = "test-1", Selection = CupSelections.All },
                                   new CupEntry { Round = "r1", League = "test-2", Selection = CupSelections.All }];
        StructureStore.Save(path, country);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var cup = game.Cup("test-cup")!;
        // eight clubs: the first rounds are skipped, and the cup is played out from the quarter-finals
        Assert.Empty(cup.Rounds[0].Ties);
        Assert.Empty(cup.Rounds[1].Ties);
        Assert.Equal(4, cup.Rounds[2].Ties.Count);
        Assert.Equal(2, cup.Rounds[3].Ties.Count);
        Assert.Single(cup.Rounds[4].Ties);
        Assert.NotNull(cup.Winner);
        // no club is left in once it has lost
        var losers = cup.Rounds.SelectMany(r => r.Ties)
            .Where(t => t.AwayId != null && t.WinnerId != null)
            .Select(t => t.WinnerId == t.HomeId ? t.AwayId!.Value : t.HomeId).ToList();
        Assert.Equal(losers.Count, losers.Distinct().Count());
    }

    [Fact]
    public void Your_own_league_is_played_inside_the_window_its_file_gives_it()
    {
        var season = 2026;
        var (tmp, db, structures, top, clubs) = World(season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // the file says 8 August to 16 May; a league of yours keeps to it like any other
        var span = db.Connection.QuerySingle<(string First, string Last, long Rounds)>(
            "SELECT min(date), max(date), count(DISTINCT round) FROM fixture WHERE season = @season AND competition_id = @top",
            new { season, top });
        Assert.Equal(6, span.Rounds);
        Assert.True(string.CompareOrdinal(span.First, $"{season}-08-08") >= 0, $"it started on {span.First}");
        Assert.True(string.CompareOrdinal(span.Last, $"{season + 1}-05-16") <= 0, $"it ran on to {span.Last}");

        // and so does the league below, which the world plays for you
        var below = db.Connection.QuerySingle<(string First, string Last)>("""
            SELECT min(f.date), max(f.date) FROM fixture f JOIN competition k ON k.id = f.competition_id
            WHERE f.season = @season AND k.name = 'Second Flight'
            """, new { season });
        Assert.True(string.CompareOrdinal(below.First, $"{season}-08-08") >= 0, $"the second flight started on {below.First}");
        Assert.True(string.CompareOrdinal(below.Last, $"{season + 1}-05-16") <= 0, $"the second flight ran on to {below.Last}");
    }

    [Fact]
    public void The_leaders_are_your_leagues_players_and_its_matches_alone()
    {
        var season = 2026;
        var (tmp, db, structures, top, clubs) = World(season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
        }

        // the world below has played its own season, and its players are not in your league's
        var below = db.Connection.Query<long>("""
            SELECT c.id FROM club c JOIN competition k ON k.id = c.competition_id WHERE k.name = 'Second Flight'
            """).ToHashSet();
        Assert.NotEmpty(below);
        Assert.True(db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM player_match m JOIN fixture f ON f.id = m.fixture_id WHERE m.club_id IN @below
            """, new { below }) > 0, "the league below played nobody, so there is nothing to leave out");

        var leaders = game.Leaders(limit: 100_000);
        Assert.NotEmpty(leaders);
        Assert.DoesNotContain(leaders, l => below.Contains(l.ClubId));
        Assert.All(leaders, l => Assert.DoesNotContain(l.ClubId, below));

        // and the goals counted are the ones scored in that league, no more
        var leagueGoals = db.Connection.ExecuteScalar<long>(
            "SELECT coalesce(sum(home_goals + away_goals), 0) FROM fixture WHERE season = @season AND competition_id = @top",
            new { season, top });
        Assert.Equal(leagueGoals, leaders.Sum(l => (long)l.Goals));
    }
}
