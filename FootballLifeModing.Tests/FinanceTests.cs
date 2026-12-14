using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Club money (docs/economy.md). The figures themselves are a model, so what is checked here is
/// the shape of it: that a bigger club earns more, that no club starts out unable to pay the
/// wages it already owes, and that a season of football moves the money at all.
/// </summary>
public class FinanceTests
{
    [Fact]
    public void Each_season_has_its_books_with_where_the_prize_money_came_from()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);

        // the season under way, its books still open
        var open = Assert.Single(game.FinanceSeasons());
        Assert.True(open.Current);
        Assert.Null(open.League);

        // a season played and its year turned: its books are closed, with where you finished
        var r = game.Continue();
        for (var i = 0; i < 400 && r.Stopped != "season-end"; i++)
        {
            if (r.Stopped == "match" && game.NextToPlay(clubs[2]) is { } f) game.Simulate(f);
            r = game.Continue();
        }
        TheYear.Finish(game);
        game.Continue();
        var books = game.FinanceSeasons();
        Assert.True(books[0].Current);
        var played = books.Single(b => b.Year == 2026);
        Assert.False(played.Current);
        var league = Assert.IsType<LeaguePrizeView>(played.League);
        Assert.InRange(league.Position, 1, league.Of);
        // the league's money and the cups' make up the season's prize money
        Assert.Equal(played.Figures.Prize, league.Prize + played.Cups.Sum(x => x.Amount));
        Assert.Equal(played.Figures.Season, game.FinanceHistory().Single(h => h.Season == played.Figures.Season).Season);
    }

    /// <summary>
    /// Runs the career on to a day. SimulateTo stops at anything that wants an answer — a
    /// contract running out, the season ending — so it is called again until the day is reached.
    /// </summary>
    static void RunTo(CareerGame game, string date)
    {
        for (var i = 0; i < 500; i++)
        {
            var info = game.Info();
            if (string.CompareOrdinal(info.Date!, date) >= 0) return;
            if (info.SeasonOver) { game.NextSeason(); continue; }
            game.SimulateTo(date);
        }
        throw new InvalidOperationException($"the career never reached {date}");
    }

    [Fact]
    public void Income_rises_with_the_squad_and_falls_down_the_pyramid()
    {
        var top = ClubFinance.Of(1_200_000_000, 1, 400_000_000);
        var mid = ClubFinance.Of(300_000_000, 1, 400_000_000);
        var small = ClubFinance.Of(3_000_000, 1, 4_000_000);
        Assert.True(top.Total > mid.Total && mid.Total > small.Total);
        // a giant takes hundreds of millions and a champion of a small country about a million
        Assert.InRange(top.Total, 250_000_000, 900_000_000);
        Assert.InRange(small.Total, 300_000, 4_000_000);
        // the same squad one division down earns less, and broadcasting is what falls away
        var second = ClubFinance.Of(300_000_000, 2, 400_000_000);
        Assert.True(second.Total < mid.Total);
        Assert.True(second.Tv < mid.Tv / 4);
    }

    [Fact]
    public void A_league_named_in_its_file_takes_its_own_share_of_the_top_divisions_broadcasting()
    {
        var top = ClubFinance.Of(300_000_000, 1, 400_000_000);
        long Share(double of) => Economy.Round(ClubFinance.TopTv(400_000_000) * of);
        Assert.Equal(Economy.Round(ClubFinance.TopTv(400_000_000)), top.Tv);
        // nothing named: an eighth at the second level, a twenty-seventh at the third
        Assert.Equal(Share(1 / 8.0), ClubFinance.Of(300_000_000, 2, 400_000_000).Tv);
        Assert.Equal(Share(1 / 27.0), ClubFinance.Of(300_000_000, 3, 400_000_000).Tv);
        // a Championship at a sixteenth, a 2. Bundesliga at a fifth: the league's own deal, not the pyramid's
        Assert.Equal(Share(0.06), ClubFinance.Of(300_000_000, 2, 400_000_000, 0.06).Tv);
        Assert.Equal(Share(0.22), ClubFinance.Of(300_000_000, 2, 400_000_000, 0.22).Tv);
        // a top division is the deal everybody else is measured against, whatever its file says
        Assert.Equal(top.Tv, ClubFinance.Of(300_000_000, 1, 400_000_000, 0.5).Tv);
        // and the gate and the sponsors do not move with it
        Assert.Equal(top.Gate, ClubFinance.Of(300_000_000, 2, 400_000_000, 0.06).Gate);
    }

    [Fact]
    public void A_parachute_pays_its_seasons_in_order_and_then_stops()
    {
        double[] england = [0.35, 0.29];
        Assert.Equal(0.35, ClubFinance.ParachuteShare(england, 1));
        Assert.Equal(0.29, ClubFinance.ParachuteShare(england, 2));
        Assert.Equal(0, ClubFinance.ParachuteShare(england, 3));
        // not down yet, or a top division that pays none
        Assert.Equal(0, ClubFinance.ParachuteShare(england, 0));
        Assert.Equal(0, ClubFinance.ParachuteShare(null, 1));
    }

    [Fact]
    public void A_global_name_out_earns_a_mid_table_side_by_far_more_than_its_squad_does()
    {
        // Liverpool and Everton in this database: squads of about €1.1bn and €290m, the same
        // television money. The real clubs take €836m and about €220m (Deloitte, 2024/25), and
        // at the gate and from their sponsors the gap is wider still — about eight to one
        var giant = ClubFinance.Of(1_092_000_000, 1, 547_000_000);
        var middling = ClubFinance.Of(289_000_000, 1, 547_000_000);
        Assert.Equal(giant.Tv, middling.Tv);
        var trading = (giant.Gate + giant.Commercial) / (double)(middling.Gate + middling.Commercial);
        Assert.InRange(trading, 5.0, 10.0);
        Assert.InRange(giant.Total / (double)middling.Total, 2.0, 4.0);
        // and below a squad of €250m nothing has changed: the pyramid's own fit stands
        Assert.Equal(ClubFinance.TradingScale * Math.Pow(50_000_000, ClubFinance.TradingExponent),
                     ClubFinance.Trading(50_000_000), 3);
    }

    [Fact]
    public void A_wage_budget_is_what_a_club_earns_and_has_saved_and_not_what_it_already_pays()
    {
        // €52m a season of income: a club may spend 62% of it on wages, a fifty-second a week
        var plain = ClubFinance.WageBudget(income: 52_000_000, balance: 0);
        Assert.Equal(620_000, plain);
        // money in the bank lets it pay a little more, and debt makes it pay less
        Assert.True(ClubFinance.WageBudget(income: 52_000_000, balance: 100_000_000) > plain);
        Assert.True(ClubFinance.WageBudget(income: 52_000_000, balance: -20_000_000) < plain);
        // and a club deep in the red has nothing to pay new wages with at all
        Assert.Equal(0, ClubFinance.WageBudget(income: 1_000_000, balance: -10_000_000));
    }

    [Fact]
    public void A_professional_league_pays_its_reserves_a_professional_wage()
    {
        // fitted to France's minimums for a first professional contract, about €650 a week in
        // Ligue 1, €500 in Ligue 2 and €390 in National
        Assert.InRange(Pay.LeagueBase(46_000), 640, 660);
        Assert.InRange(Pay.LeagueBase(7_400), 450, 520);
        Assert.InRange(Pay.LeagueBase(1_800), 340, 400);
        // where a first-eleven man earns €300 a week football is part-time, and so is the floor
        Assert.Equal(60, Pay.LeagueBase(300), 3);
        // a club paying its eleven more than its league pays its reserves more too
        Assert.True(Pay.ClubBase(650, 100_000, 46_000) > Pay.ClubBase(650, 20_000, 46_000));
        // but a club up from the part-time game pays at least 70% of its new league's base
        Assert.Equal(455, Pay.ClubBase(650, 300, 46_000), 3);
        // a man of no value is paid 70% of the floor, one at his league's typical value all of it
        Assert.Equal(0.7, Pay.Spread(1, 500_000), 3);
        Assert.Equal(1.0, Pay.Spread(2_000_000, 500_000), 3);
        // and that is what a reserve worth next to nothing is paid, where the going rate would be a few euros
        var pay = new Pay(0.8, 600, 500_000);
        Assert.Equal(420, Contracts.Wage(2_000, SquadStatus.Backup, pay));
        // while a regular well above the floor is paid the going rate, as before
        Assert.Equal(Contracts.Wage(5_000_000, SquadStatus.Regular, 0.8), Contracts.Wage(5_000_000, SquadStatus.Regular, pay));
    }

    [Fact]
    public void A_club_in_debt_pays_it_off_before_it_buys()
    {
        // Dynamo Kyiv, €22m overdrawn, were once handed €6.7m to spend by the squad-value floor
        var clear = ClubFinance.TransferBudget(squadValue: 130_000_000, income: 44_000_000, balance: 0);
        var owing = ClubFinance.TransferBudget(squadValue: 130_000_000, income: 44_000_000, balance: -3_000_000);
        Assert.Equal(Math.Max(0, clear - 3_000_000), owing);
        Assert.Equal(0, ClubFinance.TransferBudget(squadValue: 130_000_000, income: 44_000_000, balance: -22_000_000));
        // money in the bank still adds to it
        Assert.True(ClubFinance.TransferBudget(130_000_000, 44_000_000, 20_000_000) > clear);
    }

    [Fact]
    public void Prize_money_rewards_where_a_club_finished()
    {
        var champions = ClubFinance.LeaguePrize(100_000_000, position: 1, clubs: 20);
        var bottom = ClubFinance.LeaguePrize(100_000_000, position: 20, clubs: 20);
        Assert.True(champions > bottom * 3);
        Assert.True(ClubFinance.LeaguePrize(100_000, 1, 20) < champions / 100);
    }

    [Fact]
    public void What_a_club_carries_beyond_its_wages_grows_with_what_it_earns()
    {
        // The costs that are not wages used to be a flat share of the wage bill, which got both
        // ends wrong at once: a Premier League club's whole outgoings came to barely half what it
        // earned while a third-division club's came to a quarter more than it earned. They are
        // read off income now, because that is how a stadium, an academy and five years of
        // amortised transfer fees really behave (docs/economy.md).
        var giant = ClubFinance.OperatingShare(300_000_000);
        var middling = ClubFinance.OperatingShare(90_000_000);
        var small = ClubFinance.OperatingShare(2_000_000);
        Assert.True(giant > middling && middling > small, $"{giant} / {middling} / {small}");
        Assert.InRange(giant, 0.15, 0.25);
        Assert.InRange(small, 0.05, 0.08);
        // and the whole of it stays a minority of what a club earns: wages are the big cost
        Assert.True(giant < 0.5);
        // and a club with nothing coming in still carries something
        Assert.True(ClubFinance.OperatingShare(0) >= 0.05);
        Assert.True(ClubFinance.Operating(200_000_000) > ClubFinance.Operating(20_000_000) * 5);
    }

    [Fact]
    public void A_european_night_pays_what_the_competition_pays_not_what_the_club_earns()
    {
        // the fee is a share of what the competition's own entrants earn between them, so the
        // same night is worth the same to both clubs in it — which is why a European run is a
        // fortune to a small club and a useful season to a big one
        var rich = ClubFinance.ContinentalFee(400_000_000);
        var modest = ClubFinance.ContinentalFee(40_000_000);
        Assert.True(rich > modest * 5);
        // a deep run in a big competition is worth real money without being worth a TV deal:
        // seventeen nights of it against a two-hundred-million turnover
        Assert.InRange(rich * 17 / 200_000_000.0, 0.4, 1.2);
    }

    [Fact]
    public void Every_club_starts_with_money_it_earns_and_wages_it_can_pay()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var rows = db.Connection.Rows<(long Club, long Balance, long Wage, long Bill, long Tv, long Commercial, long Gate, long Stadium)>("""
                SELECT club_id, balance, wage_budget, wage_bill, tv_income, commercial_income, gate_match, stadium FROM career_club
                """);
            Assert.Equal(clubs.Count, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.True(r.Bill > 0, "a club with a squad pays wages");
                Assert.True(r.Wage >= r.Bill, "no club starts unable to pay the wages it already owes");
                // yours is choosing its sponsors on day one (docs/sponsorship.md); everybody else has them
                Assert.True((r.Club == clubs[3] || r.Commercial > 0) && r.Gate > 0, "a club earns at the gate and from its sponsors");
                Assert.True(r.Stadium >= 500);
            });
            // the stronger club of the league is the richer one
            var strongest = rows.OrderByDescending(r => r.Commercial).First();
            Assert.Equal(clubs[7], strongest.Club);
        }
    }

    [Fact]
    public void A_season_pays_wages_and_brings_money_in()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            // an empty slot pays nothing, and nobody signs it for you (docs/sponsorship.md)
            foreach (var slot in game.Sponsors().Offers.GroupBy(o => o.Slot))
                game.AcceptSponsor(slot.MaxBy(o => o.Annual)!.Id);
            RunTo(game, "2027-06-29");
            var f = game.Finance(clubs[3]);
            Assert.True(f.Season.Wages > 0, "wages are paid every Monday");
            Assert.True(f.Season.Running > 0, "the club costs something to run");
            Assert.True(f.Season.Gate > 0, "home matches are played and taken at the gate");
            Assert.True(f.Season.Tv > 0 && f.Season.Commercial > 0, "broadcasting and commercial money comes in monthly");
            Assert.True(f.Season.Prize > 0, "the league pays out when it settles");
            // and what it says it earns is of the same order as what it actually took
            var taken = f.Season.Gate + f.Season.Tv + f.Season.Commercial;
            Assert.InRange(taken, f.Income.Total * 0.5, f.Income.Total * 1.5);
        }
    }

    [Fact]
    public void Next_season_budgets_come_from_what_the_club_earned()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            RunTo(game, "2027-07-02");
            // the season just gone is kept, and the counters start again
            var kept = db.Connection.Rows<(long Club, long Gate, long Wages)>(
                "SELECT club_id, gate, wages FROM career_club_finance WHERE season = 2026");
            Assert.NotEmpty(kept);
            Assert.All(kept, k => Assert.True(k.Wages > 0));
            var f = game.Finance(clubs[3]);
            Assert.True(f.Season.Wages < kept.First(k => k.Club == clubs[3]).Wages,
                "the new season's ledger starts again from nothing");
            Assert.True(f.WageBudget >= f.WageBill);
            // and the club carries the costs that are not wages, charged every week beside them
            Assert.All(db.Connection.Rows<long>("SELECT operating_cost FROM career_club"),
                cost => Assert.True(cost > 0, "a club with income carries no costs beyond its wages"));
        }
    }

    [Fact]
    public void A_club_spending_its_whole_wage_budget_still_covers_every_cost()
    {
        // from a club of two million a season to one of three hundred million, with and without savings
        foreach (var income in new long[] { 2_000_000, 20_000_000, 75_000_000, 100_000_000, 300_000_000 })
        foreach (var balance in new long[] { 0, income / 2 })
        {
            var wages = ClubFinance.WageBudget(income, balance) * 52;
            var costs = wages + ClubFinance.Running(wages) + ClubFinance.Operating(income);
            // what it pays out is what it earns, and no more of its savings than it was allowed
            Assert.True(costs <= income + balance * ClubFinance.SavingsToWages + 52 * 2,
                $"€{income:N0} a season: €{costs:N0} out");
        }
        // a small club is still held to its share of income, not to what it could just carry
        Assert.Equal(Economy.Round(20_000_000 * ClubFinance.WageShare / 52.0), ClubFinance.WageBudget(20_000_000, 0));
        // and a big one gets less than that share, because its other costs are bigger
        Assert.True(ClubFinance.WageBudget(300_000_000, 0) < Economy.Round(300_000_000 * ClubFinance.WageShare / 52.0));
    }

    [Fact]
    public void A_club_that_changed_division_is_budgeted_on_its_new_league_not_last_seasons_takings()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            RunTo(game, "2027-06-20");
            // two clubs took a top flight's television money last season; one of them has just
            // gone down to this league, the other was here all along
            var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM career");
            var (down, stayed) = (clubs[5], clubs[6]);
            db.Connection.Execute("UPDATE career_club SET in_tv = in_tv + 150000000 WHERE club_id IN @both",
                new { both = new[] { down, stayed } });
            db.Connection.Execute("""
                INSERT INTO career_division_move (season, club_id, from_id, to_id, up, why, applied_on)
                VALUES (2026, @down, @league, @league, 0, 'relegated', '2027-06-01')
                """, new { down, league });
            RunTo(game, "2027-07-02");

            var books = db.Connection.Rows<(long Club, long Operating, long WageBudget)>(
                "SELECT club_id, operating_cost, wage_budget FROM career_club WHERE club_id IN @both",
                new { both = new[] { down, stayed } }).ToDictionary(b => b.Club);
            // the relegated club pays the running of a club of its new league, not of its old one
            Assert.True(books[down].Operating * 3 < books[stayed].Operating,
                $"relegated €{books[down].Operating:N0} a week against €{books[stayed].Operating:N0}");
            Assert.True(books[down].WageBudget * 2 < books[stayed].WageBudget);
        }
    }

    [Fact]
    public void Next_seasons_wage_budget_counts_the_sponsors_already_signed_for_it()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            // a season with the shirt empty, and a deal signed in its last weeks
            RunTo(game, "2027-06-20");
            var deal = game.Sponsors().Offers.First(o => o.Slot == "shirt" && o.Kind == Sponsorship.Kinds.Flat);
            game.AcceptSponsor(deal.Id);
            RunTo(game, "2027-07-02");

            var kept = db.Connection.Rows<(long Gate, long Tv, long Commercial, long Prize, long Balance)>(
                "SELECT gate, tv, commercial, prize, balance FROM career_club_finance WHERE season = 2026 AND club_id = @club",
                new { club = clubs[3] }).Single();
            Assert.True(kept.Commercial < deal.Annual / 4, "the club was paid its sponsor for a season it had none");
            var football = kept.Gate + kept.Tv + kept.Prize;
            var budget = game.Finance(clubs[3]).WageBudget;
            // what next season pays is the deal, not the nothing the last one did
            Assert.InRange(budget, ClubFinance.WageBudget(football + deal.Annual, kept.Balance) * 0.97,
                                   ClubFinance.WageBudget(football + deal.Annual, kept.Balance) * 1.03);
            Assert.True(budget > ClubFinance.WageBudget(football + kept.Commercial, kept.Balance));
        }
    }

    [Fact]
    public void Owners_bankroll_the_top_division_of_a_rich_league_and_nobody_else()
    {
        Assert.True(ClubFinance.Backing("KSA", true) > ClubFinance.Backing("USA", true));
        Assert.True(ClubFinance.Backing("USA", true) > 0);
        Assert.Equal(0, ClubFinance.Backing("KSA", false));
        Assert.Equal(0, ClubFinance.Backing("ENG", true));
        Assert.Equal(0, ClubFinance.Backing(null, true));
    }

    [Fact]
    public void A_bigger_club_takes_more_of_its_leagues_television_money_and_the_pool_stays_the_same()
    {
        double[] squads = [1.2e9, 6e8, 3e8, 1.5e8, 8e7];
        var meanRoot = squads.Average(Math.Sqrt);
        var shares = squads.Select(v => ClubFinance.TvShare(v, meanRoot)).ToList();
        // the biggest takes the most, the smallest the least, and none of them nothing
        Assert.Equal(shares.OrderByDescending(x => x), shares);
        Assert.True(shares[^1] > ClubFinance.TvEqual);
        Assert.InRange(shares[0] / shares[^1], 1.5, 3.0);
        // and between them they share exactly the pool an equal split would have
        Assert.Equal(1.0, shares.Average(), 6);
    }

    [Fact]
    public void A_cup_pays_more_the_further_a_club_goes_and_the_final_most()
    {
        // six rounds, the best clubs coming in at the third: their winner earns the whole prize
        const long total = 4_800_000;
        var rounds = Enumerable.Range(0, 6).Select(r => ClubFinance.CupRoundPrize(total, r, 6, from: 2)).ToList();
        Assert.Equal(rounds.OrderBy(x => x), rounds);
        // each round pays half the one after
        Assert.InRange(rounds[^2] * 2 - rounds[^1], -20_000, 20_000);
        // and from where the best clubs come in, the rounds add up to the prize; the final about half of it
        Assert.InRange(rounds.Skip(2).Sum(), total * 0.98, total * 1.02);
        Assert.InRange(rounds[^1], total * 0.5, total * 0.56);
        // a cup that pays nothing pays nothing
        Assert.Equal(0, ClubFinance.CupRoundPrize(0, 5, 6, 0));
    }
}
