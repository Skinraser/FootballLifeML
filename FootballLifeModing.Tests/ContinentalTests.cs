using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The confederations' club competitions: who enters comes from the ranking of the associations
/// and from how last season ended at home, and the stages are drawn and played on their own dates.
/// </summary>
public class ContinentalTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>Four countries, each with a top league of four clubs, and a confederation over them.</summary>
    /// <param name="split">
    /// Give each association's league a season that splits, so what a European place is marked on
    /// can be seen: the places are won in the championship group, not in the phase before it.
    /// </param>
    internal static (TempDir Tmp, WorldDb Db, string Structures, List<long> FirstClubs) Continent(int season, bool split = false)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var codes = new[] { "TSA", "TSB", "TSC", "TSD" };
        var first = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            for (var n = 0; n < codes.Length; n++)
            {
                var nation = db.Insert(Schemas.Nation,
                    new Dictionary<string, object?> { ["name"] = $"Country {codes[n]}", ["game_id"] = (long)(n + 1), ["code"] = codes[n] }, tx);
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = $"{codes[n]} League", ["nation_id"] = nation, ["source_name"] = $"{codes[n]} League" }, tx);
                for (var c = 0; c < 4; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{codes[n]} Club {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    if (n == 0) first.Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{codes[n]}{c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        // club 3 of each country is its strongest, so the order is never a tie
                        foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 55 + c * 4 + i % 3);
                        db.Insert(Schemas.Player, values, tx);
                    }
                }
            }
            tx.Commit();
        }

        var structures = tmp.Sub("structures");
        for (var n = 0; n < codes.Length; n++)
            StructureStore.Save(Path.Combine(structures, $"country-{codes[n]}.json"), new CountryStructure
            {
                Country = n + 1,
                Name = $"Country {codes[n]}",
                Season = new SeasonDates { Starts = $"{season}-07-01", Ends = $"{season + 1}-06-30" },
                Leagues =
                [
                    new LeagueStructure
                    {
                        Id = $"{codes[n].ToLowerInvariant()}-1", Name = $"{codes[n]} League", Source = [$"{codes[n]} League"],
                        Level = 1, Clubs = 4, Rounds = 2,
                        Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                        Phases = split
                            ? new SeasonPhases
                            {
                                Kind = PhaseKinds.Split, Carry = PhaseCarry.Full,
                                Groups =
                                [
                                    new PhaseGroup { Name = "Championship group", Places = [1, 2], Rounds = 1 },
                                    new PhaseGroup { Name = "Relegation group", Places = [3, 4], Rounds = 1 },
                                ],
                            }
                            : null,
                    },
                ],
            });

        var bodies = Directory.CreateDirectory(Path.Combine(structures, "confederations")).FullName;
        BodyStore.Save(Path.Combine(bodies, "test"), new BodyStructure
        {
            Id = "tbf",
            Name = "Test Confederation",
            Kind = "confederation",
            Rankings =
            [
                new RankingDef
                {
                    Id = "tbf-assoc", Name = "Association ranking", Of = "association", Method = "uefa_association",
                    Columns = [new RankingColumn { Label = "last", Weight = 1 }],
                    // the order the places are handed out in: TSA best, TSD worst
                    Table =
                    [
                        new RankingRow { Code = "TSA", Values = [40] },
                        new RankingRow { Code = "TSB", Values = [30] },
                        new RankingRow { Code = "TSC", Values = [20] },
                        new RankingRow { Code = "TSD", Values = [10] },
                    ],
                },
            ],
            Competitions =
            [
                new CompetitionDef
                {
                    Id = "tcl", Name = "Test Champions League", Short = "TCL", Kind = "club", Edition = $"{season}/{(season + 1) % 100:00}",
                    Entry = new EntryRules
                    {
                        Ranking = "tbf-assoc",
                        Rows =
                        [
                            new AccessRow
                            {
                                Ranks = [1, 4],
                                Places = [new SlotPlace { Slot = "CH", Stage = "tcl-grp" }, new SlotPlace { Slot = "N2", Stage = "tcl-grp" }],
                            },
                        ],
                    },
                    Stages =
                    [
                        new StageDef
                        {
                            Id = "tcl-grp", Name = "Group stage", Kind = "groups", Groups = 2, Meetings = 1, Clubs = 8,
                            Dates = [$"{season}-09-15", $"{season}-10-20", $"{season}-11-24"],
                            Out = [new Flow { Who = "places", Places = [1, 2], To = "tcl-sf" }],
                        },
                        new StageDef
                        {
                            Id = "tcl-sf", Name = "Semi-finals", Kind = "knockout", Legs = 2, Clubs = 4,
                            Dates = [$"{season + 1}-04-07", $"{season + 1}-04-14"],
                            Out = [new Flow { Who = "winners", To = "tcl-final" }],
                        },
                        new StageDef
                        {
                            Id = "tcl-final", Name = "Final", Kind = "final", Legs = 1, Clubs = 2, Neutral = true,
                            Dates = [$"{season + 1}-05-29"],
                        },
                    ],
                },
            ],
        });
        return (tmp, db, structures, first);
    }

    static void PlayOut(CareerGame game, long club)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    [Fact]
    public void A_place_nobody_fills_is_still_played_for_and_the_field_is_full()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // six places handed out by rank, and two more that no association's league decides: one
        // the body gives to its best association of last season, one the holder would have had —
        // and there is no holder in a first edition, so that place has to be played for by somebody
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var entry = body.Competitions[0].Entry;
        entry.Rows =
        [
            new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "CH", Stage = "tcl-grp" }] },
            new AccessRow { Ranks = [1, 2], Places = [new SlotPlace { Slot = "N2", Stage = "tcl-grp" }] },
        ];
        entry.Extra = [new ExtraPlaces { Name = "Performance spot", Count = 1, Stage = "tcl-grp" }];
        entry.Holders = [new HolderEntry { Of = "tcl", Place = "winner", Stage = "tcl-grp", Adds = true }];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1"));
        PlayOut(game, db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1"));

        var entered = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE competition = 'tcl' AND stage = 'tcl-grp'").ToList();
        // the group stage holds eight: six by rank, and the two the rules leave to the body
        Assert.Equal(8, entered.Count);
        Assert.Equal(entered.Count, entered.Distinct().Count());
    }

    [Fact]
    public void A_club_cannot_be_in_two_of_the_bodys_competitions_at_once()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // the first competition takes each association's champion, and gives its best association
        // one more place — which falls on that association's runner-up. The second competition
        // then asks for runners-up, and must not ask for one who is already in the first.
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var first = body.Competitions[0];
        first.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "CH", Stage = "tcl-grp" }] }];
        first.Entry.Extra = [new ExtraPlaces { Name = "Performance spot", Count = 1, Stage = "tcl-grp" }];

        var second = BodyStore.Load(file).Competitions[0];
        second.Id = "tel";
        second.Name = "Test Second Competition";
        second.Short = "TEL";
        second.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "N2", Stage = "tel-grp" }] }];
        second.Entry.Extra = [];
        second.Entry.Holders = [];
        foreach (var stage in second.Stages) stage.Id = stage.Id.Replace("tcl-", "tel-");
        foreach (var stage in second.Stages)
            foreach (var flow in stage.Out)
                flow.To = flow.To?.Replace("tcl-", "tel-") ?? flow.To;
        body.Competitions = [first, second];
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);

        var both = db.Connection.Rows<long>("""
            SELECT club_id FROM career_cont_entry WHERE competition = 'tcl'
            INTERSECT
            SELECT club_id FROM career_cont_entry WHERE competition = 'tel'
            """).ToList();
        Assert.Empty(both);
    }

    [Fact]
    public void Clubs_sent_in_before_a_competition_begins_do_not_shut_out_its_own_entrants()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // the senior competition takes every association's champion, and the two finalists of a
        // feeder for the runners-up of the two best — whose final is played before the senior
        // competition's first night (the CFU Club Shield and the Caribbean Cup)
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var senior = body.Competitions[0];
        senior.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "CH", Stage = "tcl-grp" }] }];
        senior.Stages[0].Clubs = 6;
        var feeder = new CompetitionDef
        {
            Id = "tsh", Name = "Test Shield", Short = "TSH", Kind = "club", Edition = senior.Edition,
            Entry = new EntryRules
            {
                Ranking = "tbf-assoc",
                Rows = [new AccessRow { Ranks = [1, 2], Places = [new SlotPlace { Slot = "N2", Stage = "tsh-final" }] }],
            },
            Stages =
            [
                new StageDef
                {
                    Id = "tsh-final", Name = "Final", Kind = "final", Legs = 1, Clubs = 2, Neutral = true,
                    Dates = [$"{Season}-09-01"],
                    Out = [new Flow { Who = "winners", To = "tcl-grp" }, new Flow { Who = "losers", To = "tcl-grp" }],
                },
            ],
        };
        body.Competitions = [senior, feeder];
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);

        var entered = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tcl' AND stage = 'tcl-grp'",
            new { Season }).ToList();
        var finalists = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tsh'", new { Season }).ToList();
        Assert.Equal(2, finalists.Count);
        Assert.Equal(6, entered.Count);
        Assert.All(finalists, f => Assert.Contains(f, entered));
    }

    [Fact]
    public void A_regional_cups_finalists_play_the_next_edition_of_the_senior_competition()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // the champions by their leagues, and the two finalists of an autumn cup by places in the
        // senior competition's next edition — the Caribbean Cup's, in the next Champions Cup. Read
        // by nothing, those places left the Champions Cup to the three countries with league places
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var senior = body.Competitions[0];
        senior.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "CH", Stage = "tcl-grp" }] }];
        senior.Stages[0].Clubs = 6;
        var regional = new CompetitionDef
        {
            Id = "trc", Name = "Test Regional Cup", Short = "TRC", Kind = "club", Edition = senior.Edition,
            Entry = new EntryRules
            {
                Ranking = "tbf-assoc",
                Rows = [new AccessRow { Ranks = [1, 2], Places = [new SlotPlace { Slot = "N2", Stage = "trc-final" }] }],
            },
            Stages =
            [
                new StageDef
                {
                    Id = "trc-final", Name = "Final", Kind = "final", Legs = 1, Clubs = 2, Neutral = true,
                    Dates = [$"{Season}-09-01"],
                    Out = [new Flow { Who = "winners", To = "tcl-grp", Next = true }, new Flow { Who = "losers", To = "tcl-grp", Next = true }],
                },
            ],
        };
        body.Competitions = [senior, regional];
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);
        var finalists = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'trc'", new { Season }).ToList();
        Assert.Equal(2, finalists.Count);
        // and its final is played though both finalists are in this year's senior edition already:
        // the place it gives is in the next one
        Assert.Single(db.Connection.Rows<long>(
            "SELECT id FROM career_cont_match WHERE edition = @Season AND competition = 'trc' AND home_goals IS NOT NULL", new { Season }));
        // not this edition's: its own field is the champions alone
        Assert.DoesNotContain(db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tcl'", new { Season }), finalists.Contains);
        PlayOut(game, club);

        var next = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @next AND competition = 'tcl' AND stage = 'tcl-grp'",
            new { next = Season + 1 }).ToList();
        Assert.Equal(6, next.Count);
        Assert.Equal(6, next.Distinct().Count());
        Assert.All(finalists, f => Assert.Contains(f, next));
    }

    [Fact]
    public void A_small_field_in_a_big_bracket_still_reaches_a_final_of_two()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // eight clubs in a bracket of sixteen, as the CFU Club Shield's few in its: played round by
        // round the field halved to one club in the final, who won it without a match
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var tcl = body.Competitions[0];
        tcl.Entry.Rows =
        [
            new AccessRow
            {
                Ranks = [1, 4],
                Places = [new SlotPlace { Slot = "CH", Stage = "tcl-r16" }, new SlotPlace { Slot = "N2", Stage = "tcl-r16" }],
            },
        ];
        tcl.Stages =
        [
            new StageDef { Id = "tcl-r16", Name = "Round of 16", Kind = "knockout", Legs = 1, Clubs = 16, Dates = [$"{Season}-09-15"],
                           Out = [new Flow { Who = "winners", To = "tcl-qf" }] },
            new StageDef { Id = "tcl-qf", Name = "Quarter-finals", Kind = "knockout", Legs = 1, Clubs = 8, Dates = [$"{Season}-10-20"],
                           Out = [new Flow { Who = "winners", To = "tcl-sf" }] },
            new StageDef { Id = "tcl-sf", Name = "Semi-finals", Kind = "knockout", Legs = 1, Clubs = 4, Dates = [$"{Season}-11-24"],
                           Out = [new Flow { Who = "winners", To = "tcl-final" }] },
            new StageDef { Id = "tcl-final", Name = "Final", Kind = "final", Legs = 1, Clubs = 2, Neutral = true, Dates = [$"{Season + 1}-04-14"] },
        ];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        int Matches(string stage) => (int)db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE edition = @Season AND competition = 'tcl' AND stage = @stage AND home_goals IS NOT NULL",
            new { Season, stage });
        // the eight skip the round of sixteen, then four ties, two and the final
        Assert.Equal(0, Matches("tcl-r16"));
        Assert.Equal(4, Matches("tcl-qf"));
        Assert.Equal(2, Matches("tcl-sf"));
        Assert.Equal(1, Matches("tcl-final"));
        Assert.NotNull(game.Continental("tbf/tcl")!.Winner);
    }

    [Fact]
    public void Two_leagues_drawn_cross_league_meet_only_each_other_three_times_each()
    {
        // the Leagues Cup's phase one: eighteen of Liga MX and eighteen of MLS, three matches each,
        // every one against the other league
        var mex = Enumerable.Range(1, 18).Select(i => (long)i).ToList();
        var usa = Enumerable.Range(101, 18).Select(i => (long)i).ToList();
        var stage = new StageDef { Id = "lc-p1", Kind = "league_phase", Matches = 3, DrawRules = ["cross_league"] };
        var dates = new List<DateOnly> { new(2027, 8, 4), new(2027, 8, 8), new(2027, 8, 12) };
        var matches = CareerGame.CrossLeagueMatches([.. mex, .. usa], stage, dates, new Random(7), c => c < 100 ? "MEX" : "USA");

        Assert.Equal(54, matches.Count);
        Assert.All(matches, m => Assert.NotEqual(m.Home < 100, m.Away < 100));
        foreach (var club in mex.Concat(usa))
        {
            var mine = matches.Where(m => m.Home == club || m.Away == club).ToList();
            Assert.Equal(3, mine.Count);
            Assert.Equal(3, mine.Select(m => m.Home == club ? m.Away : m.Home).Distinct().Count());
            Assert.Equal(3, mine.Select(m => m.Matchday).Distinct().Count());
            Assert.InRange(mine.Count(m => m.Home == club), 1, 2);
        }
    }

    [Fact]
    public void A_club_holds_places_in_two_competitions_of_different_parts_of_the_year()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // a summer cup over before the senior competition begins, for the two best associations'
        // champions — who have places in the senior competition too. Liga MX's best play the
        // spring's Champions Cup and the summer's Leagues Cup both; settled as though a club could
        // hold one place in all of a year, the summer cup went to the clubs further down
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var senior = body.Competitions[0];
        senior.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "CH", Stage = "tcl-grp" }] }];
        senior.Stages[0].Clubs = 4;
        var summer = new CompetitionDef
        {
            Id = "tsc", Name = "Test Summer Cup", Short = "TSC", Kind = "club", Edition = senior.Edition,
            Entry = new EntryRules
            {
                Ranking = "tbf-assoc",
                Rows = [new AccessRow { Ranks = [1, 2], Places = [new SlotPlace { Slot = "CH", Stage = "tsc-final" }] }],
            },
            Stages =
            [
                new StageDef
                {
                    Id = "tsc-final", Name = "Final", Kind = "final", Legs = 1, Clubs = 2, Neutral = true,
                    Dates = [$"{Season}-07-20"],
                },
            ],
        };
        body.Competitions = [senior, summer];
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);

        var senior4 = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tcl'", new { Season }).ToHashSet();
        var summer2 = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tsc'", new { Season }).ToList();
        Assert.Equal(4, senior4.Count);
        Assert.Equal(2, summer2.Count);
        // the same champions: TSA's and TSB's are in both
        Assert.All(summer2, c => Assert.Contains(c, senior4));
    }

    [Fact]
    public void A_round_fed_by_another_competitions_losers_is_drawn_once_that_round_is_over()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // the second competition's first round sends its losers into a qualifying round of the
        // first, two weeks later (the Europa League's second round and the Conference League's third)
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var senior = body.Competitions[0];
        senior.Stages.Insert(0, new StageDef
        {
            Id = "tcl-q", Name = "Qualifying round", Kind = "knockout", Legs = 2, Clubs = 4,
            Dates = [$"{Season}-08-25", $"{Season}-09-01"],
        });
        var junior = new CompetitionDef
        {
            Id = "tel", Name = "Test Europa League", Short = "TEL", Kind = "club", Edition = senior.Edition,
            Entry = new EntryRules
            {
                Ranking = "tbf-assoc",
                Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "N3", Stage = "tel-q1" }, new SlotPlace { Slot = "N4", Stage = "tel-q1" }] }],
            },
            Stages =
            [
                new StageDef
                {
                    Id = "tel-q1", Name = "First qualifying round", Kind = "knockout", Legs = 2, Clubs = 8,
                    Dates = [$"{Season}-08-04", $"{Season}-08-11"],
                    Out = [new Flow { Who = "losers", To = "tcl-q" }],
                },
            ],
        };
        body.Competitions = [senior, junior];
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        for (var i = 0; i < 400 && string.CompareOrdinal(game.Info().Date!, $"{Season}-08-18") < 0; i++)
        {
            var r = game.SimulateTo($"{Season}-08-18");
            if (r.Stopped == "season-end") break;
        }

        // the feeding round is over, and the round it fed is drawn a week before its first night
        Assert.Equal(0L, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'tel' AND stage = 'tel-q1' AND home_goals IS NULL"));
        Assert.Equal(1L, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_drawn WHERE competition = 'tcl' AND stage = 'tcl-q'"));
        var ties = db.Connection.Rows<(string Date, long? Goals)>(
            "SELECT date, home_goals FROM career_cont_match WHERE competition = 'tcl' AND stage = 'tcl-q'").ToList();
        Assert.Equal(4, ties.Count);
        Assert.All(ties, t => Assert.Null(t.Goals));
    }

    [Fact]
    public void A_competition_with_prize_money_pays_by_round_result_place_and_title()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        body.Competitions[0].Prizes = new CompetitionPrizes
        {
            Reach = new() { ["tcl-grp"] = 1_000_000, ["tcl-sf"] = 500_000, ["tcl-final"] = 700_000 },
            Out = new() { ["tcl-sf"] = 50_000 },
            Win = 10_000, Draw = 3_000,
            Table = new TablePrizes { Share = 1_000, Bands = [new PrizeBand { Places = [1, 1], Amount = 100_000 }] },
            Value = 2_000, Winner = 999_000,
        };
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);

        long Paid(string what) => db.Connection.ExecuteScalar<long>(
            "SELECT coalesce(sum(amount), 0) FROM career_cont_prize WHERE competition = 'tcl' AND what LIKE @what", new { what });
        long Count(string what) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_prize WHERE competition = 'tcl' AND what LIKE @what", new { what });
        // the eight clubs of the group stage, the four of the semi-finals, the two of the final
        Assert.Equal(8 * 1_000_000, Paid("reach:tcl-grp"));
        Assert.Equal(4 * 500_000, Paid("reach:tcl-sf"));
        Assert.Equal(2 * 700_000, Paid("reach:tcl-final"));
        // the share by standing: one to eight shares among the eight
        Assert.Equal(2_000 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8), Paid("value"));
        // every group match paid for its result: a winner, or both sides of a draw
        var results = db.Connection.Rows<(long Home, long Away)>(
            "SELECT home_goals, away_goals FROM career_cont_match WHERE competition = 'tcl' AND stage = 'tcl-grp'").ToList();
        Assert.Equal(results.Sum(r => r.Home == r.Away ? 6_000L : 10_000L), Paid("match:%"));
        // the table by place: each group's two clubs ranked across both, the best with its band
        Assert.Equal(1_000 * (1 + 2 + 3 + 4 + 5 + 6 + 7 + 8) + 100_000, Paid("table:tcl-grp"));
        // the two knocked out of the semi-finals, and the winner on top
        Assert.Equal(2, Count("out:tcl-sf"));
        var winner = db.Connection.ExecuteScalar<long>("SELECT club_id FROM career_cont_won WHERE competition = 'tcl'");
        Assert.Equal(999_000, db.Connection.ExecuteScalar<long>(
            "SELECT amount FROM career_cont_prize WHERE competition = 'tcl' AND what = 'winner' AND club_id = @winner", new { winner }));
    }

    [Fact]
    public void A_club_in_a_competition_of_another_part_of_the_year_can_still_enter()
    {
        var (tmp, db, structures, _) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // a summer competition whose final is played before the main one begins, with the field
        // the file names (the CFU Club Shield, played in July, and the Champions Cup's spring):
        // its clubs are not in the main competition at the same time, so they may enter it too
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var main = body.Competitions[0];
        main.Entry.Rows =
        [
            new AccessRow
            {
                Ranks = [1, 1],
                Places =
                [
                    new SlotPlace { Slot = "CH", Stage = "tcl-grp" }, new SlotPlace { Slot = "N2", Stage = "tcl-grp" },
                    new SlotPlace { Slot = "N3", Stage = "tcl-grp" }, new SlotPlace { Slot = "N4", Stage = "tcl-grp" },
                ],
            },
        ];
        main.Stages[0].Clubs = 4;
        var summer = new CompetitionDef
        {
            Id = "tsu", Name = "Test Summer Cup", Short = "TSU", Kind = "club", Edition = main.Edition,
            Entry = new EntryRules
            {
                Ranking = "tbf-assoc",
                Rows =
                [
                    new AccessRow { Members = ["TSA"], Places = [new SlotPlace { Slot = "named", Stage = "tsu-final" }], Edition = Season, Clubs = ["TSA Club 0"] },
                    new AccessRow { Members = ["TSB"], Places = [new SlotPlace { Slot = "named", Stage = "tsu-final" }], Edition = Season, Clubs = ["TSB Club 0"] },
                ],
            },
            Stages =
            [
                new StageDef { Id = "tsu-final", Name = "Final", Kind = "final", Legs = 1, Clubs = 2, Neutral = true, Dates = [$"{Season}-08-01"] },
            ],
        };
        body.Competitions = [main, summer];
        BodyStore.Save(file, body);

        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club ORDER BY id LIMIT 1");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club);
        PlayOut(game, club);

        var tsaClub0 = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'TSA Club 0'");
        var inSummer = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tsu'", new { Season }).ToList();
        var inMain = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'tcl' AND stage = 'tcl-grp'", new { Season }).ToList();
        Assert.Contains(tsaClub0, inSummer);
        Assert.Equal(4, inMain.Count);
        Assert.Contains(tsaClub0, inMain);
    }

    [Fact]
    public void The_field_is_the_champion_and_runner_up_of_every_association()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // the field is settled as soon as it can be: the leagues that send clubs to it are over, so
        // the career's first day draws the edition's opening stage rather than its first night
        Assert.Equal(8, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_cont_entry WHERE competition = 'tcl'"));
        PlayOut(game, clubs[0]);

        var entries = db.Connection.Query<(long Club, string Stage)>(
            "SELECT club_id, stage FROM career_cont_entry WHERE competition = 'tcl' AND stage = 'tcl-grp'").ToList();
        Assert.Equal(8, entries.Count);
        Assert.All(entries, e => Assert.Equal("tcl-grp", e.Stage));
        // two clubs from each of the four countries, and nobody twice
        Assert.Equal(8, entries.Select(e => e.Club).Distinct().Count());
        var perCountry = db.Connection.Query<(long Nation, long Count)>("""
            SELECT c.nation_id, count(*) FROM career_cont_entry e JOIN club c ON c.id = e.club_id
            WHERE e.competition = 'tcl' AND e.stage = 'tcl-grp' GROUP BY c.nation_id
            """).ToList();
        Assert.Equal(4, perCountry.Count);
        Assert.All(perCountry, p => Assert.Equal(2, p.Count));
    }

    [Fact]
    public void The_groups_are_played_then_the_knockouts_and_somebody_wins_it()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var view = game.Continental("tbf/tcl");
        Assert.NotNull(view);
        Assert.Equal("Test Champions League", view.Name);
        Assert.Equal(3, view.Stages.Count);

        // two groups of four, each club meeting the others once: six matches a group
        var groups = view.Stages[0];
        Assert.Equal(12, groups.Matches.Count);
        Assert.All(groups.Matches, m => Assert.NotNull(m.HomeGoals));
        Assert.Equal(8, groups.Table.Count);
        Assert.Equal([1, 2], groups.Table.Select(r => r.Group).Distinct().Order().ToArray());
        Assert.All(groups.Table, r => Assert.Equal(3, r.Played));
        Assert.All(groups.Table, r => Assert.Equal(r.Won * 3 + r.Drawn, r.Points));

        // the top two of each group go through to two-legged semi-finals
        var semis = view.Stages[1];
        Assert.Equal(4, semis.Matches.Count);
        Assert.Equal(2, semis.Matches.Select(m => m.Tie).Distinct().Count());
        var through = groups.Table.Where(r => r.Position <= 2).Select(r => r.ClubId).ToHashSet();
        Assert.Equal(through, semis.Matches.SelectMany(m => new[] { m.HomeId, m.AwayId }).ToHashSet());

        // and the two that come through meet in the final
        var final = view.Stages[2];
        Assert.Single(final.Matches);
        Assert.NotNull(view.Winner);
        var winners = semis.Matches.Where(m => m.WinnerId != null).Select(m => m.WinnerId!.Value).ToHashSet();
        Assert.Equal(winners, new[] { final.Matches[0].HomeId, final.Matches[0].AwayId }.ToHashSet());
    }

    [Fact]
    public void A_final_whose_night_comes_before_the_semi_finals_are_over_waits_for_them()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // the final on the semi-finals' second night, as the 2029 Club World Cup's semi-finals were
        // on its quarter-finals' once those had been moved on for their clubs' rest: drawn that
        // morning, before the semi-finals were played, the final had nobody in it and nobody won
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var stages = body.Competitions[0].Stages;
        stages[2].Dates = [stages[1].Dates[^1]];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var view = game.Continental("tbf/tcl")!;
        var semis = view.Stages[1];
        var final = view.Stages[2];
        Assert.Single(final.Matches);
        Assert.NotNull(final.Matches[0].HomeGoals);
        Assert.NotNull(view.Winner);
        var winners = semis.Matches.Where(m => m.WinnerId != null).Select(m => m.WinnerId!.Value).ToHashSet();
        Assert.Equal(winners, new[] { final.Matches[0].HomeId, final.Matches[0].AwayId }.ToHashSet());
        // played after the semi-finals, on a night of its own
        Assert.True(string.CompareOrdinal(final.Matches[0].Date, semis.Matches.Max(m => m.Date)) > 0);
    }

    [Fact]
    public void The_world_is_paid_for_its_european_nights_too_and_not_only_you()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var yours = clubs[0];
        game.Start("Manager", yours, seed: 4);
        PlayOut(game, yours);

        // every club that played a European night is better off for it. Before this the money
        // reached YOUR club alone — it was a share of your own income, paid on your own mirrored
        // fixtures — so the rest of the world played in Europe for nothing (docs/economy.md).
        var played = db.Connection.Rows<long>("""
            SELECT home_club_id FROM career_cont_match WHERE home_goals IS NOT NULL
            UNION
            SELECT away_club_id FROM career_cont_match WHERE home_goals IS NOT NULL
            """);
        Assert.True(played.Count > 2, "nobody played a European night at all");
        var others = played.Where(c => c != yours).ToList();
        Assert.NotEmpty(others);

        // what each club took from broadcasting over the season, against what its own league pays
        // it: the two groups are then on the same scale whatever each club's own deal is worth.
        // The season's books are the kept ones — 30 June clears the running counters.
        var books = db.Connection.Rows<(long Club, long Tv)>(
                "SELECT club_id, tv FROM career_club_finance")
            .ToDictionary(x => x.Club, x => (double)x.Tv);
        var deals = db.Connection.Rows<(long Club, long Tv)>(
                "SELECT club_id, tv_income FROM career_club WHERE tv_income > 0")
            .ToDictionary(x => x.Club, x => (double)x.Tv);
        Assert.NotEmpty(books);
        var stayedHome = deals.Keys.Where(c => !played.Contains(c) && books.ContainsKey(c)).ToList();
        Assert.NotEmpty(stayedHome);
        double Share(IEnumerable<long> group) => group.Where(c => books.ContainsKey(c) && deals.ContainsKey(c))
            .Average(c => books[c] / deals[c]);
        Assert.True(Share(others) > Share(stayedHome) * 1.1,
            $"Europe paid {Share(others):0.00} of a league season against {Share(stayedHome):0.00} for staying home");
    }

    [Fact]
    public void Your_own_european_nights_are_matches_you_play()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the strongest club of the first country, which wins its league and so is in Europe
        var yours = clubs[3];
        game.Start("Manager", yours);
        PlayOut(game, yours);

        var nights = game.YourCupFixtures(yours).Where(f => f.Kind == "continental").ToList();
        Assert.NotEmpty(nights);
        Assert.All(nights, f => Assert.Equal("Test Champions League", f.Competition));
        Assert.All(nights, f => Assert.False(string.IsNullOrEmpty(f.Stage)));
        // each one is a real match: a report with players behind it, not a score out of nowhere
        Assert.All(nights, f => Assert.NotNull(f.HomeGoals));
        Assert.All(nights, f => Assert.NotEmpty(game.Match(f.Id).Players));

        // every European match of yours is one of them, and carries the same score
        var view = game.Continental("tbf/tcl")!;
        var played = view.Stages.SelectMany(s => s.Matches).Where(m => m.HomeId == yours || m.AwayId == yours).ToList();
        Assert.Equal(nights.Count, played.Count);
        Assert.Equal(played.Select(m => (m.Date, m.HomeGoals, m.AwayGoals)).Order(),
            nights.Select(f => (f.Date, f.HomeGoals, f.AwayGoals)).Order());
    }

    [Fact]
    public void A_tie_level_over_both_legs_goes_to_penalties()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var semis = game.Continental("tbf/tcl")!.Stages[1];
        foreach (var tie in semis.Matches.GroupBy(m => m.Tie))
        {
            var first = tie.OrderBy(m => m.Leg).First();
            // a score is the whole match: extra time is already in it, and never more than it
            Assert.All(tie, m => Assert.True(m.ExtraHome <= m.HomeGoals && m.ExtraAway <= m.AwayGoals));
            var forHome = tie.Sum(m => m.HomeId == first.HomeId ? m.HomeGoals!.Value : m.AwayGoals!.Value);
            var forAway = tie.Sum(m => m.HomeId == first.HomeId ? m.AwayGoals!.Value : m.HomeGoals!.Value);
            var winner = tie.First().WinnerId;
            Assert.NotNull(winner);
            if (forHome != forAway)
            {
                Assert.Equal(forHome > forAway ? first.HomeId : first.AwayId, winner);
                // won in play, extra time included: no shoot-out is shown, not even a 0–0 one
                Assert.All(tie, m => Assert.Null(m.PensHome));
            }
            else
            {
                Assert.Equal("penalties", tie.First().DecidedBy);
                var shootout = Assert.Single(tie, m => m.PensHome != null);
                Assert.NotEqual(shootout.PensHome, shootout.PensAway);
            }
            // both legs of a tie carry the same winner
            Assert.All(tie, m => Assert.Equal(winner, m.WinnerId));
        }
    }

    [Fact]
    public void Last_seasons_champions_take_the_places_the_season_after()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        // the first season had no history, so the strongest clubs stood in; the second has a table
        var champions = db.Connection.Query<(long Competition, long Club)>(
            "SELECT competition_id, club_id FROM career_league_final WHERE position = 1").ToList();
        Assert.Equal(4, champions.Count);

        game.NextSeason();
        PlayOut(game, clubs[0]);
        var entries = db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @e AND competition = 'tcl' AND stage = 'tcl-grp'",
            new { e = Season + 1 }).ToHashSet();
        Assert.Equal(8, entries.Count);
        Assert.All(champions, c => Assert.Contains(c.Club, entries));
    }

    [Fact]
    public void Without_the_confederation_files_nothing_continental_is_played()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        Directory.Delete(Path.Combine(structures, "confederations"), true);
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_cont_entry"));
        Assert.Null(game.Continental("tbf/tcl"));
    }

    [Fact]
    public void A_stage_whose_file_has_no_dates_is_still_given_days_to_be_played_on()
    {
        // the real AFC and CAF files leave some stages dateless; without days of their own those
        // competitions could never reach a final
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(path);
        body.Competitions[0].Stages[1].Dates = [];   // the semi-finals lose their dates
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var view = game.Continental("tbf/tcl")!;
        var semis = view.Stages[1];
        Assert.Equal(4, semis.Matches.Count);
        Assert.All(semis.Matches, m => Assert.NotNull(m.HomeGoals));
        // and they sit between the groups and the final, where they belong
        var groupsEnd = view.Stages[0].Matches.Max(m => m.Date);
        var finalDay = view.Stages[2].Matches[0].Date;
        Assert.All(semis.Matches, m => Assert.True(string.CompareOrdinal(m.Date, groupsEnd) > 0, $"{m.Date} is not after {groupsEnd}"));
        Assert.All(semis.Matches, m => Assert.True(string.CompareOrdinal(m.Date, finalDay) < 0, $"{m.Date} is not before {finalDay}"));
        Assert.NotNull(view.Winner);
    }

    [Fact]
    public void A_league_phase_gives_every_club_the_same_number_of_matches()
    {
        var rng = new Random(11);
        var pool = Enumerable.Range(1, 36).Select(i => (long)i).ToList();
        var stage = new StageDef { Id = "lp", Kind = "league_phase", Matches = 8, Dates = [] };
        var dates = Enumerable.Range(0, 8).Select(i => new DateOnly(2026, 9, 1).AddDays(i * 21)).ToList();
        var matches = CareerGame.LeaguePhaseDraw(pool, stage, dates, rng);

        var played = pool.ToDictionary(p => p, p => matches.Count(m => m.Home == p || m.Away == p));
        Assert.All(played, p => Assert.Equal(8, p.Value));
        // nobody meets the same club twice, and nobody plays twice on a matchday
        var pairs = matches.Select(m => m.Home < m.Away ? (m.Home, m.Away) : (m.Away, m.Home)).ToList();
        Assert.Equal(pairs.Count, pairs.Distinct().Count());
        foreach (var dayGroup in matches.GroupBy(m => m.Matchday))
        {
            var clubs = dayGroup.SelectMany(m => new[] { m.Home, m.Away }).ToList();
            Assert.Equal(clubs.Count, clubs.Distinct().Count());
        }
    }

    public static TheoryData<int> HundredSeeds() => new(Enumerable.Range(1, 100));

    /// <summary>
    /// Euro 2028 qualifying as UEFA seeded it (the 2026-27 Nations League's interim ranking), with
    /// Russia added at the bottom of League D: pots of twelve and a fifth of seven, so seven groups
    /// of five and five of four. Every group takes one team of each pot, the fifth pot only the
    /// groups of five; the 24 with Nations League matches in March go in a group of four or one
    /// to a group of five, and none of them plays on the two March match days.
    /// </summary>
    [Theory]
    [MemberData(nameof(HundredSeeds))]
    public void Euro_qualifying_is_drawn_from_its_pots_and_keeps_March_free_for_the_Nations_League(int seed)
    {
        string[] ranked =
        [
            "ENG", "POR", "FRA", "GER", "ESP", "BEL", "NED", "NOR", "GRE", "ITA", "DEN", "CRO",
            "WAL", "SRB", "TUR", "CZE", "SUI", "SWE", "AUT", "NIR", "SVN", "BIH", "HUN", "IRL",
            "UKR", "SCO", "KVX", "POL", "ISR", "ROU", "GEO", "MKD", "MNE", "ALB", "ISL", "SVK",
            "EST", "BLR", "FRO", "CYP", "FIN", "MDA", "ARM", "BUL", "KAZ", "LUX", "LVA", "SMR",
            "MLT", "AZE", "LTU", "AND", "GIB", "LIE", "RUS",
        ];
        string[] march =
        [
            "FRA", "ESP", "ENG", "NOR", "POR", "NED", "GER", "BEL",                         // quarter-finals
            "DEN", "CRO", "WAL", "SRB", "SVN", "BIH", "HUN", "IRL",                         // A/B play-offs
            "ISR", "ROU", "GEO", "MKD", "EST", "BLR", "FRO", "CYP",                         // B/C play-offs
        ];
        var pool = Enumerable.Range(1, ranked.Length).Select(i => (long)i).ToList();
        long Team(string code) => Array.IndexOf(ranked, code) + 1;
        int Pot(long team) => (int)(team - 1) / 12;
        var busy = march.Select(Team).ToList();
        var stage = new StageDef { Id = "gs", Kind = "groups", Groups = 12, Meetings = 2 };
        var dates = Enumerable.Range(0, 10).Select(i => new DateOnly(2027, 3, 1).AddDays(i * 30)).ToList();
        var matches = CareerGame.GroupDraw(pool, stage, dates, new Random(seed), busy);

        var groups = matches.SelectMany(m => new[] { (m.Group, Team: m.Home), (m.Group, Team: m.Away) }).Distinct()
            .GroupBy(x => x.Group).ToDictionary(g => g.Key, g => g.Select(x => x.Team).ToList());
        Assert.Equal(12, groups.Count);
        Assert.All(pool, t => Assert.Single(groups.Values, g => g.Contains(t)));
        Assert.Equal(7, groups.Values.Count(g => g.Count == 5));
        Assert.Equal(5, groups.Values.Count(g => g.Count == 4));
        foreach (var g in groups.Values)
        {
            // one of each pot; the fifth (Malta to Russia) only in the groups of five
            Assert.Equal(Enumerable.Range(0, g.Count).ToList(), g.Select(Pot).Order().ToList());
            if (g.Count == 5) Assert.True(g.Count(busy.Contains) <= 1, "two of the Nations League's March teams in a group of five");
        }
        // nobody with Nations League matches in March plays on the first two match days
        Assert.DoesNotContain(matches, m => m.Date < dates[2] && (busy.Contains(m.Home) || busy.Contains(m.Away)));
        foreach (var g in groups)
        {
            var ms = matches.Where(m => m.Group == g.Key).ToList();
            // a group of four plays its six rounds on the last six days; a group of five every pairing twice, two a match day
            if (g.Value.Count == 4) Assert.All(ms, m => Assert.True(m.Date >= dates[4], $"{m.Date} is before {dates[4]}"));
            else
            {
                Assert.Equal(20, ms.Count);
                Assert.All(ms.GroupBy(m => m.Date), d => Assert.Equal(2, d.Count()));
            }
        }
    }

    [Theory]
    [InlineData(4, 8)]
    [InlineData(6, 6)]
    public void A_league_phase_is_drawn_from_pots_with_associations_apart(int pots, int matches)
    {
        // 36 clubs best first, three from each of twelve associations spread over the pots
        var pool = Enumerable.Range(1, 36).Select(i => (long)i).ToList();
        string Code(long t) => $"A{(t - 1) % 12}";
        var stage = new StageDef { Id = "lp", Kind = "league_phase", Draw = "pots", Pots = pots, Matches = matches };
        var dates = Enumerable.Range(0, matches).Select(i => new DateOnly(2027, 9, 15).AddDays(i * 14)).ToList();
        foreach (var seed in new[] { 1, 2, 3, 4 })
        {
            var drawn = CareerGame.LeaguePhaseDraw(pool, stage, dates, new Random(seed), t => Code(t), (a, b) => a == "A0" && b == "A1" || a == "A1" && b == "A0");
            Assert.Equal(36 * matches / 2, drawn.Count);
            var size = 36 / pots;
            foreach (var club in pool)
            {
                var mine = drawn.Where(m => m.Home == club || m.Away == club).ToList();
                var against = mine.Select(m => m.Home == club ? m.Away : m.Home).ToList();
                Assert.Equal(matches, mine.Count);
                Assert.Equal(matches / 2, mine.Count(m => m.Home == club));
                Assert.Equal(matches, mine.Select(m => m.Matchday).Distinct().Count());
                Assert.Equal(matches, against.Distinct().Count());
                // the same number from every pot
                Assert.All(against.GroupBy(o => (o - 1) / size), g => Assert.Equal(matches / pots, g.Count()));
                Assert.Equal(pots, against.Select(o => (o - 1) / size).Distinct().Count());
                // never its own association nor a banned one, never three of another
                Assert.DoesNotContain(against, o => Code(o) == Code(club));
                Assert.All(against.GroupBy(Code), g => Assert.True(g.Count() <= 2));
                if (Code(club) == "A0") Assert.DoesNotContain(against, o => Code(o) == "A1");
            }
        }
    }

    [Fact]
    public void A_league_phase_keeps_seven_clubs_of_one_association_apart()
    {
        // the 2029/30 Champions League of a career: seven English clubs, five Italian, and so down
        var counts = new[] { 7, 5, 4, 4, 3, 3, 2, 1, 1, 1, 1, 1, 1, 1, 1 };
        var codes = counts.SelectMany((n, i) => Enumerable.Repeat($"A{i}", n)).ToList();
        var stage = new StageDef { Id = "lp", Kind = "league_phase", Draw = "pots", Pots = 4, Matches = 8 };
        var dates = Enumerable.Range(0, 8).Select(i => new DateOnly(2029, 9, 15).AddDays(i * 14)).ToList();
        foreach (var seed in new[] { 1, 2, 3 })
        {
            // the associations spread over the seeding as a ranking would leave them
            var rng = new Random(seed);
            var shuffled = codes.OrderBy(_ => rng.Next()).ToList();
            var pool = Enumerable.Range(1, 36).Select(i => (long)i).ToList();
            string Code(long t) => shuffled[(int)t - 1];
            var drawn = CareerGame.LeaguePhaseDraw(pool, stage, dates, new Random(seed), Code);
            Assert.Equal(144, drawn.Count);
            Assert.DoesNotContain(drawn, m => Code(m.Home) == Code(m.Away));
        }
    }

    [Fact]
    public void A_team_in_two_competitions_is_never_given_two_matches_too_close()
    {
        // South Africa (1) plays its World Cup qualifiers on 20 and 24 March; the Cup of Nations
        // qualifiers were given 24 and 28 March for it, against Ghana (2) and Tanzania (3)
        var d = (int day) => new DateOnly(2029, 3, day);
        var busy = new Dictionary<long, List<DateOnly>> { [1] = [d(20), d(24)] };
        var matches = new List<CareerGame.ContMatch>
        {
            new(1, 5, 0, 1, d(24), 2, 1), new(1, 6, 0, 1, d(28), 1, 3),
            new(1, 5, 0, 1, d(24), 3, 4),
        };
        var spread = CareerGame.Spread(matches, busy, d(1));
        var all = busy[1].Concat(spread.Where(m => m.Home == 1 || m.Away == 1).Select(m => m.Date)).Order().ToList();
        Assert.All(all.Zip(all.Skip(1)), p => Assert.True(p.Second.DayNumber - p.First.DayNumber >= 3, $"{p.First} and {p.Second}"));
        // the match not involving South Africa keeps its day
        Assert.Equal(d(24), spread.Single(m => m.Home == 3 && m.Away == 4).Date);
    }

    [Fact]
    public void A_stage_with_two_matchdays_on_one_day_spreads_them_and_keeps_legs_in_order()
    {
        var d = (int day) => new DateOnly(2026, 8, day);
        // three matchdays of a group all given the 13th
        var group = new List<CareerGame.ContMatch> { new(1, 1, 0, 1, d(13), 1, 2), new(1, 2, 0, 1, d(13), 3, 1), new(1, 3, 0, 1, d(13), 1, 4) };
        var days = CareerGame.Spread(group, new Dictionary<long, List<DateOnly>>(), d(1)).Select(m => m.Date).Order().ToList();
        Assert.Equal(3, days.Distinct().Count());
        // a tie's second leg pushed into: the first leg must still come before it
        var tie = new List<CareerGame.ContMatch> { new(0, 0, 1, 1, d(18), 5, 6), new(0, 0, 1, 2, d(25), 6, 5) };
        var busy = new Dictionary<long, List<DateOnly>> { [5] = [d(18)], [6] = [d(25)] };
        var legs = CareerGame.Spread(tie, busy, d(1));
        Assert.True(legs.Single(m => m.Leg == 1).Date < legs.Single(m => m.Leg == 2).Date);
        Assert.DoesNotContain(legs, m => m.Date == d(18) || m.Date == d(25));
    }

    /// <summary>A club's match moved for a clash stays on a European night, clear of its weekend league.</summary>
    [Fact]
    public void A_clubs_moved_match_stays_midweek()
    {
        var wed = new DateOnly(2027, 9, 15);
        var spread = CareerGame.Spread([new(0, 1, 0, 1, wed, 1, 2)], new Dictionary<long, List<DateOnly>> { [1] = [wed] }, wed.AddDays(-30),
            day => day.DayOfWeek is DayOfWeek.Tuesday or DayOfWeek.Wednesday or DayOfWeek.Thursday);
        Assert.Contains(spread[0].Date.DayOfWeek, new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday });
        Assert.True(Math.Abs(spread[0].Date.DayNumber - wed.DayNumber) >= 3);
    }

    [Fact]
    public void A_league_phase_the_pots_dont_divide_still_keeps_associations_apart()
    {
        // 37 clubs, one over, from twelve associations: drawn without pots, but never two of one
        var pool = Enumerable.Range(1, 37).Select(i => (long)i).ToList();
        string Code(long t) => $"A{(t - 1) % 12}";
        var stage = new StageDef { Id = "lp", Kind = "league_phase", Draw = "pots", Pots = 6, Matches = 6 };
        var dates = Enumerable.Range(0, 6).Select(i => new DateOnly(2029, 10, 1).AddDays(i * 14)).ToList();
        var drawn = CareerGame.LeaguePhaseDraw(pool, stage, dates, new Random(4), Code);
        Assert.DoesNotContain(drawn, m => Code(m.Home) == Code(m.Away));
    }

    [Fact]
    public void Groups_are_drawn_from_pots_one_of_each_to_a_group()
    {
        // 48 teams best first in 12 groups: every group has one of the best twelve, one of the
        // next twelve and so on, never a group of the weakest
        var pool = Enumerable.Range(1, 48).Select(i => (long)i).ToList();
        var stage = new StageDef { Id = "gs", Kind = "groups", Groups = 12, Meetings = 2 };
        var dates = Enumerable.Range(0, 6).Select(i => new DateOnly(2027, 9, 1).AddDays(i * 7)).ToList();
        foreach (var seed in new[] { 1, 2, 3 })
        {
            var matches = CareerGame.GroupDraw(pool, stage, dates, new Random(seed));
            var groups = matches.SelectMany(m => new[] { (m.Group, Team: m.Home), (m.Group, Team: m.Away) }).Distinct()
                .GroupBy(x => x.Group).ToDictionary(g => g.Key, g => g.Select(x => x.Team).ToList());
            Assert.Equal(12, groups.Count);
            foreach (var g in groups.Values)
                Assert.Equal([0, 1, 2, 3], g.Select(t => (int)((t - 1) / 12)).OrderBy(p => p).ToList());
        }
    }

    [Fact]
    public void A_group_draw_keeps_apart_the_teams_its_rules_say()
    {
        // two clubs of each of 16 associations, 8 groups of 4: no group has two of one association
        var pool = Enumerable.Range(1, 32).Select(i => (long)i).ToList();
        string Code(long t) => $"A{(t - 1) % 16}";
        var stage = new StageDef { Id = "gs", Kind = "groups", Groups = 8, Meetings = 2 };
        var dates = Enumerable.Range(0, 6).Select(i => new DateOnly(2027, 9, 1).AddDays(i * 7)).ToList();
        var matches = CareerGame.GroupDraw(pool, stage, dates, new Random(9), apart: (team, group) => group.Any(o => Code(o) == Code(team)));
        var groups = matches.SelectMany(m => new[] { (m.Group, Team: m.Home), (m.Group, Team: m.Away) }).Distinct()
            .GroupBy(x => x.Group).Select(g => g.Select(x => x.Team).ToList()).ToList();
        Assert.Equal(8, groups.Count);
        Assert.All(groups, g => Assert.Equal(g.Count, g.Select(Code).Distinct().Count()));
    }

    [Fact]
    public void A_league_says_which_of_its_places_lead_into_the_continental_cup()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // the file gives the champion and the runner-up of every association a group-stage place
        var places = game.QualificationPlaces("tsa-1");
        Assert.Equal([1, 2], places.Select(p => p.Position).ToArray());
        Assert.All(places, p => Assert.Equal("tcl", p.Kind));
        Assert.All(places, p => Assert.Equal("Group stage", p.Stage));
        Assert.Contains("Test Champions League", places[0].Label);
        // third place leads nowhere, and a second-tier league gives out nothing at all
        Assert.DoesNotContain(places, p => p.Position > 2);
    }

    /// <summary>
    /// A second competition whose places go to the best clubs not already in the first, as the
    /// Sudamericana's S1 to S6 do. The draw has always read them that way; the table did not mark
    /// them at all, so Argentina's 7th to 12th showed nothing.
    /// </summary>
    [Fact]
    public void Places_that_go_to_the_next_clubs_not_in_are_marked_below_the_senior_ones()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var second = BodyStore.Load(file).Competitions[0];
        second.Id = "tel";
        second.Name = "Test Second Competition";
        second.Short = "TEL";
        second.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "S1", Stage = "tel-grp" },
                                                                        new SlotPlace { Slot = "S2", Stage = "tel-grp" }] }];
        second.Entry.Extra = [];
        second.Entry.Holders = [];
        foreach (var stage in second.Stages) stage.Id = stage.Id.Replace("tcl-", "tel-");
        foreach (var stage in second.Stages)
            foreach (var flow in stage.Out)
                flow.To = flow.To?.Replace("tcl-", "tel-") ?? flow.To;
        body.Competitions = [body.Competitions[0], second];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // the senior competition has 1st and 2nd, so the next two go to the second
        var places = game.QualificationPlaces("tsa-1");
        Assert.Equal([(1, "tcl"), (2, "tcl"), (3, "tel"), (4, "tel")], places.Select(p => (p.Position, p.Kind)));
    }

    [Fact]
    public void A_european_place_is_marked_on_the_group_that_wins_it()
    {
        // Czechia's shape: the places are won in the championship group, so that is the table
        // they belong on — not the regular phase's, which only says which group you carry into
        var (tmp, db, structures, clubs) = Continent(Season, split: true);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 7);

        var marks = game.TablePlaces("tsa-1");
        var europe = marks.Where(m => m.Kind == "tcl").ToList();
        Assert.NotEmpty(europe);
        Assert.All(europe, m => Assert.Equal("Championship group", m.Group));
        // and counted as that table counts: its first two rows, not the league's
        Assert.Equal([1, 2], europe.Select(m => m.Position).Order());
        // the regular phase's own table says only which group each place carries into
        Assert.All(marks.Where(m => m.Group == null), m => Assert.Equal(CareerGame.PlaceKinds.Group, m.Kind));
    }

    [Fact]
    public void A_club_is_shown_the_one_cup_it_went_into_not_every_cup_it_was_in()
    {
        // a club knocked out of the senior competition drops into the next one and is entered in
        // both. What its season earned is the one it went into; the other is where it ended up.
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // the body runs two competitions, so there is a lesser one to fall into
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        var second = BodyStore.Load(file).Competitions[0];
        second.Id = "tel";
        second.Name = "Test Second Competition";
        second.Short = "TEL";
        second.Entry.Rows = [new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "N2", Stage = "tel-grp" }] }];
        second.Entry.Extra = [];
        second.Entry.Holders = [];
        foreach (var stage in second.Stages) stage.Id = stage.Id.Replace("tcl-", "tel-");
        foreach (var stage in second.Stages)
            foreach (var flow in stage.Out)
                flow.To = flow.To?.Replace("tcl-", "tel-") ?? flow.To;
        body.Competitions = [body.Competitions[0], second];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 7);
        PlayOut(game, clubs[0]);

        var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c", new { c = clubs[0] });
        var before = game.SeasonOutcome(league, Season).Rows
            .Where(r => r.Kind == CareerGame.OutcomeKinds.Continental).ToList();
        Assert.NotEmpty(before);

        // the club goes into the senior competition and falls out of it into the next one, so it
        // is entered in both — which is what a real European season does to a club
        var fell = before.First(r => r.Label.Contains("Champions League")).ClubId;
        db.Connection.Execute("""
            INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id)
            VALUES (@edition, 'tcl', 'tcl-grp', @club), (@edition, 'tel', 'tel-grp', @club)
            """, new { edition = Season + 1, club = fell });

        var europe = game.SeasonOutcome(league, Season).Rows
            .Where(r => r.Kind == CareerGame.OutcomeKinds.Continental).ToList();
        // still one row a club, and it names the one the club went into
        Assert.Equal(europe.Select(r => r.ClubId).Distinct().Count(), europe.Count);
        var its = Assert.Single(europe, r => r.ClubId == fell);
        Assert.Contains("Test Champions League", its.Label);
    }

    [Fact]
    public void A_season_says_who_went_into_Europe_before_the_draw_has_been_made()
    {
        // the places are earned the moment the league ends, but a European edition is not settled
        // until its first round comes round, weeks later. Saying nothing in between reads as
        // nobody having qualified, so what the rules give out is shown until the draw replaces it.
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 7);
        PlayOut(game, clubs[0]);

        var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c", new { c = clubs[0] });
        var outcome = game.SeasonOutcome(league, Season);
        var europe = outcome.Rows.Where(r => r.Kind == CareerGame.OutcomeKinds.Continental).ToList();
        Assert.NotEmpty(europe);
        // the champion and the runner-up, which is what this file gives out
        Assert.Equal([1, 2], europe.Select(r => r.Position).Order());
        Assert.All(europe, r => Assert.Contains("Test Champions League", r.Label));
    }

    [Fact]
    public void A_past_season_of_the_association_ranking_is_the_ranking_as_it_stood_then()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var before = game.NationRankings().Single();
        Assert.Equal(["last"], before.Seasons!.ToArray());
        PlayOut(game, clubs[0]);

        var now = game.NationRankings().Single();
        // the season played, then the file's own table
        Assert.Equal(2, now.Seasons!.Count);
        Assert.Equal(Season, int.Parse(now.Seasons[0][..4]));
        Assert.Equal(0, now.Back);

        // a season back is the ranking the career started from: its columns, its order, its totals
        var then = game.NationRankings(rankingId: now.RankingId, back: 1).Single();
        Assert.Equal(1, then.Back);
        Assert.Equal(before.Columns.ToArray(), then.Columns.ToArray());
        Assert.Equal(before.Rows.Select(r => (r.Code, r.Total)).ToArray(), then.Rows.Select(r => (r.Code, r.Total)).ToArray());
        // a past ranking buys nothing: places are next season's, read from today's
        Assert.Empty(then.Competitions);
        Assert.All(then.Rows, r => Assert.Empty(r.Places!));
        // asked for further back than there is, it is the oldest there is
        Assert.Equal(1, game.NationRankings(back: 9).Single().Back);
        // the places moved are counted from the season before the one shown; the file's table has none before it
        var earlier = before.Rows.ToDictionary(r => r.Code, r => r.Rank);
        Assert.All(now.Rows, r => Assert.Equal(earlier[r.Code] - r.Rank, r.Moved));
        Assert.All(then.Rows, r => Assert.Equal(0, r.Moved));
    }

    [Fact]
    public void The_association_ranking_counts_the_season_the_career_has_played()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var before = game.NationRankings().Single();
        Assert.Equal(["last"], before.Columns.ToArray());
        Assert.Equal(["TSA", "TSB", "TSC", "TSD"], before.Rows.Select(r => r.Code).ToArray());
        PlayOut(game, clubs[0]);

        var after = game.NationRankings().Single();
        // the season just played is a column of its own, and it is the one being counted now
        Assert.Equal(2, after.Columns.Count);
        Assert.Equal(Season, int.Parse(after.Columns[^1][..4]));
        Assert.Equal(4, after.Rows.Count);

        // every association entered two clubs, and what they won is divided by those two
        var played = after.Rows.Sum(r => r.Values[^1]);
        Assert.True(played > 0, "no association earned anything from a season that was played");
        foreach (var row in after.Rows)
        {
            Assert.Equal(row.Values.Sum(), row.Total, 3);
            Assert.True(row.Values[^1] >= 0);
        }
        // the ranking is in order, and a country that did badly has fallen behind one that did well
        Assert.Equal(after.Rows.Select(r => r.Total).OrderByDescending(t => t).ToArray(), after.Rows.Select(r => r.Total).ToArray());
        Assert.Equal(Enumerable.Range(1, 4).ToArray(), after.Rows.Select(r => r.Rank).ToArray());
        // the file's gaps are far too wide for one season to close, so nobody has moved yet
        Assert.All(after.Rows, r => Assert.Equal(0, r.Moved));
        Assert.Contains(after.Rows, r => r.Yours);
    }

    [Fact]
    public void A_performance_spot_is_marked_on_the_table_of_the_association_that_earns_it()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // the best association of the ranking gets one place of its own, on top of its two by rank
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        body.Competitions[0].Entry.Extra = [new ExtraPlaces { Name = "Performance spot", Count = 1, Stage = "tcl-grp" }];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        // TSA is top of the file's ranking, so its third place is the performance spot
        var best = game.QualificationPlaces("tsa-1");
        Assert.Equal([1, 2, 3], best.Select(p => p.Position).ToArray());
        Assert.All(best, p => Assert.Equal("tcl", p.Kind));
        Assert.Contains("performance spot", best[2].Label);
        Assert.DoesNotContain("performance spot", best[0].Label);

        // the second-ranked association does not get one, so its table stops at the two by rank
        var next = game.QualificationPlaces("tsb-1");
        Assert.Equal([1, 2], next.Select(p => p.Position).ToArray());
        Assert.DoesNotContain(next, p => p.Label.Contains("performance spot"));

        // and the place really is handed out: nine clubs enter, not eight
        PlayOut(game, clubs[0]);
        var entered = db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE competition = 'tcl' AND stage = 'tcl-grp'");
        Assert.Equal(9, entered.Count);
        Assert.Equal(entered.Count, entered.Distinct().Count());
    }

    [Fact]
    public void A_group_table_says_where_each_of_its_places_leads()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;

        // the group's top two go on in this competition, its third drops into the body's second
        // one, and nobody says anything about its fourth — which is the table's job to say
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        body.Competitions[0].Stages[0].Out =
        [
            new Flow { Who = "places", Places = [1, 2], To = "tcl-sf" },
            new Flow { Who = "places", Places = [3], To = "tel-sf" },
        ];
        body.Competitions =
        [
            body.Competitions[0],
            new CompetitionDef
            {
                Id = "tel", Name = "Test Europa League", Short = "TEL", Kind = "club", Edition = $"{Season}/{(Season + 1) % 100:00}",
                Stages =
                [
                    new StageDef
                    {
                        Id = "tel-sf", Name = "Semi-finals", Kind = "knockout", Legs = 1, Clubs = 2,
                        Dates = [$"{Season + 1}-04-21"],
                    },
                ],
            },
        ];
        BodyStore.Save(file, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var zones = game.Continental("tbf/tcl")!.Stages[0].Zones!;
        Assert.Equal(2, zones.Count);

        // through: the two that stay in this competition, named by the stage they reach
        Assert.Equal((1, 2, "through"), (zones[0].From, zones[0].To, zones[0].Kind));
        Assert.Equal("Semi-finals", zones[0].Leads);

        // and the drop: another competition, so it is named by the competition, not by its round
        Assert.Equal((3, 3, "drop"), (zones[1].From, zones[1].To, zones[1].Kind));
        Assert.Contains("TEL", zones[1].Leads);

        // fourth is in no zone at all: a place no rule mentions is out, and the screen says so
        Assert.DoesNotContain(zones, z => z.From <= 4 && z.To >= 4);
    }

    [Fact]
    public void A_knockout_round_has_no_zones_because_it_has_no_table()
    {
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var view = game.Continental("tbf/tcl")!;
        Assert.NotEmpty(view.Stages[0].Zones!);
        Assert.Empty(view.Stages[1].Zones!);
        Assert.Empty(view.Stages[2].Zones!);
    }

    [Fact]
    public void A_european_run_is_still_going_until_a_later_round_is_drawn_without_you()
    {
        // a calendar-year league writes its season up in December with the league phase still on:
        // the board must not judge a run that has not ended (docs/objectives.md)
        var (tmp, db, structures, clubs) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var c = db.Connection;
        foreach (var t in new[] { "career_cont_match", "career_cont_entry", "career_cont_drawn", "career_cont_won" })
            c.Execute($"DELETE FROM {t} WHERE competition = 'tcl'");
        var us = clubs[0];
        var them = clubs[1];
        c.Execute("INSERT INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@e, 'tcl', 'tcl-grp', @us)", new { e = Season, us });
        c.Execute("INSERT INTO career_cont_drawn (edition, competition, stage) VALUES (@e, 'tcl', 'tcl-grp')", new { e = Season });
        c.Execute("""
            INSERT INTO career_cont_match (edition, competition, stage, date, home_club_id, away_club_id)
            VALUES (@e, 'tcl', 'tcl-grp', '2026-10-01', @us, @them)
            """, new { e = Season, us, them });

        // a match still to play
        Assert.True(game.StillInContinental(Season, "tbf/tcl", us));
        // every group match played, the semi-finals not drawn yet: waiting, not out
        c.Execute("UPDATE career_cont_match SET home_goals = 0, away_goals = 1 WHERE competition = 'tcl'");
        Assert.True(game.StillInContinental(Season, "tbf/tcl", us));
        // the semi-finals drawn without you: the run is over
        c.Execute("INSERT INTO career_cont_drawn (edition, competition, stage) VALUES (@e, 'tcl', 'tcl-sf')", new { e = Season });
        Assert.False(game.StillInContinental(Season, "tbf/tcl", us));
        // and drawn with you in them, still going
        c.Execute("INSERT INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@e, 'tcl', 'tcl-sf', @us)", new { e = Season, us });
        c.Execute("""
            INSERT INTO career_cont_match (edition, competition, stage, date, home_club_id, away_club_id)
            VALUES (@e, 'tcl', 'tcl-sf', '2027-02-01', @them, @us)
            """, new { e = Season, us, them });
        Assert.True(game.StillInContinental(Season, "tbf/tcl", us));
        // the edition won by somebody: over whatever else
        c.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @them)", new { e = Season, them });
        Assert.False(game.StillInContinental(Season, "tbf/tcl", us));
    }
}
