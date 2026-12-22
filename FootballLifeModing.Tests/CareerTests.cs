using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using FootballLifeModing.Core.Pes;
using FootballLifeModing.GameLink;

namespace FootballLifeModing.Tests;

public partial class CareerTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>A league of eight clubs of 20 players aged 17 to 36, club n's players at level 55 + 3n or so.</summary>
    internal static (TempDir Tmp, WorldDb Db, List<long> Clubs) League()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using var tx = db.Connection.BeginTransaction();
        var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L }, tx);
        var league = db.Insert(Schemas.Competition, new Dictionary<string, object?> { ["name"] = "Test League", ["nation_id"] = nation, ["source_name"] = "Test League" }, tx);
        for (var c = 0; c < 8; c++)
        {
            var club = db.Insert(Schemas.Club, new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
            clubs.Add(club);
            for (var i = 0; i < SquadPositions.Length; i++)
            {
                var values = new Dictionary<string, object?>
                {
                    ["name"] = $"Player {c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                    ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                };
                foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 55 + c * 3 + i % 4);
                db.Insert(Schemas.Player, values, tx);
            }
        }
        tx.Commit();
        return (tmp, db, clubs);
    }

    /// <summary>
    /// Fills one club out to <paramref name="squad"/> players, before the career starts, with men
    /// a club can spare: outfielders of 25 to 30, well below its side (none of them a forward), so
    /// the club is over the floor it neither sells nor lends below (<see cref="CareerGame.MinSquad"/>)
    /// without its first team, its youngsters or its strikers changing.
    /// </summary>
    internal static void Pad(WorldDb db, long club, int squad)
    {
        var have = db.Connection.ExecuteScalar<int>("SELECT count(*) FROM player WHERE club_id = @club", new { club });
        var nation = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @club", new { club });
        var first = Schemas.ColumnOf(Schemas.Abilities[0]);
        var low = db.Connection.ExecuteScalar<long>($"SELECT min({first}) FROM player WHERE club_id = @club", new { club });
        int[] positions = [Positions.CB, Positions.CMF, Positions.LB, Positions.RB, Positions.DMF];
        using var tx = db.Connection.BeginTransaction();
        for (var i = have; i < squad; i++)
        {
            var values = new Dictionary<string, object?>
            {
                ["name"] = $"Spare {club}-{i}", ["birth_date"] = $"{DateTime.Today.Year - 26 - i % 4}-03-01", ["nation_id"] = nation,
                ["club_id"] = club, ["registered_position"] = (long)positions[i % positions.Length], ["height"] = 180L, ["weight"] = 75L,
            };
            foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = Math.Max(30L, low - 15);
            db.Insert(Schemas.Player, values, tx);
        }
        tx.Commit();
    }

    [Fact]
    public void Fixtures_have_every_club_meet_every_other_twice_once_per_round()
    {
        var clubs = Enumerable.Range(1, 9).Select(i => (long)i).ToList();
        var fixtures = FixtureGenerator.DoubleRoundRobin(clubs, 2026, new Random(1));
        Assert.Equal(9 * 8, fixtures.Count);
        Assert.All(fixtures.GroupBy(f => (Math.Min(f.Home, f.Away), Math.Max(f.Home, f.Away))), g =>
        {
            Assert.Equal(2, g.Count());
            Assert.NotEqual(g.First().Home, g.Last().Home);
        });
        Assert.All(fixtures.GroupBy(f => f.Round), r =>
            Assert.Equal(r.Count() * 2, r.SelectMany(f => new[] { f.Home, f.Away }).Distinct().Count()));
        Assert.True(fixtures.Select(f => f.Date).Distinct().Count() == 18);
        Assert.All(fixtures, f => Assert.InRange(f.Date, new DateOnly(2026, 8, 8), new DateOnly(2027, 5, 31)));
    }

    [Theory]
    [InlineData(20, 2)]
    [InlineData(18, 2)]
    [InlineData(9, 2)]
    [InlineData(10, 4)]
    [InlineData(12, 3)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(16, 3)]
    public void Later_passes_are_drawn_in_their_own_order(int count, int meetings)
    {
        for (var seed = 0; seed < 30; seed++) LaterPasses(count, meetings, seed);
    }

    static void LaterPasses(int count, int meetings, int seed)
    {
        var clubs = Enumerable.Range(1, count).Select(i => (long)i).ToList();
        var rounds = FixtureGenerator.Rounds(clubs, meetings, new Random(seed));
        var perPass = count % 2 == 0 ? count - 1 : count;
        Assert.Equal(perPass * meetings, rounds.Count);
        Assert.All(rounds.SelectMany(r => r).GroupBy(p => (Math.Min(p.Home, p.Away), Math.Max(p.Home, p.Away))),
            g => Assert.Equal(meetings, g.Count()));
        // every return leg swaps the venue of the meeting before it
        for (var m = 1; m < meetings; m += 2)
        {
            var before = rounds.Skip((m - 1) * perPass).Take(perPass).SelectMany(r => r).ToHashSet();
            Assert.All(rounds.Skip(m * perPass).Take(perPass).SelectMany(r => r),
                p => Assert.Contains((p.Away, p.Home), before));
        }
        // the second pass is not the first one played again in the same order
        var firstOrder = rounds.Take(perPass).Select(r => r.Select(p => (Math.Min(p.Home, p.Away), Math.Max(p.Home, p.Away))).ToHashSet()).ToList();
        var secondOrder = rounds.Skip(perPass).Take(perPass).Select(r => r.Select(p => (Math.Min(p.Home, p.Away), Math.Max(p.Home, p.Away))).ToHashSet()).ToList();
        Assert.True(Enumerable.Range(0, perPass).Count(i => firstOrder[i].SetEquals(secondOrder[i])) <= perPass / 3,
            $"seed {seed}: the second pass keeps the first one's order");
        // ... nor the first one shifted along or turned back: the rounds are shuffled, so few that
        // followed each other in the first pass follow each other again
        if (perPass >= 5)
        {
            var index = secondOrder.Select(s => firstOrder.FindIndex(f => f.SetEquals(s))).ToList();
            var neighbours = Enumerable.Range(1, perPass - 1)
                .Count(i => Math.Abs(index[i] - index[i - 1]) is 1 || Math.Abs(index[i] - index[i - 1]) == perPass - 1);
            Assert.True(neighbours <= perPass / 3, $"seed {seed}: the second pass is the first one shifted ({string.Join(",", index)})");
        }
        // nobody meets the same club in two rounds running, and no club plays four running at home or away
        for (var i = 1; i < rounds.Count; i++)
            Assert.Empty(rounds[i].Select(p => (Math.Min(p.Home, p.Away), Math.Max(p.Home, p.Away)))
                .Intersect(rounds[i - 1].Select(p => (Math.Min(p.Home, p.Away), Math.Max(p.Home, p.Away)))));
        foreach (var club in clubs)
        {
            var venues = rounds.Select(r => r.Any(p => p.Home == club) ? 'H' : r.Any(p => p.Away == club) ? 'A' : '-')
                .Where(v => v != '-').ToList();
            var longest = 1;
            for (int i = 1, run = 1; i < venues.Count; i++) longest = Math.Max(longest, run = venues[i] == venues[i - 1] ? run + 1 : 1);
            Assert.True(longest <= 3, $"seed {seed}: club {club} plays {longest} running at one venue");
        }
    }

    [Fact]
    public void Best_eleven_puts_players_in_their_positions()
    {
        int[] noRatings = new int[13];
        var squad = SquadPositions.Select((p, i) => new SquadPlayer(i, $"P{i}", 1, p, 60 + i % 5, 25, 70, noRatings)).ToList();
        var xi = Selection.BestEleven(Formations.ByName("4-4-2"), squad);
        Assert.All(xi.Filled, x => Assert.True(x.Player.Position == x.Slot.Position || x.Slot.Position == Positions.CB || x.Slot.Position == Positions.CF || x.Slot.Position == Positions.CMF));
        Assert.Equal(Positions.GK, xi.Players[0]!.Position);
        Assert.Equal(11, xi.Filled.Count());
    }

    [Fact]
    public void A_season_runs_from_start_to_the_next_one()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            Assert.False(game.Info().Started);
            Assert.Single(game.Leagues());
            var info = game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            Assert.Equal(("2026-07-01", "2026/27"), (info.Date, info.Season));
            Assert.Equal(14, game.Fixtures(clubs[3]).Count);
            Assert.Equal(11, game.Tactics().Slots.Count(s => s.Player != null));
            Assert.Contains(game.Inbox(), m => m.Subject.StartsWith("Welcome"));

            var matches = 0;
            for (var guard = 0; guard < 100; guard++)
            {
                var step = game.Continue();
                if (step.Stopped == "season-end") { TheYear.Finish(game); break; }
                if (step.Stopped != "match") continue;
                var mine = game.Fixtures(clubs[3]).First(f => f.HomeGoals == null);
                // the career doesn't move past a match of yours: it says so again instead
                Assert.Equal("match", game.Continue().Stopped);
                if (matches++ % 2 == 0) game.Simulate(mine.Id);
                else Assert.Equal((2, 1), (game.EnterResult(mine.Id, 2, 1).Fixture.HomeGoals, game.Match(mine.Id).Fixture.AwayGoals));
            }

            Assert.Equal(14, matches);
            var table = game.Table();
            Assert.Equal(8, table.Count);
            Assert.All(table, r => Assert.Equal(14, r.Played));
            Assert.Equal(table.Sum(r => r.GoalsFor), table.Sum(r => r.GoalsAgainst));
            Assert.True(game.Info().SeasonOver);
            Assert.Single(game.Manager().Seasons);
            var goals = db.Connection.ExecuteScalar<long>("SELECT sum(home_goals + away_goals) FROM fixture");
            Assert.Equal(goals, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture_goal"));

            var next = game.NextSeason();
            Assert.Equal(("2027-07-01", "2027/28", false), (next.Date, next.Season, next.SeasonOver));
            Assert.Equal(14, game.Fixtures(clubs[3]).Count(f => f.HomeGoals == null));
        }
    }

    [Fact]
    public void A_season_already_played_can_still_be_read()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            for (var guard = 0; guard < 100; guard++)
            {
                var step = game.Continue();
                if (step.Stopped == "season-end") { TheYear.Finish(game); break; }
                if (step.Stopped == "match") game.Simulate(game.Fixtures(clubs[3]).First(f => f.HomeGoals == null).Id);
            }

            var played = game.Table();
            Assert.All(played, r => Assert.Equal(14, r.Played));
            game.NextSeason();

            // the new season has its own table, and the one behind it is still there to read
            Assert.Equal([2027, 2026], game.Seasons());
            Assert.All(game.Table(), r => Assert.Equal(0, r.Played));
            var before = game.Table(season: 2026);
            Assert.Equal(played.Select(r => (r.ClubId, r.Points, r.Position)), before.Select(r => (r.ClubId, r.Points, r.Position)));
            Assert.Equal(14, game.Fixtures(clubs[3], season: 2026).Count(f => f.HomeGoals != null));

            // and the season says what it did: who won it, with the champions named
            var outcome = game.SeasonOutcome(game.Info().CompetitionId!.Value, 2026);
            Assert.True(outcome.Finished);
            var champion = Assert.Single(outcome.Rows, r => r.Kind == CareerGame.OutcomeKinds.Champion);
            Assert.Equal(played.First(r => r.Position == 1).ClubId, champion.ClubId);
            // nothing is settled for the season still being played
            Assert.False(game.SeasonOutcome(game.Info().CompetitionId!.Value).Finished);
        }
    }

    [Fact]
    public void Transfers_need_the_window_a_fair_fee_and_the_budget()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[7], season: 2026, seed: 7);
            var target = game.Search(null, Positions.CF, null, null, null).First(t => t.ClubId == clubs[0]);
            var card = game.Player(target.Id);
            Assert.False(card.Yours);

            var low = game.Offer(target.Id, card.Asking!.Value / 3);
            Assert.Equal("rejected", low.Answer);
            var close = game.Offer(target.Id, (long)(card.Asking.Value * 0.8));
            Assert.Equal("countered", close.Answer);
            Assert.Throws<InvalidOperationException>(() => game.Offer(target.Id, game.Club().Finances.TransferBudget + 1));

            var budget = game.Club().Finances.TransferBudget;
            var yes = game.Offer(target.Id, card.Asking.Value);
            Assert.Equal("accepted", yes.Answer);
            Assert.True(game.Player(target.Id).Yours);
            Assert.Equal(budget - card.Asking.Value, game.Club().Finances.TransferBudget);
            Assert.Contains(db.EditLog(), e => e.Origin == "career" && e.EntityId == target.Id && e.Field == "club_id");
            Assert.Single(game.Transfers());

            game.Release(target.Id);
            Assert.Null(game.Player(target.Id).ClubId);

            game.End();
            Assert.False(game.Info().Started);
        }
    }

    [Fact]
    public void Players_get_contracts_and_sign_new_ones_on_their_terms()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
            var squad = game.SquadList();
            Assert.All(squad, p => Assert.NotNull(p.ContractEnds));
            Assert.Equal(3, squad.Count(p => p.Status == SquadStatus.Key));
            Assert.All(squad, p => Assert.NotNull(p.Potential));
            // the bill is the players' wages and the staff's (docs/training-and-staff.md)
            Assert.Equal(game.Club().Finances.WageBill, squad.Sum(p => p.Wage) + game.Staff().Mine.Sum(m => m.Wage));

            var young = game.Player(squad.Where(p => p.Age <= 25).OrderBy(p => p.ContractEnds).First().Id);
            var terms = young.Terms!;
            Assert.True(terms.Renewal);
            Assert.Throws<InvalidOperationException>(() => game.Renew(young.Id, terms.Wage - 1000, terms.MaxYears));
            // the seasons he signs for are added to the deal he has, not counted from this one
            var ran = int.Parse(young.Contract!.Ends[..4], System.Globalization.CultureInfo.InvariantCulture);
            var renewed = game.Renew(young.Id, terms.Wage, terms.MaxYears);
            Assert.Equal($"{ran + terms.MaxYears}-06-30", renewed.Contract!.Ends);
            Assert.Equal(terms.Wage, renewed.Contract.Wage);

            // to join you he asks more than he earns now
            var target = game.Player(game.Search(null, null, null, null, null).Last(t => t.ClubId == clubs[0] && t.Age < 30).Id);
            Assert.True(target.Terms!.Wage > target.Contract!.Wage);
            var cheap = game.Offer(target.Id, target.Asking!.Value, target.Terms.Wage / 2, 2);
            Assert.Equal("terms", cheap.Answer);
            Assert.False(game.Player(target.Id).Yours);
            Assert.Equal("accepted", game.Offer(target.Id, target.Asking.Value, target.Terms.Wage, 2).Answer);
            Assert.Equal((clubs[2], "2028-06-30"), (game.Player(target.Id).ClubId!.Value, game.Player(target.Id).Contract!.Ends));

            // releasing him pays off half of what's left
            var balance = game.Club().Finances.Balance;
            game.Release(target.Id);
            Assert.True(game.Club().Finances.Balance < balance);
        }
    }

    [Fact]
    public void Over_a_season_players_grow_and_age_clubs_trade_and_contracts_run_out()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            // the made-up league's oldest are 36, and most men play on to 38: make them old enough to stop
            db.Connection.Execute("UPDATE player SET birth_date = '1985-03-01' WHERE birth_date LIKE '1990%'");
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 11);
            var before = db.Connection.Rows<(long Id, long Level, string Birth)>("SELECT id, level, birth_date FROM player")
                .ToDictionary(p => p.Id, p => (p.Level, p.Birth));
            var ending = db.Connection.Rows<long>("SELECT player_id FROM contract WHERE ends <= '2027-06-30'");
            Assert.NotEmpty(ending);

            for (var guard = 0; guard < 100; guard++)
            {
                var step = game.Continue();
                if (step.Stopped == "season-end") { TheYear.Finish(game); break; }
                if (step.Stopped == "match") game.Simulate(game.NextToPlay(clubs[3])!.Value);
            }

            // other clubs signed players from each other
            var deals = db.Connection.Rows<(long? From, long? To)>("SELECT from_club_id, to_club_id FROM transfer");
            Assert.Contains(deals, d => d.From != null && d.To != null && d.To != clubs[3]);
            Assert.Contains(game.Inbox(), m => m.Subject == "Transfer news");

            // the young got better, the old worse, and the oldest retired. How much better depends on
            // the minutes the managers give them, so it is the direction that is held to, not a figure
            var after = db.Connection.Rows<(long Id, long Level)>("SELECT id, level FROM player").ToDictionary(p => p.Id, p => p.Level);
            var ageOf = (long id) => 2026 - int.Parse(before[id].Birth[..4]);
            Assert.True(before.Keys.Where(id => ageOf(id) <= 19).Average(id => after[id] - before[id].Level) > 0.3);
            Assert.True(before.Keys.Where(id => ageOf(id) >= 33).Average(id => after[id] - before[id].Level) < -0.5);
            Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player_growth WHERE retired = 1") > 0);
            Assert.Contains(db.EditLog(), e => e.Origin == "career" && e.Field == "finishing");

            // no contract that ended is still running
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("""
                SELECT count(*) FROM contract k JOIN player p ON p.id = k.player_id WHERE p.club_id = k.club_id AND k.ends <= '2027-06-30'
                """));
            Assert.Contains(game.Inbox(), m => m.Subject.EndsWith("end this summer"));

            game.NextSeason();
            Assert.All(game.SquadList(), p => Assert.NotNull(p.ContractEnds));
        }
    }

    [Fact]
    public void A_bid_for_your_player_can_be_taken()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[1], season: 2026, seed: 7);
            var player = game.SquadList().First(p => p.Status == SquadStatus.Rotation);
            db.Connection.Execute("""
                INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires) VALUES ('2026-07-01', @player, @buyer, 2000000, 'pending', '2026-07-08')
                """, new { player = player.Id, buyer = clubs[5] });
            var offer = Assert.Single(game.Offers());
            var balance = game.Club().Finances.Balance;
            game.AcceptOffer(offer.Id);
            Assert.Equal(clubs[5], game.Player(player.Id).ClubId);
            Assert.Equal(balance + 2_000_000, game.Club().Finances.Balance);
            Assert.Empty(game.Offers());
            Assert.Throws<InvalidOperationException>(() => game.RejectOffer(offer.Id));
        }
    }

    /// <summary>
    /// Asking a bidding club for more than it offered. What it will go to is its own (it is drawn
    /// in TransferRules.Ceiling from the player, the club and the day), so what is checked here is
    /// what holds whatever that comes to: an ask under the floor is paid, a silly one ends the
    /// talks, and asking for no more than they offered is not an ask at all.
    /// </summary>
    [Fact]
    public void A_bid_for_your_player_can_be_haggled_up()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[1], season: 2026, seed: 7);
            var player = game.SquadList().First(p => p.Status == SquadStatus.Rotation);
            // a long deal, so his price is what he is worth: the time left on a contract (FeeValue) is
            // FeeValueTests' business, not this one's
            db.Connection.Execute("UPDATE contract SET ends = '2030-06-30' WHERE player_id = @id", new { id = player.Id });
            // the buyer has money to burn, so what it will pay is what it makes of the player
            db.Connection.Execute("UPDATE career_club SET transfer_budget = 1000000000 WHERE club_id = @buyer", new { buyer = clubs[5] });
            var value = game.Player(player.Id).Value;

            long Bid(long fee)
            {
                db.Connection.Execute("""
                    INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires)
                    VALUES ('2026-07-01', @player, @buyer, @fee, 'pending', '2026-07-08')
                    """, new { player = player.Id, buyer = clubs[5], fee });
                return game.Offers().Single().Id;
            }

            // asking for no more than they have offered is not an ask at all
            var first = Bid(value / 2);
            Assert.Throws<InvalidOperationException>(() => game.CounterOffer(first, value / 2));

            // far past anything a club would pay for anyone, and they are gone
            var walked = game.CounterOffer(first, value * 20);
            Assert.Equal("withdrawn", walked.Answer);
            Assert.Empty(game.Offers());

            // under the floor of what any buyer would go to, so it is paid whoever they are
            var second = Bid(value / 2);
            var balance = game.Club().Finances.Balance;
            var asked = Economy.Round(value * 0.74);
            var paid = game.CounterOffer(second, asked);
            Assert.Equal("paid", paid.Answer);
            Assert.Equal(asked, paid.Fee);
            Assert.Equal(clubs[5], game.Player(player.Id).ClubId);
            Assert.Equal(balance + asked, game.Club().Finances.Balance);
            Assert.Empty(game.Offers());
        }
    }

    /// <summary>
    /// What a club will go to is not a multiple written down once: it moves with the player, the
    /// club and the day (TransferRules.Ceiling).
    /// </summary>
    [Fact]
    public void What_a_club_will_pay_depends_on_the_player_the_club_and_the_day()
    {
        const long value = 1_000_000, rich = 1_000_000_000;
        // the same bid, told apart by one thing at a time
        long Of(int level = 70, int strength = 70, int age = 26, int days = 60, double roll = 0.4, long budget = rich) =>
            TransferRules.Ceiling(value, budget, level, strength, age, days, roll);

        // a player who walks into their side is worth more than one who would not get in
        Assert.True(Of(level: 78) > Of(level: 70));
        Assert.True(Of(level: 70) > Of(level: 62));
        // youth is paid for; the wrong side of thirty is not
        Assert.True(Of(age: 20) > Of(age: 26));
        Assert.True(Of(age: 26) > Of(age: 33));
        // the last days of a window cost more than the first
        Assert.True(Of(days: 3) > Of(days: 60));
        // a club that would have to find the money will not stretch as far as one that has it
        Assert.True(Of(budget: rich) > Of(budget: 1_200_000));
        // and two clubs in the same position are not the same buyer
        Assert.NotEqual(Of(roll: 0.05), Of(roll: 0.95));
        // whatever it adds up to, they cannot pay what they do not have
        Assert.Equal(300_000, Of(budget: 300_000, level: 90, age: 19, days: 1, roll: 0.99));
    }

    [Fact]
    public void The_same_seed_gives_the_same_randomness_in_every_run()
    {
        Assert.Equal(Seeded.Rng(42, 1, 7).Next(), Seeded.Rng(42, 1, 7).Next());
        // the value curve is a fixed function of level and age, so the same player is worth the
        // same money in every run: about €14k at 65, €300k at 72, €35m at 81 and €200m at the
        // top, which is where the real divisions at those levels sit (docs/economy.md)
        Assert.Equal(Economy.Value(65, 25), Economy.Value(65, 25));
        Assert.InRange(Economy.Value(65, 25), 8_000, 25_000);
        Assert.InRange(Economy.Value(72, 25), 150_000, 600_000);
        Assert.InRange(Economy.Value(81, 25), 20_000_000, 50_000_000);
        Assert.InRange(Economy.Value(89, 27), 150_000_000, 250_000_000);
        // and a wage is a falling share of a value, not a fixed one: the man at the bottom is paid
        // a living wage against almost nothing, the man at the top a fraction of what he'd fetch
        Assert.True(Economy.Value(62, 27) / Economy.Wage(Economy.Value(62, 27))
                  < Economy.Value(82, 27) / Economy.Wage(Economy.Value(82, 27)));
        // and there is no least wage: a man of 40 is paid next to nothing, not a professional's floor
        Assert.InRange(Economy.Wage(Economy.Value(40, 27)), 1, Economy.WageFloor - 1);
        // and a man who has been playing asks more than one stuck in the reserves
        Assert.True(Contracts.Demand(1_000_000, 0, staying: false, 27) > Contracts.Demand(1_000_000, 0, staying: false, 27, playing: 0.2));
    }

    /// <summary>A side of eleven players at one level, plus a bench, for trying the match engine out.</summary>
    static Side Eleven(int level, TeamPlan plan, long from = 1)
    {
        var formation = Formations.ByName("4-3-3");
        var ratings = Enumerable.Repeat(2, Schemas.Positions.Length).ToArray();
        SquadPlayer Make(long id, int position) =>
            new(from + id, $"P{from + id}", from, position, level, 25, 65, ratings);
        var xi = formation.Slots.Select((slot, i) => Make(i, slot.Position)).ToList();
        var bench = Enumerable.Range(11, 7).Select(i => Make(i, i % 2 == 0 ? Positions.CMF : Positions.CF)).ToList();
        return new Side(new Lineup(formation, xi), bench, plan);
    }

    static (double Goals, double Shots, double Possession) Average(TeamPlan home, TeamPlan away, int matches = 300)
    {
        double goals = 0, shots = 0, possession = 0;
        for (var i = 0; i < matches; i++)
        {
            var r = MatchSim.Play(Eleven(70, home), Eleven(70, away, 100), new Random(i));
            goals += r.HomeGoals;
            shots += r.Stats!.HomeShots;
            possession += r.Stats.HomePossession;
        }
        return (goals / matches, shots / matches, possession / matches);
    }

    [Fact]
    public void A_match_comes_out_looking_like_football()
    {
        var (goals, shots, possession) = Average(TeamPlan.Default, TeamPlan.Default);
        Assert.InRange(goals, 1.1, 2.1);
        Assert.InRange(shots, 7, 18);
        Assert.InRange(possession, 45, 55);

        // the better side wins more often than not: sixteen levels is five divisions in this
        // database, so nearly always, with the odd upset left in (docs/match-engine.md)
        // a thousand matches, not two hundred: at 99% two hundred seeds go without an upset one time in six
        var wins = 0;
        for (var i = 0; i < 1000; i++)
        {
            var r = MatchSim.Play(Eleven(78, TeamPlan.Default), Eleven(62, TeamPlan.Default, 100), new Random(i));
            if (r.HomeGoals > r.AwayGoals) wins++;
        }
        Assert.InRange(wins, 750, 997);
    }

    [Fact]
    public void A_knockout_tie_is_never_left_level()
    {
        var drawn = 0;
        var toExtraTime = 0;
        var toPenalties = 0;
        for (var i = 0; i < 200; i++)
        {
            var r = MatchSim.Play(Eleven(70, TeamPlan.Default), Eleven(70, TeamPlan.Default, 100), new Random(i),
                rules: TieRules.ExtraTimeThenPenalties);
            // somebody always goes through, on the goals or on the kicks
            Assert.NotNull(r.Winner);
            if (r.HomePens != r.AwayPens) toPenalties++;
            else Assert.NotEqual(r.HomeGoals, r.AwayGoals);
            if (r.Players.Any(p => p.MinuteOff > 90)) toExtraTime++;
            if (r.HomeGoals == r.AwayGoals && r.HomePens == r.AwayPens) drawn++;
        }
        Assert.Equal(0, drawn);
        // level at ninety is common enough that both extra time and shoot-outs turn up
        Assert.True(toExtraTime > 20, $"only {toExtraTime} of 200 ties went to extra time");
        Assert.True(toPenalties > 5, $"only {toPenalties} of 200 ties went to penalties");

        // a league match is still allowed to be a draw
        var draws = 0;
        for (var i = 0; i < 100; i++)
        {
            var r = MatchSim.Play(Eleven(70, TeamPlan.Default), Eleven(70, TeamPlan.Default, 100), new Random(i));
            Assert.Equal(0, r.HomePens);
            if (r.HomeGoals == r.AwayGoals) draws++;
        }
        Assert.True(draws > 0);
    }

    [Fact]
    public void The_instructions_change_how_a_match_goes()
    {
        var attacking = Average(new TeamPlan(Mentality.VeryAttacking, Pressing.High, DefensiveLine.High), TeamPlan.Default);
        var defensive = Average(new TeamPlan(Mentality.VeryDefensive, Pressing.Low, DefensiveLine.Deep), TeamPlan.Default);
        Assert.True(attacking.Goals > defensive.Goals, $"attacking {attacking.Goals:0.00} should outscore defensive {defensive.Goals:0.00}");
        Assert.True(attacking.Shots > defensive.Shots);

        // keeping the ball is a midfield matter, not an attacking one
        var shortPassing = Average(new TeamPlan(Passing: PassingStyle.Short, Pressing: Pressing.High), TeamPlan.Default);
        var direct = Average(new TeamPlan(Passing: PassingStyle.Direct, Pressing: Pressing.Low), TeamPlan.Default);
        Assert.True(shortPassing.Possession > direct.Possession + 3,
            $"short passing {shortPassing.Possession:0.0}% should beat direct {direct.Possession:0.0}%");
    }

    [Fact]
    public void A_match_played_in_pieces_comes_out_the_same_as_one_played_at_once()
    {
        var players = new Dictionary<long, SquadPlayer>();
        Side Both(long from) { var s = Eleven(70, TeamPlan.Default, from); foreach (var p in s.Lineup.Filled.Select(x => x.Player).Concat(s.Bench)) players[p.Id] = p; return s; }
        var home = Both(1);
        var away = Both(100);
        Random Rng(int minute) => Seeded.Rng(7, 20 + minute, 42);

        var whole = MatchEngine.Start(42, home, away);
        MatchEngine.Play(whole, 90, players, Rng);

        var pieces = MatchEngine.Start(42, home, away);
        for (var m = 5; m <= 90; m += 5) MatchEngine.Play(pieces, m, players, Rng);

        Assert.Equal(whole.HomeGoals, pieces.HomeGoals);
        Assert.Equal(whole.AwayGoals, pieces.AwayGoals);
        Assert.Equal(whole.Feed.Count, pieces.Feed.Count);
    }

    [Fact]
    public void Every_match_records_each_players_part_and_its_consequences()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[4], season: 2026, seed: 3);
            for (var guard = 0; guard < 100; guard++)
            {
                var step = game.Continue();
                if (step.Stopped == "season-end") { TheYear.Finish(game); break; }
                if (step.Stopped == "match") game.Simulate(game.NextToPlay(clubs[4])!.Value);
            }

            var conn = db.Connection;
            // 11 starters a side, and subs on for players who went off
            Assert.Equal(0, conn.ExecuteScalar<long>("""
                SELECT count(*) FROM (SELECT fixture_id, club_id, sum(started) AS s FROM player_match GROUP BY fixture_id, club_id) WHERE s <> 11
                """));
            Assert.True(conn.ExecuteScalar<long>("SELECT count(*) FROM player_match WHERE started = 0") > 56 * 3);
            // every goal has its scorer's line, and the lines add up to the score
            Assert.Equal(conn.ExecuteScalar<long>("SELECT sum(home_goals + away_goals) FROM fixture"), conn.ExecuteScalar<long>("SELECT sum(goals) FROM player_match"));
            Assert.InRange(conn.ExecuteScalar<double>("SELECT avg(rating) FROM player_match"), 6.0, 7.0);
            Assert.True(conn.ExecuteScalar<long>("SELECT count(*) FROM match_event WHERE kind = 'yellow'") > 50);
            Assert.True(conn.ExecuteScalar<long>("SELECT count(*) FROM match_event WHERE kind = 'injury'") > 0);

            var leaders = game.Leaders();
            Assert.True(leaders.First().Rating >= leaders.Last().Rating);
            Assert.Contains(game.Awards(), a => a.Award == CareerGame.PlayerOfTheSeason);
            Assert.Equal(11, game.Awards().Count(a => a.Award == CareerGame.TeamOfTheSeason));
            Assert.Contains(game.Awards(), a => a.Award.StartsWith("Player of the month"));
            Assert.Contains(game.SquadList(), p => p.Apps >= 12 && p.Minutes > 900 && p.Rating != null);
        }
    }

    [Fact]
    public void The_subs_are_listed_by_position_from_the_keeper_forwards()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[4], season: 2026, seed: 3);
            var t = game.Tactics()!;
            // name the bench backwards, forwards first: it still reads from the keeper forwards
            var named = t.Subs!.OrderByDescending(p => Array.IndexOf(Positions.Names, p.Position)).Select(p => (long?)p.Id).ToList();
            var subs = game.SetTactics(t.Formation, t.Slots.Select(s => s.Player?.Id).ToList(), named).Subs!;
            Assert.Equal(named.Count, subs.Count);
            var order = subs.Select(p => Array.IndexOf(Positions.Names, p.Position)).ToList();
            Assert.Equal(order.Order().ToList(), order);
        }
    }

    [Fact]
    public void Injured_and_banned_players_are_left_out_and_the_tired_rotate()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[4], season: 2026, seed: 3);
            var xi = game.Tactics().Slots.Select(s => s.Player!.Id).ToList();
            db.Connection.Execute("""
                INSERT INTO player_state (player_id, injury, injured_until) VALUES (@a, 'Hamstring strain', '2026-09-01');
                INSERT INTO player_state (player_id, banned) VALUES (@b, 1);
                """, new { a = xi[5], b = xi[9] });
            var now = game.Tactics().Slots.Select(s => s.Player!.Id).ToList();
            Assert.DoesNotContain(xi[5], now);
            Assert.DoesNotContain(xi[9], now);
            Assert.Contains(game.SquadList(), p => p.Id == xi[5] && p.Unavailable!.StartsWith("Hamstring"));

            // the ban is served by missing the next match. The career stops for anything worth
            // stopping for on the way — a knock in training, a bid — so it is carried on to the
            // match day rather than assumed to land on it in one press (CareerGame.Importance).
            for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
            game.Simulate(game.NextToPlay(clubs[4])!.Value);
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT banned FROM player_state WHERE player_id = @b", new { b = xi[9] }));
            Assert.True(db.Connection.ExecuteScalar<double>("SELECT min(fitness) FROM player_state") < 90);
        }
    }

    /// <summary>A game folder with Sider, and game tables with one club of 40 players to copy.</summary>
    static (string Game, string Tables) FakeGame(TempDir tmp)
    {
        var sider = tmp.Sub("FL26/SiderAddons");
        File.WriteAllText(Path.Combine(sider, "sider.ini"), "lua.enabled = 1\r\ncpk.root = \".\\livecpk\\Kits\"\r\n");
        var tables = tmp.Sub("tables");
        var teams = new PesTable("Team", TeamRec.Size, new byte[TeamRec.Size]);
        Bin.PutU32(teams.Record(0), TeamRec.Id, 100);
        var players = new PesTable("Player", PlayerRec.Size, []);
        var assignments = new PesTable("PlayerAssignment", AssignmentRec.Size, []);
        for (uint i = 0; i < 40; i++)
        {
            var p = new byte[PlayerRec.Size];
            Bin.PutU32(p, PlayerRec.Id, 1000 + i);
            players.Append(p);
            var a = new byte[AssignmentRec.Size];
            Bin.PutU32(a, AssignmentRec.EntryId, 1 + i);
            Bin.PutU32(a, AssignmentRec.Player, 1000 + i);
            Bin.PutU32(a, AssignmentRec.Team, 100);
            Bin.PutU32(a, AssignmentRec.Pack, SlotInstaller.Pack((int)i, (int)i + 1));
            assignments.Append(a);
        }
        foreach (var t in new[] { teams, players, assignments }) PesDb.Save(tables, t);
        return (Path.GetDirectoryName(sider)!, tables);
    }

    [Fact]
    public void The_game_link_installs_exports_a_match_and_takes_its_result_back()
    {
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var (gameDir, tables) = FakeGame(tmp);
            var install = SlotInstaller.Install(db, gameDir, tables);
            var config = install.Config;
            Assert.Equal((101u, 102u), (config.HomeTeam, config.AwayTeam));
            Assert.Equal(40, config.AwayPlayers.Count);
            var ini = File.ReadAllText(Path.Combine(config.SiderDir, "sider.ini"));
            Assert.True(ini.IndexOf("_FL26Career", StringComparison.Ordinal) < ini.IndexOf("Kits", StringComparison.Ordinal));
            Assert.Contains("lua.module = \"fl26career.lua\"", ini);
            Assert.True(File.Exists(Path.Combine(config.SiderDir, "modules", "fl26career.lua")));

            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 5);
            // on to the match day, through whatever the career stops for on the way
            for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
            var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);
            var export = new MatchExporter(db).Export(fixture.Id);
            Assert.Equal(11, export.Home.Xi.Count);
            Assert.Contains("fixture = \"" + fixture.Id + "\"", File.ReadAllText(config.NextMatchFile));
            var team = PesDb.Load(config.TablesDir, "Team");
            Assert.Equal(fixture.Home, Bin.CStr(team.Record(1).Slice(TeamRec.Name, TeamRec.NameLen)));
            var slotNames = PesDb.Load(config.TablesDir, "Player");
            var first = slotNames.Record(40);
            Assert.Equal(game.MatchSquads(fixture.Id).Home.Players[0].Name, Bin.CStr(first.Slice(PlayerRec.Name, PlayerRec.NameLen)));

            // the match runner's squad file: the slot ids, in squad order, with what the game needs of each player
            using (var squad = System.Text.Json.JsonDocument.Parse(File.ReadAllText(config.SquadFile)))
            {
                var root = squad.RootElement;
                Assert.Equal(fixture.Id.ToString(), root.GetProperty("fixture").GetString());
                Assert.Equal(config.ResultsDir, root.GetProperty("results_dir").GetString());
                Assert.Equal(101u, root.GetProperty("home_team").GetUInt32());
                var home = root.GetProperty("home").GetProperty("players").EnumerateArray().ToList();
                // every slot is written, whatever the size of the squad
                Assert.Equal(RunnerSquad.SideSize, home.Count);
                Assert.Equal(config.HomePlayers[0], home[0].GetProperty("id").GetUInt32());
                Assert.Equal(0, home[0].GetProperty("pos").GetInt32());
                Assert.All(home, p => Assert.Equal(25, p.GetProperty("abil").GetArrayLength()));
                Assert.All(home, p => Assert.InRange(p.GetProperty("pos").GetInt32(), 0, 12));
            }

            // the module's file: the home XI's first player scored twice, in the game's ids
            var scorer = config.HomePlayers[10];
            File.WriteAllText(Path.Combine(config.ResultsDir, fixture.Id + ".json"), $$"""
                { "version": 1, "fixture": "{{fixture.Id}}", "home_team": 101, "away_team": 102, "home_score": 2, "away_score": 0,
                  "players": [ { "player": {{scorer}}, "team": 101, "started": true, "minute_on": 0, "minute_off": 90,
                                 "goals": 2, "assists": 0, "yellow": 1, "red": 0, "injured": false, "rating": 8.4 } ],
                  "events": [ { "minute": 12, "type": "goal", "team": 101, "player": {{scorer}} },
                              { "minute": 70, "type": "goal", "team": 101, "player": {{scorer}} },
                              { "minute": 40, "type": "yellow", "team": 101, "player": {{scorer}} } ],
                  "team_stats": { "home": { "possession": 54, "shots": 9, "shots_on_target": 4, "fouls": 7, "corners": 5 },
                                  "away": { "possession": 46, "shots": 3, "shots_on_target": 1, "fouls": 11, "corners": 2 } },
                  "shots": 14 }
                """);
            var outcome = Assert.Single(new ResultImporter(db).ImportAll());
            Assert.True(outcome.Imported, outcome.Message);
            var match = game.Match(fixture.Id);
            Assert.Equal((2, 0, "fl26-detail"), (match.Fixture.HomeGoals!.Value, match.Fixture.AwayGoals!.Value, match.Fixture.PlayedBy!));
            var ours = game.MatchSquads(game.Fixtures(clubs[2]).First(f => f.HomeGoals == null).Id);
            var line = Assert.Single(match.Players);
            Assert.Equal((2, 8.4, 1), (line.Goals, line.Rating!.Value, line.Yellow));
            // the game's own team statistics are the match report's
            Assert.Equal((54.0, 9, 3, 4, 1, 5, 2, 7, 11), (match.Stats!.HomePossession, match.Stats.HomeShots, match.Stats.AwayShots, match.Stats.HomeOnTarget,
                match.Stats.AwayOnTarget, match.Stats.HomeCorners, match.Stats.AwayCorners, match.Stats.HomeFouls, match.Stats.AwayFouls));
            Assert.Empty(Directory.GetFiles(config.ResultsDir, "*.json"));

            // a file for teams that aren't the slots stays, with the reason
            File.WriteAllText(Path.Combine(config.ResultsDir, "wrong.json"), """{ "version": 1, "fixture": "1", "home_team": 5, "away_team": 6, "home_score": 1, "away_score": 1 }""");
            var wrong = Assert.Single(new ResultImporter(db).ImportAll());
            Assert.False(wrong.Imported);
            Assert.Contains("Career Home", wrong.Message);
        }
    }
}
