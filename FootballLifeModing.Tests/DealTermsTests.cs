using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>What a fee comes with: parts, add-ons and a share of the next sale (docs/transfer-deals-plan.md, 1; CareerGame.DealClauses).</summary>
public class DealTermsTests
{
    static (TempDir Tmp, WorldDb Db, long Mine, long Theirs, CareerGame Game) Career(string date = "2026-07-06")
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[3], CareerGame.MinSquad + 4);
        CareerTests.Pad(db, clubs[7], CareerGame.MinSquad + 8);
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        db.Connection.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date });
        db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill + 10000000, transfer_budget = 900000000, balance = 900000000 WHERE club_id IN @k",
            new { k = new[] { clubs[3], clubs[7] } });
        return (tmp, db, clubs[3], clubs[7], game);
    }

    static (long Balance, long Budget) Books(WorldDb db, long club) =>
        db.Connection.QuerySingle<(long, long)>("SELECT balance, transfer_budget FROM career_club WHERE club_id = @club", new { club });

    static PlayerCard Weakest(CareerGame game, long club) => game.Player(game.SquadList(club).OrderBy(p => p.Level).First().Id);

    static List<(string Kind, string Status, long? Paid)> Clauses(WorldDb db) =>
        db.Connection.Query<(string, string, long?)>("SELECT kind, status, paid FROM career_deal_clause ORDER BY id").ToList();

    static void Bid(WorldDb db, long player, long buyer, long fee) => db.Connection.Execute("""
        INSERT INTO transfer_offer (id, date, player_id, buyer_club_id, fee, status, expires)
        VALUES (900, '2026-07-06', @player, @buyer, @fee, 'pending', '2026-07-20')
        """, new { player, buyer, fee });

    static readonly DealOutlook AtEase = new(Need: 0, Playing: 0.8, GoalsPerMatch: 0.3, TitleChance: 0.3, Later: 20_000_000, YearsToPeak: 4, Years: 3);

    [Fact]
    public void Terms_are_counted_from_what_is_likely_and_a_club_in_need_wants_its_money_now()
    {
        const long fee = 10_000_000;
        var add = new DealTerms(Apps: 1_000_000, AppsAt: 25);
        var sure = DealCounting.Count(fee, add, AtEase);
        Assert.InRange(sure.Apps, 1, 999_999);
        Assert.True(DealCounting.Count(fee, add, AtEase with { Playing = 0.05 }).Apps < sure.Apps);
        Assert.True(DealCounting.Count(fee, add, AtEase with { Need = 1 }).Apps < sure.Apps);
        var parts = new DealTerms(Seasons: 3);
        Assert.True(DealCounting.Count(fee, parts, AtEase).Total < fee);
        Assert.True(DealCounting.Count(fee, parts, AtEase with { Need = 1 }).Total < DealCounting.Count(fee, parts, AtEase).Total);
        // a share of a profit nobody expects is worth nothing
        Assert.Equal(0, DealCounting.Count(fee, new DealTerms(SellOn: 20), AtEase with { Later = 9_000_000 }).SellOn);
        Assert.True(DealCounting.Count(fee, new DealTerms(SellOn: 20), AtEase).SellOn > 0);
        // promises alone do not buy a man
        Assert.True(DealCounting.Count(fee, new DealTerms(Apps: 500_000_000, AppsAt: 1), AtEase).Total <= fee * 3 / 2);
        Assert.Equal(fee, DealCounting.Count(fee, DealTerms.None, AtEase).Total);
    }

    [Fact]
    public void The_parts_of_a_fee_come_to_the_whole_of_it()
    {
        foreach (var seasons in new[] { 1, 2, 3, 4 })
        {
            var t = new DealTerms(Seasons: seasons);
            Assert.Equal(10_000_001, t.Now(10_000_001) + t.Part(10_000_001) * (seasons - 1));
        }
    }

    [Fact]
    public void A_fee_over_two_seasons_leaves_in_two_parts()
    {
        var (tmp, db, mine, theirs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Weakest(game, theirs);
        var fee = p.Asking!.Value * 2;
        var t = new DealTerms(Seasons: 2);
        var (me, them) = (Books(db, mine), Books(db, theirs));
        Assert.Equal("accepted", game.Offer(p.Id, fee, p.Terms!.Wage * 2, null, t).Answer);
        Assert.Equal((me.Balance - t.Now(fee), me.Budget - t.Now(fee)), Books(db, mine));
        Assert.Equal(them.Balance + t.Now(fee), Books(db, theirs).Balance);
        var owed = game.Owed();
        Assert.Equal((t.Part(fee), "2027-07-01"), (owed.Owe, owed.NextDue));
        Assert.Equal(-t.Part(fee), owed.NextSeason);

        game.DealClauses(new DateOnly(2027, 6, 30));
        Assert.Equal(me.Balance - t.Now(fee), Books(db, mine).Balance);
        game.DealClauses(new DateOnly(2027, 7, 1));
        game.DealClauses(new DateOnly(2027, 7, 2));
        Assert.Equal((me.Balance - fee, me.Budget - fee), Books(db, mine));
        Assert.Equal(them.Balance + fee, Books(db, theirs).Balance);
        Assert.Empty(game.Owed().Rows);
    }

    [Fact]
    public void An_add_on_is_paid_once_when_he_gets_there()
    {
        var (tmp, db, mine, theirs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Weakest(game, theirs);
        var fee = p.Asking!.Value * 2;
        Assert.Equal("accepted", game.Offer(p.Id, fee, p.Terms!.Wage * 2, null, new DealTerms(Apps: 70_000, AppsAt: 10, Goals: 50_000, GoalsAt: 5)).Answer);
        var before = Books(db, mine).Balance;
        void Played(int apps) => db.Connection.Execute("""
            DELETE FROM player_season WHERE player_id = @id AND club_id = @mine;
            INSERT INTO player_season (player_id, season, club_id, apps, goals) VALUES (@id, 2026, @mine, @apps, 1)
            """, new { id = p.Id, mine, apps });
        Played(9);
        game.DealClauses(new DateOnly(2026, 11, 1));
        Assert.Equal(before, Books(db, mine).Balance);
        Assert.Equal(9, game.Owed().Rows.Single(r => r.Kind == "apps").So);
        Played(10);
        game.DealClauses(new DateOnly(2026, 11, 8));
        game.DealClauses(new DateOnly(2026, 11, 9));
        Assert.Equal(before - 70_000, Books(db, mine).Balance);
        // gone from you, the goals can no longer come
        db.Connection.Execute("UPDATE player SET club_id = @theirs WHERE id = @id", new { theirs, id = p.Id });
        game.DealClauses(new DateOnly(2026, 11, 10));
        Assert.Equal([("apps", "paid", 70_000L), ("goals", "lapsed", null)], Clauses(db));
    }

    [Fact]
    public void His_old_club_gets_its_share_of_the_profit_and_nothing_when_there_is_none()
    {
        foreach (var profit in new[] { true, false })
        {
            var (tmp, db, mine, theirs, game) = Career();
            using var _t = tmp;
            using var _d = db;
            var p = Weakest(game, theirs);
            var fee = p.Asking!.Value * 2;
            Assert.Equal("accepted", game.Offer(p.Id, fee, p.Terms!.Wage * 2, null, new DealTerms(SellOn: 20)).Answer);
            var buyer = db.Connection.ExecuteScalar<long>(
                "SELECT club_id FROM career_club WHERE club_id NOT IN (@mine, @theirs) ORDER BY club_id LIMIT 1", new { mine, theirs });
            var sale = profit ? fee * 3 : fee / 2;
            Bid(db, p.Id, buyer, sale);
            var (me, them) = (Books(db, mine).Balance, Books(db, theirs).Balance);
            game.AcceptOffer(900);
            var share = profit ? (sale - fee) / 5 : 0;
            Assert.Equal(me + sale - share, Books(db, mine).Balance);
            Assert.Equal(them + share, Books(db, theirs).Balance);
            Assert.Equal(profit ? "paid" : "lapsed", Clauses(db).Single().Status);
        }
    }

    [Fact]
    public void A_bid_can_be_answered_with_a_share_and_parts_and_the_money_comes_to_you()
    {
        var (tmp, db, mine, theirs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var p = Weakest(game, mine);
        Bid(db, p.Id, theirs, p.Value / 2);
        // the same bid with nothing better in it is not an ask
        Assert.Throws<InvalidOperationException>(() => game.CounterOffer(900, p.Value / 2));
        var before = Books(db, mine).Balance;
        var ask = p.Value * 7 / 10;
        var t = new DealTerms(Seasons: 2, SellOn: 10);
        var r = game.CounterOffer(900, ask, t);
        Assert.Equal("paid", r.Answer);
        Assert.Equal(before + t.Now(ask), Books(db, mine).Balance);
        var owed = game.Owed();
        Assert.Equal(t.Part(ask), owed.Owed);
        Assert.All(owed.Rows, x => Assert.True(x.In));
        Assert.Equal(["instalment", "sell_on"], owed.Rows.Select(x => x.Kind));
        game.DealClauses(new DateOnly(2027, 7, 1));
        Assert.Equal(before + ask, Books(db, mine).Balance);
    }

    [Fact]
    public void Terms_travel_with_an_offer_through_the_days_it_waits_and_a_window_that_is_shut()
    {
        var (tmp, db, mine, theirs, game) = Career("2026-10-05");
        using var _t = tmp;
        using var _d = db;
        var p = Weakest(game, theirs);
        var fee = p.Asking!.Value * 2;
        var t = new DealTerms(Seasons: 2, SellOn: 10);
        var before = Books(db, mine);
        var due = DateOnly.Parse(game.SendOffer(p.Id, fee, p.Terms!.Wage * 2, null, t).Due!);
        Assert.Equal(t, game.SentFor(p.Id)!.Terms);
        game.AnswersComing(due);
        game.AnswersComing(due.AddDays(1));
        // agreed: only what is paid on the day he moves is held
        Assert.Equal((before.Balance, before.Budget - t.Now(fee)), Books(db, mine));
        game.CompleteAgreed(new DateOnly(2027, 1, 1));
        Assert.Equal((before.Balance - t.Now(fee), before.Budget - t.Now(fee)), Books(db, mine));
        var rows = game.Owed().Rows;
        Assert.Equal(["instalment", "sell_on"], rows.Select(x => x.Kind));
        Assert.Equal("2027-07-01", rows[0].Due);
    }

    [Fact]
    public void A_club_selling_a_young_man_asks_for_a_share_that_would_close_the_gap()
    {
        var (tmp, db, mine, theirs, game) = Career();
        using var _t = tmp;
        using var _d = db;
        var id = Weakest(game, theirs).Id;
        db.Connection.Execute("UPDATE player SET birth_date = '2007-02-01' WHERE id = @id", new { id });
        db.Connection.Execute("INSERT OR REPLACE INTO player_growth (player_id, potential, season_start_level) VALUES (@id, 95, 70)", new { id });
        var p = game.Player(id);
        OfferResult? r = null;
        // the first fee they do not say yes to, from the top down
        for (var pc = 98; pc >= 60 && r?.Ask == null; pc -= 2)
        {
            db.Connection.Execute("DELETE FROM career_bargain WHERE player_id = @id", new { id });
            r = game.Offer(id, p.Asking!.Value * pc / 100, 1);
            Assert.NotEqual("accepted", r.Answer);
        }
        Assert.InRange(r!.Ask!.SellOn, 10, DealTerms.MostSellOn);
        Assert.Contains("% of the profit", r.Message);
    }
}
