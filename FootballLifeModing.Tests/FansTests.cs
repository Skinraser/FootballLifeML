using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The people who pay to be there (docs/fans.md). A club's gate was a season's takings divided by
/// nineteen, paid out on the day whatever had happened — the same cheque for a derby in a title
/// race as for a dead rubber in February with four straight defeats behind it.
/// </summary>
public class FansTests
{
    // ---- what moves them ----

    [Fact]
    public void Beating_somebody_better_is_worth_more_than_beating_somebody_worse()
    {
        var up = Fans.After(Fans.Settled, points: 3, yours: 40, theirs: 80, derby: false);
        var down = Fans.After(Fans.Settled, points: 3, yours: 80, theirs: 40, derby: false);
        Assert.True(up > down, $"beating a better side ({up:F1}) should be worth more than beating a worse one ({down:F1})");
        Assert.True(down > Fans.Settled, "winning should still be worth something");

        // and losing to somebody worse hurts more than losing to somebody better
        var toWorse = Fans.After(Fans.Settled, 0, 80, 40, false);
        var toBetter = Fans.After(Fans.Settled, 0, 40, 80, false);
        Assert.True(toWorse < toBetter, $"losing to a worse side ({toWorse:F1}) should hurt more ({toBetter:F1})");
        Assert.True(toBetter < Fans.Settled, "losing should never be good news");
    }

    [Fact]
    public void A_derby_is_worth_double_either_way()
    {
        var won = Fans.After(Fans.Settled, 3, 60, 60, derby: false);
        var wonDerby = Fans.After(Fans.Settled, 3, 60, 60, derby: true);
        var lost = Fans.After(Fans.Settled, 0, 60, 60, derby: false);
        var lostDerby = Fans.After(Fans.Settled, 0, 60, 60, derby: true);
        Assert.True(wonDerby - Fans.Settled > won - Fans.Settled);
        Assert.True(Fans.Settled - lostDerby > Fans.Settled - lost);
    }

    [Fact]
    public void They_never_go_past_the_ends_of_the_scale()
    {
        var high = Fans.Most;
        for (var i = 0; i < 50; i++) high = Fans.After(high, 3, 20, 95, true);
        Assert.InRange(high, Fans.Least, Fans.Most);

        var low = Fans.Least;
        for (var i = 0; i < 50; i++) low = Fans.After(low, 0, 95, 20, true);
        Assert.InRange(low, Fans.Least, Fans.Most);
    }

    [Fact]
    public void Being_where_the_board_said_you_would_be_keeps_them_patient()
    {
        Assert.True(Fans.AfterWeek(Fans.Settled, place: 2, expected: 8) > Fans.Settled);
        Assert.True(Fans.AfterWeek(Fans.Settled, place: 15, expected: 6) < Fans.Settled);
        Assert.Equal(Fans.Settled, Fans.AfterWeek(Fans.Settled, place: 6, expected: 6));
    }

    [Fact]
    public void They_notice_being_gouged_far_more_than_being_given_a_discount()
    {
        var dearer = Fans.Settled - Fans.AfterPrice(Fans.Settled, asked: 40, going: 20);
        var cheaper = Fans.AfterPrice(Fans.Settled, asked: 10, going: 20) - Fans.Settled;
        Assert.True(dearer > 0, "doubling the price should cost you something");
        Assert.True(cheaper > 0, "halving it should buy a little goodwill");
        Assert.True(dearer > cheaper * 2, $"a gouge ({dearer:F1}) should bite far harder than a discount helps ({cheaper:F1})");
        Assert.Equal(Fans.Settled, Fans.AfterPrice(Fans.Settled, 20, 20));
    }

    // ---- who comes ----

    [Fact]
    public void A_ground_fills_and_empties_with_the_mood_and_never_past_its_walls()
    {
        var happy = Fans.Fill(90, 60, 60, 20, 20, derby: false);
        var angry = Fans.Fill(10, 60, 60, 20, 20, derby: false);
        Assert.True(happy > angry, $"a happy ground ({happy:P0}) should beat an angry one ({angry:P0})");
        Assert.True(angry > 0.2, "even at their angriest some of them still come");
        Assert.All(new[] { happy, angry }, f => Assert.InRange(f, 0.0, 1.0));

        // the settled point is EXACTLY the crowd the economy was always built on, so a career
        // already running takes the same at the gate until something changes
        Assert.Equal(Fans.Ordinary, Fans.Fill(Fans.Settled, 60, 60, 20, 20, false), 6);
        Assert.Equal(1.0, Fans.Mood(Fans.Settled), 6);
        Assert.True(Fans.Mood(Fans.Least) < 0.7 && Fans.Mood(Fans.Most) > 1.15);
    }

    [Fact]
    public void A_big_visitor_and_a_derby_both_bring_people_in()
    {
        var ordinary = Fans.Fill(Fans.Settled, 60, 60, 20, 20, false);
        Assert.True(Fans.Fill(Fans.Settled, 60, 95, 20, 20, false) > ordinary, "a big name should draw");
        Assert.True(Fans.Fill(Fans.Settled, 60, 60, 20, 20, derby: true) > ordinary, "a derby should draw");
        // and a sell-out is a sell-out
        Assert.Equal(1.0, Fans.Fill(Fans.Most, 60, 99, 1, 100, derby: true));
    }

    [Fact]
    public void Charging_more_empties_the_ground()
    {
        var atRate = Fans.Fill(Fans.Settled, 60, 60, 20, 20, false);
        var dear = Fans.Fill(Fans.Settled, 60, 60, 40, 20, false);
        Assert.True(dear < atRate, $"doubling the price ({dear:P0}) should cost you a crowd ({atRate:P0})");
        // and there is no price at which an empty ground makes you rich: charging a hundred times
        // the rate used to cost 40% of the crowd and nothing else
        var silly = Fans.Fill(Fans.Settled, 60, 60, 2000, 20, false);
        Assert.True(silly < 0.05, $"charging a hundred times the going rate still filled it to {silly:P0}");
        Assert.True(Fans.Crowd(10000, silly) * 2000 < Fans.Crowd(10000, atRate) * 20,
            "gouging should take LESS money than charging the going rate, not more");
        // there is a right price and it is near the going one: a little over pays, a lot does not
        long Takings(long price) =>
            Fans.Crowd(10000, Fans.Fill(Fans.Settled, 60, 60, price, 20, false)) * price;
        Assert.True(Takings(22) > Takings(20), "a small rise should be worth making");
        Assert.True(Takings(60) < Takings(20), "trebling it should not be");
        Assert.Equal(1.0, Fans.Price(20, 20), 6);

        Assert.Equal(0, Fans.Crowd(0, 0.9));
        Assert.Equal(5000, Fans.Crowd(10000, 0.5));
    }

    [Fact]
    public void A_club_with_nobody_in_its_town_has_no_derby_at_all()
    {
        // the league harness gives its clubs no city, which is the ordinary case in the world:
        // four clubs in five have no town in their name and so no neighbour to hate
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            Assert.Null(game.RivalOf(clubs[3]));
            Assert.All(clubs, c => Assert.False(game.IsDerby(clubs[3], c)));
        }
    }

    // ---- against a career ----

    [Fact]
    public void Your_ground_takes_what_the_crowd_paid_and_the_world_takes_what_it_always_did()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            var flat = db.Connection.ExecuteScalar<long>(
                "SELECT gate_match FROM career_club WHERE club_id = @mine", new { mine });

            for (var i = 0; i < 160; i++)
            {
                var r = game.Continue();
                if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
                if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
                if (db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_attendance") >= 2) break;
            }

            var gates = db.Connection.Rows<(long Crowd, long Cap, long Ticket, long Gate)>(
                "SELECT crowd, capacity, ticket, gate FROM career_attendance");
            Assert.NotEmpty(gates);
            Assert.All(gates, g =>
            {
                Assert.InRange(g.Crowd, 1, g.Cap);                       // never more than the ground holds
                Assert.True(g.Gate > 0);
            });
            // and it is a real crowd rather than the old flat nineteenth of a season — but it is
            // the flat one SCALED, so a league whose tickets round to a euro does not lose its
            // gate (and its wage budget) to the rounding
            Assert.Contains(gates, g => g.Gate != flat);
            Assert.All(gates, g => Assert.InRange(g.Gate, flat / 4, flat * 3));
        }
    }

    [Fact]
    public void What_the_supporters_make_of_you_follows_your_results()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            var v = game.Support();
            Assert.True(v != null, "a managed club should have supporters");
            Assert.Equal(Fans.Settled, v!.Confidence, 1);
            Assert.False(string.IsNullOrWhiteSpace(v.Mood));
            Assert.True(v.Going > 0, "a ticket should be worth something");
            Assert.Equal(v.Going, v.Ticket);

            // charging double is noticed
            game.SetTicketPrice(v.Going * 2);
            var after = game.Support()!;
            Assert.Equal(v.Going * 2, after.Ticket);
            Assert.True(after.Confidence < v.Confidence, "doubling the price should cost you something");
        }
    }

    [Fact]
    public void The_one_match_of_the_season_is_recognised_on_the_day_it_is_played()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            // two of them share a town, which is the only thing that makes a derby now
            db.Connection.Execute("UPDATE club SET city = 'Verona' WHERE id IN @ids",
                new { ids = new[] { clubs[3], clubs[1] } });
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            var rival = game.RivalOf(mine);
            Assert.Equal(clubs[1], rival);

            // the derby has to be recognised INSIDE the match-day transaction, which is where the
            // gate is worked out: asked for on the wrong connection the club list comes back empty
            // and every derby in the career quietly stops being one
            var seen = false;
            for (var i = 0; i < 400 && !seen; i++)
            {
                var r = game.Continue();
                if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
                if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
                seen = db.Connection.ExecuteScalar<long>("""
                    SELECT count(*) FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
                    WHERE f.home_club_id = @mine AND f.away_club_id = @rival
                    """, new { mine, rival }) > 0;
            }
            if (!seen) return;   // the fixture list may not bring them here this season

            var row = db.Connection.Rows<(long Derby, long Crowd, long Cap)>("""
                SELECT a.derby, a.crowd, a.capacity FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
                WHERE f.home_club_id = @mine AND f.away_club_id = @rival
                """, new { mine, rival }).Single();
            Assert.Equal(1, row.Derby);
            var ordinary = db.Connection.ExecuteScalar<double?>("""
                SELECT avg(crowd * 1.0 / capacity) FROM career_attendance WHERE derby = 0
                """);
            if (ordinary is { } usual)
                Assert.True(row.Crowd / (double)row.Cap > usual, "more of them turn up for the derby");
        }
    }

    [Fact]
    public void A_turned_crowd_makes_trouble_worse_and_never_makes_it()
    {
        // the crowd is not the board. It cannot put you in danger — counting it before the
        // board's own gate meant a weak side with a restless crowd could not survive a season at
        // all — it only makes danger you are already in worse.
        Assert.Equal(0, Fans.Pressure(Fans.Settled));
        Assert.Equal(0, Fans.Pressure(Fans.Restless));
        Assert.True(Fans.Pressure(Fans.Restless - 1) > 0);
        Assert.True(Fans.Pressure(Fans.Least) > Fans.Pressure(Fans.WantYouOut));
        // and even at their worst they are a nudge beside the board, not a verdict
        Assert.True(Fans.Pressure(Fans.Least) < 10);
    }

    [Fact]
    public void A_defeat_nobody_expected_costs_more_than_the_result_alone()
    {
        var ordinary = Fans.After(Fans.Settled, 0, yours: 60, theirs: 60, derby: false);
        var shock = Fans.AfterShock(Fans.After(Fans.Settled, 0, 60, 30, false), 60, 30, atHome: true);
        Assert.True(shock < ordinary, $"losing at home to a far worse side ({shock:F1}) should hurt more ({ordinary:F1})");
        // losing at the champions is a Tuesday
        Assert.Equal(Fans.Settled, Fans.AfterShock(Fans.Settled, yours: 40, theirs: 85, atHome: false));
        // and it is worse at home than away
        Assert.True(Fans.AfterShock(Fans.Settled, 60, 30, atHome: true)
                  < Fans.AfterShock(Fans.Settled, 60, 30, atHome: false));
    }
}
