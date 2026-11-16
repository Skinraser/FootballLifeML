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
        Assert.True(player with { Morale = 100 } is { MoraleBonus: > 0.4 });
        Assert.True(player with { Morale = 0 } is { MoraleBonus: < -0.4 });
        Assert.Equal((player with { Morale = 100 }).MoraleBonus, (player with { Form = 9 }).FormBonus, 6);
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
    public void A_man_back_in_the_side_does_not_ask_to_leave_over_the_games_he_missed()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        void PlayOn(string until)
        {
            for (var i = 0; i < 300; i++)
            {
                var r = game.Continue();
                if (r.Stopped == "match" && game.NextToPlay(clubs[2]) is { } f) game.Simulate(f);
                if (r.Stopped is "season-end" or "season") return;
                if (string.CompareOrdinal(r.Date, until) >= 0) return;
            }
        }
        PlayOn("2026-12-01");

        // the man who has played the most of the last five, with everything before them taken
        // away: left out until a month ago, in the side since — a season share far under the 80%
        // a key man expects, and every minute lately
        var recent = db.Connection.Query<long>("""
            SELECT id FROM fixture WHERE season = 2026 AND home_goals IS NOT NULL
              AND (home_club_id = @club OR away_club_id = @club) ORDER BY date DESC, id DESC LIMIT 5
            """, new { club = clubs[2] }).ToList();
        var man = db.Connection.ExecuteScalar<long>("""
            SELECT player_id FROM player_match WHERE fixture_id IN @recent
            GROUP BY player_id ORDER BY sum(minute_off - minute_on) DESC LIMIT 1
            """, new { recent });
        db.Connection.Execute("""
            DELETE FROM player_match WHERE player_id = @man AND fixture_id NOT IN @recent
              AND fixture_id IN (SELECT id FROM fixture WHERE season = 2026)
            """, new { man, recent });
        var him = game.DressingRoom()!.Players.Single(p => p.Id == man);
        Assert.True(him.Share >= 0.8, $"back in the side he reads {him.Share:P0} of the minutes");

        // and however sore he still is, a month of being picked is not a month of asking to go
        for (var week = 0; week < 4; week++)
        {
            db.Connection.Execute("UPDATE player_state SET morale = 10 WHERE player_id = @man", new { man });
            PlayOn(DateOnly.Parse(game.Info().Date!).AddDays(7).ToString("yyyy-MM-dd"));
        }
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_request WHERE player_id = @man", new { man }));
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
        // tearing into them on the first weekend of a season, with nothing behind them to deserve
        // it, lifts nobody and stings the brittle: a blast has to be earned before it is answered
        Assert.DoesNotContain(talk.Reactions, r => r.Took == "lifted");
        Assert.Contains(talk.Reactions, r => r.Took == "stung");

        Assert.NotNull(game.TalkFor(fixture.Id));
        Assert.Throws<InvalidOperationException>(() => game.TeamTalk(fixture.Id, Talks.Calm));
        Assert.Throws<ArgumentException>(() => game.TeamTalk(fixture.Id + 1, "shout a bit"));
    }

    [Fact]
    public void The_same_words_are_a_lift_in_one_week_and_an_insult_in_another()
    {
        var mild = new Personality(10, 10, 10, 10, 10);
        var settled = Morale.Settled;
        var flat = new TalkRoom(Underdog: false, Home: true, Form: 0);
        var losing = new TalkRoom(Underdog: true, Home: false, Form: -0.8);
        var cruising = new TalkRoom(Underdog: false, Home: true, Form: 0.8);

        // saying nothing is safe — until a run of defeats makes it look like having no answers
        Assert.InRange(Talks.Reaction(Talks.Calm, mild, flat, settled, 0.5), -1, 1);
        Assert.True(Talks.Reaction(Talks.Calm, mild, losing, settled, 0.5) < Talks.Stung,
            "saying nothing through a bad run cost nothing");

        // telling them they can win it is worth most to a side nobody fancies, and is wasted on
        // favourites at home who already believe it
        Assert.True(Talks.Reaction(Talks.Encourage, mild, losing, settled, 0.5)
                  > Talks.Reaction(Talks.Encourage, mild, cruising, settled, 0.5));

        // a standard demanded of a side already winning is nagging
        var pro = new Personality(10, 10, 19, 10, 10);
        Assert.True(Talks.Reaction(Talks.Demand, pro, flat, settled, 0.5)
                  > Talks.Reaction(Talks.Demand, pro, cruising, settled, 0.5));
    }

    [Fact]
    public void Tearing_into_them_needs_a_squad_that_has_it_coming()
    {
        var hard = new Personality(10, 10, 10, 14, 19);
        var brittle = new Personality(10, 10, 10, 3, 2);
        // losing is not having it coming: a weak side losing is a weak side
        var outmatched = new TalkRoom(Underdog: true, Home: false, Form: -0.8);
        // this is: a squad eight places below the table its strength says it belongs in
        var letting = new TalkRoom(Underdog: false, Home: false, Form: -0.6, Behind: 8);

        // a steady, determined man answers it; a brittle one hears only the shouting
        Assert.True(Talks.Reaction(Talks.Blast, hard, letting, Morale.Settled, 0.5) > Talks.Lifted);
        Assert.True(Talks.Reaction(Talks.Blast, brittle, letting, Morale.Settled, 0.5) < Talks.Stung);

        // telling off a side that is simply not good enough is telling it off for not being good
        // enough, and an ordinary man takes it as badly as that deserves
        var ordinary = new Personality(10, 10, 10, 10, 10);
        Assert.True(Talks.Reaction(Talks.Blast, ordinary, outmatched, Morale.Settled, 0.5) < Talks.Stung);
        // the hardest man alive answers it wherever it comes, which is most of what makes him
        // that — he is a sliver of a squad, not a reason to shout at one
        Assert.True(Talks.Reaction(Talks.Blast, hard, outmatched, Morale.Settled, 0.5) > 0);

        // a man already down still takes it harder than one who is not
        Assert.True(Talks.Reaction(Talks.Blast, hard, letting, 20, 0.5)
                  < Talks.Reaction(Talks.Blast, hard, letting, Morale.Settled, 0.5));
    }

    [Fact]
    public void Every_thing_you_can_say_is_the_right_thing_to_say_somewhere()
    {
        // the question this answers: is there ever a reason to tear into them? There was not —
        // encouragement beat a blast in every state worth measuring, which made one of the five
        // a trap and another a free win. Each now has a room it is the best thing to say in.
        var people = Enumerable.Range(1, 600).Select(id => Personality.Of(99, id)).ToList();

        string Best(TalkRoom room, double morale, double share) => Talks.All
            .OrderByDescending(tone => people.Average(w => Talks.Reaction(tone, w, room, morale, share)))
            .First();

        // a squad well below the table its strength says it belongs in has it coming
        Assert.Equal(Talks.Blast, Best(new TalkRoom(false, false, -0.6, 8), Morale.Settled, 0.6));
        // one simply outmatched needs telling it can win
        Assert.Equal(Talks.Encourage, Best(new TalkRoom(true, false, -0.6), Morale.Settled, 0.6));
        // and a man out of the side wants to hear he was picked, whatever else is going on
        Assert.Equal(Talks.Trust, Best(new TalkRoom(false, true, 0.8), 80, 0.0));

        // the soft word is actively wrong where the hard one is right: a side letting you down
        // is not a side to be told it is doing fine
        var letting = new TalkRoom(false, false, -0.6, 8);
        Assert.True(people.Average(w => Talks.Reaction(Talks.Encourage, w, letting, Morale.Settled, 0.6)) < 0);
    }

    [Fact]
    public void Being_told_you_were_picked_on_purpose_is_worth_most_to_the_man_who_never_hears_it()
    {
        var mild = new Personality(10, 10, 10, 10, 10);
        var room = new TalkRoom(Underdog: false, Home: true, Form: 0);
        // the man on the fringe hears it; the ever-present has heard it every week
        Assert.True(Talks.Reaction(Talks.Trust, mild, room, Morale.Settled, share: 0.05)
                  > Talks.Reaction(Talks.Trust, mild, room, Morale.Settled, share: 1.0));
        Assert.True(Talks.Reaction(Talks.Trust, mild, room, Morale.Settled, share: 0.05) > Talks.Lifted);
    }

    [Fact]
    public void What_each_thing_would_do_can_be_read_before_it_is_said()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
        var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);

        var options = game.TalkOptions(fixture.Id);
        Assert.Equal(Talks.All.Length, options.Options.Count);
        Assert.NotEmpty(options.Opponent);
        Assert.Null(options.Said);
        // it is said to the men who are there — the eleven and the bench, never more than twenty
        Assert.InRange(options.InTheRoom, 11, 20);
        Assert.All(options.Options, o => Assert.Equal(options.InTheRoom, o.Lifted + o.Unmoved + o.Stung));
        // and reading it changes nothing: it is the room read, not spoken to
        Assert.Null(game.TalkFor(fixture.Id));

        // what it said would happen is what happens
        var blast = options.Options.Single(o => o.Tone == Talks.Blast);
        var said = game.TeamTalk(fixture.Id, Talks.Blast);
        Assert.Equal(blast.Lifted, said.Reactions.Count(r => r.Took == "lifted"));
        Assert.Equal(blast.Stung, said.Reactions.Count(r => r.Took == "stung"));

        // and afterwards the options still read, with what was said among them
        Assert.Equal(Talks.Blast, game.TalkOptions(fixture.Id).Said?.Tone);
    }

    [Fact]
    public void Nothing_you_can_say_lifts_the_whole_room_for_free()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
        var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);

        var options = game.TalkOptions(fixture.Id);
        // in week one nobody has been left out of anything yet, so being told you were picked is
        // not news. Read the other way round it lifted all twenty, which is a free win and so
        // not a choice at all — and a thing with no cost is not worth putting on a screen.
        Assert.All(options.Options, o =>
            Assert.True(o.Lifted < options.InTheRoom, $"{o.Tone} lifted the entire room"));
    }

    [Fact]
    public void A_talk_is_given_to_the_men_who_are_there_and_nobody_else()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
        var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);

        // three of them are hurt, so they are at the club but not at the ground. A test club is
        // exactly twenty men, which is an eleven and a bench to the last player, so there is no
        // other way to have somebody outside the room.
        var hurt = game.SquadList().Take(3).Select(p => p.Id).ToList();
        db.Connection.Execute(
            "INSERT INTO player_state (player_id, injury, injured_until) VALUES (@id, 'Knock', '2027-06-01') " +
            "ON CONFLICT(player_id) DO UPDATE SET injury = excluded.injury, injured_until = excluded.injured_until",
            hurt.Select(id => new { id }));

        var before = game.DressingRoom()!.Players.ToDictionary(p => p.Id, p => p.Morale);
        var said = game.TeamTalk(fixture.Id, Talks.Trust);
        var after = game.DressingRoom()!.Players.ToDictionary(p => p.Id, p => p.Morale);

        // the eleven and the bench heard it; the three who are hurt were not there to
        var heard = said.Reactions.Select(r => r.PlayerId).ToHashSet();
        Assert.InRange(heard.Count, 11, 20);
        Assert.True(heard.Count < before.Count, "everybody at the club heard it");
        Assert.All(hurt, id => Assert.DoesNotContain(id, heard));

        // and nobody outside the room moved a point either way
        foreach (var (id, was) in before)
            if (!heard.Contains(id))
                Assert.Equal(was, after[id]);
        // while somebody inside it did: telling a side you picked them is worth something to the
        // men in it who are not used to being
        Assert.Contains(heard, id => after[id] != before[id]);
    }

    static double Mood(WorldDb db, long playerId) =>
        db.Connection.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @playerId", new { playerId })
        ?? Morale.Settled;
}
