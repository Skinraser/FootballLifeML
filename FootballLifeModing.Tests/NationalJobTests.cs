using FootballLifeModing.Engine.Sim;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Managing a country. A national job is held beside a club one, and a country's matches are
/// yours the way your club's are: the world leaves them alone and you play them.
/// </summary>
public class NationalJobTests
{
    const int Seed = 20260131;

    /// <summary>The test league, plus a second country with players enough for a side of its own.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) World()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Otherland", ["game_id"] = 2L }, tx);
            var club = db.Insert(Schemas.Club, new Dictionary<string, object?>
                { ["name"] = "Otherland FC", ["nation_id"] = nation, ["competition_id"] = null }, tx);
            for (var i = 0; i < 24; i++)
            {
                var values = new Dictionary<string, object?>
                {
                    ["name"] = $"Other {i}", ["birth_date"] = $"{1995 + i % 10}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                    ["registered_position"] = (long)(i % 11), ["height"] = 180L, ["weight"] = 75L,
                };
                foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 60L;
                db.Insert(Schemas.Player, values, tx);
            }
            tx.Commit();
        }
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: Seed);
        return (tmp, db, game, clubs);
    }

    static (long Mine, long Other) Teams(WorldDb db)
    {
        var teams = db.Connection.Query<(long Id, string Name)>(
            "SELECT id, name FROM club WHERE kind = @kind ORDER BY name", new { kind = Schemas.ClubKindNation }).ToList();
        return (teams.Single(t => t.Name == "Testland").Id, teams.Single(t => t.Name == "Otherland").Id);
    }

    /// <summary>Offers you a country, as an association that wanted you would.</summary>
    static long OfferTheCountry(WorldDb db, long team)
    {
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@team, NULL, '2026-07-01', '2026-07-29', 'between managers', 50, 'nation')
            """, new { team });
        return db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note, job)
            VALUES (@team, NULL, 'approach', '2026-07-01', '2026-07-01', '2026-07-15', 'open', 'They want you.', 'nation')
            RETURNING id
            """, new { team });
    }

    /// <summary>An international for the two countries, as a window would arrange.</summary>
    static long ArrangeMatch(WorldDb db, long home, long away, string date) => db.Connection.ExecuteScalar<long>("""
        INSERT INTO career_international (window, date, kind, home_club_id, away_club_id, neutral)
        VALUES ('test-window', @date, 'friendly', @home, @away, 0)
        RETURNING id
        """, new { home, away, date });

    [Fact]
    public void A_country_is_held_beside_your_club_not_instead_of_it()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));

        var jobs = game.Jobs();
        Assert.Equal("Testland", jobs.Country);
        // you still have the club you started at
        Assert.True(jobs.Managing);
        Assert.Equal(clubs[0], game.Info().ClubId);
        Assert.Equal(2, jobs.Spells.Count);
        Assert.Contains(jobs.Spells, s => s.Kind == "nation" && s.Club == "Testland" && s.Ended == null);
        Assert.Contains(jobs.Spells, s => s.Kind == "club" && s.Ended == null);
    }

    [Fact]
    public void Your_countrys_match_is_left_for_you_to_play()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        var match = ArrangeMatch(db, mine, other, "2026-07-08");

        // the world runs past the day and leaves the match alone
        for (var i = 0; i < 6; i++) game.Continue();
        Assert.Null(db.Connection.ExecuteScalar<long?>(
            "SELECT home_goals FROM career_international WHERE id = @match", new { match }));

        var said = game.SimulateInternational(match);
        Assert.Contains("Testland", said);
        Assert.NotNull(db.Connection.ExecuteScalar<long?>(
            "SELECT home_goals FROM career_international WHERE id = @match", new { match }));
    }

    [Fact]
    public void A_friendly_of_your_countrys_is_a_match_day_of_yours_and_the_next_match_on_home()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        // the day before the club's first match
        var first = game.Home().Next!;
        var day = DateOnly.Parse(first.Date).AddDays(-1).ToString("yyyy-MM-dd");
        var match = ArrangeMatch(db, mine, other, day);

        // on the fixture list like a qualifier, so match day, the talk and FL26 all have it
        var next = game.Home().Next!;
        Assert.Equal(day, next.Date);
        Assert.Equal("Friendly", next.Competition);
        Assert.Equal("international", next.Kind);
        Assert.True(next.Id > 0);
        Assert.Contains(game.NationFixtures(), f => f.Id == next.Id);
        Assert.DoesNotContain(game.NationFixtures(), f => f.Id < 0 && f.Date == day);

        // the career stops on it as on any match of yours, and it is played like one
        ContinueResult r;
        do r = game.Continue(); while (r.Stopped != "match");
        Assert.Equal(next.Id, r.Fixture);
        game.Simulate(next.Id);
        Assert.NotNull(db.Connection.ExecuteScalar<long?>(
            "SELECT home_goals FROM career_international WHERE id = @match", new { match }));
        Assert.True(db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_national_cap WHERE kind = 'friendly'") > 0);

        // and once played it is a result, and the club's match is next again
        var home = game.Home();
        Assert.Equal(first.Id, home.Next!.Id);
        Assert.Contains(home.Recent, f => f.Date == day);
    }

    [Fact]
    public void A_country_match_goes_to_fl26_with_the_two_countries_squads()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        ArrangeMatch(db, other, mine, game.Info().Date!);
        var fixture = game.Home().Next!.Id;

        var plan = game.MatchSquads(fixture);
        Assert.Equal(other, plan.Home.ClubId);
        Assert.Equal(mine, plan.Away.ClubId);
        // you are the away side, so the pad goes to them
        Assert.False(plan.UserIsHome);
        Assert.Equal("friendly", plan.Competition!.Kind);
        // the countries' own players, not a club's
        var nationOf = db.Connection.Query<(long Id, long Nation)>("SELECT id, nation_id FROM player").ToDictionary(x => x.Id, x => x.Nation);
        var otherland = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @other", new { other });
        Assert.NotEmpty(plan.Home.Players);
        Assert.All(plan.Home.Players, p => Assert.Equal(otherland, nationOf[p.PlayerId]));
        Assert.NotEmpty(plan.Away.Players);
        Assert.DoesNotContain(plan.Away.Players, p => nationOf[p.PlayerId] == otherland);
    }

    [Fact]
    public void A_team_talk_before_a_country_match_is_to_the_countrys_call_ups()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        ArrangeMatch(db, mine, other, game.Info().Date!);
        var fixture = game.Home().Next!.Id;
        var testland = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @mine", new { mine });

        var options = game.TalkOptions(fixture);
        Assert.Equal("Otherland", options.Opponent);
        Assert.True(options.InTheRoom > 0);

        var said = game.TeamTalk(fixture, options.Options[0].Tone);
        Assert.NotEmpty(said.Reactions);
        // the country's men, wherever their clubs are, and their mood is their own
        var nations = db.Connection.Query<(long Id, long Nation)>("SELECT id, nation_id FROM player").ToDictionary(x => x.Id, x => x.Nation);
        Assert.All(said.Reactions, r => Assert.Equal(testland, nations[r.PlayerId]));
        Assert.Throws<InvalidOperationException>(() => game.TeamTalk(fixture, options.Options[0].Tone));
    }

    [Fact]
    public void A_real_match_drawn_beside_a_friendly_calls_the_friendly_off()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        var day = DateOnly.Parse(game.Info().Date!).AddDays(10);
        var match = ArrangeMatch(db, mine, other, day.ToString("yyyy-MM-dd"));
        Assert.Contains(game.NationFixtures(), f => f.Id > 0 && f.Competition == "Friendly");

        // a qualifier two days later: the friendly goes, from the list and from your fixtures
        game.CallOffFriendliesBeside([(mine, day.AddDays(2))]);
        Assert.Equal(0L, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_international WHERE id = @match", new { match }));
        Assert.Equal(0L, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture WHERE international_id = @match", new { match }));
        Assert.DoesNotContain(game.NationFixtures(), f => f.Competition == "Friendly");
        Assert.Equal(1L, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message WHERE subject LIKE 'Friendly called off%'"));

        // one further off is left alone
        var later = ArrangeMatch(db, mine, other, day.AddDays(20).ToString("yyyy-MM-dd"));
        game.CallOffFriendliesBeside([(mine, day.AddDays(2))]);
        Assert.Equal(1L, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_international WHERE id = @later", new { later }));
    }

    [Fact]
    public void A_friendly_simulated_from_the_country_screen_is_kept_as_its_fixture()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        var match = ArrangeMatch(db, mine, other, game.Info().Date!);
        var fixture = game.Home().Next!.Id;

        game.SimulateInternational(match);
        Assert.NotNull(db.Connection.ExecuteScalar<long?>("SELECT home_goals FROM fixture WHERE id = @fixture", new { fixture }));
        Assert.NotNull(db.Connection.ExecuteScalar<long?>(
            "SELECT home_goals FROM career_international WHERE id = @match", new { match }));
    }

    [Fact]
    public void The_career_stops_on_your_countrys_match()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        ArrangeMatch(db, mine, other, "2026-07-08");

        var stops = new List<string>();
        for (var i = 0; i < 8; i++) stops.Add(game.Continue().Stopped);
        Assert.Contains("international", stops);
    }

    [Fact]
    public void A_match_that_is_not_your_countrys_is_not_yours_to_play()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        var match = ArrangeMatch(db, mine, other, "2026-07-08");
        // you manage no country at all
        var refused = Assert.Throws<InvalidOperationException>(() => game.SimulateInternational(match));
        Assert.Contains("your country", refused.Message);
    }

    [Fact]
    public void Resigning_the_country_leaves_your_club_job_alone()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        game.Resign("nation");

        var jobs = game.Jobs();
        Assert.Null(jobs.Country);
        Assert.True(jobs.Managing);
        Assert.Contains(jobs.Spells, s => s.Kind == "nation" && s.Why == "resigned");
        // and the country is on the market again
        Assert.Contains(jobs.Vacancies, v => v.ClubId == mine && v.Kind == "nation");
    }

    [Fact]
    public void The_squad_you_name_is_the_one_that_plays()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        var match = ArrangeMatch(db, mine, other, "2026-07-08");

        var country = game.Country();
        Assert.NotNull(country);
        Assert.Equal("Testland", country!.Name);
        // a window has to be open before a squad can be named, and this world's calendar has none
        var refused = Assert.Throws<InvalidOperationException>(() => game.PickNationalSquad([country.Pool[0].Id]));
        Assert.Contains("window", refused.Message);

        // played anyway, the side picks itself and the players get their caps
        game.SimulateInternational(match);
        var caps = db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_national_cap WHERE club_id = @mine", new { mine });
        Assert.True(caps > 0, "nobody was capped");
    }

    [Fact]
    public void A_country_is_a_job_like_any_other_on_the_market()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@team, NULL, '2026-07-01', '2026-07-29', 'between managers', 45, 'nation')
            """, new { team = mine });
        var vacancy = Assert.Single(game.Jobs().Vacancies, v => v.Kind == "nation");
        Assert.Equal("Testland", vacancy.Club);
        Assert.True(vacancy.Within);

        game.Apply(mine);
        var talking = Assert.Single(game.Jobs().Talking);
        Assert.Equal("nation", talking.Job);
    }

    /// <summary>What an association holds against its manager: one campaign's verdict, after he came.</summary>
    static void Verdict(WorldDb db, long team, double points, string date = "2026-07-12") => db.Connection.Execute("""
        INSERT INTO career_nation_ask (team, tag, body, competition, edition, kind, name, seed, field, target, text, detail,
                                             set_on, outcome, result_text, points, last_match, closed_on)
        VALUES (@team, 'afc/test-cup:2026', 'afc', 'test-cup', 2026, 'finals', 'Test Cup 2026', 1, 16, 5, 'Win the Test Cup', '',
                '2026-06-01', 'missed', 'went out of the Test Cup in the group stage, seeded 1st of 16', @points, @date, @date)
        """, new { team, date, points });

    /// <summary>Otherland's manager: in the job since a day, 45 years old, his contract run out before the campaign closed.</summary>
    static void Expired(WorldDb db, long team, string since = "2024-08-01") => db.Connection.Execute("""
        UPDATE career_manager SET contract_ends = '2026-06-30', born = 1981 WHERE club_id = @team AND status = 'work';
        UPDATE career_manager_spell SET started = @since WHERE club_id = @team AND ended IS NULL;
        """, new { team, since });

    [Fact]
    public void An_association_lets_a_contract_run_out_when_it_holds_half_its_patience_against_him()
    {
        Assert.False(CareerGame.LetsItRunOut(held: 0.3, patience: 1.25));
        Assert.True(CareerGame.LetsItRunOut(held: 0.7, patience: 1.25));
        Assert.False(CareerGame.LetsItRunOut(held: 0.7, patience: 1.75));
    }

    [Fact]
    public void A_national_contract_is_decided_only_once_it_has_run_out()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (_, other) = Teams(db);
        Verdict(db, other, 0.9, date: "2026-07-12");
        db.Connection.Execute("UPDATE career_manager SET contract_ends = '2028-06-30' WHERE club_id = @other AND status = 'work'", new { other });
        Assert.False(game.NationalContractsDue(new DateOnly(2026, 7, 12)));
        Assert.Empty(db.Connection.Query<long>("SELECT club_id FROM career_vacancy WHERE kind = 'nation'"));
    }

    [Fact]
    public void A_country_whose_campaign_fell_short_lets_his_run_out_contract_go_and_renews_a_good_one()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (_, other) = Teams(db);
        Verdict(db, other, 0.3, date: "2026-07-12");
        Expired(db, other);
        Assert.False(game.NationalContractsDue(new DateOnly(2026, 7, 12)));
        Assert.Empty(db.Connection.Query<long>("SELECT club_id FROM career_vacancy WHERE kind = 'nation'"));
        // renewed: his new contract runs on past the day
        Assert.True(string.CompareOrdinal(db.Connection.QuerySingle<string>(
            "SELECT contract_ends FROM career_manager WHERE club_id = @other AND status = 'work'", new { other }), "2027-06-30") >= 0);

        db.Connection.Execute("UPDATE career_nation_ask SET points = 0.9");
        Expired(db, other);
        Assert.False(game.NationalContractsDue(new DateOnly(2026, 7, 12)));
        var reason = db.Connection.QuerySingle<string>("SELECT reason FROM career_vacancy WHERE club_id = @other", new { other });
        Assert.Contains("not renewed", reason);
        Assert.StartsWith("Went out of the Test Cup", reason);
    }

    [Fact]
    public void A_long_spell_with_nothing_in_it_ends_in_a_fresh_start_past_the_association_s_temper()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (_, other) = Teams(db);
        var c = game.Require();
        var years = game.FreshStartYears(c, other, "nation");
        var day = new DateOnly(2026, 7, 12);
        Verdict(db, other, 0.2, date: "2026-07-12");
        db.Connection.Execute("UPDATE career_nation_ask SET kind = 'qualifying'");

        // short of the association's temper he is renewed
        Expired(db, other, since: day.AddDays(-(int)((years - 0.5) * 365.25)).ToString("yyyy-MM-dd"));
        game.NationalContractsDue(day);
        Assert.Empty(db.Connection.Query<long>("SELECT club_id FROM career_vacancy WHERE kind = 'nation'"));

        // past it, with nothing to show, the association wants somebody new
        Expired(db, other, since: day.AddDays(-(int)((years + 0.5) * 365.25)).ToString("yyyy-MM-dd"));
        game.NationalContractsDue(day);
        Assert.Contains("fresh start", db.Connection.QuerySingle<string>("SELECT reason FROM career_vacancy WHERE club_id = @other", new { other }));
    }

    [Fact]
    public void A_spell_with_a_finals_run_in_it_does_not_end_in_a_fresh_start()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (_, other) = Teams(db);
        var c = game.Require();
        var day = new DateOnly(2026, 7, 12);
        Verdict(db, other, 0.2, date: "2026-07-12");
        Expired(db, other, since: day.AddYears(-12).ToString("yyyy-MM-dd"));
        game.NationalContractsDue(day);
        Assert.Empty(db.Connection.Query<long>("SELECT club_id FROM career_vacancy WHERE kind = 'nation'"));
    }

    [Fact]
    public void An_old_man_with_little_drive_steps_away_and_a_driven_one_in_his_prime_does_not()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var c = game.Require();
        var day = new DateOnly(2026, 7, 12);
        var men = db.Connection.Query<long>("SELECT id FROM career_manager").ToList();
        var lazy = men.MinBy(id => { var p = FootballLifeModing.Engine.Sim.Personality.Of(c.Seed, -id); return p.DeterminationShare + p.AmbitionShare; });
        var driven = men.MaxBy(id => { var p = FootballLifeModing.Engine.Sim.Personality.Of(c.Seed, -id); return p.DeterminationShare + p.AmbitionShare; });
        CareerGame.WorldManager Man(long id, int age) => game.ManagerById(id)! with { Born = day.Year - age };
        Assert.True(CareerGame.StepsAway(c, Man(lazy, 68), 6, day));
        Assert.False(CareerGame.StepsAway(c, Man(driven, 50), 6, day));
    }

    [Fact]
    public void A_country_that_qualified_keeps_its_manager_until_its_finals_are_over()
    {
        var (tmp, db, _) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, StructureTests.RepoFile("data", "structures"));
        // 1 is through to the Euro's group stage; 2 is only in its play-offs
        db.Connection.Execute("""
            INSERT INTO career_cont_entry (edition, competition, stage, club_id) VALUES
                (2028, 'euro', 'euro-gs', 1), (2028, 'euro-q', 'euro-po-f', 2)
            """);
        var autumn = game.WaitingForFinals(new DateOnly(2027, 11, 20));
        Assert.Contains(1L, autumn);
        Assert.DoesNotContain(2L, autumn);
        Assert.Contains(1L, game.WaitingForFinals(new DateOnly(2028, 7, 9)));
        // once the final has been played the association judges the tournament, and him with it
        Assert.DoesNotContain(1L, game.WaitingForFinals(new DateOnly(2028, 7, 10)));
    }

    [Fact]
    public void Your_country_can_let_your_contract_run_out()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        Verdict(db, mine, 0.9, date: "2026-11-10");
        // a contract still running is not decided
        db.Connection.Execute("UPDATE career_job SET contract_ends = '2027-06-30' WHERE kind = 'nation'");
        Assert.False(game.NationalContractsDue(new DateOnly(2026, 11, 10)));
        Assert.NotNull(game.Jobs().Country);
        db.Connection.Execute("UPDATE career_job SET contract_ends = '2026-06-30' WHERE kind = 'nation'");
        Assert.True(game.NationalContractsDue(new DateOnly(2026, 11, 10)));
        Assert.Null(game.Jobs().Country);
        Assert.Equal("contract not renewed",
            db.Connection.QuerySingle<string>("SELECT why FROM career_job WHERE kind = 'nation'"));
    }

    [Fact]
    public void A_bigger_job_takes_the_manager_doing_best_below_it_and_his_job_falls_open()
    {
        var (tmp, db, game, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var (_, other) = Teams(db);
        // Otherland's manager has earned credit with a campaign well beyond what was expected
        Verdict(db, other, -1.0, date: "2026-07-12");
        var standing = game.StandingOf(other, "nation");
        var season = db.Connection.ExecuteScalar<int>("SELECT season FROM career");
        game.MoveManagersUp(new DateOnly(2026, 7, 29), season, [(clubs[1], "club", standing + 6)]);
        var reason = db.Connection.QuerySingle<string>("SELECT reason FROM career_vacancy WHERE club_id = @other", new { other });
        Assert.Contains("left to take over", reason);

        // a job no bigger than his own does not tempt him
        db.Connection.Execute("DELETE FROM career_vacancy");
        game.MoveManagersUp(new DateOnly(2026, 7, 29), season, [(clubs[1], "club", standing)]);
        Assert.Empty(db.Connection.Query<long>("SELECT club_id FROM career_vacancy"));
    }

    [Fact]
    public void Failing_to_qualify_as_a_favourite_is_a_failure_and_the_top_seeds_the_worst()
    {
        var top = CareerGame.QualifyingVerdict(seed: 1, places: 13, qualified: false, "WC qualifying").Points;
        var lastFavourite = CareerGame.QualifyingVerdict(seed: 13, places: 13, qualified: false, "WC qualifying").Points;
        // the top seed failing is two disappointments; the last of the places failing was a coin toss
        Assert.Equal(2.0, top, 3);
        Assert.True(lastFavourite < 0.25, $"the last favourite {lastFavourite:0.00}");
        var middle = CareerGame.QualifyingVerdict(seed: 17, places: 24, qualified: false, "AFCON qualifying").Points;
        Assert.InRange(middle, 0.5, 0.8);
        // an outsider that does not go through has done what the ranking said, and one that does has earned credit
        Assert.Equal(0, CareerGame.QualifyingVerdict(seed: 30, places: 13, qualified: false, "WC qualifying").Points);
        Assert.True(CareerGame.QualifyingVerdict(seed: 30, places: 13, qualified: true, "WC qualifying").Points < 0);
        Assert.Equal(0, CareerGame.QualifyingVerdict(seed: 2, places: 13, qualified: true, "WC qualifying").Points);
    }

    [Fact]
    public void A_tournament_is_judged_by_how_far_below_its_seeding_a_country_went_out()
    {
        var topSeedOutEarly = CareerGame.FinalsVerdict(seed: 1, achieved: 20, field: 24, won: false, "group stage", "AFCON").Points;
        var aFewPlacesShort = CareerGame.FinalsVerdict(seed: 10, achieved: 12, field: 24, won: false, "round of 16", "AFCON").Points;
        var wonAsOutsider = CareerGame.FinalsVerdict(seed: 6, achieved: 1, field: 24, won: true, "final", "AFCON").Points;
        Assert.True(topSeedOutEarly >= 1.75, $"a top seed out in the groups is {topSeedOutEarly:0.00}");
        // a mid-table seed out in the groups is a disappointment, but not one that costs a job on its own
        var midOutEarly = CareerGame.FinalsVerdict(seed: 24, achieved: 40, field: 48, won: false, "group stage", "World Cup").Points;
        Assert.InRange(midOutEarly, 0.2, 0.8);
        Assert.InRange(aFewPlacesShort, 0.01, 0.5);
        Assert.True(wonAsOutsider < 0);
    }

    [Fact]
    public void One_failed_campaign_as_a_favourite_costs_the_job_and_a_middling_one_does_not()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        Verdict(db, mine, 0.4);
        Assert.False(game.NationSackCheck(new DateOnly(2026, 7, 20)));
        Assert.NotNull(game.Jobs().Country);
        db.Connection.Execute("UPDATE career_nation_ask SET points = 2.0");
        Assert.True(game.NationSackCheck(new DateOnly(2026, 7, 20)));
        Assert.Null(game.Jobs().Country);
    }

    [Fact]
    public void A_campaign_that_ended_before_you_came_is_not_held_against_you()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, _) = Teams(db);
        Verdict(db, mine, 2.0, date: "2026-06-20");
        game.AcceptJob(OfferTheCountry(db, mine));
        Assert.False(game.NationSackCheck(new DateOnly(2026, 7, 20)));
    }

    [Fact]
    public void Nobody_is_sacked_while_the_country_is_playing_a_final_tournament()
    {
        var (tmp, db, game, _) = World();
        using var _t = tmp;
        using var _d = db;
        var (mine, other) = Teams(db);
        game.AcceptJob(OfferTheCountry(db, mine));
        Verdict(db, mine, 2.0);
        // a tournament from 15 to 31 July, with a match of your country's in it
        var structures = tmp.Sub("structures");
        File.WriteAllText(Path.Combine(structures, "calendar.json"), """
            { "tournaments": [ { "id": "test-cup", "name": "Test Cup", "from": "2026-07-15", "to": "2026-07-31" } ] }
            """);
        db.Connection.Execute("""
            INSERT INTO career_cont_match (edition, competition, stage, date, home_club_id, away_club_id)
            VALUES (2026, 'test-cup', 'gs', '2026-07-22', @mine, @other)
            """, new { mine, other });
        var during = new CareerGame(db, structures);

        Assert.True(during.InATournament(mine, new DateOnly(2026, 7, 20)));
        Assert.False(during.NationSackCheck(new DateOnly(2026, 7, 20)));
        Assert.NotNull(during.Jobs().Country);
        // and a country not in it is not protected by it
        Assert.False(during.InATournament(other + 1000, new DateOnly(2026, 7, 20)));
        // once it is over, the association judges what it saw
        Assert.False(during.InATournament(mine, new DateOnly(2026, 8, 3)));
        Assert.True(during.NationSackCheck(new DateOnly(2026, 8, 3)));
    }

    [Fact]
    public void A_nations_league_group_is_judged_from_the_place_asked_for_and_costs_less_than_a_tournament()
    {
        var topSeedLast = CareerGame.NationsLeagueVerdict(asked: 1, place: 4, group: 4, "Nations League").Points;
        var secondThird = CareerGame.NationsLeagueVerdict(asked: 2, place: 3, group: 4, "Nations League").Points;
        var asked = CareerGame.NationsLeagueVerdict(asked: 2, place: 2, group: 4, "Nations League").Points;
        var better = CareerGame.NationsLeagueVerdict(asked: 3, place: 1, group: 4, "Nations League").Points;
        Assert.InRange(topSeedLast, 0.6, 1.0);
        Assert.InRange(secondThird, 0.05, 0.3);
        Assert.Equal(0, asked);
        Assert.True(better < 0);
        // a top seed finishing last of its group is not, on its own, a sacking
        Assert.True(topSeedLast < 1.25);
    }

    [Fact]
    public void The_association_s_confidence_reads_its_disappointments_against_its_patience()
    {
        Assert.Equal(60, CareerGame.NationConfidence(0, 1.5));
        Assert.Equal(10, CareerGame.NationConfidence(1.5, 1.5));
        Assert.True(CareerGame.NationConfidence(-0.5, 1.5) > 60);
        Assert.True(CareerGame.NationConfidence(1.2, 1.5) < Board.WarningBelow);
    }

    [Fact]
    public void What_is_at_stake_reads_a_miss_against_what_the_association_already_holds()
    {
        var miss = new[] { new CareerGame.NationMiss("missing out", 1.6) };
        // a fresh manager of a patient association survives it, barely; of a hasty one he does not
        Assert.Equal("As things stand, missing out would leave your job hanging by a thread.", CareerGame.StakesFor(miss, 0, 1.75));
        Assert.Equal("As things stand, missing out would cost you the job.", CareerGame.StakesFor(miss, 0, 1.5));
        // a good campaign before it buys room; a bad one takes it away
        Assert.Contains("held against you", CareerGame.StakesFor([new("missing out", 0.4)], -0.5, 1.5));
        Assert.Contains("cost you the job", CareerGame.StakesFor([new("missing out", 0.4)], 1.2, 1.5));
        Assert.Contains("Nobody would hold it against you", CareerGame.StakesFor([], 1.4, 1.5));
        // two ways of falling short are said together
        var both = CareerGame.StakesFor([new("going out in the group stage", 2.0), new("going out in the round of 16", 0.3)], 0, 1.5);
        Assert.Equal("As things stand, going out in the group stage would cost you the job; going out in the round of 16 would be held against you.", both);
    }
}
