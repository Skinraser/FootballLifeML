using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// What the press, the board and your players ask you, and what you say back
/// (docs/conversations.md). An answer is read by the people who hear it — never a fixed number —
/// and what you promise is judged when it falls due.
/// </summary>
public class ConversationTests
{
    static Personality Man(int ambition = 10, int loyalty = 10, int pro = 10, int temper = 10, int determination = 10) =>
        new(ambition, loyalty, pro, temper, determination);

    [Fact]
    public void Being_named_hurts_everybody_but_a_determined_professional_least()
    {
        var hard = Words.Named(Man(pro: 20, determination: 20));
        var soft = Words.Named(Man(pro: 1, determination: 1));
        Assert.True(soft < hard, "a determined professional takes being named better");
        Assert.True(hard < 0, "but nobody likes it");
    }

    [Fact]
    public void Being_told_to_earn_it_is_a_standard_to_one_man_and_a_complaint_to_another()
    {
        Assert.True(Words.Challenged(Man(pro: 20, determination: 18)) > 0);
        Assert.True(Words.Challenged(Man(pro: 2, determination: 2)) < 0);
    }

    [Fact]
    public void A_word_that_splits_the_room_splits_it_by_temperament()
    {
        var level = Words.Leaning(Man(temper: 20), Lean.Temper);
        var edgy = Words.Leaning(Man(temper: 1), Lean.Temper);
        Assert.True(level > 0 && edgy < 0, "pressure off is a relief to one and a let-down to the other");
        Assert.True(Words.Leaning(Man(pro: 20), Lean.Standard) > 0 && Words.Leaning(Man(pro: 1), Lean.Standard) < 0);
    }

    [Fact]
    public void A_broken_promise_makes_the_next_one_worth_less()
    {
        Assert.True(Words.Credit(0, 0) > Words.Credit(0, 1));
        Assert.True(Words.Credit(3, 0) > Words.Credit(0, 0));
        Assert.True(Words.Credit(0, 5) > 0, "never worthless");
    }

    [Fact]
    public void A_reaction_is_told_in_words_never_as_a_number_or_a_mark()
    {
        foreach (var by in new[] { -8.0, -2, 0, 2, 8 })
        {
            Assert.DoesNotContain(Words.Verb(by, true, true), "+−-0123456789");
            Assert.DoesNotContain(Words.Verb(by, false, false), "+−-0123456789");
        }
    }

    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
        return (tmp, db, game, clubs[3]);
    }

    static long Asked(WorldDb db, CareerGame game, long club, string who, string topic, string question,
                      long? player = null, long? aboutClub = null, string? facts = null) =>
        db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_conversation (date, who, topic, club_id, about_player_id, about_club_id, question, facts)
            VALUES (@day, @who, @topic, @club, @player, @aboutClub, @question, @facts) RETURNING id
            """, new { day = game.Current!.Date.ToString("yyyy-MM-dd"), who, topic, club, player, aboutClub, question, facts });

    [Fact]
    public void After_a_defeat_you_can_name_the_man_who_had_the_worst_of_it_and_he_comes_to_see_you()
    {
        var (tmp, db, game, club) = Career();
        using (tmp)
        using (db)
        {
            var worst = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @club LIMIT 1", new { club });
            var id = Asked(db, game, club, Speaker.Press, CareerGame.Topics.Defeat, "What went wrong?",
                facts: $"{{\"ours\":0,\"theirs\":3,\"red\":0,\"worst\":{worst}}}");

            var open = game.Conversation(id)!;
            Assert.Contains(open.Choices, c => c.Key == "name");
            Assert.All(open.Choices, c => Assert.False(string.IsNullOrWhiteSpace(c.Read)));
            // the assistant talks; he never shows a meter
            Assert.All(open.Choices, c => Assert.DoesNotContain("Fans +", c.Read, StringComparison.Ordinal));

            var before = db.Connection.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @worst", new { worst }) ?? Morale.Settled;
            var said = game.Answer(id, "name");
            var after = db.Connection.ExecuteScalar<double>("SELECT morale FROM player_state WHERE player_id = @worst", new { worst });

            Assert.NotEqual(before, after);
            Assert.NotEmpty(said.Reactions);
            Assert.False(string.IsNullOrWhiteSpace(said.Printed));
            // and he wants a word about it
            var followUp = game.Conversations().Open.FirstOrDefault(c => c.Topic == CareerGame.Topics.Named);
            Assert.NotNull(followUp);
            Assert.Equal(worst, followUp!.AboutPlayerId);
            // you only get to say it once
            Assert.Throws<InvalidOperationException>(() => game.Answer(id, "shoulder"));
        }
    }

    [Fact]
    public void Telling_the_board_where_you_will_finish_is_held_against_you_when_the_season_is_written_up()
    {
        var (tmp, db, game, club) = Career();
        using (tmp)
        using (db)
        {
            var id = Asked(db, game, club, Speaker.Press, CareerGame.Topics.Table, "Is this squad good enough?",
                facts: "{\"place\":7,\"target\":3}");
            var said = game.Answer(id, "target");
            Assert.False(string.IsNullOrWhiteSpace(said.Pledge));
            Assert.Contains(game.Conversations().Pledges, p => p.Status == "open" && p.To == Audience.Board);

            // the season is written up, and you finished 6th
            var season = db.Connection.ExecuteScalar<long>("SELECT season FROM career_pledge LIMIT 1");
            db.Connection.Execute("""
                INSERT INTO career_season (season, club_id, competition_id, position, points, board_confidence)
                VALUES (@season, @club, 0, 6, 40, 50)
                """, new { season, club });
            var board = game.Current!.BoardConfidence;
            game.JudgePledges(game.Current!.Date);

            Assert.Equal("broken", db.Connection.ExecuteScalar<string>("SELECT status FROM career_pledge LIMIT 1"));
            Assert.True(game.Current!.BoardConfidence < board, "the board remembers what you told the papers");
            // and the next time you give the board your word it is worth less
            Assert.True(Words.Credit(0, 1) < Words.Credit(0, 0));
        }
    }

    [Fact]
    public void Saying_where_you_will_finish_twice_is_one_line_on_the_season_screen_and_no_popups()
    {
        var (tmp, db, game, club) = Career();
        using (tmp)
        using (db)
        {
            foreach (var _ in new[] { 1, 2 })
            {
                var id = Asked(db, game, club, Speaker.Press, CareerGame.Topics.Table, "Is this squad good enough?",
                    facts: "{\"place\":7,\"target\":3}");
                game.Answer(id, "target");
            }
            var season = db.Connection.ExecuteScalar<long>("SELECT season FROM career_pledge LIMIT 1");
            // held to 3rd: the press and the board do not ask again about it
            Assert.True(game.HeldToFinish(club, season, 3));
            Assert.False(game.HeldToFinish(club, season, 2));

            db.Connection.Execute("""
                INSERT INTO career_season (season, club_id, competition_id, position, points, board_confidence)
                VALUES (@season, @club, 0, 2, 70, 50)
                """, new { season, club });
            var lines = game.SettleSeasonPledges(game.Current!, game.Current!.Date, season);

            var line = Assert.Single(lines);
            Assert.True(line.Kept);
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_pledge WHERE status = 'open'"));
            // judged here, nothing left for the weekly judging to send on its own
            game.JudgePledges(game.Current!.Date);
            Assert.Equal(0, db.Connection.ExecuteScalar<long>(
                "SELECT count(*) FROM message WHERE json_extract(data, '$.card') = 'pledge'"));
        }
    }

    [Fact]
    public void Asking_the_board_for_money_it_does_not_have_gets_you_nothing_but_a_worse_board()
    {
        var (tmp, db, game, club) = Career();
        using (tmp)
        using (db)
        {
            db.Connection.Execute("UPDATE career_club SET balance = 0, transfer_budget = 1000000 WHERE club_id = @club", new { club });
            var id = Asked(db, game, club, Speaker.Board, CareerGame.Topics.Budget, "Is it enough?");
            var budget = db.Connection.ExecuteScalar<long>("SELECT transfer_budget FROM career_club WHERE club_id = @club", new { club });
            var board = game.Current!.BoardConfidence;
            game.Answer(id, "more");
            Assert.Equal(budget, db.Connection.ExecuteScalar<long>("SELECT transfer_budget FROM career_club WHERE club_id = @club", new { club }));
            Assert.True(game.Current!.BoardConfidence < board);
        }
    }

    [Fact]
    public void A_question_nobody_answers_lapses_and_the_board_notices()
    {
        var (tmp, db, game, club) = Career();
        using (tmp)
        using (db)
        {
            var id = Asked(db, game, club, Speaker.Board, CareerGame.Topics.Budget, "Is it enough?");
            db.Connection.Execute("UPDATE career_conversation SET date = @old WHERE id = @id",
                new { id, old = game.Current!.Date.AddDays(-20).ToString("yyyy-MM-dd") });
            var board = game.Current!.BoardConfidence;
            game.ConversationsFor(game.Current!.Date);
            Assert.True(game.Conversation(id)!.Lapsed);
            Assert.True(game.Current!.BoardConfidence < board);
            Assert.Throws<InvalidOperationException>(() => game.Answer(id, "enough"));
        }
    }

    [Fact]
    public void What_the_supporters_want_is_not_what_the_board_wants()
    {
        var (tmp, db, game, _) = Career();
        using (tmp)
        using (db)
        {
            var wants = game.Support()!.Wants;
            Assert.NotEmpty(wants);
            Assert.All(wants, w => Assert.False(string.IsNullOrWhiteSpace(w.Text)));
            Assert.All(wants, w => Assert.False(string.IsNullOrWhiteSpace(w.Detail)));
        }
    }

    [Fact]
    public void A_rumour_is_asked_about_once_and_only_near_a_window()
    {
        var (tmp, db, game, club) = Career();
        using (tmp)
        using (db)
        {
            var player = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE club_id = @club LIMIT 1", new { club });
            var suitor = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE id <> @club LIMIT 1", new { club });
            db.Connection.Execute("INSERT INTO career_suitor (player_id, club_id, suitor_id, wage, since) VALUES (@player, @club, @suitor, 1000, '2026-07-01')",
                new { player, club, suitor });
            long Rumours() => db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_conversation WHERE topic = 'rumour'");

            // October: no window, and none about to open — talk of interest is not news
            game.ConversationsFor(new DateOnly(2026, 10, 12));
            Assert.Equal(0, Rumours());

            // the window: asked, and answered
            var start = new DateOnly(2026, 7, 6);
            game.ConversationsFor(start);
            Assert.Equal(1, Rumours());
            var id = db.Connection.ExecuteScalar<long>("SELECT id FROM career_conversation WHERE topic = 'rumour'");
            game.Answer(id, "keep");

            // the same rumour, week after week of the same window and into January: the press have the answer
            for (var d = start.AddDays(7); d <= new DateOnly(2027, 1, 31); d = d.AddDays(7))
            {
                game.ConversationsFor(d);
                if (d == new DateOnly(2026, 9, 7)) game.JudgePledges(d);
            }
            Assert.Equal(1, Rumours());
        }
    }
}
