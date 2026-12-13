using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Which club takes each continental place a country has (docs/continental-places.md): the body
/// names the places, the country says what each name means, and a place whose club is in already
/// or may not enter passes on by the country's rule. Read off a season far in the future, written
/// straight into the tables, so each rule can be set up exactly.
/// </summary>
public class ContinentalPlacesTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>The season every test writes its results into, and the edition it feeds.</summary>
    const int Fed = 2090, Edition = 2091;

    sealed record World(TempDir Tmp, WorldDb Db, string Structures, List<long> Tsa) : IDisposable
    {
        public string BodyDir => Path.Combine(Structures, "confederations", "test");
        public string CountryFile(string code) => Path.Combine(Structures, $"country-{code}.json");
        public void Dispose() { Db.Dispose(); Tmp.Dispose(); }
    }

    /// <summary>
    /// The four-country continent of <see cref="ContinentalTests"/>, its competition taking each
    /// association's places by the names given, and TSA with a cup. The body names its countries,
    /// as CONMEBOL does, so a country's own rules count; <see cref="MakeRanked"/> gives places by
    /// rank, as UEFA does, where they do not.
    /// </summary>
    static World Make(params string[] slots) => Make(ranked: false, slots);

    static World MakeRanked(params string[] slots) => Make(ranked: true, slots);

    static World Make(bool ranked, string[] slots)
    {
        var (tmp, db, structures, first) = ContinentalTests.Continent(Season);
        var w = new World(tmp, db, structures, first);
        var body = BodyStore.Load(w.BodyDir);
        var places = slots.Select(s => new SlotPlace { Slot = s, Stage = "tcl-grp" }).ToList();
        body.Competitions[0].Entry.Rows =
        [
            ranked
                ? new AccessRow { Ranks = [1, 4], Places = places }
                : new AccessRow { Members = ["TSA", "TSB", "TSC", "TSD"], Places = places },
        ];
        BodyStore.Save(w.BodyDir, body);
        Country(w, "TSA", c => c.Cups = [new CupStructure { Id = "tsa-cup", Name = "TSA Cup", Kind = CupKinds.Knockout }]);
        return w;
    }

    static void Country(World w, string code, Action<CountryStructure> change)
    {
        var c = StructureStore.Load(w.CountryFile(code));
        change(c);
        StructureStore.Save(w.CountryFile(code), c);
    }

    static void Body(World w, Action<BodyStructure> change)
    {
        var b = BodyStore.Load(w.BodyDir);
        change(b);
        BodyStore.Save(w.BodyDir, b);
    }

    static CareerGame Start(World w)
    {
        var game = new CareerGame(w.Db, w.Structures);
        game.Start("Manager", w.Tsa[0]);
        return game;
    }

    /// <summary>TSA's season ended in this order, best first.</summary>
    static void Final(World w, params long[] order)
    {
        var league = w.Db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @id", new { id = order[0] });
        for (var i = 0; i < order.Length; i++)
            w.Db.Connection.Execute("""
                INSERT INTO career_league_final (season, competition_id, club_id, position) VALUES (@Fed, @league, @club, @at)
                """, new { Fed, league, club = order[i], at = i + 1 });
    }

    /// <summary>A cup's final, won by <paramref name="winner"/> against <paramref name="loser"/>.</summary>
    static void CupFinal(World w, string cup, long winner, long loser)
    {
        w.Db.Connection.Execute("""
            INSERT INTO career_cup_entry (season, cup, round, club_id) VALUES (@Fed, @cup, 'f', @winner), (@Fed, @cup, 'f', @loser);
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id, away_club_id, home_goals, away_goals, winner_club_id)
            VALUES (@Fed, @cup, 'f', 0, 0, '2091-05-20', @winner, @loser, 1, 0, @winner);
            INSERT INTO career_cup_won (season, cup, club_id) VALUES (@Fed, @cup, @winner);
            """, new { Fed, cup, winner, loser });
    }

    static List<long?> Places(CareerGame game, string code = "TSA") =>
        game.ProjectedPlaces(game.Bodies().Single(), code, Edition).Select(p => p.ClubId).ToList();

    [Fact]
    public void Without_rules_a_name_means_what_it_always_has()
    {
        using var w = Make("CH", "N2", "CW");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        var game = Start(w);
        Final(w, c3, c2, c1, c0);
        CupFinal(w, "tsa-cup", c3, c0);
        // the champions won the cup too, so the cup's place goes on down the table: the 3rd
        Assert.Equal([c3, c2, c1], Places(game));
    }

    [Fact]
    public void A_season_the_career_never_played_reads_the_clubs_by_strength()
    {
        using var w = Make("CH", "N2");
        var game = Start(w);
        // club 3 of each country is its strongest, then 2 (ContinentalTests.Continent)
        Assert.Equal([w.Tsa[3], w.Tsa[2]], Places(game));
    }

    [Fact]
    public void A_cup_winner_already_in_can_pass_its_place_to_the_cup_runner_up()
    {
        using var w = Make("CH", "N2", "CW");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        Country(w, "TSA", c => c.Continental["tbf"] = new CountryContinental
        {
            Places =
            [
                new PlaceRule
                {
                    Slots = ["CW"], Source = new PlaceSource { Kind = SourceKinds.Cup, Cup = "tsa-cup" },
                    IfTaken = new PlaceSource { Kind = SourceKinds.Cup, Cup = "tsa-cup", Result = PlaceResults.RunnerUp },
                },
            ],
        });
        var game = Start(w);
        Final(w, c3, c2, c1, c0);
        CupFinal(w, "tsa-cup", c3, c0);
        // the 4th, who lost the final, rather than the 3rd the table would have given
        Assert.Equal([c3, c2, c0], Places(game));
    }

    [Fact]
    public void A_relegated_cup_winner_gives_its_place_to_the_runner_up()
    {
        using var w = Make("CH", "CW");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        Body(w, b => b.Exclude = [PlaceExclusions.Relegated]);
        Country(w, "TSA", c => c.Continental["tbf"] = new CountryContinental
        {
            Places =
            [
                new PlaceRule
                {
                    Slots = ["CW"], Source = new PlaceSource { Kind = SourceKinds.Cup },
                    IfIneligible = new PlaceSource { Kind = SourceKinds.Cup, Result = PlaceResults.RunnerUp },
                },
            ],
        });
        var game = Start(w);
        Final(w, c3, c2, c1, c0);
        CupFinal(w, "tsa-cup", c0, c1);
        var league = w.Db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c0", new { c0 });
        w.Db.Connection.Execute("""
            INSERT INTO career_division_move (season, club_id, from_id, to_id, up, why) VALUES (@Fed, @c0, @league, @league, 0, 'relegated')
            """, new { Fed, c0, league });
        Assert.Equal([c3, c1], Places(game));
    }

    [Fact]
    public void Each_tournament_sends_its_own_champion_and_one_who_won_both_passes_the_second_down()
    {
        using var w = Make("CH", "N2");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        Country(w, "TSA", c =>
        {
            c.Leagues[0].Phases = new SeasonPhases
            {
                Kind = PhaseKinds.Tournaments,
                Tournaments = [new SeasonTournament { Name = "Apertura", Rounds = 1 }, new SeasonTournament { Name = "Clausura", Rounds = 1 }],
            };
            c.Continental["tbf"] = new CountryContinental
            {
                Places =
                [
                    new PlaceRule { Slots = ["CH"], Source = new PlaceSource { Kind = SourceKinds.Tournament, Tournament = "Apertura" } },
                    new PlaceRule { Slots = ["N2"], Source = new PlaceSource { Kind = SourceKinds.Tournament, Tournament = "Clausura" } },
                ],
            };
        });
        var game = Start(w);
        var league = w.Db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c0", new { c0 });
        // c1 wins every Apertura match, c0 every Clausura one
        Tournament(w, league, "Apertura", c1, [c0, c2, c3]);
        Tournament(w, league, "Clausura", c0, [c1, c2, c3]);
        Final(w, c3, c2, c1, c0);
        Assert.Equal([c1, c0], Places(game));

        // the same club winning both: the second tournament's place goes to the best club of the
        // season's table not already in
        w.Db.Connection.Execute("DELETE FROM fixture WHERE season = @Fed", new { Fed });
        Tournament(w, league, "Apertura", c1, [c0, c2, c3]);
        Tournament(w, league, "Clausura", c1, [c0, c2, c3]);
        Assert.Equal([c1, c3], Places(game));
    }

    /// <summary>A tournament in which <paramref name="winner"/> beats each of the others and they draw among themselves.</summary>
    static void Tournament(World w, long league, string phase, long winner, long[] others)
    {
        var round = 1;
        foreach (var o in others)
            w.Db.Connection.Execute("""
                INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, home_goals, away_goals, phase)
                VALUES (@Fed, @league, @round, '2090-03-01', @winner, @o, 2, 0, @phase)
                """, new { Fed, league, round = round++, winner, o, phase });
        for (var i = 0; i < others.Length; i++)
        for (var j = i + 1; j < others.Length; j++)
            w.Db.Connection.Execute("""
                INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, home_goals, away_goals, phase)
                VALUES (@Fed, @league, @round, '2090-03-08', @a, @b, 1, 1, @phase)
                """, new { Fed, league, round = round++, a = others[i], b = others[j], phase });
    }

    [Fact]
    public void A_cap_gives_up_an_associations_last_places()
    {
        using var w = Make("CH", "N2");
        Body(w, b => b.Caps = [new CapRule { Max = 1 }]);
        var game = Start(w);
        var (c2, c3) = (w.Tsa[2], w.Tsa[3]);
        Final(w, c3, c2, w.Tsa[1], w.Tsa[0]);
        var body = game.Bodies().Single();
        game.SettleEdition(body, Edition);
        var tsa = w.Db.Connection.Rows<(string Slot, long? Club)>(
            "SELECT slot, club_id FROM career_cont_place WHERE edition = @Edition AND country = 'TSA' ORDER BY ord", new { Edition }).ToList();
        Assert.Equal([("CH", (long?)c3), ("N2", null)], tsa);
    }

    [Fact]
    public void A_holder_that_passes_down_keeps_its_place_and_its_league_sends_the_next_club()
    {
        using var w = Make("CH", "N2");
        Body(w, b => b.Competitions[0].Entry.Holders =
            [new HolderEntry { Of = "tcl", Place = "winner", Stage = "tcl-grp", Adds = true, PassesDown = true }]);
        var game = Start(w);
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        Final(w, c3, c2, c1, c0);
        w.Db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @c3)", new { e = Fed, c3 });
        game.SettleEdition(game.Bodies().Single(), Edition);
        var tsa = w.Db.Connection.Rows<long?>(
            "SELECT club_id FROM career_cont_place WHERE edition = @Edition AND country = 'TSA' ORDER BY ord", new { Edition }).ToList();
        Assert.Equal([c2, c1], tsa);
    }

    [Fact]
    public void A_vacated_holders_place_goes_to_the_qualifier_with_the_best_club_coefficient()
    {
        // every champion straight into the groups, every runner-up into a qualifying round, and the
        // title holder — TSA's champions, in through their league anyway — leaves its place to the
        // qualifier with the best club coefficient, not to TSA's next club
        using var w = MakeRanked("CH");
        Body(w, b =>
        {
            var c = b.Competitions[0];
            c.Stages.Insert(0, new StageDef
            {
                Id = "tcl-q", Name = "Qualifying", Kind = "knockout", Legs = 2, Clubs = 4,
                Dates = [$"{Season}-07-20", $"{Season}-07-27"],
                Out = [new Flow { Who = "winners", To = "tcl-grp" }],
            });
            c.Entry.Rows.Add(new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "N2", Stage = "tcl-q" }] });
            c.Entry.Holders = [new HolderEntry { Of = "tcl", Place = "winner", Stage = "tcl-grp", Adds = true, VacatedFrom = ["tcl-q"] }];
            b.Rankings.Add(new RankingDef
            {
                Id = "tbf-club", Name = "Club coefficient", Of = "club", Method = "uefa_club", Seasons = 1,
                Columns = [new RankingColumn { Label = "last", Weight = 1 }],
                Table =
                [
                    new RankingRow { Code = "TSA", Name = "TSA Club 2", Values = [1] },
                    new RankingRow { Code = "TSB", Name = "TSB Club 2", Values = [10] },
                    new RankingRow { Code = "TSD", Name = "TSD Club 2", Values = [50] },
                ],
            });
        });
        var game = Start(w);
        // a season the career never played reads the clubs by strength: club 3 is champion, club 2 runner-up
        var tsa3 = w.Tsa[3];
        var tsd2 = w.Db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'TSD Club 2'");
        w.Db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @tsa3)", new { e = Fed, tsa3 });
        var body = game.Bodies().Single();
        game.BeginEdition(body, body.Competitions[0], Edition);

        var groups = w.Db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Edition AND stage = 'tcl-grp'", new { Edition }).ToList();
        var qualifying = w.Db.Connection.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Edition AND stage = 'tcl-q'", new { Edition }).ToList();
        Assert.Equal(5, groups.Count);
        Assert.Contains(tsd2, groups);
        Assert.DoesNotContain(w.Tsa[2], groups);
        Assert.Equal(3, qualifying.Count);
        Assert.DoesNotContain(tsd2, qualifying);
    }

    [Fact]
    public void A_round_a_club_moved_up_out_of_is_filled_from_the_round_before_it()
    {
        // champions straight into the groups, runners-up into the second qualifying round, third
        // places into the first; the holder is in already, so a runner-up moves into the groups
        // and a third-placed club takes its place: the second round keeps its four clubs
        using var w = MakeRanked("CH");
        Body(w, b =>
        {
            var c = b.Competitions[0];
            StageDef Round(string id, string to, string date) => new()
            {
                Id = id, Name = id, Kind = "knockout", Legs = 1, Clubs = 4, Dates = [date],
                Out = [new Flow { Who = "winners", To = to }],
            };
            c.Stages.InsertRange(0, [Round("tcl-q1", "tcl-q2", $"{Season}-07-10"), Round("tcl-q2", "tcl-grp", $"{Season}-07-20")]);
            c.Entry.Rows.Add(new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "N2", Stage = "tcl-q2" }] });
            c.Entry.Rows.Add(new AccessRow { Ranks = [1, 4], Places = [new SlotPlace { Slot = "N3", Stage = "tcl-q1" }] });
            c.Entry.Holders = [new HolderEntry { Of = "tcl", Place = "winner", Stage = "tcl-grp", Adds = true, VacatedFrom = ["tcl-q1", "tcl-q2"] }];
        });
        var game = Start(w);
        w.Db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @tsa3)", new { e = Fed, tsa3 = w.Tsa[3] });
        var body = game.Bodies().Single();
        game.BeginEdition(body, body.Competitions[0], Edition);

        long In(string stage) => w.Db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE edition = @Edition AND stage = @stage", new { Edition, stage });
        Assert.Equal((5L, 4L, 3L), (In("tcl-grp"), In("tcl-q2"), In("tcl-q1")));
    }

    /// <summary>
    /// TSE has no league: its one club, TSA Club 1, plays in TSA's. TSE's file is a cup that names
    /// it, and the body gives TSE a cup-winner place.
    /// </summary>
    static World MakeLeagueless()
    {
        var w = Make("CH", "N2");
        using (var tx = w.Db.Connection.BeginTransaction())
        {
            w.Db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Country TSE", ["game_id"] = 5L, ["code"] = "TSE" }, tx);
            tx.Commit();
        }
        StructureStore.Save(w.CountryFile("TSE"), new CountryStructure
        {
            Country = 5,
            Name = "Country TSE",
            Season = new SeasonDates { Starts = $"{Season}-07-01", Ends = $"{Season + 1}-06-30" },
            Cups =
            [
                new CupStructure
                {
                    Id = "tse-cup", Name = "TSE Cup", Kind = CupKinds.Knockout,
                    Rounds = [new CupRound { Id = "f", Name = "Final", Date = $"{Season + 1}-05-06" }],
                    Entries = [new CupEntry { Round = "f", League = "", Clubs = ["TSA Club 1", "Nobody FC"] }],
                },
            ],
        });
        Body(w, b => b.Competitions[0].Entry.Rows.Add(
            new AccessRow { Members = ["TSE"], Places = [new SlotPlace { Slot = "CW", Stage = "tcl-grp" }] }));
        return w;
    }

    [Fact]
    public void A_country_with_no_league_sends_the_winner_of_its_cup_of_named_clubs()
    {
        using var w = MakeLeagueless();
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        var game = Start(w);
        // before its cup has been played, its strongest named club; a name the data lacks is skipped
        Assert.Equal([c1], Places(game, "TSE"));
        Assert.Equal("TSE", game.ClubNations()[c1]);
        CupFinal(w, "tse-cup", c1, c0);
        Assert.Equal([c1], Places(game, "TSE"));
        // the club is TSE's: it takes no place of TSA's, whose table passes on down
        Final(w, c1, c3, c2, c0);
        Assert.Equal([c3, c2], Places(game));
    }

    [Fact]
    public void A_cup_of_named_clubs_is_played_by_them_and_not_their_leagues_countrys_cup()
    {
        using var w = MakeLeagueless();
        Country(w, "TSA", c => c.Cups =
        [
            new CupStructure
            {
                Id = "tsa-cup", Name = "TSA Cup", Kind = CupKinds.Knockout,
                Rounds = [new CupRound { Id = "sf", Name = "Semi-finals", Date = $"{Season + 1}-04-06" },
                          new CupRound { Id = "f", Name = "Final", Date = $"{Season + 1}-05-06" }],
                Entries = [new CupEntry { Round = "sf", League = "tsa-1" }],
            },
        ]);
        var game = Start(w);
        var entries = w.Db.Connection.Query<(string Cup, long Club)>("SELECT cup, club_id FROM career_cup_entry").ToList();
        Assert.Equal([w.Tsa[1]], entries.Where(e => e.Cup == "tse-cup").Select(e => e.Club));
        Assert.DoesNotContain(w.Tsa[1], entries.Where(e => e.Cup == "tsa-cup").Select(e => e.Club));
        Assert.Equal(3, entries.Count(e => e.Cup == "tsa-cup"));
    }

    [Fact]
    public void A_country_can_give_itself_places_the_body_does_not()
    {
        using var w = Make("CH");
        Country(w, "TSD", c => c.Continental["tbf"] = new CountryContinental
        {
            Override = [new PlaceOverride { Competition = "tcl", Slot = "CH", Stage = "tcl-grp" },
                        new PlaceOverride { Competition = "tcl", Slot = "N2", Stage = "tcl-grp" }],
        });
        var game = Start(w);
        Assert.Equal(2, Places(game, "TSD").Count);
        Assert.Single(Places(game, "TSC"));
    }

    [Fact]
    public void A_continental_play_off_is_played_by_the_best_clubs_the_places_before_it_left()
    {
        using var w = Make("CH", "CW", "N2");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        Country(w, "TSA", c =>
        {
            c.Leagues[0].Playoffs =
            [
                new Playoff { For = PlayoffPurposes.Continental, Id = "tsa-europe", Best = 2, Format = "knockout", Final = $"{Season + 1}-05-30" },
            ];
            c.Continental["tbf"] = new CountryContinental
            {
                Places = [new PlaceRule { Slots = ["N2"], Source = new PlaceSource { Kind = SourceKinds.Playoff, Playoff = "tsa-europe" } }],
            };
        });
        var game = Start(w);
        Final(w, c3, c2, c1, c0);
        var po = game.Playoffs().Single(p => p.Rules.Id == "tsa-europe");
        // the cup has been played but its final not yet: the play-off waits to know who is left
        w.Db.Connection.Execute("INSERT INTO career_cup_entry (season, cup, round, club_id) VALUES (@Fed, 'tsa-cup', 'f', @c2)", new { Fed, c2 });
        Assert.Null(game.ContinentalField(po, 2, Fed));
        // the 2nd won the cup, so the play-off is the 3rd and the 4th
        w.Db.Connection.Execute("DELETE FROM career_cup_entry");
        CupFinal(w, "tsa-cup", c2, c0);
        Assert.Equal([c1, c0], game.ContinentalField(po, 2, Fed));
        // and its winner takes the place it was played for
        w.Db.Connection.Execute("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id, away_club_id, home_goals, away_goals, winner_club_id)
            VALUES (@Fed, @cup, 'po-final', @last, 0, '2091-05-30', @c1, @c0, 0, 1, @c0)
            """, new { Fed, cup = po.Cup.Id, last = po.Cup.Rounds.Count - 1, c1, c0 });
        Assert.Equal([c3, c2, c0], Places(game));
    }

    [Fact]
    public void A_season_ends_with_its_continental_play_off_drawn_from_the_clubs_left_and_played()
    {
        using var w = Make("CH", "N2");
        Country(w, "TSA", c =>
        {
            c.Leagues[0].Playoffs =
            [
                new Playoff { For = PlayoffPurposes.Continental, Id = "tsa-europe", Best = 2, Format = "knockout", Final = $"{Season + 1}-05-30" },
            ];
            c.Continental["tbf"] = new CountryContinental
            {
                Places = [new PlaceRule { Slots = ["N2"], Source = new PlaceSource { Kind = SourceKinds.Playoff, Playoff = "tsa-europe" } }],
            };
        });
        var game = Start(w);
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(w.Tsa[0])!.Value);
        }
        var po = game.Playoffs().Single(p => p.Rules.Id == "tsa-europe");
        var tie = w.Db.Connection.QuerySingle<(long Home, long Away, long? Winner)>(
            "SELECT home_club_id, away_club_id, winner_club_id FROM career_cup_tie WHERE cup = @cup", new { cup = po.Cup.Id });
        var final = w.Db.Connection.Rows<long>("""
            SELECT club_id FROM career_league_final f JOIN club c ON c.id = f.club_id
            WHERE f.season = @Season AND c.id IN @tsa ORDER BY position
            """, new { Season, tsa = w.Tsa }).ToList();
        // the champions have a place already; the play-off is the next two
        Assert.Equal([final[1], final[2]], new[] { tie.Home, tie.Away });
        Assert.NotNull(tie.Winner);
        // and nobody changed division for it
        Assert.Equal(0, w.Db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_division_move WHERE why LIKE '%play-off%'"));
    }

    [Fact]
    public void Every_countrys_continental_places_check_out_against_its_file_and_the_bodies()
    {
        var bodies = new BodyStore(WorldCalendarTests.RepoDir("data", "structures", "confederations")).LoadAll()
            .Select(f => f.Structure).ToList();
        var codes = NationCodes();
        var problems = new StructureStore(WorldCalendarTests.RepoDir("data", "structures")).LoadAll()
            .Select(f => f.Structure)
            .SelectMany(c => ContinentalCheck.OfCountry(c)
                .Concat(ContinentalCheck.AgainstBodies(c, bodies, codes.GetValueOrDefault(c.Country)))
                .Select(p => $"{c.Name}: {p.Message}"))
            .ToList();
        Assert.Empty(problems);
        Assert.Empty(bodies.SelectMany(b => ContinentalCheck.OfBody(b).Select(p => $"{b.Name}: {p.Message}")));
    }

    /// <summary>
    /// The sweep: every place every confederation can hand a country is pointed at a club in that
    /// country's own file. Nothing is left to the body's default for the name, or to the reading
    /// of the name in code: the file says it, for every country of every confederation.
    /// </summary>
    [Fact]
    public void Every_place_every_confederation_can_give_is_named_in_the_countrys_own_file()
    {
        var bodies = new BodyStore(WorldCalendarTests.RepoDir("data", "structures", "confederations")).LoadAll()
            .Select(f => f.Structure).ToList();
        var codes = NationCodes();
        var missing = new List<string>();
        foreach (var f in new StructureStore(WorldCalendarTests.RepoDir("data", "structures")).LoadAll())
        {
            var c = f.Structure;
            if (codes.GetValueOrDefault(c.Country) is not { } code) continue;
            foreach (var body in bodies.Where(b => b.Kind == "confederation"))
            {
                var wanted = BodyPlaces.SlotsFor(body, code);
                if (wanted.Count == 0) continue;
                var said = c.Continental.TryGetValue(body.Id, out var own)
                    ? own.Override.Count > 0 ? wanted.ToHashSet() : own.Places.SelectMany(r => r.Slots).ToHashSet()
                    : [];
                foreach (var slot in wanted.Where(x => !said.Contains(x)))
                    missing.Add($"{c.Name} ({code}) says nothing about {body.Id} {slot}");
            }
        }
        Assert.Empty(missing);
    }

    /// <summary>Each country file's nation code, from the same list the world is built from.</summary>
    static Dictionary<int, string> NationCodes()
    {
        var lines = File.ReadAllLines(Path.Combine(WorldCalendarTests.RepoDir("data"), "nations.csv"));
        var codes = new Dictionary<int, string>();
        foreach (var line in lines.Skip(1))
        {
            var cells = line.Split(',');
            if (cells.Length > 2 && int.TryParse(cells[0], out var id)) codes[id] = cells[2];
        }
        return codes;
    }

    [Fact]
    public void A_ranked_bodys_places_mean_what_the_countrys_own_file_says()
    {
        using var w = MakeRanked("CH", "N2");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        // the body's ranking gives TSA two places and names them; what each one means is the
        // country's to say, a ranked body's as much as one that names its members
        Country(w, "TSA", c => c.Continental["tbf"] = new CountryContinental
        {
            Places =
            [
                new PlaceRule { Slots = ["CH"], Source = new PlaceSource { Kind = SourceKinds.Table, Place = 1 } },
                new PlaceRule { Slots = ["N2"], Source = new PlaceSource { Kind = SourceKinds.Table, Place = 4 } },
            ],
        });
        var game = Start(w);
        Final(w, c3, c2, c1, c0);
        Assert.Equal([c3, c0], Places(game));
        // and the check is happy: every place the body can give it is described
        var tsa = StructureStore.Load(w.CountryFile("TSA"));
        Assert.Empty(ContinentalCheck.AgainstBodies(tsa, game.Bodies(), "TSA"));
    }

    [Fact]
    public void A_place_the_country_leaves_undescribed_is_a_problem()
    {
        using var w = MakeRanked("CH", "N2");
        Country(w, "TSA", c => c.Continental["tbf"] = new CountryContinental
        {
            Places = [new PlaceRule { Slots = ["CH"], Source = new PlaceSource { Kind = SourceKinds.Table, Place = 1 } }],
        });
        var game = Start(w);
        var tsa = StructureStore.Load(w.CountryFile("TSA"));
        Assert.Contains(ContinentalCheck.AgainstBodies(tsa, game.Bodies(), "TSA"),
                        p => p.Message.Contains("N2") && p.Message.Contains("nothing in the country's file"));
        // without a code to read the body's rows against, only what it does say is checked
        Assert.Empty(ContinentalCheck.AgainstBodies(tsa, game.Bodies()));
    }

    [Fact]
    public void A_play_off_of_a_ranked_body_takes_the_last_place_the_ranking_gives_off_the_table()
    {
        using var w = MakeRanked("CH", "CW", "N2");
        var (c0, c1, c2, c3) = (w.Tsa[0], w.Tsa[1], w.Tsa[2], w.Tsa[3]);
        Country(w, "TSA", c => c.Leagues[0].Playoffs =
        [
            new Playoff { For = PlayoffPurposes.Continental, Id = "tsa-europe", Takes = PlayoffTakes.Last, Best = 2,
                          Format = "knockout", Final = $"{Season + 1}-05-30" },
        ]);
        var game = Start(w);
        Final(w, c3, c2, c1, c0);
        CupFinal(w, "tsa-cup", c3, c1);
        var po = game.Playoffs().Single(p => p.Rules.Id == "tsa-europe");
        // CH the 1st; the cup winners are in, so CW goes to the 2nd. N2, the last place off the
        // table, is the play-off's, between the two clubs left
        Assert.Equal([c1, c0], game.ContinentalField(po, 2, Fed));
        w.Db.Connection.Execute("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id, away_club_id, home_goals, away_goals, winner_club_id)
            VALUES (@Fed, @cup, 'po-final', @last, 0, '2091-05-30', @c1, @c0, 0, 1, @c0)
            """, new { Fed, cup = po.Cup.Id, last = po.Cup.Rounds.Count - 1, c1, c0 });
        Assert.Equal([c3, c2, c0], Places(game));
    }

    [Fact]
    public void A_continental_play_off_moves_nobody_between_divisions()
    {
        var league = new LeagueStructure
        {
            Id = "x-1", Name = "X", Clubs = 18,
            Promotion = [],
            Playoffs = [new Playoff { For = PlayoffPurposes.Continental, Id = "x-europe", Best = 4, Format = "knockout" }],
            Relegation = [new Movement { To = "x-2", Places = [17, 18] }],
        };
        var m = StructureRules.Movement(league);
        Assert.NotNull(m);
        Assert.Empty(m!.Playoffs);
        StructureRules.SetMovement(league, m);
        Assert.Single(league.Playoffs, p => p.Id == "x-europe");
    }
}
