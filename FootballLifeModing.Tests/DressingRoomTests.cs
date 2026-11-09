using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The dressing room (docs/dressing-room.md): who a player is, what he feels about being here, and
/// what it costs you when he stops feeling much.
/// </summary>
public class DressingRoomTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career(int seed = 7)
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: seed);
        return (tmp, db, game, clubs);
    }

    // ---- who he is ----

    [Fact]
    public void A_personality_is_the_same_every_time_it_is_asked_for()
    {
        // it is a pure function of the career's seed and his id: nothing is written for it, so
        // every player in the world has one and none of them had to be generated
        var once = Personality.Of(12345, 999);
        var again = Personality.Of(12345, 999);
        Assert.Equal(once, again);
        // and a different career makes a different man of him
        Assert.NotEqual(once, Personality.Of(54321, 999));
    }

    [Fact]
    public void Most_players_are_ordinary_and_a_few_are_not()
    {
        var all = Enumerable.Range(1, 4000).Select(id => Personality.Of(1, id)).ToList();
        Assert.All(all, p => Assert.InRange(p.Ambition, 1, Personality.Most));
        Assert.All(all, p => Assert.InRange(p.Temperament, 1, Personality.Most));
        // a bell, not a flat draw: the middle third holds far more than a third of them
        var middle = all.Count(p => p.Determination is >= 8 and <= 13);
        Assert.True(middle > all.Count * 0.45, $"only {middle} of {all.Count} were ordinary");
        // but the edges exist, or personality would mean nothing
        Assert.Contains(all, p => p.Professionalism <= 4);
        Assert.Contains(all, p => p.Professionalism >= 17);
    }

    [Fact]
    public void A_settled_player_changes_nothing_on_the_pitch()
    {
        // this is what lets the rest of the world carry on exactly as it was: morale is only
        // written for the club you manage, and everybody else sits at the settled point
        var squad = new CareerGame(WorldDb.Open(Path.Combine(new TempDir().Path, "w.fl26db")));
        var player = new SquadPlayer(1, "A", 1, 0, 70, 25, 60, new int[14]);
        Assert.Equal(Morale.Settled, player.Morale);
        Assert.Equal(0, player.MoraleBonus, 6);
        // and a mood either way is worth about what five games of form are worth
        Assert.True(player with { Morale = 100 } is { MoraleBonus: > 1.5 });
        Assert.True(player with { Morale = 0 } is { MoraleBonus: < -1.5 });
        GC.KeepAlive(squad);
    }

    // ---- what he feels ----

    [Fact]
    public void A_player_who_never_plays_grows_unhappy_and_one_who_plays_does_not()
    {
        var who = new Personality(14, 10, 10, 10, 10);
        double benched = Morale.Settled, playing = Morale.Settled;
        for (var week = 0; week < 20; week++)
        {
            benched = Morale.AfterWeek(benched, who, 0.0, SquadStatus.Key);
            playing = Morale.AfterWeek(playing, who, 0.85, SquadStatus.Key);
        }
        Assert.True(benched < Morale.Unrest, $"a key player left out all season was only {benched:0}");
        Assert.True(playing >= Morale.Settled, $"a key player who played was {playing:0}");
        // and what his standing expects is the whole of it: the same minutes suit a backup
        double backup = Morale.Settled;
        for (var week = 0; week < 20; week++) backup = Morale.AfterWeek(backup, who, 0.15, SquadStatus.Backup);
        Assert.True(backup >= Morale.Settled - 2, $"a backup playing his share was {backup:0}");
    }

    [Fact]
    public void A_level_head_feels_it_less_than_a_brittle_one()
    {
        var calm = new Personality(14, 10, 10, 19, 10);
        var brittle = new Personality(14, 10, 10, 2, 10);
        var afterCalm = Morale.AfterWeek(Morale.Settled, calm, 0, SquadStatus.Key);
        var afterBrittle = Morale.AfterWeek(Morale.Settled, brittle, 0, SquadStatus.Key);
        Assert.True(afterBrittle < afterCalm, $"the brittle one fell to {afterBrittle:0} and the calm one to {afterCalm:0}");
    }

    [Fact]
    public void The_room_is_read_with_every_player_in_it()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;

        var room = game.DressingRoom();
        Assert.NotNull(room);
        Assert.Equal(game.SquadList().Count, room.Players.Count);
        // nothing has happened yet, so the room is settled
        Assert.Equal("settled", room.Mood);
        Assert.All(room.Players, p => Assert.Equal("settled", p.Mood));
        // and every one of them has something the staff say about him
        Assert.All(room.Players, p => Assert.NotEmpty(p.Person));
        // the unhappiest first, because they are the ones that want doing something about
        Assert.Equal(room.Players.OrderBy(p => p.Morale).Select(p => p.Id), room.Players.Select(p => p.Id));
    }

    [Fact]
    public void A_man_who_starts_every_match_has_played_all_of_them()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;

        // a few months of actually playing, so there are minutes to read
        for (var i = 0; i < 200; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(clubs[2]) is { } f) game.Simulate(f);
            if (r.Stopped is "season-end" or "season") break;
            if (string.CompareOrdinal(r.Date, "2026-12-01") >= 0) break;
        }

        var room = game.DressingRoom()!;
        var played = room.Players.Where(p => p.Share > 0).ToList();
        Assert.NotEmpty(played);

        // The share is of the minutes HE could have played — his club's matches at ninety each —
        // not of the eleven places the club had to fill. Read the other way an ever-present came
        // out on 9% of them and the whole first team was furious by Christmas.
        Assert.True(played.Max(p => p.Share) > 0.8,
            $"the most-played man had only {played.Max(p => p.Share):P0} of the minutes he could have had");

        // and so the men who play are not the unhappy ones
        var regulars = room.Players.Where(p => p.Share >= 0.7).ToList();
        Assert.NotEmpty(regulars);
        Assert.All(regulars, p => Assert.False(p.Unhappy, $"{p.Name} played {p.Share:P0} and is {p.Mood}"));
    }

    [Fact]
    public void Between_jobs_there_is_no_dressing_room()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        Assert.NotNull(game.DressingRoom());
        game.Resign();
        Assert.Null(game.DressingRoom());
        Assert.Empty(game.Promises());
    }

    // ---- asking to leave, and what you say ----

    [Fact]
    public void Letting_him_go_settles_him_and_turning_him_down_does_not()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var squad = game.SquadList();
        var (first, second) = (squad[0].Id, squad[1].Id);
        // he has asked, as a week of being left out would have him ask
        db.Connection.Execute("""
            INSERT INTO career_request (player_id, asked, status) VALUES (@a, '2026-08-01', 'open'), (@b, '2026-08-01', 'open')
            """, new { a = first, b = second });

        var before = Mood(db, first);
        game.GrantRequest(first);
        Assert.True(Mood(db, first) > before, "letting him go did not settle him");

        var was = Mood(db, second);
        game.RefuseRequest(second);
        Assert.True(Mood(db, second) < was, "turning him down cost him nothing");

        // and neither can be answered twice
        Assert.Throws<InvalidOperationException>(() => game.GrantRequest(first));
        Assert.Throws<InvalidOperationException>(() => game.RefuseRequest(second));
    }

    [Fact]
    public void A_promise_costs_less_than_a_flat_no_and_far_more_when_it_is_broken()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var squad = game.SquadList();
        var (flat, promised) = (squad[0].Id, squad[1].Id);
        db.Connection.Execute("""
            INSERT INTO career_request (player_id, asked, status) VALUES (@a, '2026-08-01', 'open'), (@b, '2026-08-01', 'open')
            """, new { a = flat, b = promised });

        var start = Mood(db, flat);
        game.RefuseRequest(flat);
        game.RefuseRequest(promised, CareerGame.PromiseKinds.PlayingTime);
        // being held off with a promise stings less than simply being told no
        Assert.True(Mood(db, promised) > Mood(db, flat),
            $"the promise left him at {Mood(db, promised):0} and the flat no at {Mood(db, flat):0}");
        Assert.True(Mood(db, promised) < start);

        // the promise is on the books with a day it has to be true by
        var promise = Assert.Single(game.Promises(), p => p.PlayerId == promised);
        Assert.Equal(CareerGame.PromiseStatus.Open, promise.Status);
        Assert.Equal(CareerGame.PromiseKinds.PlayingTime, promise.Kind);
        Assert.True(string.CompareOrdinal(promise.Due, promise.Made) > 0, "a promise with no end is not one");
    }

    [Fact]
    public void A_promise_to_sell_him_falls_due_at_the_end_of_a_window()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var player = game.SquadList()[0].Id;
        db.Connection.Execute("INSERT INTO career_request (player_id, asked, status) VALUES (@a, '2026-08-01', 'open')",
            new { a = player });

        game.RefuseRequest(player, CareerGame.PromiseKinds.Sell);
        var promise = Assert.Single(game.Promises());
        // the window he was promised closes, and that is the day it is judged
        Assert.Null(SeasonCalendar.Window(DateOnly.Parse(promise.Due).AddDays(1)));
        Assert.NotNull(SeasonCalendar.Window(DateOnly.Parse(promise.Due)));
    }

    [Fact]
    public void The_room_says_who_is_waiting_on_an_answer_and_puts_him_first()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        // somebody well down the list, so being put first is the flag talking and not his mood
        var player = game.SquadList()[^1].Id;
        db.Connection.Execute("INSERT INTO career_request (player_id, asked, status) VALUES (@a, '2026-08-01', 'open')",
            new { a = player });

        var room = game.DressingRoom()!;
        var asking = Assert.Single(room.Players, p => p.Asked);
        Assert.Equal(player, asking.Id);
        // he is waiting on you, so he is the first thing the screen shows
        Assert.Equal(player, room.Players[0].Id);

        // and once he has his answer there is nothing left to answer
        game.GrantRequest(player);
        Assert.DoesNotContain(game.DressingRoom()!.Players, p => p.Asked);
    }

    // ---- what you say before kick-off ----

    [Fact]
    public void A_talk_lands_on_the_men_it_suits_and_is_given_once()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
        var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);

        Assert.Null(game.TalkFor(fixture.Id));
        var talk = game.TeamTalk(fixture.Id, Talks.Blast);

        Assert.Equal(Talks.Blast, talk.Tone);
        Assert.NotEmpty(talk.Reactions);
        // tearing into them is the hard one: it works on some and not on others, which is the
        // whole reason there is more than one thing to say
        Assert.Contains(talk.Reactions, r => r.Took == "lifted");
        Assert.Contains(talk.Reactions, r => r.Took == "stung");

        Assert.NotNull(game.TalkFor(fixture.Id));
        Assert.Throws<InvalidOperationException>(() => game.TeamTalk(fixture.Id, Talks.Calm));
        Assert.Throws<ArgumentException>(() => game.TeamTalk(fixture.Id + 1, "shout a bit"));
    }

    [Fact]
    public void Saying_nothing_much_is_never_wrong_and_never_worth_anything()
    {
        var mild = new Personality(10, 10, 10, 10, 10);
        Assert.InRange(Talks.Reaction(Talks.Calm, mild, underdog: false), -1, 1);
        // telling a faint-hearted side it can win is worth most to them
        var doubter = new Personality(10, 10, 10, 10, 2);
        var sure = new Personality(10, 10, 10, 10, 19);
        Assert.True(Talks.Reaction(Talks.Encourage, doubter, true) > Talks.Reaction(Talks.Encourage, sure, true));
        // and a professional hears a standard where anybody else hears a complaint
        var pro = new Personality(10, 10, 19, 10, 10);
        var slacker = new Personality(10, 10, 2, 10, 10);
        Assert.True(Talks.Reaction(Talks.Demand, pro, false) > 0);
        Assert.True(Talks.Reaction(Talks.Demand, slacker, false) < 0);
    }

    static double Mood(WorldDb db, long playerId) =>
        db.Connection.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @playerId", new { playerId })
        ?? Morale.Settled;
}
