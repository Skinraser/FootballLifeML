using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A confederation's competition for its countries, played through from the draw to the final by
/// the same code as a club competition (docs/national-teams.md).
/// </summary>
public class NationalCupTests
{
    static readonly int[] SquadPositions =
        [0, 0, 0, 1, 1, 1, 1, 2, 2, 3, 3, 4, 5, 5, 5, 6, 7, 8, 9, 10, 11, 12, 12, 12];

    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>
    /// Eight countries of one confederation, each with a club in one league, and a body whose only
    /// competition is a little cup for them: two groups of four, then semi-finals and a final.
    /// </summary>
    internal static (TempDir Tmp, WorldDb Db, string Structures, List<long> Clubs) World()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var league = 0L;
            for (var c = 0; c < 8; c++)
            {
                var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?>
                {
                    ["name"] = $"Country {c}", ["code"] = $"N{c}", ["confederation"] = 5L, ["game_id"] = (long)(c + 1),
                }, tx);
                if (c == 0)
                    league = db.Insert(Schemas.Competition,
                        new Dictionary<string, object?> { ["name"] = "The League", ["nation_id"] = nation, ["source_name"] = "The League" }, tx);
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                clubs.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"Player {c}-{i}", ["birth_date"] = $"{1996 + i % 8}-03-01",
                        ["nation_id"] = nation, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities)
                        values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 45 + c * 6 + i % 5);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            tx.Commit();
        }

        var structures = tmp.Sub("structures");
        File.WriteAllText(Path.Combine(structures, "calendar.json"),
            $$"""
              {"windows": [{"id": "jan", "from": "{{Season + 1}}-01-06", "to": "{{Season + 1}}-01-14", "matches": 2}],
               "tournaments": [{"id": "little-cup", "confederation": "afc",
                                "from": "{{Season + 1}}-01-07", "to": "{{Season + 1}}-02-05"}]}
              """);
        var bodies = Directory.CreateDirectory(Path.Combine(structures, "confederations")).FullName;
        BodyStore.Save(Path.Combine(bodies, "afc"), new BodyStructure
        {
            Id = "afc", Name = "Test Confederation", Kind = "confederation", Confederation = "AFC",
            Competitions =
            [
                new CompetitionDef
                {
                    Id = "little-cup", Name = "Little Cup", Short = "LC", Kind = "national_team", Edition = $"{Season + 1}",
                    Entry = new EntryRules
                    {
                        Rows = [new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "lc-gs", Count = 8 }] }],
                    },
                    Stages =
                    [
                        new StageDef
                        {
                            Id = "lc-gs", Name = "Group stage", Kind = "groups", Clubs = 8, Groups = 2, Meetings = 1, Draw = "pots",
                            Dates = [$"{Season + 1}-01-07", $"{Season + 1}-01-12", $"{Season + 1}-01-17"],
                            Out = [new Flow { Who = "places", Places = [1, 2], To = "lc-sf" }],
                        },
                        new StageDef
                        {
                            Id = "lc-sf", Name = "Semi-finals", Kind = "knockout", Clubs = 4, Advance = 2, Legs = 1,
                            ExtraTime = true, Neutral = true, Draw = "fixed", Dates = [$"{Season + 1}-01-30"],
                            Out = [new Flow { Who = "winners", To = "lc-f" }],
                        },
                        new StageDef
                        {
                            Id = "lc-f", Name = "Final", Kind = "knockout", Clubs = 2, Advance = 1, Legs = 1,
                            ExtraTime = true, Neutral = true, Draw = "fixed", Dates = [$"{Season + 1}-02-05"],
                        },
                    ],
                },
            ],
        });
        return (tmp, db, structures, clubs);
    }

    static void PlayUntil(CareerGame game, long club, DateOnly until)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(club) is { } fixtureId) game.Simulate(fixtureId);
            if (DateOnly.Parse(r.Date) > until || r.Stopped == "season-end") return;
        }
    }

    [Fact]
    public void A_tournament_is_drawn_played_and_won()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 2, 6));

        var cup = game.Continental("little-cup");
        Assert.NotNull(cup);
        Assert.Equal("Little Cup", cup!.Name);
        // the whole field came off the ranking: eight countries into the groups, and four and
        // then two carried on into the rounds after
        Assert.Equal(8, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-gs'"));
        Assert.Equal(4, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-sf'"));
        // two groups of four meeting once is twelve matches, then two semi-finals and a final
        Assert.Equal(12, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-gs'"));
        Assert.Equal(2, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-sf'"));
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-f'"));
        // every one of them played, and a country won it
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND home_goals IS NULL"));
        Assert.NotNull(cup.Winner);
        // and the view itself carries them: the screen reads a country's competition exactly as it
        // reads a club's, so the stages it gets back must hold the football, not only the dates
        Assert.Equal(15, cup.Stages.Sum(s => s.Matches.Count));
        Assert.All(cup.Stages, s => Assert.All(s.Matches, m => Assert.NotNull(m.HomeGoals)));
        Assert.NotEmpty(cup.Stages.Single(s => s.Id == "lc-gs").Table);
        // the countries played it, not the clubs
        Assert.Equal(15, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cont_match m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
            WHERE m.competition = 'little-cup' AND m.edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND h.kind = 1 AND a.kind = 1
            """));
    }

    /// <summary>
    /// FIFA's play-off tournament: six teams, the two best-ranked waiting in the two finals while
    /// the other four play semi-finals, and each final a waiting team against a semi-final winner.
    /// </summary>
    [Fact]
    public void The_best_ranked_wait_in_the_finals_while_the_rest_play_semi_finals()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        var cup = body.Competitions[0];
        cup.Entry.Rows[0].Places[0] = new SlotPlace { Slot = "ranking", Stage = "lc-sf", Count = 6 };
        cup.Stages =
        [
            new StageDef
            {
                Id = "lc-sf", Name = "Semi-finals", Kind = "knockout", Clubs = 6, Advance = 4, SeedsThrough = 2, Legs = 1,
                ExtraTime = true, Neutral = true, Draw = "seeded", Dates = [$"{Season + 1}-01-08"],
                Out = [new Flow { Who = "winners", To = "lc-f" }],
            },
            new StageDef
            {
                Id = "lc-f", Name = "Finals", Kind = "knockout", Clubs = 4, Advance = 2, Legs = 1,
                ExtraTime = true, Neutral = true, Draw = "fixed", Dates = [$"{Season + 1}-01-13"],
            },
        ];
        BodyStore.Save(path, body);
        Assert.Empty(BodyCheck.Problems(BodyStore.Load(path), [BodyStore.Load(path)]));

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 20));

        var edition = db.Connection.ExecuteScalar<long>("SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup'");
        var matches = db.Connection.Query<(string Stage, long Home, long Away, long? Winner)>("""
            SELECT stage, home_club_id, away_club_id, winner_club_id FROM career_cont_match
            WHERE competition = 'little-cup' AND edition = @edition ORDER BY stage, tie
            """, new { edition }).ToList();
        var semis = matches.Where(m => m.Stage == "lc-sf").ToList();
        var finals = matches.Where(m => m.Stage == "lc-f").ToList();
        // four play the semi-finals, two ties; the two best wait
        Assert.Equal(2, semis.Count);
        var entered = db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE competition = 'little-cup' AND edition = @edition AND stage = 'lc-sf'", new { edition }).ToList();
        Assert.Equal(6, entered.Count);
        var played = semis.SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
        var waited = entered.Where(c => !played.Contains(c)).ToList();
        Assert.Equal(2, waited.Count);
        // two finals, each a waiting team against a semi-final winner, never the two waiting teams together
        Assert.Equal(2, finals.Count);
        var semiWinners = semis.Select(m => m.Winner!.Value).ToHashSet();
        Assert.All(finals, f =>
        {
            Assert.Equal(1, waited.Count(w => w == f.Home || w == f.Away));
            Assert.Equal(1, semiWinners.Count(w => w == f.Home || w == f.Away));
            Assert.NotNull(f.Winner);
        });
    }

    [Fact]
    public void A_country_in_the_tournament_plays_no_friendlies_in_that_window()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 2, 6));

        // the group stage opens on the window's second day, so nobody is free for a friendly
        var friendlies = game.Internationals(limit: 500).Where(m => m.Kind == "friendly").ToList();
        var busy = db.Connection.Query<long>(
            "SELECT DISTINCT home_club_id FROM career_cont_match WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup')").ToHashSet();
        Assert.All(friendlies, m => Assert.False(busy.Contains(m.HomeId) && m.Date.StartsWith($"{Season + 1}-01"),
            $"{m.Home} played a friendly on {m.Date} while the Little Cup was on"));
    }

    /// <summary>
    /// A tournament that invites another confederation's countries, as the Copa América invites
    /// six from CONCACAF. The world here has two confederations, and the cup takes two guests.
    /// </summary>
    [Fact]
    public void A_tournament_can_invite_guests_from_another_confederation()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        // half the countries move to the other confederation, and the cup invites two of them
        db.Connection.Execute("UPDATE nation SET confederation = 2 WHERE name IN ('Country 6', 'Country 7')");
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        var entry = body.Competitions[0].Entry;
        entry.Rows[0].Places[0].Count = 6;
        entry.Rows.Add(new AccessRow
        {
            Members = ["CONMEBOL"],
            Places = [new SlotPlace { Slot = "guest", Stage = "lc-gs", Count = 2 }],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 8));

        var field = db.Connection.Query<string>("""
            SELECT n.name FROM career_cont_entry e JOIN club c ON c.id = e.club_id JOIN nation n ON n.id = c.nation_id
            WHERE e.competition = 'little-cup' AND e.edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND e.stage = 'lc-gs'
            """).ToList();
        Assert.Equal(8, field.Count);
        // the two guests are in it, and they are the ones from the other confederation
        Assert.Contains("Country 7", field);
        Assert.Contains("Country 6", field);
        Assert.Equal(6, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cont_entry e JOIN club c ON c.id = e.club_id JOIN nation n ON n.id = c.nation_id
            WHERE e.competition = 'little-cup' AND e.edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND n.confederation = 5
            """));
    }

    /// <summary>
    /// Qualifying played in one year filling a tournament played the next — which is what the
    /// World Cup's does, over two years of windows, and AFCON's over one. The teams have to land
    /// in the edition the finals are played in, not the one qualifying started in.
    /// </summary>
    [Fact]
    public void Qualifying_fills_a_tournament_played_the_following_year()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        // the cup takes nobody of its own any more: its field comes through qualifying
        body.Competitions[0].Entry.Rows.Clear();
        body.Competitions.Insert(0, new CompetitionDef
        {
            Id = "little-q", Name = "Little Cup qualifying", Short = "LQ", Kind = "national_team", Edition = $"{Season}",
            Entry = new EntryRules
            {
                Rows = [new AccessRow { Places = [new SlotPlace { Slot = "all", Stage = "lq-gs", Count = 1 }] }],
            },
            Stages =
            [
                new StageDef
                {
                    Id = "lq-gs", Name = "Group stage", Kind = "groups", Clubs = 8, Groups = 2, Meetings = 1, Draw = "pots",
                    Tiebreakers = ["points", "goal_difference", "goals_for"],
                    Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
                    Out = [new Flow { Who = "places", Places = [1, 4], To = "lc-gs" }],
                },
            ],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 2, 6));

        // qualifying was played in its own year
        Assert.Equal(12, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'little-q' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-q') AND home_goals IS NOT NULL"));
        // and its countries are in the finals, under the year the finals are played
        Assert.Equal(8, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND stage = 'lc-gs' AND edition = @e",
            new { e = Season + 1 }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND edition = @e", new { e = Season }));
        // the finals were played out to a winner
        var cup = game.Continental("little-cup");
        Assert.NotNull(cup!.Winner);
    }

    /// <summary>
    /// A tournament its qualifying has started already — by sending teams in before its own first
    /// day — still takes the places its own rules give: the Gold Cup's guest, whom the Nations
    /// League's teams in the prelims used to leave out, so it was played with fifteen.
    /// </summary>
    [Fact]
    public void A_tournament_qualifying_fills_still_gets_its_guests()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE nation SET confederation = 2 WHERE name IN ('Country 6', 'Country 7')");
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        // six through qualifying, two guests from the other confederation
        body.Competitions[0].Entry.Rows =
        [
            new AccessRow { Members = ["CONMEBOL"], Places = [new SlotPlace { Slot = "guest", Stage = "lc-gs", Count = 2 }] },
        ];
        body.Competitions.Insert(0, new CompetitionDef
        {
            Id = "little-q", Name = "Little Cup qualifying", Short = "LQ", Kind = "national_team", Edition = $"{Season}",
            Entry = new EntryRules { Rows = [new AccessRow { Places = [new SlotPlace { Slot = "all", Stage = "lq-gs", Count = 1 }] }] },
            Stages =
            [
                new StageDef
                {
                    Id = "lq-gs", Name = "Group stage", Kind = "groups", Clubs = 6, Groups = 2, Meetings = 1, Draw = "pots",
                    Tiebreakers = ["points", "goal_difference", "goals_for"],
                    Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
                    Out = [new Flow { Who = "places", Places = [1, 3], To = "lc-gs" }],
                },
            ],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 8));

        var field = db.Connection.Query<string>("""
            SELECT n.name FROM career_cont_entry e JOIN club c ON c.id = e.club_id JOIN nation n ON n.id = c.nation_id
            WHERE e.competition = 'little-cup' AND e.edition = @e AND e.stage = 'lc-gs'
            """, new { e = Season + 1 }).ToList();
        Assert.Equal(8, field.Count);
        Assert.Contains("Country 6", field);
        Assert.Contains("Country 7", field);
    }

    /// <summary>
    /// Runners-up of groups of different sizes compared on the same matches: the results against a
    /// bigger group's last team are left out, as UEFA does in Euro qualifying.
    /// </summary>
    [Fact]
    public void Runners_up_of_unequal_groups_are_compared_on_the_same_matches()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var (a, b, c, d, e) = (clubs[1], clubs[2], clubs[3], clubs[4], clubs[5]);
        // group 1 of three: A beats B 3-0, A beats C, B beats C 5-0; group 2 of two: D beats E 1-0
        foreach (var (g, home, away, hg, ag) in new[] { (1, a, b, 3, 0), (1, a, c, 1, 0), (1, b, c, 5, 0), (2, d, e, 1, 0) })
            db.Connection.Execute("""
                INSERT INTO career_cont_match (edition, competition, stage, grp, date, home_club_id, away_club_id, home_goals, away_goals)
                VALUES (2099, 'x', 's', @g, '2099-01-01', @home, @away, @hg, @ag)
                """, new { g, home, away, hg, ag });
        var stage = new StageDef { Id = "s", Kind = "groups", Groups = 2 };
        // on every match B (3 points) is the better runner-up; without its win over C it has none
        // and a worse goal difference than E
        Assert.Equal([b], game.ClubsLeaving(2099, "x", stage, new Flow { Who = "places", Places = [2, 2], Best = 1 }));
        Assert.Equal([e], game.ClubsLeaving(2099, "x", stage, new Flow { Who = "places", Places = [2, 2], Best = 1, SameMatches = true }));
    }

    /// <summary>
    /// The losers of a knockout round ranked against each other on their ties, as the AFC sends
    /// its three best first-round losers to Asian Cup qualifying and the next ones to a play-off.
    /// </summary>
    [Fact]
    public void Losers_of_a_round_are_ranked_on_their_ties()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var (a, b, c, d, e, f) = (clubs[1], clubs[2], clubs[3], clubs[4], clubs[5], clubs[6]);
        // B loses to A on two draws and a shoot-out (2 points, 0 goal difference);
        // D loses to C 1-0 and 1-1 (1 point, -1); F loses to E 0-3 and 0-2 (0 points, -5)
        foreach (var (tie, winner, home, away, hg, ag, leg) in new[]
                 {
                     (1, a, a, b, 1, 1, 1), (1, a, b, a, 0, 0, 2), (2, c, c, d, 1, 0, 1), (2, c, d, c, 1, 1, 2),
                     (3, e, e, f, 3, 0, 1), (3, e, f, e, 0, 2, 2),
                 })
            db.Connection.Execute("""
                INSERT INTO career_cont_match (edition, competition, stage, tie, leg, date, home_club_id, away_club_id, home_goals, away_goals, winner_club_id)
                VALUES (2099, 'x', 'r1', @tie, @leg, '2099-01-01', @home, @away, @hg, @ag, @winner)
                """, new { tie, leg, home, away, hg, ag, winner });
        var stage = new StageDef { Id = "r1", Kind = "knockout", Clubs = 6, Legs = 2 };
        Assert.Equal([b], game.ClubsLeaving(2099, "x", stage, new Flow { Who = "losers", Places = [1, 1] }));
        Assert.Equal([d, f], game.ClubsLeaving(2099, "x", stage, new Flow { Who = "losers", Places = [2, 3] }));
        Assert.Equal([f], game.ClubsLeaving(2099, "x", stage, new Flow { Who = "losers", Worst = 1 }));
        // without a range they all go, in the order of the ties
        Assert.Equal(3, game.ClubsLeaving(2099, "x", stage, new Flow { Who = "losers" }).Count);
    }

    /// <summary>
    /// Qualifying that fills a tournament four years on (the AFC's joint qualifying begun in 2027
    /// fills the 2031 Asian Cup), while the file's own edition takes the field its rows name,
    /// rows that no later edition uses.
    /// </summary>
    [Fact]
    public void Qualifying_can_fill_an_edition_years_on_and_first_rows_fill_only_the_first()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        var cup = body.Competitions[0];
        cup.Entry.Rows =
        [
            new AccessRow { First = true, Members = ["N0", "N1", "N2", "N3", "N4", "N5", "N6", "N7"],
                            Places = [new SlotPlace { Slot = "qualified", Stage = "lc-gs", Count = 1 }] },
        ];
        body.Competitions.Insert(0, new CompetitionDef
        {
            Id = "little-q", Name = "Little Cup qualifying", Short = "LQ", Kind = "national_team", Edition = $"{Season}",
            Entry = new EntryRules { Rows = [new AccessRow { Places = [new SlotPlace { Slot = "all", Stage = "lq-gs", Count = 1 }] }] },
            Stages =
            [
                new StageDef
                {
                    Id = "lq-gs", Name = "Group stage", Kind = "groups", Clubs = 8, Groups = 2, Meetings = 1, Draw = "pots",
                    Tiebreakers = ["points", "goal_difference", "goals_for"],
                    Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
                    Out = [new Flow { Who = "places", Places = [1, 3], To = "lc-gs", Years = 4 }],
                },
            ],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 8));

        long Entries(int edition) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'little-cup' AND edition = @edition", new { edition });
        // the first edition is the eight its rows name; the qualifiers went four years on
        Assert.Equal(8, Entries(Season + 1));
        Assert.Equal(6, Entries(Season + 4));
        // and a later edition takes nothing from the first edition's rows
        var loaded = BodyStore.Load(path);
        game.BeginNationalEdition(loaded, loaded.Competitions.Single(c => c.Id == "little-cup"), Season + 2);
        Assert.Equal(0, Entries(Season + 2));
    }

    /// <summary>The file can set its own edition's groups as the real draw made them, instead of drawing them.</summary>
    [Fact]
    public void The_first_edition_plays_the_groups_the_file_sets()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        // the strongest and weakest apart would never come out of a draw by pots this way
        body.Competitions[0].Stages[0].FirstGroups = [["N0", "N2", "N4", "N6"], ["N1", "N3", "N5", "N7"]];
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 8));

        var groups = db.Connection.Query<(long Group, string Code)>("""
            SELECT DISTINCT m.grp, n.code FROM career_cont_match m
            JOIN club c ON c.id IN (m.home_club_id, m.away_club_id) JOIN nation n ON n.id = c.nation_id
            WHERE m.competition = 'little-cup' AND m.edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND m.stage = 'lc-gs'
            """).GroupBy(x => x.Group).OrderBy(g => g.Key).Select(g => g.Select(x => x.Code).Order().ToList()).ToList();
        Assert.Equal([["N0", "N2", "N4", "N6"], ["N1", "N3", "N5", "N7"]], groups);
    }

    /// <summary>
    /// A play-off whose places another competition's results fill when it is drawn, as the Euro
    /// play-offs take the Nations League group winners who have not qualified: League A's teams
    /// are all through, so the place falls to League B's winner, and then to the ranking.
    /// </summary>
    [Fact]
    public void A_play_off_takes_the_group_winners_not_already_through()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        var cup = body.Competitions[0];
        cup.Entry.Rows.Clear();
        cup.Stages.Insert(0, new StageDef
        {
            Id = "lc-po", Name = "Play-off", Kind = "knockout", Clubs = 2, Advance = 1, Legs = 1, ExtraTime = true,
            Draw = "fixed", Dates = [$"{Season + 1}-01-03"],
            Out = [new Flow { Who = "winners", To = "lc-gs" }],
        });
        cup.Entry.Extra =
        [
            new ExtraPlaces
            {
                Name = "Group winners", Count = 2, Stage = "lc-po",
                From = "mini-nl", Stages = ["nl-a"], Places = [1, 1], Fallback = ["nl-b"],
            },
        ];
        StageDef League(string id) => new()
        {
            Id = id, Name = id, Kind = "groups", Clubs = 4, Groups = 1, Meetings = 1, Draw = "pots",
            Tiebreakers = ["points", "goal_difference", "goals_for"],
            Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
        };
        var a = League("nl-a");
        // League A's teams all go to the cup itself, so none of them needs the play-off
        a.Out = [new Flow { Who = "places", Places = [1, 4], To = "lc-gs" }];
        body.Competitions.Insert(0, new CompetitionDef
        {
            Id = "mini-nl", Name = "Mini Nations League", Short = "MNL", Kind = "national_team", Edition = $"{Season}",
            Entry = new EntryRules
            {
                Rows =
                [
                    new AccessRow { Members = ["N0", "N1", "N2", "N3"], Places = [new SlotPlace { Slot = "ranking", Stage = "nl-a", Count = 1 }] },
                    new AccessRow { Members = ["N4", "N5", "N6", "N7"], Places = [new SlotPlace { Slot = "ranking", Stage = "nl-b", Count = 1 }] },
                ],
            },
            Stages = [a, League("nl-b")],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 4));

        var code = db.Connection.Query<(long Team, string Code)>("""
            SELECT c.id, n.code FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = 1
            """).ToDictionary(x => x.Team, x => x.Code);
        var bWinner = game.Continental("mini-nl")!.Stages.Single(s => s.Id == "nl-b").Table.Single(r => r.Position == 1).ClubId;
        var playOff = db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-po'").ToList();
        Assert.Equal(2, playOff.Count);
        Assert.Contains(bWinner, playOff);
        Assert.All(playOff, t => Assert.DoesNotContain(code[t], new[] { "N0", "N1", "N2", "N3" }));
    }

    /// <summary>
    /// Guests picked by another confederation's own competition, as the Copa América takes
    /// CONCACAF's from its Nations League: the places go to the best of that table, not to the
    /// best of the ranking.
    /// </summary>
    [Fact]
    public void Guests_can_come_from_another_confederations_competition()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE nation SET confederation = 2 WHERE name IN ('Country 4', 'Country 5', 'Country 6', 'Country 7')");
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        var cup = body.Competitions[0];
        cup.Entry.Rows[0].Places[0] = new SlotPlace { Slot = "all", Stage = "lc-gs", Count = 1 };
        cup.Entry.Extra =
        [
            new ExtraPlaces
            {
                Name = "Guests", Count = 2, Stage = "lc-gs",
                From = "other/mini-nl", Stages = ["nl-a"], Places = [1, 2],
            },
        ];
        BodyStore.Save(path, body);
        BodyStore.Save(Path.Combine(structures, "confederations", "other"), new BodyStructure
        {
            Id = "other", Name = "Other Confederation", Kind = "confederation", Confederation = "CONMEBOL",
            Competitions =
            [
                new CompetitionDef
                {
                    Id = "mini-nl", Name = "Mini Nations League", Short = "MNL", Kind = "national_team", Edition = $"{Season}",
                    Entry = new EntryRules
                    {
                        Rows = [new AccessRow { Places = [new SlotPlace { Slot = "all", Stage = "nl-a", Count = 1 }] }],
                    },
                    Stages =
                    [
                        new StageDef
                        {
                            Id = "nl-a", Name = "League A", Kind = "groups", Clubs = 4, Groups = 1, Meetings = 1, Draw = "pots",
                            Tiebreakers = ["points", "goal_difference", "goals_for"],
                            Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
                        },
                    ],
                },
            ],
        });
        Assert.DoesNotContain(BodyCheck.Problems(BodyStore.Load(path), [BodyStore.Load(path), BodyStore.Load(Path.Combine(structures, "confederations", "other"))]),
            p => p.Message.Contains("come from"));

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 8));

        var table = game.Continental("mini-nl")!.Stages.Single(s => s.Id == "nl-a").Table;
        var field = db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE competition = 'little-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'little-cup') AND stage = 'lc-gs'").ToList();
        // the confederation's own four, and the top two of the other's table
        Assert.Equal(6, field.Count);
        Assert.All(table.Where(r => r.Position <= 2), r => Assert.Contains(r.ClubId, field));
    }

    /// <summary>
    /// A competition played in tiers keeps them from one edition to the next: the winner of the
    /// lower league goes up and the bottom of the upper one comes down, as the Nations Leagues do.
    /// </summary>
    [Fact]
    public void A_tiered_competition_promotes_and_relegates_between_its_editions()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        body.Competitions.Clear();
        body.Competitions.Add(new CompetitionDef
        {
            Id = "tiny-league", Name = "Tiny League", Short = "TL", Kind = "national_team", Edition = $"{Season}", Tiers = true,
            Entry = new EntryRules
            {
                Rows =
                [
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-a", Count = 4 }] },
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-b", Count = 4 }] },
                ],
            },
            Stages =
            [
                new StageDef
                {
                    Id = "tl-a", Name = "League A", Kind = "groups", Clubs = 4, Groups = 1, Meetings = 1, Draw = "pots",
                    Tiebreakers = ["points", "goal_difference", "goals_for"],
                    Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
                },
                new StageDef
                {
                    Id = "tl-b", Name = "League B", Kind = "groups", Clubs = 4, Groups = 1, Meetings = 1, Draw = "pots",
                    Tiebreakers = ["points", "goal_difference", "goals_for"],
                    Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
                },
            ],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 6, 30));
        game.NextSeason();
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 11, 19));

        List<long> In(int edition, string tier) => db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = 'tiny-league' AND stage = @tier",
            new { edition, tier }).ToList();

        var (firstA, firstB) = (In(Season, "tl-a"), In(Season, "tl-b"));
        var (nextA, nextB) = (In(Season + 1, "tl-a"), In(Season + 1, "tl-b"));
        Assert.Equal(4, firstA.Count);
        Assert.Equal(4, nextA.Count);
        Assert.Equal(4, nextB.Count);

        // the leagues were kept, not drawn again: exactly one country changed places each way
        var promoted = nextA.Except(firstA).ToList();
        var relegated = nextB.Except(firstB).ToList();
        Assert.Single(promoted);
        Assert.Single(relegated);
        Assert.Contains(promoted[0], firstB);
        Assert.Contains(relegated[0], firstA);
        // and nobody was lost or invented on the way
        Assert.Equal(firstA.Concat(firstB).Order(), nextA.Concat(nextB).Order());

        // and the competition reads back for the edition being played
        Assert.NotNull(game.Continental("tiny-league"));
    }

    /// <summary>
    /// The movements a file writes down, which is how the Nations Leagues really work: a position
    /// goes down directly, another goes to a play-off, and the play-off decides the rest.
    /// </summary>
    [Fact]
    public void A_file_can_say_who_goes_up_who_goes_down_and_who_plays_off()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        body.Competitions.Clear();

        StageDef League(string id, string name, Flow[] outs) => new()
        {
            Id = id, Name = name, Kind = "groups", Clubs = 4, Groups = 1, Meetings = 1, Draw = "pots",
            Tiebreakers = ["points", "goal_difference", "goals_for"],
            Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
            Out = [.. outs],
        };
        body.Competitions.Add(new CompetitionDef
        {
            Id = "tiny-league", Name = "Tiny League", Short = "TL", Kind = "national_team", Edition = $"{Season}", Tiers = true,
            Entry = new EntryRules
            {
                Rows =
                [
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-a", Count = 4 }] },
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-b", Count = 4 }] },
                ],
            },
            Stages =
            [
                League("tl-a", "League A", [new Flow { Who = "places", Places = [3, 3], To = "tl-po" }]),
                League("tl-b", "League B", [new Flow { Who = "places", Places = [2, 2], To = "tl-po" }]),
                new StageDef
                {
                    Id = "tl-po", Name = "Play-off", Kind = "knockout", Clubs = 2, Advance = 1, Legs = 1,
                    ExtraTime = true, Draw = "seeded", Dates = [$"{Season + 1}-03-24"],
                },
            ],
            // fourth goes down of its own accord, first comes up, and the play-off settles the middle
            Movements =
            [
                new TierMove { From = "tl-a", Places = [4, 4], To = "tl-b" },
                new TierMove { From = "tl-b", Places = [1, 1], To = "tl-a" },
                new TierMove { From = "tl-po", Who = "winners", To = "tl-a" },
                new TierMove { From = "tl-po", Who = "losers", To = "tl-b" },
            ],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 6, 30));
        game.NextSeason();
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 11, 19));

        List<long> In(int edition, string tier) => db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = 'tiny-league' AND stage = @tier",
            new { edition, tier }).ToList();

        // the play-off was actually played
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'tiny-league' AND stage = 'tl-po' AND home_goals IS NOT NULL AND edition = @Season",
            new { Season }));
        var (winner, loser) = db.Connection.QuerySingle<(long Winner, long Loser)>("""
            SELECT winner_club_id, CASE WHEN winner_club_id = home_club_id THEN away_club_id ELSE home_club_id END
            FROM career_cont_match WHERE competition = 'tiny-league' AND stage = 'tl-po' AND edition = @Season
            """, new { Season });

        var (firstA, nextA, nextB) = (In(Season, "tl-a"), In(Season + 1, "tl-a"), In(Season + 1, "tl-b"));
        Assert.Equal(4, nextA.Count);
        Assert.Equal(4, nextB.Count);
        // and the tables say so: League A's fourth is relegated and its third plays off; League B's
        // winner is promoted, its runner-up plays off, and nobody is simply "out"
        var zones = game.Continental("tiny-league", Season)!.Stages.ToDictionary(s => s.Id, s => s.Zones!);
        Assert.Contains(zones["tl-a"], z => z.From == 4 && z.Kind == "relegated" && z.Leads == "Relegated to League B");
        Assert.Contains(zones["tl-a"], z => z.From == 3 && z.Kind == "relegation_playoff");
        Assert.Contains(zones["tl-b"], z => z.From == 1 && z.Kind == "promoted" && z.Leads == "Promoted to League A");
        Assert.Contains(zones["tl-b"], z => z.From == 2 && z.Kind == "promotion_playoff");
        Assert.DoesNotContain(zones["tl-b"], z => z.Kind == "through");

        // whoever came through the play-off is in the top league, and whoever lost it is below
        Assert.Contains(winner, nextA);
        Assert.Contains(loser, nextB);
        // somebody went down from League A without playing anyone for it: the bottom club, which
        // is not the one that lost the play-off
        var down = firstA.Except(nextA).Where(c => c != loser).ToList();
        Assert.Single(down);
        Assert.Contains(down[0], nextB);
        // and nobody was lost or invented on the way
        Assert.Equal(firstA.Concat(In(Season, "tl-b")).Order(), nextA.Concat(nextB).Order());
    }

    [Fact]
    public void A_tournament_match_moves_the_ranking_further_than_a_friendly()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var ranking = game.FifaRanking();
        var a = ranking[0].Id;
        var b = ranking[^1].Id;
        var before = ranking[^1].Points;

        // the same upset, once as a friendly and once as a confederation's finals
        game.RateResult(a, b, 0, 1, CareerGame.MatchImportance.Friendly);
        var asFriendly = game.FifaRanking().First(r => r.Id == b).Points - before;
        var mid = game.FifaRanking().First(r => r.Id == b).Points;
        game.RateResult(a, b, 0, 1, CareerGame.MatchImportance.ConfederationFinals);
        var asFinals = game.FifaRanking().First(r => r.Id == b).Points - mid;

        Assert.True(asFriendly > 0);
        Assert.True(asFinals > asFriendly * 3, $"finals {asFinals} should dwarf a friendly's {asFriendly}");
    }

    /// <summary>
    /// The Nations League from 2028-29: a group of six, two of each pot, in which each team plays the
    /// other of its pot home and away and the other four once (docs/structures-next-format.md).
    /// </summary>
    [Fact]
    public void A_group_of_pot_rivals_plays_its_pot_twice_and_everybody_else_once()
    {
        var clubs = new List<long> { 1, 2, 3, 4, 5, 6 };
        var days = Enumerable.Range(0, 6).Select(i => new DateOnly(2028, 9, 21).AddDays(i * 7)).ToList();
        for (var seed = 0; seed < 20; seed++)
        {
            var m = CareerGame.PotRivalMatches(clubs, new Random(seed), days).ToList();
            Assert.Equal(18, m.Count);
            Assert.Equal(6, m.Select(x => x.Round).Distinct().Count());
            foreach (var team in clubs)
            {
                var mine = m.Where(x => x.Home == team || x.Away == team).ToList();
                Assert.Equal(6, mine.Count);
                Assert.Equal(3, mine.Count(x => x.Home == team));
                // once a match day
                Assert.Equal(6, mine.Select(x => x.Round).Distinct().Count());
                var rival = clubs[(clubs.IndexOf(team) / 2) * 2 + (1 - clubs.IndexOf(team) % 2)];
                var opponents = mine.Select(x => x.Home == team ? x.Away : x.Home).ToList();
                Assert.Equal(2, opponents.Count(o => o == rival));
                // home once and away once against the rival
                Assert.Single(mine, x => x.Home == team && x.Away == rival);
                Assert.Equal(5, opponents.Distinct().Count());
            }
        }
        // a group of seven plays everybody once, on seven match days, the first of them earlier
        var seven = new List<long> { 1, 2, 3, 4, 5, 6, 7 };
        var more = new List<DateOnly> { new(2028, 9, 7) }.Concat(days).ToList();
        var g7 = CareerGame.PotRivalMatches(seven, new Random(3), more).ToList();
        Assert.Equal(21, g7.Count);
        Assert.Equal(7, g7.Select(x => x.Round).Distinct().Count());
        Assert.Contains(g7, x => x.Date == new DateOnly(2028, 9, 7));
        foreach (var team in seven)
            Assert.Equal(6, g7.Where(x => x.Home == team || x.Away == team).Select(x => x.Home == team ? x.Away : x.Home).Distinct().Count());
    }

    /// <summary>
    /// A file with two formats: three leagues this edition, two from the next (as the Nations League
    /// goes from four to three in 2028-29). The first is played to the end, its own rules move the
    /// countries, and the next edition is played in the new leagues.
    /// </summary>
    [Fact]
    public void A_competition_plays_its_next_format_once_the_old_ones_last_edition_is_over()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        body.Competitions.Clear();
        StageDef League(string id, string name, int count, int year, bool rivals = false) => new()
        {
            Id = id, Name = name, Kind = "groups", Clubs = count, Groups = 1, Meetings = 1, Draw = "pots", PotRivals = rivals,
            Tiebreakers = ["points", "goal_difference", "goals_for"],
            Dates = [$"{year}-11-10", $"{year}-11-14", $"{year}-11-18"],
        };
        body.Competitions.Add(new CompetitionDef
        {
            Id = "tiny-league", Name = "Tiny League", Short = "TL", Kind = "national_team", Edition = $"{Season}", Tiers = true,
            Entry = new EntryRules
            {
                Rows =
                [
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-a", Count = 3 }] },
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-b", Count = 3 }] },
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-c", Count = 2 }] },
                ],
            },
            Stages = [League("tl-a", "League A", 3, Season), League("tl-b", "League B", 3, Season), League("tl-c", "League C", 2, Season)],
            // the last edition of three leagues: B's winner goes up, and all of C into B
            Movements =
            [
                new TierMove { From = "tl-b", Places = [1, 1], To = "tl-a" },
                new TierMove { From = "tl-c", Places = [1, 2], To = "tl-b" },
            ],
            Next = new CompetitionDef
            {
                Edition = $"{Season + 1}", Tiers = true,
                Entry = new EntryRules
                {
                    Rows =
                    [
                        new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "tl-a", Count = 4 }] },
                        new AccessRow { Places = [new SlotPlace { Slot = "all", Stage = "tl-b" }] },
                    ],
                },
                Stages = [League("tl-a", "League A", 4, Season + 1), League("tl-b", "League B", 4, Season + 1)],
            },
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 6, 30));
        game.NextSeason();
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 11, 19));

        List<long> In(int edition, string tier) => db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = 'tiny-league' AND stage = @tier",
            new { edition, tier }).ToList();
        var (oldA, oldB, oldC) = (In(Season, "tl-a"), In(Season, "tl-b"), In(Season, "tl-c"));
        Assert.Equal((3, 3, 2), (oldA.Count, oldB.Count, oldC.Count));
        var (newA, newB) = (In(Season + 1, "tl-a"), In(Season + 1, "tl-b"));
        // the new edition has the new leagues, filled by the old rules: A kept and B's winner added,
        // B what was left of it and the whole of the abolished League C
        Assert.Equal(4, newA.Count);
        Assert.Equal(4, newB.Count);
        Assert.Empty(In(Season + 1, "tl-c"));
        Assert.All(oldA, t => Assert.Contains(t, newA));
        Assert.All(oldC, t => Assert.Contains(t, newB));
        Assert.Equal(oldA.Concat(oldB).Concat(oldC).Order(), newA.Concat(newB).Order());
        // and it is played in the new format: four in a league, every one of them meeting the other three
        Assert.Equal(6, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'tiny-league' AND edition = @e AND stage = 'tl-a'", new { e = Season + 1 }));
    }
}
