using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Haggling (docs/negotiation.md). Every number the world named used to be its last word: a club
/// wanted 1.1x a player's value and would take not one euro less, a player wanted a wage and an
/// offer a euro under it was refused out of hand, and a club lending a youngster wanted 60% of his
/// wages and 59% was a flat no. Nothing anywhere asked whether the other side wanted the deal.
/// </summary>
public class NegotiationTests
{
    /// <summary>
    /// A squad a few over the floor (<see cref="CareerGame.MinSquad"/>) it neither sells nor lends
    /// below, for the club these tests need to have a man to spare (CareerTests.Pad).
    /// </summary>
    static int Spared => CareerGame.MinSquad + 4;

    // ---- the model itself, without a world around it ----

    [Fact]
    public void A_side_that_does_not_want_the_deal_never_moves_off_its_price()
    {
        var firm = Haggling.From(asking: 1_000_000, keenness: 0, mostGivenAway: 0.4);
        Assert.True(firm.Firm);
        Assert.Equal(firm.Asking, firm.Floor);
        // however many times you go back, the number is the number
        foreach (var round in new[] { 0, 1, 2, 3, 5 })
            Assert.Equal(1_000_000, Haggling.AskAt(firm, round));
    }

    [Fact]
    public void A_side_that_wants_it_done_comes_down_and_never_below_what_it_would_take()
    {
        var keen = Haggling.From(asking: 1_000_000, keenness: 1, mostGivenAway: 0.4);
        Assert.False(keen.Firm);
        Assert.Equal(600_000, keen.Floor);

        var asks = Enumerable.Range(0, 8).Select(r => Haggling.AskAt(keen, r)).ToList();
        Assert.Equal(1_000_000, asks[0]);
        // it never goes back up, it never goes under what they would take, and it gets there
        for (var i = 1; i < asks.Count; i++) Assert.True(asks[i] <= asks[i - 1], $"round {i} went back up");
        Assert.All(asks, a => Assert.True(a >= keen.Floor, $"{a} is under the floor of {keen.Floor}"));
        Assert.True(asks[1] < asks[0], "the first no should cost them ground");
        Assert.Equal(keen.Floor, asks[^1]);
        Assert.True(asks[0] - asks[1] > asks[2] - asks[3], "the first no should cost them the most ground");
    }

    [Fact]
    public void An_insult_costs_two_goes_but_does_not_end_the_talks()
    {
        var s = Haggling.From(asking: 1_000_000, keenness: 0.6, mostGivenAway: 0.4);
        var (derisory, _) = Haggling.Weigh(s, offered: 1, round: 0);
        Assert.Equal(Haggle.Rejected, derisory);
        Assert.Equal(2, Haggling.Spends(derisory));

        var (fair, wants) = Haggling.Weigh(s, offered: s.Floor, round: 0);
        Assert.Equal(Haggle.Countered, fair);
        Assert.Equal(1, Haggling.Spends(fair));
        Assert.True(wants > s.Floor, "their opening ask is above what they would take");

        // and meeting what they want today ends it, at your number, costing them nothing
        var (yes, _) = Haggling.Weigh(s, offered: s.Asking, round: 0);
        Assert.Equal(Haggle.Agreed, yes);
        Assert.Equal(0, Haggling.Spends(yes));
    }

    [Fact]
    public void Patience_runs_out_and_a_side_that_does_not_want_it_runs_out_first()
    {
        var keen = Haggling.From(asking: 100, keenness: 1, mostGivenAway: 0.4);
        var cold = Haggling.From(asking: 100, keenness: 0, mostGivenAway: 0.4);
        Assert.True(Haggling.Patience(keen.Resolve) > Haggling.Patience(cold.Resolve),
            "a side that needs the deal will talk longer than one that does not");

        var (out_, _) = Haggling.Weigh(cold, offered: 50, round: Haggling.Patience(cold.Resolve));
        Assert.Equal(Haggle.BrokenOff, out_);
    }

    // ---- buying a player ----

    [Fact]
    public void A_selling_club_names_a_price_and_then_comes_down_off_it()
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[0], Spared); // the club dealt with has a man to spare
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[7], season: 2026, seed: 7);
            var target = Target(game, clubs[0]);

            // a fair opening bid under the asking price: they say what they want
            var first = game.Offer(target.Id, (long)(target.Asking!.Value * 0.8));
            Assert.Equal("countered", first.Answer);
            var talk = Assert.IsType<NegotiationView>(first.Talk);
            Assert.Equal(target.Asking.Value, talk.Opening);
            Assert.False(talk.Moved);
            Assert.True(talk.Left > 0);
            Assert.False(string.IsNullOrWhiteSpace(talk.Why));

            // go back again and their number has come down, which it never did before
            var second = game.Offer(target.Id, (long)(target.Asking.Value * 0.82));
            Assert.Equal("countered", second.Answer);
            Assert.True(second.Asking < first.Asking,
                $"they asked {second.Asking} the second time against {first.Asking} the first");
            Assert.True(second.Talk!.Moved);
            Assert.True(second.Talk.Left < talk.Left, "a round of this costs them patience");
        }
    }

    [Fact]
    public void Going_back_once_too_often_ends_the_talks_for_three_weeks()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[7], season: 2026, seed: 7);
            var target = Target(game, clubs[0]);
            var low = (long)(target.Asking!.Value * 0.75);

            string answer = "";
            for (var go = 0; go < 12 && answer != "broken"; go++) answer = game.Offer(target.Id, low).Answer;
            Assert.Equal("broken", answer);

            // and they will not sit down again today, whatever you offer — even the full price
            var again = game.Offer(target.Id, target.Asking.Value);
            Assert.Equal("broken", again.Answer);
            Assert.Contains("will not listen again", again.Message, StringComparison.Ordinal);
            Assert.False(game.Player(target.Id).Yours);
        }
    }

    [Fact]
    public void A_club_that_must_sell_will_take_less_than_one_that_need_not()
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[0], Spared); // the club dealt with has a man to spare
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[7], season: 2026, seed: 7);
            var squad = game.SquadList(clubs[0]).OrderByDescending(p => p.Level).ToList();
            // one of their three best, against a man who is not in their side at all
            var prized = game.Player(squad[0].Id);
            // (one of their own, not one of the spare men CareerTests.Pad filled them out with, whose
            // age and contract would weigh as much as where he stands in the side)
            var spare = game.Player(squad.Last(p => !p.Name.StartsWith("Spare ", StringComparison.Ordinal)).Id);

            var (keenFor, _) = Keenness(game, clubs[0], prized);
            var (keenAgainst, _) = Keenness(game, clubs[0], spare);
            Assert.True(keenAgainst > keenFor,
                $"a club should want to sell its reserve ({keenAgainst:F2}) more than its best player ({keenFor:F2})");
        }
    }

    [Fact]
    public void A_contract_running_out_is_what_makes_a_club_sell()
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[0], Spared); // the club dealt with has a man to spare
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[7], season: 2026, seed: 7);
            var man = game.Player(game.SquadList(clubs[0]).OrderByDescending(p => p.Level).Skip(5).First().Id);
            // years left on his deal to begin with: a contract's length follows his age and place,
            // and a man past thirty is signed for a season or two
            db.Connection.Execute("UPDATE contract SET ends = '2030-06-30' WHERE player_id = @id", new { id = man.Id });
            var before = Keenness(game, clubs[0], man).Keenness;

            // run his deal down to this summer: it is sell him now or lose him for nothing
            db.Connection.Execute("UPDATE contract SET ends = '2027-06-30' WHERE player_id = @id", new { id = man.Id });
            var after = Keenness(game, clubs[0], man);
            Assert.True(after.Keenness > before, $"{after.Keenness:F2} should beat {before:F2}");
            Assert.Contains("contract is up", after.Why, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- a player's wages ----

    [Fact]
    public void A_player_names_a_wage_and_it_comes_down_as_you_argue()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
            var man = game.Player(game.SquadList().OrderBy(p => p.Level).First(p => p.Age <= 28).Id);
            var asked = man.Terms!.Wage;

            var first = game.Talk(man.Id, (long)(asked * 0.9), 2);
            Assert.Equal("terms", first.Answer);
            var wanted = first.Talk!.Wants;
            Assert.Equal(asked, first.Talk.Opening);

            var second = game.Talk(man.Id, (long)(asked * 0.9), 2);
            if (second.Answer == "terms")
            {
                Assert.True(second.Talk!.Wants <= wanted, "he should not ask for more the second time");
                // and what he settles at is never under what he would actually take
                Assert.True(second.Talk.Wants > 0);
            }

            // meet whatever he is asking now and he signs
            var third = game.Talk(man.Id, Math.Max(asked, second.Talk?.Wants ?? asked), 2);
            Assert.Equal("accepted", third.Answer);
            Assert.NotNull(game.Player(man.Id).Contract);
        }
    }

    [Fact]
    public void A_loyal_man_takes_less_to_stay_than_a_mercenary_does()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
            var squad = game.SquadList().ToList();
            var people = squad.Select(p => (p, who: Personality.Of(game.Current!.Seed, p.Id))).ToList();
            var loyal = people.OrderByDescending(x => x.who.Loyalty).First();
            var mercenary = people.OrderBy(x => x.who.Loyalty).First();
            Assert.True(loyal.who.Loyalty > mercenary.who.Loyalty, "the harness has no spread of loyalty to test");

            var keenLoyal = game.WageKeenness(loyal.p.Id, loyal.p.Age, loyal.p.Level, staying: true, game.Current!.Date);
            var keenMerc = game.WageKeenness(mercenary.p.Id, mercenary.p.Age, mercenary.p.Level, staying: true, game.Current!.Date);
            Assert.True(keenLoyal.Keenness > keenMerc.Keenness,
                $"the loyal man ({keenLoyal.Keenness:F2}) should be easier to keep than the mercenary ({keenMerc.Keenness:F2})");
        }
    }

    // ---- loans ----

    /// <summary>Runs the career on, playing your matches, which is how a window's Mondays come round.</summary>
    static void Run(CareerGame game, long club, int steps)
    {
        for (var i = 0; i < steps; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match" && game.NextToPlay(club) is { } next) game.Simulate(next);
        }
    }

    [Fact]
    public void A_club_asking_for_one_of_yours_can_be_pushed_up_or_sent_away()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var lad = game.SquadList().OrderBy(p => p.Level).First();
        // a club of the world comes in for him at 40% of his wages, which is what LoanRequests
        // writes on a Monday of a window (LoanRequestTests covers how it gets there)
        var them = clubs[1];
        db.Connection.Execute("""
            INSERT INTO career_loan_request (date, player_id, club_id, wage_share, status, expires)
            VALUES (@date, @player, @club, 40, 'open', @expires)
            """, new
        {
            date = game.Current!.Date.ToString("yyyy-MM-dd"), player = lad.Id, club = them,
            expires = game.Current!.Date.AddDays(7).ToString("yyyy-MM-dd"),
        });
        var ask = Assert.Single(game.LoanAsking().Requests);
        Assert.Equal(40, ask.WageShare);

        // asking for less than they already offered is not a counter-offer
        Assert.Throws<InvalidOperationException>(() => game.CounterLoanRequest(ask.Id, 30));

        // ask for the lot. A club does one of three things, and all three are real answers
        var r = game.CounterLoanRequest(ask.Id, 100);
        var now = game.LoanAsking().Requests.FirstOrDefault(q => q.Id == ask.Id);
        if (r.Done)
        {
            Assert.Equal(100, now!.WageShare);
        }
        else if (now != null)
        {
            // they improved, or they said how far they could go: either way you are never left
            // worse off than their opening offer for having asked
            Assert.True(now.WageShare >= 40, $"their offer fell from 40% to {now.WageShare}% for asking");
            Assert.NotNull(r.Talk);
            Assert.False(string.IsNullOrWhiteSpace(r.Talk!.Why));
        }
        else
        {
            Assert.Contains("looked elsewhere", r.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_club_lending_you_a_youngster_names_a_share_instead_of_just_refusing()
    {
        var (tmp, db, clubs) = CareerTests.League();
        CareerTests.Pad(db, clubs[0], Spared); // the club dealt with has a man to spare
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            // room on your own wage budget, so what is being tried here is the lending club's
            // answer rather than your ability to pay a share of his wages
            db.Connection.Execute("UPDATE career_club SET wage_budget = wage_bill * 6 WHERE club_id = @club",
                new { club = clubs[3] });

            // somebody else's young reserve. The test league's squads are flat, so nobody is far
            // enough below his club's eleven to be lent out: make one of them genuinely spare,
            // which is the only state in which a loan is on the table at all
            var club = clubs[0];
            var theirs = game.SquadList(club).Where(p => p.Age <= 21).OrderBy(p => p.Level).ToList();
            Assert.NotEmpty(theirs);
            var lad = theirs[0];
            db.Connection.Execute("UPDATE player SET level = @level WHERE id = @id",
                new { id = lad.Id, level = game.SquadList(club).OrderByDescending(p => p.Level).Take(11).Min(p => p.Level) - 10 });

            // offering to pay nothing at all used to be a flat no. Now they say what they want
            var mean = game.Borrow(lad.Id, 0);
            Assert.False(mean.Done, mean.Text);
            var t = Assert.IsType<NegotiationView>(mean.Talk);

            Assert.True(t.Wants > 0, "they should name a share of his wages");
            Assert.Equal(t.Opening, t.Wants);
            Assert.False(t.Moved);
            Assert.False(string.IsNullOrWhiteSpace(t.Why));
            Assert.Contains($"{t.Wants}%", mean.Text, StringComparison.Ordinal);

            // push them with less than they asked for. Either they come down and take it — which
            // under the old rule, where the share was a hard floor, could not happen — or they
            // name a smaller number than before. Both are the point.
            var pushed = game.Borrow(lad.Id, (int)t.Wants - 5);
            if (!pushed.Done)
            {
                var after = Assert.IsType<NegotiationView>(pushed.Talk);
                Assert.True(after.Wants <= t.Wants, $"they asked {after.Wants}% after asking {t.Wants}%");
                // and meeting what they ask brings him, which is the other half of a number that
                // moves: there is always a figure that works
                pushed = game.Borrow(lad.Id, 100);
            }
            Assert.True(pushed.Done, pushed.Text);
            Assert.Contains(lad.Id, game.Loans().In.Select(l => l.PlayerId));
        }
    }

    // ---- the clock ----

    [Fact]
    public void A_closing_window_makes_everybody_more_of_what_they_already_were()
    {
        const double keen = 0.8, cold = 0.15, middling = Haggling.Middle;
        // far out, nothing is pressing anybody
        Assert.Equal(keen, Haggling.Pressed(keen, 60));
        Assert.Equal(cold, Haggling.Pressed(cold, 60));

        // and in the last days it pulls them APART, which is the whole point: a club that wants
        // rid of him is running out of time to get money, and one that does not is running out of
        // time to replace him
        Assert.True(Haggling.Pressed(keen, 3) > keen, "a keen side should get keener");
        Assert.True(Haggling.Pressed(cold, 3) < cold, "a cold side should get colder");
        Assert.True(Haggling.Pressed(middling, 3) == middling, "a side with no lean has nothing to amplify");

        // and it bites harder the nearer the day. Measured off a side that is not already at the
        // end of the scale, because a club that could not want it more cannot be made to want it
        // more: 0.8 is pressed past 1 a fortnight out and simply stays there
        const double leaning = 0.6;
        Assert.True(Haggling.Pressed(leaning, 3) > Haggling.Pressed(leaning, 7));
        Assert.True(Haggling.Pressed(leaning, 7) > Haggling.Pressed(leaning, 21));
        Assert.True(Haggling.Pressed(leaning, 21) > Haggling.Pressed(leaning, 60));
        Assert.Equal(1, Haggling.Pressed(keen, 3));
    }

    [Fact]
    public void The_clock_is_only_mentioned_when_it_is_doing_something()
    {
        Assert.Null(Haggling.Clock(60, keen: true));
        Assert.Null(Haggling.Clock(60, keen: false, contract: true));
        // a transfer runs out of window; a contract runs out of contract, and they do not say the
        // same thing, because a player whose deal is up is not waiting on a transfer window
        Assert.Contains("window", Haggling.Clock(3, keen: true)!, StringComparison.Ordinal);
        Assert.Contains("contract", Haggling.Clock(3, keen: true, contract: true)!, StringComparison.Ordinal);
        Assert.Contains("replace him", Haggling.Clock(3, keen: false)!, StringComparison.Ordinal);
        Assert.Contains("signing where he likes", Haggling.Clock(3, keen: false, contract: true)!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_deadline_squeezes_a_real_club_harder_than_an_open_window_does()
    {
        var early = Haggling.From(1_000_000, Haggling.Pressed(0.8, 60), 0.4);
        var late = Haggling.From(1_000_000, Haggling.Pressed(0.8, 3), 0.4);
        Assert.True(late.Floor < early.Floor, "a club out of time should take less");
        Assert.True(late.Resolve < early.Resolve, "and hold out less hard");
        Assert.True(Haggling.Patience(late.Resolve) >= Haggling.Patience(early.Resolve),
            "and it will keep talking, because it needs the deal");

        // the other way for a side that did not want it: the deadline is when it stops listening
        var firmEarly = Haggling.From(1_000_000, Haggling.Pressed(0.2, 60), 0.4);
        var firmLate = Haggling.From(1_000_000, Haggling.Pressed(0.2, 3), 0.4);
        Assert.True(firmLate.Floor > firmEarly.Floor, "a club out of time to replace him should want more");
        Assert.True(Haggling.Patience(firmLate.Resolve) <= Haggling.Patience(firmEarly.Resolve));
    }

    // ---- somebody else in for him ----

    [Fact]
    public void A_rival_hardens_the_club_you_are_talking_to()
    {
        var alone = Haggling.From(1_000_000, 0.8, 0.4);
        var contested = Haggling.From(1_000_000, 0.8 * Haggling.RivalHardens, 0.4);
        Assert.True(contested.Floor > alone.Floor, "a club with another buyer should not come down as far");
        Assert.True(contested.Resolve > alone.Resolve, "and should hold out harder");
        Assert.True(Haggling.Patience(contested.Resolve) <= Haggling.Patience(alone.Resolve),
            "and should run out of patience sooner, because it does not need you");
    }

    [Fact]
    public void A_rival_is_only_ever_a_club_that_could_actually_sign_him()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);

        var seen = 0;
        foreach (var club in clubs.Skip(1))
        foreach (var p in game.SquadList(club).Take(6))
        {
            var fee = Economy.Value(p.Level, p.Age);
            if (game.RivalFor(p.Id, p.Level, fee, club, game.Current!.Date) is not { } rival) continue;
            seen++;
            Assert.NotEqual(mine, rival);
            Assert.NotEqual(club, rival);
            // it has to be a club that could take him: his level near their side, and the money
            var strength = db.Connection.ExecuteScalar<double>(
                "SELECT strength FROM career_strength WHERE club_id = @rival", new { rival });
            Assert.InRange(p.Level, strength - 3, strength + 5);
            Assert.True(db.Connection.ExecuteScalar<long>(
                "SELECT transfer_budget FROM career_club WHERE club_id = @rival", new { rival }) >= fee,
                "a club that cannot pay the fee is not in for him");
            // and asking again does not conjure him away, or a different one into being
            Assert.Equal(rival, game.RivalFor(p.Id, p.Level, fee, club, game.Current!.Date));
        }
        Assert.True(seen > 0, "nobody in the test world had a rival, so nothing was tested");
    }

    [Fact]
    public void A_club_in_against_you_signs_him_when_it_pays_more_and_he_prefers_it()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var day = game.Current!.Date;
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 900000000");

        foreach (var club in clubs.Skip(1))
        foreach (var p in game.SquadList(club).Take(8))
        {
            var fee = Economy.Value(p.Level, p.Age);
            if (game.RivalFor(p.Id, p.Level, fee, club, day) is not { } rival) continue;
            var talk = game.BeginTalk(CareerGame.TalkKinds.Transfer, p.Id, club, null, fee, 0.5,
                0.4, p.Id, "they would listen", day, rival: rival);
            // half his worth and hardly a wage: they pay more, and he would rather go there
            if (game.RivalTakes(talk, fee / 2, 1, day) is not { } gone) continue;

            var rivalName = db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @rival", new { rival });
            Assert.Contains(rivalName!, gone, StringComparison.Ordinal);
            Assert.Contains("paid more", gone, StringComparison.Ordinal);
            // and he has actually moved, not merely been talked about
            Assert.Equal(rival, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id = p.Id }));
            Assert.DoesNotContain(p.Id, game.SquadList(club).Select(x => x.Id));
            return;
        }
        Assert.Fail("nobody was signed from under us over the whole test world");
    }

    [Fact]
    public void A_rival_you_outbid_drops_out_and_his_club_is_as_keen_as_before()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var day = game.Current!.Date;

        foreach (var club in clubs.Skip(1))
        foreach (var p in game.SquadList(club).Take(8))
        {
            var fee = Economy.Value(p.Level, p.Age);
            if (game.RivalFor(p.Id, p.Level, fee, club, day) is not { } rival) continue;
            var talk = game.BeginTalk(CareerGame.TalkKinds.Transfer, p.Id, club, null, fee, 0.5,
                0.4, p.Id, "they would listen", day, rival: rival);
            Assert.Null(game.RivalTakes(talk, fee * 5, 1_000_000, day));
            var after = game.TalkOn(CareerGame.TalkKinds.Transfer, p.Id)!;
            Assert.Null(after.RivalClubId);
            Assert.InRange(after.Keen!.Value, 49, 51);
            return;
        }
        Assert.Fail("nobody in the test world had a rival");
    }

    [Fact]
    public void An_insult_ends_it_at_once_only_with_a_side_that_did_not_want_to_sell()
    {
        var cold = Haggling.From(10_000_000, 0.2, 0.4);
        var line = (long)(cold.Floor * Haggling.FeeInsult);
        Assert.Equal(Haggle.BrokenOff, Haggling.Weigh(cold, line - 1, 0, line).Answer);
        Assert.NotEqual(Haggle.BrokenOff, Haggling.Weigh(cold, line, 0, line).Answer);

        // one that wants to sell only counts it as a low bid
        var keen = Haggling.From(10_000_000, 0.7, 0.4);
        line = (long)(keen.Floor * Haggling.FeeInsult);
        Assert.Equal(Haggle.Rejected, Haggling.Weigh(keen, line - 1, 0, line).Answer);
    }

    // ---- helpers ----

    static PlayerCard Target(CareerGame game, long club) =>
        game.Player(game.Search(null, Positions.CF, null, null, null).First(t => t.ClubId == club).Id);

    static (double Keenness, string Why) Keenness(CareerGame game, long club, PlayerCard p) =>
        game.SellKeenness(club, p.Id, p.Level, p.Age, game.Current!.Date);
}
