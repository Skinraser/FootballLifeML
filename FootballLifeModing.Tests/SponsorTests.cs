using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Who pays to have their name on a club (docs/sponsorship.md). A club's commercial income used
/// to be one number worked out from what its squad was worth; it is the sum of three signed deals
/// now, and what the next one is worth depends on how big a name the club has become.
/// </summary>
public class SponsorTests
{
    /// <summary>Takes the richest proposal for every slot on the table, as a manager in a hurry would.</summary>
    static void SignEverything(CareerGame game)
    {
        foreach (var slot in game.Sponsors().Offers.GroupBy(o => o.Slot))
            game.AcceptSponsor(slot.MaxBy(o => o.Annual)!.Id);
    }

    [Fact]
    public void Every_club_in_the_world_has_somebody_paying_to_be_on_it()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);

            var deals = db.Connection.Rows<(long Club, string Slot, long Annual)>(
                "SELECT club_id, slot, annual FROM career_sponsor");
            // every club but yours has its three; yours is choosing (see below)
            Assert.Equal((clubs.Count - 1) * Sponsorship.Slots.Length, deals.Count);
            Assert.Equal(3, Sponsorship.Slots.Length);
            Assert.All(deals, d => Assert.True(d.Annual > 0, $"club {d.Club} has a {d.Slot} deal worth nothing"));

            // and the club's commercial income IS what those deals pay, not a number beside them
            foreach (var club in clubs.Where(c => c != clubs[3]))
            {
                var signed = deals.Where(d => d.Club == club).Sum(d => d.Annual);
                var income = db.Connection.ExecuteScalar<long>(
                    "SELECT commercial_income FROM career_club WHERE club_id = @club", new { club });
                Assert.Equal(signed, income);
            }
        }
    }

    [Fact]
    public void A_new_manager_chooses_the_club_s_sponsors_on_the_first_day()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            // nothing inherited: three proposals for each of the three slots, and a message saying so
            var sponsors = game.Sponsors();
            Assert.Empty(sponsors.Deals);
            Assert.Equal(Sponsorship.Slots.Length * Sponsorship.Shapes.Length, sponsors.Offers.Count);
            Assert.Contains(game.Inbox(), m => m.Subject.StartsWith("Sponsors want the", StringComparison.Ordinal));

            SignEverything(game);
            Assert.Equal(Sponsorship.Slots.Length, game.Sponsors().Deals.Count);
            Assert.True(db.Connection.ExecuteScalar<long>(
                "SELECT commercial_income FROM career_club WHERE club_id = @club", new { club = clubs[3] }) > 0);
        }
    }

    [Fact]
    public void A_bigger_name_is_offered_more_for_the_same_space()
    {
        // the appeal of a club to somebody buying advertising leans on its standing, not only on
        // what its players are worth: that is what makes going up worth money off the pitch
        var big = Sponsorship.Appeal(90, inEurope: false);
        var small = Sponsorship.Appeal(20, inEurope: false);
        Assert.True(big > small, $"{big} against {small}");
        // and Europe is seen by people who have never heard of the league
        Assert.True(Sponsorship.Appeal(60, inEurope: true) > Sponsorship.Appeal(60, inEurope: false));
        // the shirt is worth more than the sleeve
        var shirt = Sponsorship.Slots.First(s => s.Slot == "shirt");
        var sleeve = Sponsorship.Slots.First(s => s.Slot == "sleeve");
        Assert.True(Sponsorship.SlotValue(100_000_000, shirt.Share, 1.0)
                    > Sponsorship.SlotValue(100_000_000, sleeve.Share, 1.0) * 3);
    }

    [Fact]
    public void The_three_shapes_are_a_real_choice_rather_than_the_same_money_three_ways()
    {
        var slot = 10_000_000L;
        var flat = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Flat);
        var bonus = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Bonus);
        var brief = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Short);

        // the safe one pays most up front and runs longest
        Assert.True(Sponsorship.Annual(slot, flat, 1.0) > Sponsorship.Annual(slot, bonus, 1.0));
        Assert.True(flat.Years > bonus.Years && bonus.Years > brief.Years);
        // the gamble pays less up front and more than the safe one if everything is won
        var most = Sponsorship.Annual(slot, bonus, 1.0) * (1 + bonus.BonusPc / 100.0);
        Assert.True(most > Sponsorship.Annual(slot, flat, 1.0), $"winning everything paid {most}");
        // and what a season is worth to a deal that bet on it rises with what was won
        Assert.Equal(1.0, Sponsorship.Earned(1, 20, inEurope: true));
        Assert.True(Sponsorship.Earned(5, 20, inEurope: true) > Sponsorship.Earned(5, 20, inEurope: false));
        Assert.Equal(0.0, Sponsorship.Earned(19, 20, inEurope: false));
    }

    [Fact]
    public void A_deal_that_runs_out_is_put_to_you_when_the_new_season_starts()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            SignEverything(game);

            // the shirt falls in with the season: on 30 June it is torn up and nothing is offered
            // for it yet — the season being written up is not the one a sponsor is buying
            db.Connection.Execute("UPDATE career_sponsor SET until = 2026 WHERE club_id = @club AND slot = 'shirt'",
                new { club = clubs[3] });
            game.PlanFinances(new DateOnly(2027, 6, 30), 2026);
            Assert.DoesNotContain(game.Sponsors().Deals, d => d.Slot == "shirt");
            Assert.Empty(game.Sponsors().Offers);

            // the first day of the new one, three companies want it
            game.OpenSponsorTalks(new DateOnly(2027, 7, 1), 2027);
            var sponsors = game.Sponsors();
            var offers = sponsors.Offers.Where(o => o.Slot == "shirt").ToList();
            Assert.Equal(Sponsorship.Shapes.Length, offers.Count);
            // and only for slots that are empty: a deal still running is not up for grabs
            Assert.All(sponsors.Offers, o => Assert.DoesNotContain(sponsors.Deals, d => d.Slot == o.Slot));
            // three different shapes, each with its own company behind it
            Assert.Equal(offers.Count, offers.Select(o => o.Kind).Distinct().Count());
            Assert.All(offers, o => Assert.True(o.Annual > 0 && o.Pitch.Length > 20));

            // and taking one fills the slot and moves the club's money the same day
            var take = offers.MaxBy(o => o.Annual)!;
            var before = db.Connection.ExecuteScalar<long>(
                "SELECT commercial_income FROM career_club WHERE club_id = @club", new { club = clubs[3] });
            game.AcceptSponsor(take.Id);
            var after = game.Sponsors();
            Assert.Contains(after.Deals, d => d.Slot == "shirt" && d.Sponsor == take.Sponsor);
            Assert.DoesNotContain(after.Offers, o => o.Slot == "shirt");
            Assert.True(db.Connection.ExecuteScalar<long>(
                "SELECT commercial_income FROM career_club WHERE club_id = @club", new { club = clubs[3] }) > before);
        }
    }

    [Fact]
    public void An_empty_slot_draws_new_offers_every_month_until_one_is_signed()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var first = game.Sponsors().Offers;
            Assert.NotEmpty(first);
            // on the table until the 1st of next month
            Assert.All(first, o => Assert.Equal("2026-08-01", o.Closes));

            // nobody answers: the board signs nothing, the offers are replaced by new companies'
            game.RenewSponsorOffers(new DateOnly(2026, 8, 1));
            var second = game.Sponsors();
            Assert.Empty(second.Deals);
            Assert.Equal(first.Count, second.Offers.Count);
            // new companies with new numbers, not the same offers dated a month on
            Assert.NotEqual(first.Select(o => (o.Sponsor, o.Annual)).ToHashSet(),
                            second.Offers.Select(o => (o.Sponsor, o.Annual)).ToHashSet());
            Assert.All(second.Offers, o => Assert.Equal("2026-09-01", o.Closes));
            Assert.Contains(game.Inbox(), m => m.Subject.StartsWith("New offers for", StringComparison.Ordinal));

            // a slot that has been signed is left alone the month after
            game.AcceptSponsor(second.Offers.First(o => o.Slot == "shirt").Id);
            game.RenewSponsorOffers(new DateOnly(2026, 9, 1));
            var third = game.Sponsors();
            Assert.Single(third.Deals);
            Assert.DoesNotContain(third.Offers, o => o.Slot == "shirt");
            Assert.Equal(2 * Sponsorship.Shapes.Length, third.Offers.Count);
        }
    }

    [Fact]
    public void Signing_a_sponsor_raises_the_wage_budget_at_once()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var before = game.Finance(clubs[3]).WageBudget;
            var deal = game.Sponsors().Offers.First(o => o.Slot == "shirt" && o.Kind == Sponsorship.Kinds.Flat);
            game.AcceptSponsor(deal.Id);
            // the wage share of what the deal pays a year, a week of it at a time
            var flat = game.Finance(clubs[3]).WageBudget;
            Assert.Equal(before + Economy.Round(deal.Annual * ClubFinance.WageShare / 52.0), flat);


            // a deal that pays for winning things counts for its guaranteed money only: the
            // bonus is not the club's until the season has earned it
            var gamble = game.Sponsors().Offers.First(o => o.Slot == "kit" && o.Kind == Sponsorship.Kinds.Bonus);
            Assert.True(gamble.BonusPc > 0);
            game.AcceptSponsor(gamble.Id);
            var pays = game.Sponsors().Deals.Single(d => d.Slot == "kit").Payable;
            Assert.Equal(flat + Economy.Round(pays * ClubFinance.WageShare / 52.0), game.Finance(clubs[3]).WageBudget);
        }
    }

    [Fact]
    public void A_bonus_won_raises_the_wage_budget_when_it_is_paid()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var gamble = game.Sponsors().Offers.First(o => o.Slot == "shirt" && o.Kind == Sponsorship.Kinds.Bonus);
            game.AcceptSponsor(gamble.Id);
            var before = game.Finance(clubs[3]).WageBudget;
            var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[3] });
            var annual = db.Connection.ExecuteScalar<long>("SELECT annual FROM career_sponsor WHERE club_id = @club AND slot = 'shirt'",
                new { club = clubs[3] });

            // a season that won nothing pays nothing, and the budget stays where it was
            db.Connection.Execute("INSERT INTO career_league_final (season, competition_id, club_id, position) VALUES (2026, @league, @club, 20)", new { league, club = clubs[3] });
            game.PaySponsorBonuses(2026, new DateOnly(2027, 6, 30));
            Assert.Equal(before, game.Finance(clubs[3]).WageBudget);

            // the title pays all of it, and its wage share is the club's to spend at once
            db.Connection.Execute("UPDATE career_league_final SET position = 1 WHERE club_id = @club", new { club = clubs[3] });
            game.PaySponsorBonuses(2026, new DateOnly(2027, 6, 30));
            var bonus = Economy.Round(annual * gamble.BonusPc / 100.0);
            Assert.Equal(before + Economy.Round(bonus * ClubFinance.WageShare / 52.0), game.Finance(clubs[3]).WageBudget);
        }
    }

    [Fact]
    public void An_empty_slot_whose_offers_have_gone_is_offered_again_on_the_first()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            game.AcceptSponsor(game.Sponsors().Offers.First(o => o.Slot == "kit").Id);
            // the shirt's and the sleeve's offers are gone before their month is out — a Dinamo
            // Batumi career found its two slots never offered to anybody again after that
            db.Connection.Execute("DELETE FROM career_sponsor_offer");
            game.RenewSponsorOffers(new DateOnly(2026, 8, 1));
            var after = game.Sponsors().Offers;
            Assert.Equal(new[] { "shirt", "sleeve" }, after.Select(o => o.Slot).Distinct().Order());
            Assert.Equal(2 * Sponsorship.Shapes.Length, after.Count);
            // and the 1st of a month with offers still open leaves them as they are
            game.RenewSponsorOffers(new DateOnly(2026, 8, 1));
            Assert.Equal(after.Select(o => o.Id), game.Sponsors().Offers.Select(o => o.Id));
        }
    }

    [Fact]
    public void The_deals_with_a_review_are_looked_at_again_when_the_season_is_over()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            SignEverything(game);
            db.Connection.Execute("""
                UPDATE career_sponsor SET review_pc = 25, review_both = 1, review_place = 8, review_clubs = 8
                WHERE club_id = @club
                """, new { club = clubs[3] });
            var competition = db.Connection.ExecuteScalar<long>(
                "SELECT competition_id FROM club WHERE id = @club", new { club = clubs[3] });
            foreach (var (club, place) in clubs.Select((c, i) => (c, i + 1)))
                db.Connection.Execute("""
                    INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position)
                    VALUES (2026, @competition, @club, @place)
                    """, new { competition, club, place = club == clubs[3] ? 2 : place == 2 ? 4 : place });

            game.ReviewSponsorsAfterSeason(new DateOnly(2027, 7, 1));

            var told = Assert.Single(game.Inbox(), m => m.Subject == "Your sponsors have reviewed the deals after the season");
            Assert.Contains("You finished 2nd of", told.Body, StringComparison.Ordinal);
            // six places above the mark at 2.5% a place: 15% on every deal, and that is what is paid
            var sponsors = game.Sponsors();
            Assert.All(sponsors.Deals, d => Assert.Equal(Economy.Round(d.Annual * 1.15), d.Payable));
            Assert.Equal(sponsors.Total, db.Connection.ExecuteScalar<long>(
                "SELECT commercial_income FROM career_club WHERE club_id = @club", new { club = clubs[3] }));
        }
    }

    [Fact]
    public void A_division_clause_pays_the_rate_of_the_division_the_club_is_in_now()
    {
        // a deal signed in the first division pays its rate there, less a division down, more a
        // division up — and a club that goes down and comes back up is paid what it was promised
        // rather than what it was cut to, because the rate is read off where the club IS
        const long rate = 10_000_000;
        Assert.Equal(rate, Sponsorship.Payable(rate, signedTier: 1, nowTier: 1, downPc: 50, upPc: 140));
        Assert.Equal(5_000_000, Sponsorship.Payable(rate, 1, 2, 50, 140));
        Assert.Equal(2_500_000, Sponsorship.Payable(rate, 1, 3, 50, 140));
        Assert.Equal(14_000_000, Sponsorship.Payable(rate, 2, 1, 50, 140));
        // back where it started, it is back on the rate it signed
        Assert.Equal(rate, Sponsorship.Payable(rate, 1, 1, 50, 140));
        // nobody writes a clause deeper than a couple of divisions
        Assert.Equal(Sponsorship.Payable(rate, 1, 3, 50, 140), Sponsorship.Payable(rate, 1, 6, 50, 140));
        // and a deal with no clause is the same money wherever the club plays
        Assert.Equal(rate, Sponsorship.Payable(rate, 1, 4, 100, 100));
    }

    [Fact]
    public void The_safe_deal_has_no_clause_and_the_gamble_has_the_hardest_one()
    {
        var rng = new Random(1);
        var flat = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Flat);
        var bonus = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Bonus);
        Assert.Equal((100, 100), Sponsorship.Clause(rng, flat, standing: 50));
        var (down, up) = Sponsorship.Clause(rng, bonus, standing: 50);
        Assert.True(down is >= 45 and <= 60, $"a relegation clause of {down}%");
        Assert.True(up is >= 130 and <= 150, $"a promotion clause of {up}%");

        // a club that looks like going down is offered a harder cut than a strong one
        var weak = Enumerable.Range(0, 40).Select(i => Sponsorship.Clause(new Random(i), bonus, 10).Down).Average();
        var strong = Enumerable.Range(0, 40).Select(i => Sponsorship.Clause(new Random(i), bonus, 95).Down).Average();
        Assert.True(strong > weak, $"strong clubs were cut to {strong:0.0}% and weak ones to {weak:0.0}%");
    }

    [Fact]
    public void A_season_on_the_pitch_can_move_a_deal_without_anybody_changing_division()
    {
        // the point of the review: a club that goes from fifteenth to fifth has not been promoted
        // and has not won anything, but it is a bigger name in May than it was in August
        const int perPlace = 25;   // 2.5% of the rate a place
        Assert.Equal(1.0, Sponsorship.Reviewed(0, perPlace, both: true));
        Assert.Equal(1.25, Sponsorship.Reviewed(10, perPlace, both: true), 3);
        Assert.Equal(0.75, Sponsorship.Reviewed(-10, perPlace, both: true), 3);
        // a one-way review never takes money away, which is what it is for
        Assert.Equal(1.0, Sponsorship.Reviewed(-10, perPlace, both: false));
        Assert.Equal(1.25, Sponsorship.Reviewed(10, perPlace, both: false), 3);
        // and a deal with no review in it does not move at all
        Assert.Equal(1.0, Sponsorship.Reviewed(10, 0, both: true));
        // however far a club climbs, the review has a ceiling and a floor
        Assert.True(Sponsorship.Reviewed(60, perPlace, true) <= 1.8);
        Assert.True(Sponsorship.Reviewed(-60, perPlace, true) >= 0.6);
    }

    [Fact]
    public void The_three_shapes_differ_in_whether_the_deal_can_change_at_all()
    {
        var rng = new Random(5);
        var flat = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Flat);
        var bonus = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Bonus);
        var brief = Sponsorship.Shapes.First(s => s.Kind == Sponsorship.Kinds.Short);

        // the safe one cannot be changed by anything: not the division, not the table
        Assert.Equal(0, Sponsorship.Review(rng, flat, standing: 60));
        Assert.Equal((100, 100), Sponsorship.Clause(rng, flat, 60));
        // the short one can only ever go up
        Assert.True(Sponsorship.Review(rng, brief, 60) > 0);
        Assert.False(brief.ReviewBoth);
        // and the gamble moves both ways, by more
        Assert.True(bonus.ReviewBoth);
        var gamble = Enumerable.Range(0, 30).Select(i => Sponsorship.Review(new Random(i), bonus, 60)).Average();
        var shortish = Enumerable.Range(0, 30).Select(i => Sponsorship.Review(new Random(i), brief, 60)).Average();
        Assert.True(gamble > shortish, $"the gamble reviews at {gamble:0.0} against the short deal's {shortish:0.0}");
    }

    [Fact]
    public void A_club_that_climbs_the_table_is_paid_more_without_going_up_a_division()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            SignEverything(game);
            var competition = db.Connection.ExecuteScalar<long>(
                "SELECT competition_id FROM club WHERE id = @club", new { club = clubs[3] });
            // deals measured against a mid-table finish, reviewed both ways
            db.Connection.Execute("""
                UPDATE career_sponsor SET review_pc = 25, review_both = 1, review_place = 8, review_clubs = 8
                WHERE club_id = @club
                """, new { club = clubs[3] });
            // a league table that has the club finishing well above that, in the same division
            foreach (var (club, place) in clubs.Select((c, i) => (c, i + 1)))
                db.Connection.Execute("""
                    INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position)
                    VALUES (2026, @competition, @club, @place)
                    """, new { competition, club, place = club == clubs[3] ? 1 : place + 1 });

            // the career reads the finish of the season before the one it is in
            db.Connection.Execute("UPDATE career SET season = 2027");
            var sponsors = game.Sponsors();

            Assert.True(sponsors.Total > sponsors.Signed,
                $"finishing top paid {sponsors.Total} against a signed {sponsors.Signed}");
            Assert.All(sponsors.Deals, d =>
            {
                Assert.True(d.Payable > d.Annual, $"{d.Sponsor}'s {d.SlotName} did not move");
                Assert.Contains("Reviewed on the 1st of every month", d.Review, StringComparison.Ordinal);
            });

            // nothing changed division: this is the table alone
            Assert.Equal(competition,
                db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[3] }));
        }
    }

    [Fact]
    public void Going_down_cuts_what_the_club_is_paid_and_the_manager_is_told()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            SignEverything(game);
            // a deal with a relegation clause in it, signed in the top division
            db.Connection.Execute("""
                UPDATE career_sponsor SET kind = 'bonus', down_pc = 50, up_pc = 140, signed_tier = 1
                WHERE club_id = @club
                """, new { club = clubs[3] });
            var before = game.Sponsors();
            Assert.Equal(before.Signed, before.Total);
            Assert.All(before.Deals, d => Assert.Contains("a division down", d.Clause, StringComparison.Ordinal));

            // the club drops a division: the rate it is PAID falls, what it signed does not
            var second = db.Connection.ExecuteScalar<long>(
                "SELECT id FROM competition WHERE id <> (SELECT competition_id FROM club WHERE id = @club) LIMIT 1",
                new { club = clubs[3] });
            if (second == 0) return;
            db.Connection.Execute("UPDATE club SET competition_id = @second WHERE id = @club",
                new { second, club = clubs[3] });

            var after = game.Sponsors();
            Assert.Equal(before.Signed, after.Signed);
            Assert.True(after.Total < before.Total, $"paid {after.Total} where it signed {after.Signed}");
            Assert.All(after.Deals, d => Assert.True(d.Payable < d.Annual));

            // and it is not something you find out from a smaller commercial line: the clause is
            // quoted back to you, in the money it is now worth against the money it was
            game.TellAboutDivisionClauses(game.Require(), new DateOnly(2027, 6, 30), up: false);
            var told = Assert.Single(game.Inbox(), m => m.Subject.Contains("cut their rates", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("now pay", told.Body, StringComparison.Ordinal);
            Assert.Contains("against", told.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_deals_that_bet_on_the_season_are_paid_out_on_what_was_won()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            // one club of the league on a deal that bet on it, and a season it won
            var champion = clubs[0];
            db.Connection.Execute("""
                UPDATE career_sponsor SET kind = 'bonus', bonus_pc = 60 WHERE club_id = @club AND slot = 'shirt'
                """, new { club = champion });
            var competition = db.Connection.ExecuteScalar<long>(
                "SELECT competition_id FROM club WHERE id = @club", new { club = champion });
            db.Connection.Execute("""
                INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position)
                VALUES (2026, @competition, @club, 1)
                """, new { competition, club = champion });
            var before = db.Connection.ExecuteScalar<long>(
                "SELECT in_commercial FROM career_club WHERE club_id = @club", new { club = champion });

            game.PaySponsorBonuses(2026, new DateOnly(2027, 5, 20));

            var after = db.Connection.ExecuteScalar<long>(
                "SELECT in_commercial FROM career_club WHERE club_id = @club", new { club = champion });
            Assert.True(after > before, "the champions' sponsor paid nothing for the title");
            // and a club on a safe deal is paid nothing extra, whatever it did
            var safe = clubs[1];
            db.Connection.Execute("""
                INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position)
                VALUES (2026, @competition, @club, 2)
                """, new { competition, club = safe });
            db.Connection.Execute("UPDATE career_sponsor SET kind = 'flat', bonus_pc = 0 WHERE club_id = @club",
                new { club = safe });
            var had = db.Connection.ExecuteScalar<long>(
                "SELECT in_commercial FROM career_club WHERE club_id = @club", new { club = safe });
            game.PaySponsorBonuses(2026, new DateOnly(2027, 5, 21));
            Assert.Equal(had, db.Connection.ExecuteScalar<long>(
                "SELECT in_commercial FROM career_club WHERE club_id = @club", new { club = safe }));
        }
    }

    [Fact]
    public void The_deals_with_a_review_move_on_the_first_of_every_month_with_the_table()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            SignEverything(game);
            // every deal reviewed both ways, measured against bottom of an eight-club league
            db.Connection.Execute("""
                UPDATE career_sponsor SET review_pc = 25, review_both = 1, review_place = 8, review_clubs = 8
                WHERE club_id = @club
                """, new { club = clubs[3] });
            var signed = game.Sponsors();
            Assert.Equal(signed.Signed, signed.Total);

            // a couple of months of football, with the 1st of each in them
            for (var i = 0; i < 50 && string.CompareOrdinal(game.Info().Date!, "2026-11-02") < 0; i++)
                game.SimulateTo("2026-11-02");

            // the reading kept on the 1st is where the club stood then, and the deals pay from it
            var kept = db.GetMeta("sponsor_review")!.Split(':');
            Assert.Equal(clubs[3].ToString(), kept[0]);
            var place = int.Parse(kept[2]);
            var after = game.Sponsors();
            Assert.All(after.Deals, d => Assert.Equal(
                Economy.Round(Math.Max(1, d.Annual * Sponsorship.Reviewed(8 - place, 25, both: true))), d.Payable));
            // and what the club is paid this month is what the screen says
            Assert.Equal(after.Total, db.Connection.ExecuteScalar<long>(
                "SELECT commercial_income FROM career_club WHERE club_id = @club", new { club = clubs[3] }));
        }
    }
}
