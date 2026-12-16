using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The club and its money (docs/club-and-money-plan.md): facilities that do nothing for a club that
/// does nothing with them, sponsors' exit fees, takeovers read from the facts, the club's dates on the
/// calendar, any club's past, and the month's crowd report.
/// </summary>
public class ClubAndMoneyTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        return (tmp, db, game, clubs[2], clubs);
    }

    // ---- facilities ----

    [Fact]
    public void A_facility_where_a_club_of_its_size_keeps_one_changes_nothing()
    {
        Assert.Equal(0, Facilities.Lift(55, 55));
        Assert.Equal(1.0, Facilities.Growth(0));
        Assert.Equal(1.0, Facilities.InjuryChance(0));
        Assert.Equal(1.0, Facilities.Recovery(0));
        Assert.Equal(40, Facilities.Treated(40, 0));
    }

    [Fact]
    public void Investment_helps_more_than_neglect_hurts_and_none_of_it_beats_a_coach()
    {
        Assert.Equal(1, Facilities.Lift(90, 55));
        Assert.Equal(-1, Facilities.Lift(20, 55));
        Assert.Equal(1.04, Facilities.Growth(1), 3);
        Assert.Equal(0.97, Facilities.Growth(-1), 3);
        Assert.Equal(0.85, Facilities.InjuryChance(1), 3);
        Assert.Equal(1.10, Facilities.InjuryChance(-1), 3);
        Assert.Equal(90, Facilities.Treated(100, 1));
        Assert.Equal(107, Facilities.Treated(100, -1));
    }

    [Fact]
    public void New_seats_fill_only_where_the_old_ground_was_full()
    {
        // an ordinary day at a ground that never fills: the new stand stays empty
        Assert.Equal(15_000, Facilities.CrowdWithStands(20_000, 25_000, 0.75, 1));
        // a ground that would have drawn more than it held: the new seats take them
        Assert.Equal(24_000, Facilities.CrowdWithStands(20_000, 25_000, 1.2, 1));
        Assert.Equal(25_000, Facilities.CrowdWithStands(20_000, 25_000, 1.6, 1));
        // eight seasons of a full seat, to round money
        Assert.InRange(Facilities.StandCost(100, 30), 100 * 30 * 19 * 8 * 0.98, 100 * 30 * 19 * 8 * 1.02);
    }

    [Fact]
    public void Your_facilities_start_where_your_standing_puts_them_and_take_a_spend()
    {
        var (tmp, db, game, _, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var view = game.FacilitiesOf();
        Assert.Equal(2, view.Facilities.Count);
        Assert.All(view.Facilities, f => Assert.Equal(f.Standing, f.Rating));
        Assert.All(view.Facilities, f => Assert.Contains("as at any club your size", f.What));
        var after = game.SetFacilitySpend(Facilities.Medical, 250_000);
        Assert.Equal(250_000, after.Facilities.Single(f => f.Kind == Facilities.Medical).Spend);
        Assert.Equal(0, game.FacilityLift(game.Current!.ClubId, Facilities.Medical));
    }

    [Fact]
    public void The_board_will_not_build_on_a_ground_nobody_has_tested()
    {
        var (tmp, db, game, _, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var stand = game.FacilitiesOf().Stands.First();
        var answer = game.AskToExpand(stand.Size);
        Assert.False(answer.Yes);
        Assert.Contains("season of crowds", answer.Said);
        // and it is not asked again the next day
        Assert.Contains("not long ago", game.AskToExpand(stand.Size).Said);
    }

    // ---- sponsors' exit fees ----

    [Fact]
    public void Leaving_a_safe_deal_costs_most_and_a_one_year_deal_nothing()
    {
        Assert.Equal(40, Sponsorship.ExitPc(Sponsorship.Kinds.Flat, 50, null));
        Assert.Equal(25, Sponsorship.ExitPc(Sponsorship.Kinds.Bonus, 50, null));
        Assert.Equal(0, Sponsorship.ExitPc(Sponsorship.Kinds.Short, 50, 30));
        // a sponsor that has watched the club grow wants more to let go, ten points at most
        Assert.Equal(46, Sponsorship.ExitPc(Sponsorship.Kinds.Flat, 56, 50));
        Assert.Equal(50, Sponsorship.ExitPc(Sponsorship.Kinds.Flat, 80, 50));
        Assert.Equal(40, Sponsorship.ExitPc(Sponsorship.Kinds.Flat, 40, 50));
        Assert.Equal(800_000, Sponsorship.ExitFee(1_000_000, 2, 40));
    }

    [Fact]
    public void A_sponsor_walks_only_when_the_deal_is_far_beyond_what_the_club_is_worth_now()
    {
        // an ordinary bad season: the slot is worth a little less than the deal pays
        var fee = Sponsorship.ExitFee(1_000_000, 3, 40);
        Assert.False(Sponsorship.Walks(1_000_000, 800_000, 3, fee));
        // two divisions down: the slot is worth a third of what the deal pays
        Assert.True(Sponsorship.Walks(1_000_000, 300_000, 3, fee));
        // and nothing left to run is nothing to walk from
        Assert.False(Sponsorship.Walks(1_000_000, 1, 0, 0));
    }

    [Fact]
    public void A_deal_of_yours_can_be_bought_out_and_the_slot_empties()
    {
        var (tmp, db, game, club, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var offer = game.Sponsors().Offers.First(o => o.Kind == Sponsorship.Kinds.Flat);
        game.AcceptSponsor(offer.Id);
        var quote = game.SponsorExit(offer.Slot);
        Assert.True(quote.Fee > 0);
        Assert.True(quote.ExitPc >= 40);
        var before = db.Connection.ExecuteScalar<long>("SELECT balance FROM career_club WHERE club_id = @club", new { club });
        game.BuyOutSponsor(offer.Slot);
        Assert.Equal(before - quote.Fee, db.Connection.ExecuteScalar<long>("SELECT balance FROM career_club WHERE club_id = @club", new { club }));
        Assert.DoesNotContain(game.Sponsors().Deals, d => d.Slot == offer.Slot);
    }

    // ---- takeovers ----

    [Fact]
    public void A_healthy_club_is_not_for_sale_and_a_sinking_one_in_a_rich_league_is()
    {
        Assert.Equal(0, Takeover.WantsOut(false, 0, false));
        Assert.True(Takeover.WantsOut(true, 0.8, true) > 0.9);
        var appeal = Takeover.Appeal(1, bigCity: true, underAchieved: 0.3, debtOfIncome: 0.2);
        Assert.True(Takeover.WantsOut(true, 0.6, false) * appeal >= Takeover.Threshold);
        Assert.Equal(Takeover.Investor, Takeover.OwnerKind(0.9, 0.6, 0.2, 0.3));
        Assert.Equal(Takeover.Consortium, Takeover.OwnerKind(0.2, 0.3, 1.2, 0.8));
        Assert.Equal(Takeover.Stripper, Takeover.OwnerKind(0.2, 0.3, 1.2, 0.2));
    }

    [Fact]
    public void A_club_losing_money_two_seasons_running_and_deep_in_debt_is_sold_and_its_debt_moves()
    {
        var (tmp, db, game, mine, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var club = clubs.First(c => c != mine);
        // every club of the league earned something last season; this one lost money two running and owes a season and more
        foreach (var c in clubs)
            db.Connection.Execute("""
                INSERT OR REPLACE INTO career_club_finance (club_id, season, gate, tv, commercial, prize, transfers_in, wages, running, transfers_out, balance)
                VALUES (@c, @s, 1000000, 9000000, 2000000, 0, 0, @wages, 1000000, 0, 0)
                """, new[] { 2025, 2026 }.Select(s => new { c, s, wages = c == club ? 20_000_000 : 8_000_000 }));
        db.Connection.Execute("UPDATE career_club SET balance = -18000000 WHERE club_id = @club", new { club });
        game.Takeovers(new DateOnly(2027, 6, 30), 2026);
        var owner = db.Connection.Rows<(string Kind, long LoanLeft)>("SELECT kind, loan_left FROM career_owner WHERE club_id = @club", new { club }).Single();
        var balance = db.Connection.ExecuteScalar<long>("SELECT balance FROM career_club WHERE club_id = @club", new { club });
        Assert.Contains(owner.Kind, new[] { Takeover.Investor, Takeover.Consortium, Takeover.Stripper });
        Assert.True(balance > -18_000_000);
        if (owner.Kind == Takeover.Stripper) Assert.Equal(18_000_000, owner.LoanLeft);
        Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_takeover WHERE club_id = @club", new { club }));
        // and the club's page says who owns it
        Assert.NotNull(game.ClubPast(club).Owner);
    }

    // ---- the calendar, any club's past, the month's crowd ----

    [Fact]
    public void The_club_dates_include_the_academy_intake_and_the_sponsors_closing()
    {
        var (tmp, db, game, _, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var dates = game.ClubDates();
        Assert.Contains(dates, d => d.Kind == "academy" && d.Date.EndsWith("-06-30"));
        Assert.Contains(dates, d => d.Kind == "sponsor");
        Assert.Equal(dates.OrderBy(d => d.Date, StringComparer.Ordinal).Select(d => d.Date), dates.Select(d => d.Date));
    }

    [Fact]
    public void Any_clubs_past_and_transfers_read_without_a_season_played()
    {
        var (tmp, db, game, _, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var past = game.ClubPast(clubs[0]);
        Assert.Equal(clubs[0], past.ClubId);
        var moves = game.ClubTransfers(clubs[0]);
        Assert.Equal(moves.Windows.Sum(w => w.Spent), moves.Spent);
    }

    [Fact]
    public void A_month_with_nothing_at_home_and_a_still_crowd_sends_no_report()
    {
        var (tmp, db, game, _, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var before = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message");
        game.CrowdReport(game.Current!.Date.AddMonths(1));
        Assert.Equal(before, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM message"));
    }
}
