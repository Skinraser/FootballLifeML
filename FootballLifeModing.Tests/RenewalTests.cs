using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// A player's answer to a new contract (Sim/Renewal.cs) and the talks every club but yours holds
/// with the men it needs as their deals run down (CareerGame.Renewals, docs/contracts.md part 2).
/// </summary>
public class RenewalTests
{
    static readonly Personality Ordinary = new(10, 10, 10, 10, 10);
    static readonly Personality Ambitious = new(19, 10, 10, 10, 10);
    static readonly Personality Content = new(3, 10, 10, 10, 10);
    static readonly Personality Disloyal = new(10, 2, 10, 10, 10);

    /// <summary>A regular who plays what his level expects, offered what he asks, with nowhere else to go.</summary>
    static RenewalTalk Happy() => new(Played: 0.85, Expects: 0.85, AboveClub: 0, Offer: 10_000, Demand: 10_000, Age: 27, Wanted: false, LastWindow: false);

    [Fact]
    public void A_man_who_plays_and_is_paid_what_he_asks_signs()
    {
        Assert.Equal(RenewalAnswer.Signs, Renewal.Answer(Ordinary, Happy()).Answer);
    }

    [Fact]
    public void A_man_who_is_not_playing_wants_first_team_football()
    {
        // he is good enough to start here and plays a third of the minutes
        var (answer, reason) = Renewal.Answer(Ambitious, Happy() with { Played = 0.35 });
        Assert.Equal(RenewalAnswer.Refuses, answer);
        Assert.Equal(RenewalReason.Minutes, reason);
    }

    [Fact]
    public void Being_better_than_the_side_matters_only_to_an_ambitious_man()
    {
        var talk = Happy() with { AboveClub = 6, Wanted = true };
        Assert.Equal(RenewalAnswer.Signs, Renewal.Answer(Content, talk).Answer);
        var (answer, reason) = Renewal.Answer(Ambitious, talk);
        Assert.NotEqual(RenewalAnswer.Signs, answer);
        Assert.Equal(RenewalReason.StepUp, reason);
    }

    [Fact]
    public void An_offer_well_short_of_what_he_asks_is_turned_down()
    {
        var (answer, reason) = Renewal.Answer(Ordinary, Happy() with { Offer = 6_000 });
        Assert.Equal(RenewalAnswer.Refuses, answer);
        Assert.Equal(RenewalReason.Wages, reason);
    }

    [Fact]
    public void A_man_with_little_to_keep_him_waits_to_see_what_else_there_is()
    {
        // nothing wrong here, but he has no attachment to the club and clubs that would have him
        var (answer, reason) = Renewal.Answer(Disloyal, Happy() with { Wanted = true, Offer = 9_000 });
        Assert.NotEqual(RenewalAnswer.Signs, answer);
        Assert.Equal(RenewalReason.Options, reason);
    }

    [Fact]
    public void In_the_last_window_waiting_is_no_longer_an_answer()
    {
        // the same talk that left him waiting, with no window left before his deal ends
        var talk = Happy() with { Wanted = true, Offer = 9_000 };
        var early = Renewal.Answer(Disloyal, talk).Answer;
        var last = Renewal.Answer(Disloyal, talk with { LastWindow = true }).Answer;
        Assert.Equal(RenewalAnswer.Waits, early);
        Assert.NotEqual(RenewalAnswer.Waits, last);
    }

    [Fact]
    public void An_older_man_wants_to_know_where_he_will_be_next_year()
    {
        // a little short of what he asks: at 27 he holds out, at 33 he takes it
        var talk = Happy() with { Offer = 9_000 };
        Assert.NotEqual(RenewalAnswer.Signs, Renewal.Answer(Ordinary, talk).Answer);
        Assert.Equal(RenewalAnswer.Signs, Renewal.Answer(Ordinary, talk with { Age = 33 }).Answer);
    }

    [Fact]
    public void A_club_goes_as_far_towards_his_demand_as_it_needs_him()
    {
        // it would pay 10,000 for a man in his place and he asks 14,000
        Assert.Equal(14_000, Renewal.Offer(10_000, 14_000, SquadRole.Starter, 27));
        Assert.Equal(12_000, Renewal.Offer(10_000, 14_000, SquadRole.Cover, 27));
        Assert.Equal(10_000, Renewal.Offer(10_000, 14_000, SquadRole.Prospect, 27));
        // and never more than he asked
        Assert.Equal(10_000, Renewal.Offer(10_000, 8_000, SquadRole.Starter, 27));
    }

    [Fact]
    public void Past_his_prime_a_man_gets_less_of_the_rise_he_asks_for()
    {
        Assert.Equal(12_000, Renewal.Offer(10_000, 14_000, SquadRole.Starter, 31));
        Assert.Equal(10_000, Renewal.Offer(10_000, 14_000, SquadRole.Starter, 33));
        // and the club no longer keeps him on what he earns: it opens below it, a little at a time
        Assert.Equal(20_000, Renewal.Keeps(20_000, 29));
        Assert.True(Renewal.Keeps(20_000, 33) < Renewal.Keeps(20_000, 31));
        Assert.True(Renewal.Keeps(20_000, 35) < Renewal.Keeps(20_000, 33));
    }

    [Fact]
    public void Past_his_prime_his_pay_comes_down_a_little_at_a_time()
    {
        // a range for each age, never a cliff: 85-90% at 33 and 34, 75-80% at 35 and 36
        Assert.Equal((0.85, 0.90), Contracts.PastPrime(33));
        Assert.Equal((0.75, 0.80), Contracts.PastPrime(35));
        Assert.True(Contracts.PastPrime(31).Floor >= 0.95);
        // he asks for the top of it, and a club that needs him opens there, one that does not lower
        Assert.Equal(180_000, Contracts.Demand(1, 200_000, staying: true, 33));
        Assert.Equal(180_000, Renewal.Keeps(200_000, 33, SquadRole.Starter));
        Assert.Equal(170_000, Renewal.Keeps(200_000, 33, SquadRole.Surplus));
        // so a man in the side signs, which a 25% cut did not let him do
        var demand = Renewal.Demand(Ordinary, 1, 200_000, 33);
        var offer = Renewal.Offer(Renewal.Keeps(200_000, 33, SquadRole.Starter), demand, SquadRole.Starter, 33);
        Assert.Equal(RenewalAnswer.Signs, Renewal.Answer(Ordinary, Happy() with { Offer = offer, Demand = demand, Age = 33 }).Answer);
    }

    [Fact]
    public void A_star_still_at_the_top_takes_no_cut()
    {
        // 83 at his best and still 81 at 34: he is paid what he was, and gets the rise he asks for
        Assert.True(Contracts.Star(81, 84, 34));
        Assert.False(Contracts.Star(79, 86, 34));
        Assert.False(Contracts.Star(81, 82, 34));
        Assert.Equal(200_000, Renewal.Keeps(200_000, 34, SquadRole.Cover, star: true));
        Assert.Equal(200_000, Contracts.Demand(1, 200_000, staying: true, 34, star: true));
        Assert.Equal(14_000, Renewal.Offer(10_000, 14_000, SquadRole.Starter, 34, star: true));
    }

    [Fact]
    public void A_man_asks_most_in_his_prime()
    {
        // the same worth and place: at 27 he asks more than at 22 or at 34
        var prime = Contracts.Demand(5_000_000, 0, staying: false, 27);
        Assert.True(prime > Contracts.Demand(5_000_000, 0, staying: false, 22));
        Assert.True(prime > Contracts.Demand(5_000_000, 0, staying: false, 34));
        // and past it he asks a smaller rise on what he has
        Assert.True(Contracts.Demand(1, 200_000, staying: true, 34) < Contracts.Demand(1, 200_000, staying: true, 28));
    }

    [Fact]
    public void A_free_agent_nobody_signs_comes_down_in_what_he_asks()
    {
        var fresh = Contracts.Demand(5_000_000, 0, staying: false, 27, months: 0);
        var later = Contracts.Demand(5_000_000, 0, staying: false, 27, months: 4);
        var long_ = Contracts.Demand(5_000_000, 0, staying: false, 27, months: 24);
        Assert.True(later < fresh);
        Assert.True(long_ < later);
        // but not below what he would rather stop than play for
        Assert.True(long_ >= fresh * 0.43);  // 45%, give or take the rounding of both
    }

    [Fact]
    public void A_free_agent_long_without_a_club_still_asks_the_clubs_least()
    {
        // a poor league, where the going rate for him is next to nothing and the floor is what he is paid
        var poor = new Pay(0.03, Base: 39, Typical: 23_000);
        var least = poor.Floor(900_000);
        var waited = Contracts.Demand(900_000, 0, staying: false, 31, months: 12, scale: poor);
        Assert.True(least > 0);
        Assert.True(waited >= least, $"asks €{waited}, the club's least is €{least}");
    }

    [Fact]
    public void What_he_asks_is_his_own_worth_and_only_partly_the_clubs_league()
    {
        // a 66 of 31, priced where men of his level play (a fifth of the world's rate), joining a
        // league that pays 3% of it: he comes some of the way down, not all of it
        var value = Economy.Value(66, 31);
        var poor = new Pay(0.03);
        var own = Contracts.Demand(value, 0, staying: false, 31, scale: new Pay(0.2));
        var there = Contracts.Demand(value, 0, staying: false, 31, scale: poor, market: 0.2);
        var allTheWay = Contracts.Demand(value, 0, staying: false, 31, scale: poor);
        Assert.True(there < own);
        Assert.True(there > 2 * allTheWay, $"asks €{there}; at the club's own rate €{allTheWay}");
        // a richer league he takes most of the way up
        var rich = Contracts.Demand(value, 0, staying: false, 31, scale: new Pay(1.0), market: 0.2);
        Assert.True(rich > own * 2);
        // the longer without a club, and the less he has played, the less he asks
        Assert.True(Contracts.Demand(value, 0, staying: false, 31, months: 8, scale: poor, market: 0.2) < there);
        Assert.True(Contracts.Demand(value, 0, staying: false, 31, scale: poor, market: 0.2, playing: 0.1) < there);
        // and a man stuck in the reserves asks no rise to move
        Assert.Equal(1_000, Contracts.Demand(1, 1_000, staying: false, 27, playing: 0));
    }

    // ---- the talks in a career ----

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 4);
        return (tmp, db, game, clubs);
    }

    /// <summary>Every senior contract of a club running out at the end of the season.</summary>
    static void AllEnding(WorldDb db, long club) =>
        db.Connection.Execute("UPDATE contract SET ends = '2027-06-30' WHERE club_id = @club", new { club });

    [Fact]
    public void Every_man_another_club_needs_is_talked_to_and_a_signing_moves_his_deal_on()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var club = clubs[5];
        AllEnding(db, club);

        var day = new DateOnly(2027, 1, 4);
        var plan = game.PlanOf(club, day);
        game.RenewalTalks(day);

        var talks = db.Connection.Query<(long Player, string Answer)>(
            "SELECT player_id, answer FROM career_renewal WHERE club_id = @club", new { club }).ToDictionary(x => x.Player, x => x.Answer);
        // every man it needs was talked to, and nobody it does not
        Assert.All(plan.Where(p => SquadPlan.Needed(p.Value)), p => Assert.True(talks.ContainsKey(p.Key), $"{p.Key} ({p.Value}) was not talked to"));
        Assert.All(plan.Where(p => !SquadPlan.Needed(p.Value)), p => Assert.False(talks.ContainsKey(p.Key), $"{p.Key} is surplus and was offered a deal"));
        // and a man who signed has a deal that runs past this summer; one who did not still ends in it
        foreach (var (player, answer) in talks)
        {
            var ends = db.Connection.ExecuteScalar<string>("SELECT ends FROM contract WHERE player_id = @player", new { player });
            if (answer == "signed") Assert.True(string.CompareOrdinal(ends, "2027-06-30") > 0, $"{player} signed but his deal still ends {ends}");
            else Assert.Equal("2027-06-30", ends);
        }
    }

    [Fact]
    public void A_man_is_asked_once_a_window_and_your_own_players_not_at_all()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        AllEnding(db, clubs[5]);
        AllEnding(db, clubs[2]);

        game.RenewalTalks(new DateOnly(2027, 1, 4));
        var first = db.Connection.Query<(long Player, string Talked)>("SELECT player_id, talked_on FROM career_renewal").ToList();
        game.RenewalTalks(new DateOnly(2027, 1, 11));
        var second = db.Connection.Query<(long Player, string Talked)>("SELECT player_id, talked_on FROM career_renewal").ToList();

        // a man talked to on the first Monday is not asked again on the second (others may have come
        // due in the week between, as the year ahead moves on with the calendar)
        Assert.NotEmpty(first);
        var then = second.ToDictionary(x => x.Player, x => x.Talked);
        Assert.All(first, x => Assert.Equal(x.Talked, then[x.Player]));
        var yours = db.Connection.Query<long>("SELECT id FROM player WHERE club_id = @club", new { club = clubs[2] }).ToHashSet();
        Assert.DoesNotContain(first, x => yours.Contains(x.Player));
    }

    [Fact]
    public void A_man_his_club_would_not_let_go_will_not_sign_again()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var club = clubs[5];
        AllEnding(db, club);
        var day = new DateOnly(2027, 1, 4);
        var plan = game.PlanOf(club, day);
        var man = plan.First(p => p.Value == SquadRole.Starter).Key;
        // he asked to leave in the summer and his club said no (Sim/Wishes.cs)
        db.Connection.Execute("""
            INSERT INTO career_world_request (player_id, club_id, asked_on, reason, granted) VALUES (@man, @club, '2026-07-06', 'wants a bigger club', 0)
            """, new { man, club });

        game.RenewalTalks(day);
        var (answer, reason) = db.Connection.QuerySingle<(string, string)>(
            "SELECT answer, reason FROM career_renewal WHERE player_id = @man", new { man });
        Assert.Equal("refused", answer);
        Assert.Equal(Wishes.Reason, reason);
    }

    [Fact]
    public void Outside_a_window_nobody_talks()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        AllEnding(db, clubs[5]);
        game.RenewalTalks(new DateOnly(2026, 11, 2));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_renewal"));
    }
}
