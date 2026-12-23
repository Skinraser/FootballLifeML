using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Every other club's transfer list (CareerGame.Listing, docs/contracts.md parts 3 and 4).</summary>
public class WorldListingTests
{
    /// <summary>A week of a window: the lists reviewed and priced on the Monday, and bids for listed men on each country's own trading days.</summary>
    static void Week(CareerGame game, DateOnly monday)
    {
        game.ListingWeek(monday);
        for (var i = 0; i < 5; i++) game.BidsForWorldListed(monday.AddDays(i));
    }

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 4);
        return (tmp, db, game, clubs);
    }

    /// <summary>
    /// Fills a club to two good men for every place of any shape, so that a man added below them is
    /// one it has no place for: the test league's clubs hold barely more than an eleven and its cover.
    /// </summary>
    static void TwoDeep(WorldDb db, long club)
    {
        var level = db.Connection.ExecuteScalar<long>("SELECT max(level) FROM player WHERE club_id = @club", new { club });
        int[] positions = [Positions.GK, Positions.CB, Positions.CB, Positions.LB, Positions.RB, Positions.DMF, Positions.CMF, Positions.CMF,
                           Positions.LMF, Positions.RMF, Positions.AMF, Positions.LWF, Positions.RWF, Positions.SS, Positions.CF, Positions.CF];
        foreach (var (position, i) in positions.Concat(positions).Select((p, i) => (p, i)))
            Add(db, club, $"Depth {i}", 1998, (int)level, position, "2030-06-30");
    }

    /// <summary>A senior player at a club, far below its side: nobody it will ever need.</summary>
    static long Spare(WorldDb db, long club, int born, int ability, string ends = "2029-06-30")
    {
        TwoDeepOnce(db, club);
        return Add(db, club, $"Spare {born}-{ability}", born, ability, Positions.CB, ends);
    }

    static readonly HashSet<(WorldDb, long)> Filled = [];

    static void TwoDeepOnce(WorldDb db, long club)
    {
        if (Filled.Add((db, club))) TwoDeep(db, club);
    }

    static long Add(WorldDb db, long club, string name, int born, int ability, int position, string ends)
    {
        var nation = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @club", new { club });
        var values = new Dictionary<string, object?>
        {
            ["name"] = name, ["birth_date"] = $"{born}-03-01", ["nation_id"] = nation, ["club_id"] = club,
            ["registered_position"] = (long)position, ["height"] = 180L, ["weight"] = 75L,
        };
        foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)ability;
        using var tx = db.Connection.BeginTransaction();
        var id = db.Insert(Schemas.Player, values, tx);
        tx.Commit();
        db.Connection.Execute("""
            INSERT INTO contract (player_id, club_id, wage, starts, ends, status) VALUES (@id, @club, 5000, '2026-07-01', @ends, 'backup')
            ON CONFLICT(player_id) DO UPDATE SET ends = excluded.ends
            """, new { id, club, ends });
        return id;
    }

    [Fact]
    public void A_man_a_club_has_no_place_for_is_listed_and_a_boy_is_given_a_window_to_be_loaned()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = Spare(db, clubs[5], 1995, 60);
        var boy = Spare(db, clubs[5], 2007, 60);
        // a boy with nothing above him: his ceiling is what he is
        db.Connection.Execute("""
            INSERT INTO player_growth (player_id, potential, season_start_level) SELECT id, level, level FROM player WHERE id = @boy
            ON CONFLICT(player_id) DO UPDATE SET potential = excluded.potential
            """, new { boy });

        game.ReviewListings(new DateOnly(2027, 1, 4));
        var rows = db.Connection.Query<(long Player, long Waiting, string Reason)>("SELECT player_id, waiting, reason FROM career_world_listed")
            .ToDictionary(x => x.Player);
        Assert.Equal(0, rows[man].Waiting);
        Assert.Equal(1, rows[boy].Waiting);
        Assert.Equal("surplus", rows[man].Reason);

        // a window later nobody has taken the boy on loan, and he is for sale too
        game.ReviewListings(new DateOnly(2027, 6, 7));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT waiting FROM career_world_listed WHERE player_id = @boy", new { boy }));
        // and nobody the club needs is on its list
        var plan = game.PlanOf(clubs[5], new DateOnly(2027, 6, 7));
        // and nobody the club needs is on its list, unless he asked to go and it let him (Sim/Wishes.cs)
        var listed = db.Connection.Query<(long Player, string Reason)>(
            "SELECT player_id, reason FROM career_world_listed WHERE club_id = @club", new { club = clubs[5] });
        Assert.All(listed, l => Assert.True(!SquadPlan.Needed(plan[l.Player]) || l.Reason == "asked", $"{l.Player} is needed and listed"));
    }

    [Fact]
    public void Your_own_players_are_never_on_another_clubs_list()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var yours = Spare(db, clubs[2], 1995, 60);
        game.ReviewListings(new DateOnly(2027, 1, 4));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_world_listed WHERE player_id = @yours", new { yours }));
    }

    [Fact]
    public void A_man_who_will_not_sign_is_put_up_for_sale()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var player = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @club LIMIT 1", new { club = clubs[5] });
        game.ListRefusers([(player, clubs[5], 70, 27, 70, "2027-06-30")], new DateOnly(2027, 1, 4));
        Assert.Equal("refused", db.Connection.ExecuteScalar<string>("SELECT reason FROM career_world_listed WHERE player_id = @player", new { player }));
    }

    [Fact]
    public void The_price_comes_down_week_by_week_without_a_buyer()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // far below every side in the league, so nobody has a place for him and the weeks go by: a
        // man of 60 was in the weakest club's band, and it signed him whenever it was short
        var man = Spare(db, clubs[5], 1995, 45);
        game.ReviewListings(new DateOnly(2027, 1, 4));
        var asked = new List<long>();
        foreach (var day in new[] { 4, 11, 18, 25 })
        {
            game.ListingWeek(new DateOnly(2027, 1, day));
            asked.Add(db.Connection.ExecuteScalar<long>("SELECT asking FROM career_world_listed WHERE player_id = @man", new { man }));
        }
        Assert.True(asked.Zip(asked.Skip(1)).All(x => x.Second <= x.First), string.Join(", ", asked));
        Assert.True(asked[^1] < asked[0], string.Join(", ", asked));
    }

    [Fact]
    public void A_club_in_trouble_lets_an_unsold_man_go_and_a_club_at_ease_keeps_him()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // men nobody in the league would buy, so what becomes of them is their own club's call
        var poor = Spare(db, clubs[5], 1995, 45);
        var rich = Spare(db, clubs[6], 1995, 45);
        // one club's wage bill is well over its budget; the other has room
        db.Connection.Execute("UPDATE career_club SET wage_budget = 100000, wage_bill = 150000, balance = -5000000 WHERE club_id = @club", new { club = clubs[5] });
        db.Connection.Execute("UPDATE career_club SET wage_budget = 300000, wage_bill = 100000, balance = 50000000 WHERE club_id = @club", new { club = clubs[6] });
        db.Connection.Execute("UPDATE contract SET wage = 20000 WHERE player_id IN (@poor, @rich)", new { poor, rich });
        game.ReviewListings(new DateOnly(2027, 1, 4));
        // a window on the list, ending on its last Monday
        foreach (var day in new[] { 4, 11, 18, 25 }) Week(game, new DateOnly(2027, 1, day));

        Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @poor", new { poor }));
        Assert.Equal(clubs[6], db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @rich", new { rich }));
    }

    [Fact]
    public void A_club_has_a_place_for_a_listed_man_only_as_a_starter_or_the_cover_behind_one()
    {
        var shape = Formations.ByName("4-4-2");
        // an eleven and nobody behind it: a man a little below it is the cover it lacks
        List<(int Position, int Level)> eleven =
        [
            (Positions.GK, 70), (Positions.LB, 70), (Positions.CB, 70), (Positions.CB, 70), (Positions.RB, 70), (Positions.LMF, 70),
            (Positions.CMF, 70), (Positions.CMF, 70), (Positions.RMF, 70), (Positions.CF, 70), (Positions.CF, 70),
        ];
        Assert.True(CareerGame.ListedPlace(eleven, shape, Positions.CB, 65));
        // two deep at centre-back already: a fifth below them is nobody's, one better than the cover is
        var deep = eleven.Concat([(Positions.CB, 69), (Positions.CB, 69)]).ToList();
        Assert.False(CareerGame.ListedPlace(deep, shape, Positions.CB, 65));
        Assert.True(CareerGame.ListedPlace(deep, shape, Positions.CB, 70));
        // a line the shape does not play has no place for anyone, however good
        Assert.False(CareerGame.ListedPlace(eleven, shape, Positions.AMF, 80));
        // a first team as big as a squad needs takes only a man who would start
        var full = deep.Concat([(Positions.GK, 70), (Positions.LB, 70), (Positions.RB, 70), (Positions.LMF, 70), (Positions.RMF, 70),
                                (Positions.CMF, 70), (Positions.CMF, 70), (Positions.CF, 70), (Positions.CF, 70), (Positions.GK, 66), (Positions.CMF, 66)]).ToList();
        Assert.Equal(24, full.Count);
        Assert.False(CareerGame.ListedPlace(full, shape, Positions.CF, 70));
        Assert.True(CareerGame.ListedPlace(full, shape, Positions.CF, 71));
    }

    /// <summary>
    /// Lists men at the strongest club just about at the level of the middle of the league, every
    /// club with the money to buy them, and moves one of the clubs that could take them abroad.
    /// </summary>
    static (List<long> Men, long Abroad) ListedAtMidLevel(WorldDb db, List<long> clubs)
    {
        var level = (int)Math.Round(db.Connection.Query<long>(
            "SELECT level FROM player WHERE club_id = @club ORDER BY level DESC LIMIT 11", new { club = clubs[4] }).Average(x => (double)x));
        int[] positions = [Positions.GK, Positions.CB, Positions.LB, Positions.RB, Positions.CMF, Positions.DMF, Positions.LMF, Positions.RMF,
                           Positions.CF, Positions.CF, Positions.CB, Positions.CMF];
        var men = positions.Select((p, i) => Add(db, clubs[7], $"Listed {i}", 1999, level, p, "2028-06-30")).ToList();
        db.Connection.Execute("""
            INSERT INTO career_world_listed (player_id, club_id, since, reason, waiting, opening, asking, weeks)
            VALUES (@man, @club, '2027-01-03', 'surplus', 0, 1000, 1000, 0)
            """, men.Select(man => new { man, club = clubs[7] }));
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 100000000, wage_budget = 10000000, wage_bill = 0");
        // the club just below them plays in another country now
        var nation = db.Connection.ExecuteScalar<long>("INSERT INTO nation (name, confederation, game_id) SELECT 'Elsewhere', confederation, 99999 FROM nation LIMIT 1 RETURNING id");
        var league = db.Connection.ExecuteScalar<long>(
            "INSERT INTO competition (name, nation_id, source_name) VALUES ('Elsewhere League', @nation, 'Elsewhere League') RETURNING id", new { nation });
        db.Connection.Execute("UPDATE club SET competition_id = @league, nation_id = @nation WHERE id = @club", new { league, nation, club = clubs[3] });
        // and nobody is reviewed off the list before the bids
        db.SetMeta("career_listing_review", "2027-01-01");
        return (men, clubs[3]);
    }

    [Fact]
    public void A_club_full_of_foreigners_buys_none_from_abroad()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // the club abroad still fields the men it had, every one of them a foreigner there now
        var (men, abroad) = ListedAtMidLevel(db, clubs);
        foreach (var day in new[] { 4, 11, 18, 25 }) Week(game, new DateOnly(2027, 1, day));

        var moves = db.Connection.Query<(string Date, long To)>(
            "SELECT date, to_club_id FROM transfer WHERE player_id IN @men", new { men }).ToList();
        Assert.NotEmpty(moves);
        // it holds far more foreigners than it did when the career began, and its scouts do not
        // work in their country: it keeps to its way (CareerGame.ClubWays)
        Assert.DoesNotContain(moves, m => m.To == abroad);
    }

    [Fact]
    public void A_listed_man_who_has_agreed_where_he_goes_next_is_not_sold_from_under_it()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var (men, _) = ListedAtMidLevel(db, clubs);
        var agreed = men.Where((_, i) => i % 2 == 0).ToList();
        db.Connection.Execute("""
            INSERT INTO transfer_agreed (player_id, from_club_id, to_club_id, kind, agreed_on, moves_on) VALUES (@man, @from, @to, 'free', '2027-01-02', '2027-07-01')
            """, agreed.Select(man => new { man, from = clubs[7], to = clubs[2] }));
        foreach (var day in new[] { 4, 11, 18, 25 }) Week(game, new DateOnly(2027, 1, day));
        var moved = db.Connection.Query<long>("SELECT player_id FROM transfer WHERE player_id IN @men", new { men }).ToList();
        Assert.NotEmpty(moved);
        Assert.Empty(moved.Intersect(agreed));
    }

    /// <summary>The club abroad is made of its own country's men, and goes about the market the way the biggest clubs do.</summary>
    static void ShapedAbroad(WorldDb db, long abroad, long? scoutsIn)
    {
        db.Connection.Execute("""
            UPDATE player SET nation_id = (SELECT nation_id FROM club WHERE id = @club) WHERE club_id = @club
            """, new { club = abroad });
        db.Connection.Execute("UPDATE career_club SET wage_budget = 60000000 WHERE club_id = @club", new { club = abroad });
        db.Connection.Execute("UPDATE career_club_way SET purpose = 'best there is', quality = 1, share = 0 WHERE club_id = @club", new { club = abroad });
        db.Connection.Execute("DELETE FROM career_club_scouting WHERE club_id = @club", new { club = abroad });
        if (scoutsIn is { } nation)
            db.Connection.Execute("INSERT INTO career_club_scouting (club_id, nation_id, weight) VALUES (@club, @nation, 5)", new { club = abroad, nation });
    }

    [Fact]
    public void A_club_whose_scouts_work_in_a_country_comes_in_for_its_listed_men()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var (men, abroad) = ListedAtMidLevel(db, clubs);
        var home = db.Connection.ExecuteScalar<long>("SELECT co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @club", new { club = clubs[7] });
        // its scouts work in the listed men's country, and it takes the best man wherever he is:
        // a man from abroad costs it nothing over one from home (Sim/ClubWay.cs). There is no roll
        ShapedAbroad(db, abroad, home);
        foreach (var day in new[] { 4, 11, 18, 25 }) Week(game, new DateOnly(2027, 1, day));

        var to = db.Connection.Query<long>("SELECT to_club_id FROM transfer WHERE player_id IN @men", new { men }).ToList();
        Assert.Contains(abroad, to);
    }

    [Fact]
    public void A_club_abroad_does_not_hear_of_men_where_its_scouts_do_not_work()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var (men, abroad) = ListedAtMidLevel(db, clubs);
        // the same club, as keen on the best wherever he is, but with no scouts in their country
        ShapedAbroad(db, abroad, scoutsIn: null);
        foreach (var day in new[] { 4, 11, 18, 25 }) Week(game, new DateOnly(2027, 1, day));

        var to = db.Connection.Query<long>("SELECT to_club_id FROM transfer WHERE player_id IN @men", new { men }).ToList();
        Assert.DoesNotContain(abroad, to);
    }

    [Fact]
    public void A_club_s_purpose_is_read_from_its_squad()
    {
        // well under its league's better-off clubs though as well off as its middle club: its own first (Dynamo Kyiv)
        Assert.Equal(ClubWay.Purpose.OwnFirst, ClubWay.Of(share: 0.14, peersShare: 0.22, leagueShare: 0.16, youngForeigners: 0.4, stature: 0.7, leagueStature: 0.4));
        // more foreigners than its league, most of them young: buys to sell on (Shakhtar)
        Assert.Equal(ClubWay.Purpose.SellOn, ClubWay.Of(0.32, 0.22, 0.16, 0.6, 0.75, 0.4));
        // about as many as its better-off peers, not young, at a rich club: the best there is (Chelsea)
        Assert.Equal(ClubWay.Purpose.BestThereIs, ClubWay.Of(0.46, 0.48, 0.47, 0.3, 0.98, 0.9));
        // among the world's poorest: getting by, whatever its squad
        Assert.Equal(ClubWay.Purpose.GetBy, ClubWay.Of(0.0, 0.06, 0.05, 0, 0.1, 0.15));
    }

    [Fact]
    public void A_man_from_abroad_has_to_be_better_the_more_a_club_looks_to_its_own()
    {
        // its own first asks most of a foreigner, then getting by; the best there is asks nothing
        Assert.True(ClubWay.AwayCost(ClubWay.Purpose.OwnFirst, 1, 26, 0) > ClubWay.AwayCost(ClubWay.Purpose.GetBy, 1, 26, 0));
        Assert.True(ClubWay.AwayCost(ClubWay.Purpose.GetBy, 1, 26, 0) > ClubWay.AwayCost(ClubWay.Purpose.SellOn, 1, 26, 0));
        Assert.Equal(0, ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 1, 26, 0));
        // selling on asks nothing of a young man, something of an older one
        Assert.Equal(0, ClubWay.AwayCost(ClubWay.Purpose.SellOn, 1, 21, 0));
        // a poor network is trusted less, and a club that has strayed from its way asks more
        Assert.True(ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 0.2, 26, 0) > ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 0.9, 26, 0));
        Assert.True(ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 1, 26, 0.1) > ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 1, 26, 0));
    }

    [Fact]
    public void A_thin_route_costs_more_than_a_worn_one()
    {
        // one man from a country is a contact, not a network: an Argentine to a side with one asks
        // more than a Brazilian to a side with a dozen, and a famous man carries no route at all
        var one = ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 1, 26, 0, routeMen: 1);
        var dozen = ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 1, 26, 0, routeMen: 12);
        Assert.True(one > dozen + 1);
        Assert.Equal(0, ClubWay.AwayCost(ClubWay.Purpose.BestThereIs, 1, 26, 0, routeMen: 0));
    }
}
