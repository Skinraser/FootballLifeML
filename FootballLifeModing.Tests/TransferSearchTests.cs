using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The transfer screen's search (docs/transfers-search.md): every filter narrows what you see as you
/// see it, a page at a time, and beside it where your squad is short and what one man would be to you.
/// </summary>
public class TransferSearchTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        return (tmp, db, game, clubs[3], clubs);
    }

    [Fact]
    public void A_position_filter_keeps_men_who_play_it_naturally_and_a_page_is_a_page()
    {
        var (tmp, db, game, club, _) = Career();
        using (tmp)
        using (db)
        {
            var all = game.Find(new SearchQuery(PageSize: 10));
            Assert.True(all.Total > 10);
            Assert.Equal(10, all.Rows.Count);
            Assert.DoesNotContain(all.Rows, r => r.ClubId == club);
            var second = game.Find(new SearchQuery(PageSize: 10, Page: 1));
            Assert.Empty(second.Rows.Select(r => r.Id).Intersect(all.Rows.Select(r => r.Id)));

            var cbs = game.Find(new SearchQuery(Positions: ["CB"], PageSize: 200));
            Assert.NotEmpty(cbs.Rows);
            foreach (var r in cbs.Rows)
                Assert.True(r.Position == "CB" || db.Connection.ExecuteScalar<long>("SELECT pos_cb FROM player WHERE id = @id", new { id = r.Id }) == 2);
            Assert.True(game.Find(new SearchQuery(Positions: ["CB"], CanPlay: true)).Total >= cbs.Total);
        }
    }

    [Fact]
    public void Age_level_and_money_filters_are_applied_to_what_you_see()
    {
        var (tmp, db, game, _, _) = Career();
        using (tmp)
        using (db)
        {
            var found = game.Find(new SearchQuery(MinAge: 20, MaxAge: 25, MinLevel: 60, MaxFee: 2_000_000, PageSize: 200));
            Assert.All(found.Rows, r =>
            {
                Assert.InRange(r.Age, 20, 25);
                Assert.True(r.Level >= 60);
                Assert.True(r.Fee <= 2_000_000);
            });
            var cheap = game.Find(new SearchQuery(Affordable: true, PageSize: 200));
            Assert.All(cheap.Rows, r => Assert.True(r.Affordable));
        }
    }

    [Fact]
    public void Free_agents_and_the_unwilling_can_be_told_apart()
    {
        var (tmp, db, game, _, clubs) = Career();
        using (tmp)
        using (db)
        {
            var free = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @c LIMIT 1", new { c = clubs[0] });
            db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @free", new { free });
            db.Connection.Execute("DELETE FROM contract WHERE player_id = @free", new { free });
            var agents = game.Find(new SearchQuery(Availability: CareerGame.Availability.Free, PageSize: 200));
            Assert.Contains(agents.Rows, r => r.Id == free);
            Assert.All(agents.Rows, r => { Assert.Null(r.ClubId); Assert.Equal(0, r.Fee); });

            var willing = game.Find(new SearchQuery(Willing: true, PageSize: 200));
            Assert.All(willing.Rows, r => Assert.NotEqual(CareerGame.Joins.Unlikely, r.Join));
        }
    }

    [Fact]
    public void Each_sort_orders_the_whole_result()
    {
        var (tmp, db, game, _, _) = Career();
        using (tmp)
        using (db)
        {
            var byAge = game.Find(new SearchQuery(Sort: CareerGame.SearchSorts.Age, PageSize: 100)).Rows;
            Assert.Equal(byAge.Select(r => r.Age).Order(), byAge.Select(r => r.Age));
            var byLevel = game.Find(new SearchQuery(Sort: CareerGame.SearchSorts.Level, PageSize: 100)).Rows;
            Assert.Equal(byLevel.Select(r => r.Level).OrderDescending(), byLevel.Select(r => r.Level));
            var byValue = game.Find(new SearchQuery(Sort: CareerGame.SearchSorts.Value, PageSize: 100)).Rows;
            // "Fee, lowest first": what his club would ask, not your read of him
            Assert.Equal(byValue.Select(r => r.Fee).Order(), byValue.Select(r => r.Fee));
        }
    }

    [Fact]
    public void A_man_is_measured_against_the_one_he_would_replace_and_priced()
    {
        var (tmp, db, game, _, clubs) = Career();
        using (tmp)
        using (db)
        {
            var target = game.Find(new SearchQuery(PageSize: 50)).Rows.First(r => r.ClubId != null);
            // nobody has watched him: there is no comparing him, only his price
            var blind = game.TransferFit(target.Id)!;
            Assert.Empty(blind.Compare);
            Assert.Contains("scouts haven't watched him", blind.Fit);
            // once a scout has, he is measured against your man
            db.Connection.Execute("INSERT INTO career_knowledge (player_id, known, seen) VALUES (@id, 60, '2026-07-01')", new { id = target.Id });
            game.ForgetKnowledge();
            var fit = game.TransferFit(target.Id)!;
            Assert.False(string.IsNullOrWhiteSpace(fit.Fit));
            Assert.Equal(6, fit.Compare.Count);
            Assert.True(fit.Fee > 0);
            Assert.True(fit.Wage > 0);
            Assert.Contains(fit.Join, new[] { CareerGame.Joins.Keen, CareerGame.Joins.Open, CareerGame.Joins.Unlikely });
        }
    }

    [Fact]
    public void Squad_needs_name_positions_the_formation_plays()
    {
        var (tmp, db, game, club, _) = Career();
        using (tmp)
        using (db)
        {
            // take away every keeper but one: there is nobody behind him
            var keepers = db.Connection.Query<long>("SELECT id FROM player WHERE club_id = @club AND registered_position = 0 AND youth = 0 ORDER BY level DESC", new { club }).ToList();
            foreach (var k in keepers.Skip(1)) db.Connection.Execute("UPDATE player SET club_id = NULL WHERE id = @k", new { k });
            var needs = game.SquadNeeds();
            Assert.Contains(needs, n => n.Position == "GK" && n.Kind == "cover");
            Assert.All(needs, n => Assert.False(string.IsNullOrWhiteSpace(n.Detail)));
        }
    }

    [Fact]
    public void A_saved_search_comes_back_as_it_was_saved()
    {
        var (tmp, db, game, _, _) = Career();
        using (tmp)
        using (db)
        {
            var q = new SearchQuery(Positions: ["LB", "CB"], MaxAge: 26, Affordable: true, Countries: [1, 2], Sort: "value", Page: 3);
            game.SaveSearch("Young defenders", q);
            game.SaveSearch("Young defenders", q with { MaxAge = 24 });
            var saved = Assert.Single(game.SavedSearches());
            Assert.Equal("Young defenders", saved.Name);
            Assert.Equal(24, saved.Query.MaxAge);
            Assert.Equal(new[] { "LB", "CB" }, saved.Query.Positions);
            Assert.Equal(0, saved.Query.Page);
            game.DeleteSearch(saved.Id);
            Assert.Empty(game.SavedSearches());
        }
    }

    [Fact]
    public void One_clubs_men_and_what_they_are_worth_can_be_asked_for()
    {
        var (tmp, db, game, _, clubs) = Career();
        using (tmp)
        using (db)
        {
            var squad = game.Find(new SearchQuery(Club: clubs[0], PageSize: 200));
            Assert.Equal(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @c AND youth = 0", new { c = clubs[0] }), squad.Total);
            Assert.All(squad.Rows, r => Assert.Equal(clubs[0], r.ClubId));

            var values = squad.Rows.Select(r => r.Value).Order().ToList();
            long from = values[values.Count / 4], to = values[values.Count * 3 / 4];
            var between = game.Find(new SearchQuery(Club: clubs[0], MinValue: from, MaxValue: to, PageSize: 200));
            Assert.Equal(values.Count(v => v >= from && v <= to), between.Total);
            Assert.All(between.Rows, r => Assert.InRange(r.Value, from, to));

            var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @c", new { c = clubs[0] });
            var offered = game.SearchClubs(league).Select(c => c.Id).ToList();
            Assert.Contains(clubs[0], offered);
            Assert.DoesNotContain(clubs[3], offered);
        }
    }

    [Fact]
    public void The_loan_list_is_the_men_their_clubs_would_lend()
    {
        var (tmp, db, game, _, clubs) = Career();
        using (tmp)
        using (db)
        {
            var c = clubs[0];
            // room above the floor a club lends down to
            db.Connection.Execute("UPDATE player SET club_id = @c WHERE id IN (SELECT id FROM player WHERE club_id = @from AND youth = 0 LIMIT 8)", new { c, from = clubs[1] });
            var ids = db.Connection.Query<long>("SELECT id FROM player WHERE club_id = @c AND youth = 0 ORDER BY level DESC, id", new { c }).ToList();
            var weakest = db.Connection.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id = ids[10] });
            void Make(long id, long level, string born) =>
                db.Connection.Execute("UPDATE player SET level = @level, birth_date = @born WHERE id = @id", new { id, level, born });
            // a boy well below the side who has not played; an older man as far below it, and one his club has no place for
            long boy = ids[^1], kept = ids[^2], surplus = ids[^3], starter = ids[0];
            Make(boy, weakest - 8, "2006-01-15");
            Make(kept, weakest - 8, "1998-01-15");
            Make(surplus, weakest - 8, "1998-01-15");
            db.Connection.Execute("DELETE FROM career_world_listed");
            foreach (var id in new[] { surplus, starter })
                db.Connection.Execute("INSERT INTO career_world_listed (player_id, club_id, since, reason, waiting, opening, asking) VALUES (@id, @c, '2026-07-01', 'surplus', 0, 1000000, 1000000)", new { id, c });

            List<SearchRow> Loans() => game.Find(new SearchQuery(Availability: CareerGame.Availability.Loan, Club: c, PageSize: 200)).Rows.ToList();
            var found = Loans();
            Assert.Contains(found, r => r.Id == boy);
            Assert.DoesNotContain(found, r => r.Id == kept);
            Assert.DoesNotContain(found, r => r.Id == starter);
            var man = Assert.Single(found, r => r.Id == surplus);
            Assert.Equal(CareerGame.Availability.Loan, man.Status);
            Assert.InRange(man.LoanShare!.Value, LoanTerms.ReliefShare, 100);

            // a man already out on loan is not to be had
            db.Connection.Execute("INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share) VALUES (@boy, @c, @to, '2026-07-01', '2027-06-30', 50)", new { boy, c, to = clubs[1] });
            Assert.DoesNotContain(Loans(), r => r.Id == boy);
        }
    }
}
