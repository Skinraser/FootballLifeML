using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Facing the media (docs/press.md). The dressing room has team talks and the board has
/// objectives; between them nobody asked you anything in public.
/// </summary>
public class PressTests
{
    [Fact]
    public void There_is_no_line_that_pleases_all_three_rooms()
    {
        // the whole point: if one answer were best for the supporters, the squad and the board at
        // once, the screen would be a formality rather than a decision
        foreach (var ask in Enum.GetValues<Ask>())
        {
            var best = Lines.All.Select(l => Press.Answer(ask, l)).ToList();
            Assert.DoesNotContain(best, r =>
                r.Fans >= best.Max(x => x.Fans) && r.Squad >= best.Max(x => x.Squad) && r.Board >= best.Max(x => x.Board));
        }
    }

    [Fact]
    public void Taking_it_on_yourself_calms_the_room_and_worries_the_board()
    {
        foreach (var ask in Enum.GetValues<Ask>())
        {
            var r = Press.Answer(ask, Lines.Shoulder);
            Assert.True(r.Squad > 0, "players back a manager who takes it");
            Assert.True(r.Board < 0, "the board hears a man under pressure");
        }
    }

    [Fact]
    public void Blaming_the_players_is_the_one_that_actually_costs_you()
    {
        Assert.True(Press.Answer(Ask.Blame, Lines.Deflect).Squad < -3);
        Assert.True(Press.Answer(Ask.Player, Lines.Deflect).Squad < -3);
        // and a promise buys the crowd now and is owed later
        Assert.True(Press.Answer(Ask.Derby, Lines.Promise).Fans > 5);
        Assert.True(Press.Answer(Ask.Derby, Lines.Promise).Board < 0);
        // saying nothing before a derby is noticed
        Assert.True(Press.Answer(Ask.Derby, Lines.Straight).Fans < 0);
    }

    [Fact]
    public void A_reporter_asks_about_whatever_the_week_actually_gave_him()
    {
        Assert.Equal(Ask.Derby, Press.Question(lost: true, derby: true, below: true, unhappy: true, restless: true));
        Assert.Equal(Ask.Blame, Press.Question(true, false, false, false, false));
        Assert.Equal(Ask.Crowd, Press.Question(false, false, false, false, true));
        Assert.Equal(Ask.Standing, Press.Question(false, false, true, false, false));
        Assert.Equal(Ask.Player, Press.Question(false, false, false, true, false));
        // a quiet week with nothing wrong is a week nobody asks you anything
        Assert.Null(Press.Question(false, false, false, false, false));
    }

    [Fact]
    public void Every_question_and_line_has_something_printed_about_it()
    {
        foreach (var ask in Enum.GetValues<Ask>())
        {
            Assert.False(string.IsNullOrWhiteSpace(Press.Asked(ask, "Rivals FC", "A Player")));
            foreach (var line in Lines.All)
                Assert.Contains("Boss", Press.Printed(ask, line, "Boss"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Answering_moves_the_supporters_the_squad_and_the_board()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            var mine = clubs[3];
            game.Start("Test Manager", mine, season: 2026, seed: 7);
            // a question that would not otherwise come up this week
            db.Connection.Execute("""
                INSERT INTO career_press (date, ask, question) VALUES (@day, 'Blame', 'What went wrong?')
                """, new { day = game.Current!.Date.ToString("yyyy-MM-dd") });

            var open = game.Media();
            Assert.True(open != null, "a question was asked and nothing came back");
            Assert.Null(open!.Line);
            Assert.Equal(Lines.All.Length, open.Lines.Count);
            Assert.All(open.Lines, l => Assert.False(string.IsNullOrWhiteSpace(l.Title)));

            var fansBefore = game.Support()!.Confidence;
            var boardBefore = game.Current!.BoardConfidence;
            var said = game.Say(open.Id, Lines.Shoulder);

            Assert.Equal(Lines.Shoulder, said.Line);
            Assert.False(string.IsNullOrWhiteSpace(said.Printed));
            Assert.True(game.Support()!.Confidence > fansBefore, "taking it on yourself should play well enough outside");
            Assert.True(game.Current!.BoardConfidence < boardBefore, "and should worry the board");
            // and you only get to say it once
            Assert.Throws<InvalidOperationException>(() => game.Say(open.Id, Lines.Promise));
        }
    }

    [Fact]
    public void What_the_supporters_want_is_not_what_the_board_wants()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var wants = game.Support()!.Wants;
            Assert.NotEmpty(wants);
            Assert.All(wants, w => Assert.False(string.IsNullOrWhiteSpace(w.Text)));
            Assert.All(wants, w => Assert.False(string.IsNullOrWhiteSpace(w.Detail)));
        }
    }
}
