using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using Xunit.Abstractions;

namespace FootballLifeModing.Tests;

/// <summary>
/// The supporters beyond the turnstiles (docs/fans.md): the home edge their noise gives the side,
/// what a sponsor and a club hiring make of them, the players they love, and the ones they turn on.
/// </summary>
public class FanReachTests(ITestOutputHelper output)
{
    // ---- the noise they make ----

    [Fact]
    public void A_settled_ground_of_the_ordinary_size_changes_nothing()
    {
        // every match calibrated against real results has to stay calibrated until something moves
        Assert.Equal(1.0, Fans.HomeCrowd(Fans.Ordinary, Fans.Settled), 9);
    }

    [Fact]
    public void Fewer_and_angrier_people_give_less_and_a_full_happy_ground_a_little_more()
    {
        var empty = Fans.HomeCrowd(0, Fans.Settled);
        var angry = Fans.HomeCrowd(0.3, 10);
        var settled = Fans.HomeCrowd(Fans.Ordinary, Fans.Settled);
        var full = Fans.HomeCrowd(1.0, 95);
        Assert.Equal(Fans.EmptyGround, empty, 9);
        Assert.True(angry < settled && angry >= Fans.EmptyGround, $"a thin, angry crowd ({angry:F2}) should give less than a settled one");
        Assert.True(full > settled && full <= Fans.LoudestGround, $"a full, happy ground ({full:F2}) should give a little more, never past the cap");
    }

    /// <summary>
    /// The calibration: across 4,844 empty-stadium matches in eleven countries the home edge fell
    /// from 0.39 points a match to 0.22 (Leeds/Northumbria, Psychology of Sport and Exercise), a
    /// little over half of it surviving. The engine's own edge at an empty ground should keep about
    /// that much — between two fifths and three quarters of it, given the noise of a few thousand matches.
    /// </summary>
    [Fact]
    public void An_empty_ground_keeps_about_as_much_home_edge_as_the_empty_stadium_seasons_did()
    {
        const int matches = 12000;
        double Edge(double crowd)
        {
            double home = 0, away = 0;
            var h = MatchCalibrationTests.Side(70, TeamPlan.Default, 1000);
            var a = MatchCalibrationTests.Side(70, TeamPlan.Default, 2000);
            for (var i = 0; i < matches; i++)
            {
                var r = MatchSim.Play(h, a, new Random(i * 7919 + 13), crowd: crowd);
                home += r.HomeGoals > r.AwayGoals ? 3 : r.HomeGoals == r.AwayGoals ? 1 : 0;
                away += r.AwayGoals > r.HomeGoals ? 3 : r.HomeGoals == r.AwayGoals ? 1 : 0;
            }
            return (home - away) / matches;
        }
        var full = Edge(1);
        var empty = Edge(Fans.EmptyGround);
        output.WriteLine($"home edge: {full:F3} points a match with the crowd, {empty:F3} without ({empty / full:P0} kept)");
        Assert.True(full > 0, "a home side should take more points than its visitors");
        Assert.InRange(empty / full, 0.38, 0.75);
    }

    [Fact]
    public void The_reception_lifts_or_quietens_and_is_nothing_at_the_settled_point()
    {
        Assert.Equal(0, Fans.Reception(Fans.Settled), 9);
        Assert.True(Fans.Reception(90) > 0);
        Assert.True(Fans.Reception(15) < 0);
        // and small next to a win, which is worth 2.2 to a man who played (Morale.AfterMatch)
        Assert.InRange(Math.Abs(Fans.Reception(Fans.Most)), 0, 1);
        Assert.InRange(Math.Abs(Fans.Reception(Fans.Least)), 0, 1);
    }

    // ---- sponsors and the market ----

    [Fact]
    public void A_sponsor_pays_the_same_at_the_settled_point_less_for_a_turned_ground_and_more_for_a_happy_one()
    {
        Assert.Equal(1.0, Fans.Commercial(Fans.Settled), 9);
        Assert.Equal(0.85, Fans.Commercial(Fans.Least), 9);
        Assert.Equal(1.10, Fans.Commercial(Fans.Most), 9);
        Assert.True(Fans.Commercial(30) < Fans.Commercial(50));
    }

    [Fact]
    public void Only_the_ends_of_the_scale_are_heard_by_a_club_hiring()
    {
        Assert.Equal(0, Fans.Heard(Fans.Settled, "Chornomorets", left: false).Points);
        Assert.Null(Fans.Heard(50, "Chornomorets", left: false).Read);
        Assert.True(Fans.Heard(75, "Chornomorets", left: false).Points > 0);
        Assert.True(Fans.Heard(90, "Chornomorets", left: true).Points > Fans.Heard(75, "Chornomorets", left: true).Points);
        Assert.True(Fans.Heard(25, "Chornomorets", left: false).Points < 0);
        Assert.True(Fans.Heard(10, "Chornomorets", left: false).Points < Fans.Heard(25, "Chornomorets", left: false).Points);
        Assert.Contains("left", Fans.Heard(80, "Chornomorets", left: true).Read);
    }

    // ---- favourites ----

    [Fact]
    public void A_favourite_is_made_by_years_by_being_one_of_their_own_and_by_being_the_one_they_come_to_watch()
    {
        // a new signing who is the best in the squad but has done nothing yet is not one
        Assert.True(Fans.Love(0, false, rank: 1, involved: 4) < Fans.Favourite);
        // the long-serving academy boy is, whether or not he is the best
        Assert.True(Fans.Love(4, true, rank: 9, involved: 0) >= Fans.Favourite);
        // and so is the star who has scored for two seasons
        Assert.True(Fans.Love(2, false, rank: 1, involved: 18) >= Fans.Favourite);
        Assert.InRange(Fans.Love(30, true, 1, 300), 0, 100);
        // at a career's start nobody has seasons to count: the best player in the squad is still theirs
        Assert.True(Fans.Love(1, false, rank: 1, involved: 0) >= Fans.Favourite);
    }

    [Fact]
    public void Selling_a_favourite_costs_more_than_letting_him_go_and_less_when_there_is_a_reason()
    {
        const double love = 80;
        double Cost(bool asked = false, int age = 26, long fee = 10_000_000, long value = 10_000_000, bool free = false) =>
            Fans.Settled - Fans.AfterDeparture(Fans.Settled, love, asked, age, fee, value, free);

        var sold = Cost();
        Assert.True(sold > 5, $"selling a favourite should cost real goodwill ({sold:F1})");
        Assert.True(Cost(asked: true) < sold, "he asked to go");
        Assert.True(Cost(age: 32) < sold, "he is past his best years");
        Assert.True(Cost(fee: 30_000_000) < sold, "a fee they would have taken themselves");
        Assert.True(Cost(free: true, fee: 0) < sold, "a contract running out is nobody's decision");
        Assert.True(Cost(free: true, fee: 0) > 0, "but it is not nothing");
        // and somebody who was not a favourite costs nothing at all
        Assert.Equal(Fans.Settled, Fans.AfterDeparture(Fans.Settled, Fans.Favourite - 1, false, 26, 0, 1, false));
        Assert.Null(Fans.DepartureRead(Fans.Favourite - 1, false));
        Assert.NotNull(Fans.DepartureRead(love, false));
    }

    [Fact]
    public void A_favourite_sold_to_the_derby_rival_costs_more_and_no_fee_makes_up_for_it()
    {
        const double love = 80;
        double Cost(bool rival, long fee = 10_000_000, bool asked = false) =>
            Fans.Settled - Fans.AfterDeparture(Fans.Settled, love, asked, 26, fee, 10_000_000, false, toRival: rival);

        Assert.True(Cost(rival: true) > Cost(rival: false) * 1.5, "the rival is the one club they will not forgive");
        // a big fee softens a sale anywhere else, and not to the rival
        Assert.True(Cost(rival: false, fee: 30_000_000) < Cost(rival: false));
        Assert.Equal(Cost(rival: true), Cost(rival: true, fee: 30_000_000), 6);
        // he asked to go still counts for something, even there
        Assert.True(Cost(rival: true, asked: true) < Cost(rival: true));
        // nobody's favourite costs nothing wherever he goes
        Assert.Equal(Fans.Settled, Fans.AfterDeparture(Fans.Settled, Fans.Favourite - 1, false, 26, 0, 1, false, toRival: true));
        Assert.Contains("Dynamo", Fans.DepartureRead(love, false, "Dynamo"));
    }

    // ---- a man coming in ----

    static Fans.Signing Nothing => new(false, false, false, false, false, false, false, false, false);

    [Fact]
    public void Most_signings_do_nothing_to_the_crowd()
    {
        var (after, read) = Fans.OnSigning(Fans.Settled, Nothing);
        Assert.Equal(Fans.Settled, after);
        Assert.Null(read);
        // a man below the squad is only noticed by a crowd that has stopped being patient
        Assert.Null(Fans.OnSigning(Fans.Settled, Nothing with { BelowSquad = true }).Read);
        Assert.True(Fans.OnSigning(Fans.Restless, Nothing with { BelowSquad = true }).After < Fans.Restless);
    }

    [Fact]
    public void A_star_a_record_or_one_of_theirs_coming_back_lifts_them_and_money_thrown_away_does_not()
    {
        double Move(Fans.Signing s) => Fans.OnSigning(Fans.Settled, s).After - Fans.Settled;
        var win = Fans.After(Fans.Settled, 3, 50, 50, derby: false) - Fans.Settled;

        Assert.True(Move(Nothing with { BestInSquad = true }) > 0);
        Assert.True(Move(Nothing with { Returning = true }) > Move(Nothing with { Homecoming = true }));
        Assert.True(Move(Nothing with { FromRival = true, Good = true }) > 0, "taking a good man from the rival is a coup");
        Assert.True(Move(Nothing with { FromRival = true, Good = false }) < 0, "a poor one from them is an insult");
        Assert.True(Move(Nothing with { OldOnBigWage = true }) < 0);
        Assert.True(Move(Nothing with { Overpaid = true }) < 0);
        // never more than about a win either way, however much they see at once
        var all = new Fans.Signing(true, true, true, false, true, true, false, false, false);
        Assert.InRange(Move(all), 0, win * 1.05);
        var worst = new Fans.Signing(false, false, false, false, true, false, true, true, true);
        Assert.InRange(-Fans.OnSigning(Fans.Restless, worst).After + Fans.Restless, 0, win * 1.05);
        // and what they make of it is said in words
        Assert.Contains("Dynamo", Fans.OnSigning(Fans.Settled, Nothing with { FromRival = true, Good = true }, "Dynamo").Read);
    }

    // ---- the ones they turn on ----

    [Fact]
    public void They_turn_on_a_real_slump_and_not_on_a_bad_afternoon_and_give_a_favourite_more_rope()
    {
        // not seen enough of him
        Assert.False(Fans.OnHim(-1.5, Fans.FormSeen - 1, false, false, already: false));
        // a little below the others is a bad spell, not a target
        Assert.False(Fans.OnHim(-0.2, 6, false, false, false));
        // well below is
        Assert.True(Fans.OnHim(-0.7, 6, false, false, false));
        Assert.False(Fans.OnHim(-0.5, 6, false, false, false));
        // a favourite gets more rope, a big signing less
        Assert.False(Fans.OnHim(-0.7, 6, favourite: true, false, false));
        Assert.True(Fans.OnHim(-0.45, 6, false, bigSigning: true, false));
        // once on him, one decent run above the line they turned at is not enough
        Assert.True(Fans.OnHim(-0.4, 6, false, false, already: true));
        Assert.False(Fans.OnHim(-0.1, 6, false, false, already: true));
    }

    // ---- against a career ----

    [Fact]
    public void Every_move_of_the_mood_is_written_down_with_what_moved_it()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            var going = game.Support()!.Going;
            game.SetTicketPrice(going * 3 / 2);
            for (var i = 0; i < 160; i++)
            {
                var r = game.Continue();
                if (r.Stopped == "season-end") break;
                if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
                if (db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_fans_log WHERE cause = 'match'") >= 3) break;
            }
            var v = game.Support()!;
            Assert.NotNull(v.History);
            Assert.Contains(v.History!, h => h.Cause == "price");
            Assert.Contains(v.History!, h => h.Cause == "match" && h.Detail != null);
            // and the last line of the log is where they are now
            Assert.Equal(v.Confidence, v.History![^1].Confidence, 6);
        }
    }

    [Fact]
    public void The_price_can_be_stepped_through_and_the_crowd_seen_to_change_before_it_is_set()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var v = game.Support()!;
            var prices = v.Prices!;
            // a step is a twentieth of the going rate, or a euro where a ticket is only a few
            output.WriteLine(string.Join(", ", prices.Select(p => $"€{p.Ticket}: {p.Crowd}")));
            Assert.True(prices.Count >= 3);
            Assert.Contains(prices, p => p.Ticket == v.Going && p.Read == null);
            // dearer is never fuller
            for (var i = 1; i < prices.Count; i++)
                Assert.True(prices[i].Crowd <= prices[i - 1].Crowd, $"{prices[i].Ticket} drew more than {prices[i - 1].Ticket}");
            Assert.All(prices.Where(p => p.Ticket > v.Going), p => Assert.NotNull(p.Read));
        }
    }

    [Fact]
    public void Selling_a_favourite_costs_you_with_the_supporters_and_the_bid_says_so_first()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            var star = db.Connection.ExecuteScalar<long>(
                "SELECT id FROM player WHERE club_id = @mine AND youth = 0 ORDER BY level DESC, id LIMIT 1", new { mine });
            // five seasons at the club: with the best level in the squad that is a favourite by any reading
            foreach (var s in Enumerable.Range(2021, 5))
                db.Connection.Execute("INSERT INTO player_season (player_id, season, club_id, apps) VALUES (@star, @s, @mine, 30)",
                    new { star, s, mine });
            Assert.Contains(game.Support()!.Favourites!, f => f.PlayerId == star);

            db.Connection.Execute("""
                INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires)
                VALUES (@date, @star, @buyer, 1000000, 'pending', '2099-01-01')
                """, new { date = game.Current!.GameDate, star, buyer = clubs[0] });
            var offer = game.Offers().Single(o => o.PlayerId == star);
            Assert.NotNull(offer.Fans);

            var before = game.Support()!.Confidence;
            game.AcceptOffer(offer.Id);
            var after = game.Support()!;
            output.WriteLine($"confidence {before:F1} -> {after.Confidence:F1}");
            Assert.True(after.Confidence < before - 3, "selling a favourite should cost real goodwill");
            Assert.Contains(after.History!, h => h.Cause == "departure");
        }
    }

    [Fact]
    public void A_man_in_a_slump_is_turned_on_and_hears_it_at_home()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            for (var i = 0; i < 200; i++)
            {
                var r = game.Continue();
                if (r.Stopped == "season-end") break;
                if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
                if (db.Connection.ExecuteScalar<long>("""
                        SELECT count(DISTINCT m.fixture_id) FROM player_match m WHERE m.club_id = @mine
                        """, new { mine }) >= 6) break;
            }
            // the outfield man who has played most for you — a keeper is measured against keepers,
            // and a side plays one — and six dreadful afternoons
            var (man, fixture) = db.Connection.Rows<(long Player, long Fixture)>("""
                SELECT player_id, max(fixture_id) FROM player_match WHERE club_id = @mine AND rating IS NOT NULL AND position <> 0
                GROUP BY player_id ORDER BY count(*) DESC, player_id LIMIT 1
                """, new { mine }).Single();
            db.Connection.Execute("UPDATE player_match SET rating = 4.8 WHERE player_id = @man AND club_id = @mine", new { man, mine });
            db.Connection.Execute("UPDATE player_state SET morale = 65 WHERE player_id = @man", new { man });

            game.FansOnThePlayers(game.Current!, fixture, atHome: true, [man]);
            Assert.Contains(game.Support()!.OnHim!, j => j.PlayerId == man);
            var morale = db.Connection.ExecuteScalar<double>("SELECT morale FROM player_state WHERE player_id = @man", new { man });
            Assert.True(morale < 65 + Fans.Reception(game.Support()!.Confidence) * 1.5, $"he should hear it ({morale:F1})");

            // and when he is back near the others they leave him alone
            db.Connection.Execute("""
                UPDATE player_match SET rating = (SELECT avg(rating) FROM player_match WHERE club_id = @mine AND player_id <> @man)
                WHERE player_id = @man AND club_id = @mine
                """, new { man, mine });
            game.FansOnThePlayers(game.Current!, fixture, atHome: false, [man]);
            Assert.DoesNotContain(game.Support()!.OnHim!, j => j.PlayerId == man);
        }
    }

    [Fact]
    public void A_crowd_that_would_carry_you_out_is_something_a_club_hiring_hears_of()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            Assert.Null(game.CaseFor(game.Current!).CrowdRead);
            db.Connection.Execute("""
                INSERT INTO career_fans (club_id, confidence) VALUES (@mine, 90)
                ON CONFLICT(club_id) DO UPDATE SET confidence = 90
                """, new { mine });
            game.ForgetFans();
            var m = game.CaseFor(game.Current!);
            Assert.True(m.Crowd > 0);
            Assert.NotNull(m.CrowdRead);
        }
    }
}
