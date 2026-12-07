using FootballLifeModing.Engine.Sim;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>The Transfer Centre: every move in the world in one window (docs/transfer-centre.md).</summary>
public class TransferCentreTests
{
    /// <summary>
    /// The test league, put in UEFA, beside a second country in CAF with two clubs of its own, and
    /// a career at Club 3. Whatever moves the start made are cleared, so each test writes the
    /// window it is about.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, long FarA, long FarB, CareerGame Game) World()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var testland = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @club", new { club = clubs[0] });
        db.Connection.Execute("UPDATE nation SET confederation = 1 WHERE id = @testland", new { testland });
        using (var tx = db.Connection.BeginTransaction())
        {
            var farland = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Farland", ["game_id"] = 2L, ["confederation"] = 4L }, tx);
            var league = db.Insert(Schemas.Competition, new Dictionary<string, object?> { ["name"] = "Far League", ["nation_id"] = farland, ["source_name"] = "Far League" }, tx);
            var a = db.Insert(Schemas.Club, new Dictionary<string, object?> { ["name"] = "Far A", ["nation_id"] = farland, ["competition_id"] = league }, tx);
            var b = db.Insert(Schemas.Club, new Dictionary<string, object?> { ["name"] = "Far B", ["nation_id"] = farland, ["competition_id"] = league }, tx);
            tx.Commit();
            // three men of Club 7 each, so the second country has players to sell
            db.Connection.Execute("""
                UPDATE player SET club_id = @a, nation_id = @farland WHERE id IN (SELECT id FROM player WHERE club_id = @from ORDER BY id LIMIT 3);
                UPDATE player SET club_id = @b, nation_id = @farland WHERE id IN (SELECT id FROM player WHERE club_id = @from ORDER BY id LIMIT 3);
                """, new { a, b, farland, from = clubs[7] });
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            db.Connection.Execute("DELETE FROM transfer; DELETE FROM loan;");
            return (tmp, db, clubs, a, b, game);
        }
    }

    /// <summary>A player of <paramref name="club"/>, the <paramref name="nth"/> of its squad.</summary>
    static long PlayerOf(WorldDb db, long club, int nth = 0) =>
        db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @club ORDER BY id LIMIT 1 OFFSET @nth", new { club, nth });

    /// <summary>A move as the market writes it; a null buyer is a release.</summary>
    static void Move(WorldDb db, string date, long player, long? from, long? to, long fee) =>
        db.Connection.Execute("""
            INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee, level)
            VALUES (@date, @player, @from, @to, @fee, (SELECT level FROM player WHERE id = @player))
            """, new { date, player, from, to, fee });

    [Fact]
    public void A_window_lists_its_moves_biggest_first_and_leaves_releases_out()
    {
        var (tmp, db, clubs, farA, _, game) = World();
        using (tmp)
        using (db)
        {
            Move(db, "2026-07-03", PlayerOf(db, clubs[0]), clubs[0], clubs[1], 5_000_000);
            Move(db, "2026-07-10", PlayerOf(db, clubs[2]), clubs[2], clubs[4], 40_000_000);
            Move(db, "2026-07-12", PlayerOf(db, clubs[5]), null, clubs[6], 0);
            Move(db, "2026-07-15", PlayerOf(db, clubs[7]), clubs[7], null, 0);
            Move(db, "2026-08-01", PlayerOf(db, farA), farA, clubs[0], 12_000_000);

            var v = game.TransferCentre(new TransferCentreQuery());

            Assert.Equal("2026-summer", v.Period);
            Assert.Equal(4, v.Summary.Deals);
            Assert.Equal(3, v.Summary.Paid);
            Assert.Equal(1, v.Summary.Free);
            Assert.Equal(57_000_000, v.Summary.Spent);
            Assert.Equal(40_000_000, v.Summary.Record?.Fee);
            Assert.Equal([40_000_000, 12_000_000, 5_000_000], v.Headlines.Select(d => d.Fee));
            Assert.Equal([40_000_000, 12_000_000, 5_000_000, 0], v.Rows.Select(d => d.Fee));
            // a free agent signing comes from nowhere; a release goes nowhere and is not a deal
            var free = Assert.Single(v.Rows, d => d.Type == "Free");
            Assert.Null(free.From);
            Assert.DoesNotContain(v.Rows, d => d.To.Id == clubs[7] || d.From?.Id == clubs[7] && d.Fee == 0);
        }
    }

    [Fact]
    public void A_confederation_and_a_country_narrow_it_to_the_deals_either_club_of_which_is_in_them()
    {
        var (tmp, db, clubs, farA, farB, game) = World();
        using (tmp)
        using (db)
        {
            Move(db, "2026-07-03", PlayerOf(db, clubs[0]), clubs[0], clubs[1], 5_000_000);
            Move(db, "2026-07-04", PlayerOf(db, farA), farA, clubs[2], 9_000_000);
            Move(db, "2026-07-05", PlayerOf(db, farB, 1), farB, farA, 1_000_000);

            var all = game.TransferCentre(new TransferCentreQuery());
            Assert.Equal(2, all.Confederations.Single(c => c.Key == "UEFA").Deals);
            Assert.Equal(2, all.Confederations.Single(c => c.Key == "CAF").Deals);
            Assert.DoesNotContain(all.Confederations, c => c.Key == "OFC");

            var caf = game.TransferCentre(new TransferCentreQuery(Confederation: "CAF"));
            Assert.Equal([9_000_000, 1_000_000], caf.Rows.Select(d => d.Fee));
            var farland = Assert.Single(caf.Countries);
            Assert.Equal("Farland", farland.Name);
            // the money is counted where the part of the world is: CAF's clubs sold for 9m and spent 1m
            Assert.Equal(10_000_000, caf.Summary.Spent);
            Assert.Equal(["Far League"], caf.ByLeague.Select(l => l.Name));

            var country = game.TransferCentre(new TransferCentreQuery(Confederation: "CAF", Country: long.Parse(farland.Key)));
            Assert.Equal(["Far League"], country.Leagues.Select(l => l.Name));
            Assert.Equal(2, country.Total);
        }
    }

    [Fact]
    public void Type_line_search_and_your_club_narrow_the_table_but_not_the_headlines()
    {
        var (tmp, db, clubs, _, _, game) = World();
        using (tmp)
        using (db)
        {
            var keeper = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @club AND registered_position = 0 LIMIT 1", new { club = clubs[0] });
            Move(db, "2026-07-03", keeper, clubs[0], clubs[1], 5_000_000);
            Move(db, "2026-07-04", PlayerOf(db, clubs[2], 3), clubs[2], clubs[3], 8_000_000);
            Move(db, "2026-07-05", PlayerOf(db, clubs[4], 4), null, clubs[5], 0);

            Assert.Equal([0], game.TransferCentre(new TransferCentreQuery(Type: "Free")).Rows.Select(d => d.Fee));
            Assert.Equal([keeper], game.TransferCentre(new TransferCentreQuery(Line: "GK")).Rows.Select(d => d.PlayerId));
            Assert.Equal([8_000_000], game.TransferCentre(new TransferCentreQuery(Search: "club 2")).Rows.Select(d => d.Fee));

            var yours = game.TransferCentre(new TransferCentreQuery(Mine: true));
            var signing = Assert.Single(yours.Rows);
            Assert.True(signing.Yours);
            Assert.Contains("Your club", signing.Tags);
            Assert.Equal(2, yours.Headlines.Count);
        }
    }

    [Fact]
    public void A_record_and_a_move_between_confederations_are_tagged()
    {
        var (tmp, db, clubs, farA, _, game) = World();
        using (tmp)
        using (db)
        {
            Move(db, "2026-07-03", PlayerOf(db, clubs[0]), clubs[0], clubs[1], 5_000_000);
            Move(db, "2026-07-04", PlayerOf(db, clubs[2]), clubs[2], clubs[1], 3_000_000);
            Move(db, "2026-07-05", PlayerOf(db, farA), farA, clubs[2], 2_000_000);

            var rows = game.TransferCentre(new TransferCentreQuery()).Rows.ToDictionary(d => d.Fee);
            // the most any club of the league has paid is the league's record; Club 2's first
            // signing is its own record, and Club 1's smaller one is neither
            Assert.Contains("Test League record", rows[5_000_000].Tags);
            Assert.DoesNotContain(rows[3_000_000].Tags, t => t.EndsWith("record"));
            Assert.Contains("Club record", rows[2_000_000].Tags);
            Assert.Contains("CAF → UEFA", rows[2_000_000].Tags);
        }
    }

    [Fact]
    public void Each_window_is_its_own_and_the_latest_with_moves_is_the_one_it_opens_on()
    {
        var (tmp, db, clubs, _, _, game) = World();
        using (tmp)
        using (db)
        {
            Move(db, "2026-01-20", PlayerOf(db, clubs[0]), clubs[0], clubs[1], 1_000_000);
            Move(db, "2026-07-03", PlayerOf(db, clubs[2]), clubs[2], clubs[4], 2_000_000);

            var latest = game.TransferCentre(new TransferCentreQuery());
            Assert.Equal("2026-summer", latest.Period);
            Assert.Equal(["2026-summer", "2026-january"], latest.Periods.Select(p => p.Key));
            Assert.Equal([2_000_000], latest.Rows.Select(d => d.Fee));

            var january = game.TransferCentre(new TransferCentreQuery(Period: "2026-january"));
            Assert.Equal("January 2026", january.PeriodLabel);
            Assert.Equal([1_000_000], january.Rows.Select(d => d.Fee));
        }
    }

    [Fact]
    public void A_loan_is_a_deal_of_the_window_it_started_in()
    {
        var (tmp, db, clubs, _, _, game) = World();
        using (tmp)
        using (db)
        {
            var player = PlayerOf(db, clubs[6]);
            db.Connection.Execute("""
                INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share) VALUES (@player, @from, @to, '2026-07-20', '2027-06-30', 50)
                """, new { player, from = clubs[6], to = clubs[0] });

            var loan = Assert.Single(game.TransferCentre(new TransferCentreQuery(Type: "Loan")).Rows);
            Assert.Equal(player, loan.PlayerId);
            Assert.Equal(clubs[6], loan.From?.Id);
            Assert.Equal(clubs[0], loan.To.Id);
        }
    }

    [Fact]
    public void A_player_you_have_not_watched_has_no_level_a_watched_one_a_range_and_yours_his_level()
    {
        var (tmp, db, clubs, farA, _, game) = World();
        using (tmp)
        using (db)
        {
            // a modest man abroad nobody has been to see, and one who has just joined you
            var stranger = PlayerOf(db, farA);
            db.Connection.Execute("UPDATE player SET level = 64 WHERE id = @stranger", new { stranger });
            Move(db, "2026-07-03", stranger, farA, clubs[5], 2_000_000);
            var signing = PlayerOf(db, clubs[2]);
            Move(db, "2026-07-04", signing, clubs[2], clubs[3], 3_000_000);
            db.Connection.Execute("UPDATE player SET club_id = @mine WHERE id = @signing", new { mine = clubs[3], signing });
            var level = db.Connection.ExecuteScalar<long>("SELECT level FROM player WHERE id = @signing", new { signing });

            var rows = game.TransferCentre(new TransferCentreQuery()).Rows.ToDictionary(d => d.PlayerId);
            Assert.Equal(Scouting.Unseen, rows[stranger].Level);
            Assert.Equal(level.ToString(), rows[signing].Level);

            // a scout has had a look at him: a range, still not his level
            db.Connection.Execute("INSERT INTO career_knowledge (player_id, known, seen) VALUES (@stranger, 40, '2026-07-05')", new { stranger });
            game.ForgetKnowledge();
            Assert.Contains("–", game.TransferCentre(new TransferCentreQuery()).Rows.First(d => d.PlayerId == stranger).Level);
        }
    }

    [Fact]
    public void Leagues_and_clubs_sum_what_they_paid_and_took_in()
    {
        var (tmp, db, clubs, farA, farB, game) = World();
        using (tmp)
        using (db)
        {
            Move(db, "2026-07-03", PlayerOf(db, farA), farA, clubs[0], 9_000_000);
            Move(db, "2026-07-04", PlayerOf(db, clubs[1]), clubs[1], clubs[0], 4_000_000);
            Move(db, "2026-07-05", PlayerOf(db, farB), farB, clubs[2], 1_000_000);
            Move(db, "2026-07-06", PlayerOf(db, clubs[4]), null, farA, 0);

            var leagues = game.TransferLeagues(new TransferCentreQuery()).Leagues.ToDictionary(l => l.Name);
            var test = leagues["Test League"];
            Assert.Equal(14_000_000, test.Spent);
            Assert.Equal(4_000_000, test.Received);
            Assert.Equal(-10_000_000, test.Net);
            Assert.Equal(3, test.In);
            var far = leagues["Far League"];
            Assert.Equal(10_000_000, far.Net);
            Assert.Equal(2, far.Clubs);
            Assert.Equal(10_000_000, far.Received);
            // the first is the one that spent most
            Assert.Equal("Test League", game.TransferLeagues(new TransferCentreQuery()).Leagues[0].Name);
            Assert.Equal(["Far League"], game.TransferLeagues(new TransferCentreQuery(Confederation: "CAF")).Leagues.Select(l => l.Name));

            var spenders = game.TransferClubs(new TransferCentreQuery());
            Assert.Equal(clubs[0], spenders.Rows[0].Club.Id);
            Assert.Equal(13_000_000, spenders.Rows[0].Spent);
            Assert.Equal(9_000_000, spenders.Rows[0].BiggestBuy?.Fee);
            var sellers = game.TransferClubs(new TransferCentreQuery(Sort: "net", Ascending: true));
            Assert.Equal(farA, sellers.Rows[^1].Club.Id);
            Assert.Equal(clubs[0], sellers.Rows[0].Club.Id);
            Assert.Equal([farB], game.TransferClubs(new TransferCentreQuery(Search: "far b")).Rows.Select(c => c.Club.Id));
            Assert.Equal(1, game.TransferClubs(new TransferCentreQuery(PageSize: 10)).Pages);
        }
    }

    [Fact]
    public void A_league_and_a_club_open_on_their_biggest_deals()
    {
        var (tmp, db, clubs, farA, _, game) = World();
        using (tmp)
        using (db)
        {
            Move(db, "2026-07-03", PlayerOf(db, farA), farA, clubs[0], 9_000_000);
            Move(db, "2026-07-04", PlayerOf(db, clubs[1]), clubs[1], clubs[0], 4_000_000);
            Move(db, "2026-07-05", PlayerOf(db, clubs[0], 5), clubs[0], clubs[2], 2_000_000);
            var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[0] });

            var l = game.TransferLeague(league, null);
            Assert.Equal("Test League", l.Totals.Name);
            Assert.Equal([9_000_000, 4_000_000, 2_000_000], l.Buys.Select(d => d.Fee));
            Assert.Equal([4_000_000, 2_000_000], l.Sales.Select(d => d.Fee));
            Assert.Equal(clubs[0], l.Clubs[0].Club.Id);
            Assert.All(l.Buys, d => Assert.NotEqual("", d.Level));

            var c = game.TransferClub(clubs[0], null);
            Assert.Equal([9_000_000, 4_000_000], c.Ins.Select(d => d.Fee));
            Assert.Equal([2_000_000], c.Outs.Select(d => d.Fee));
            Assert.Equal(-11_000_000, c.Totals.Net);

            // a club that did nothing still opens, with nothing in it
            var quiet = game.TransferClub(clubs[6], null);
            Assert.Equal("Club 6", quiet.Totals.Club.Name);
            Assert.Empty(quiet.Ins);
            Assert.Equal(0, quiet.Totals.Spent);
        }
    }
}
