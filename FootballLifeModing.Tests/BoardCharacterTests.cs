using Dapper;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// What a board is like, and what that makes it ask for (docs/board.md). Every board used to be the
/// same board: the same four asks, pressed the same way, each worth the same to its confidence. Now
/// a board's character is read off the club, kept for the season, never shown, and shows only in
/// which asks it makes and how hard it presses each.
/// </summary>
public class BoardCharacterTests
{
    static void AskAgain(FootballLifeModing.Data.WorldDb db, long club)
    {
        db.Connection.Execute("DELETE FROM career_objective WHERE club_id = @club", new { club });
        db.Connection.Execute("DELETE FROM career_board WHERE club_id = @club", new { club });
    }

    [Fact]
    public void Every_ask_has_a_weight_and_the_league_is_a_must()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);

        var asked = game.Objectives();
        Assert.NotEmpty(asked);
        Assert.All(asked, o => Assert.Contains(o.Weight, new[] { "must", "should", "like" }));
        Assert.Equal("must", asked.Single(o => o.Kind == CareerGame.ObjectiveKinds.League).Weight);
    }

    [Fact]
    public void The_character_is_kept_for_the_season_and_not_read_again()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        var c = game.Require();
        var season = game.YourSeason(c);
        var kept = game.BoardCharacterOf(top[0], season);
        Assert.NotNull(kept);

        // the club's money changes completely; the board it had when it asked is the board it is
        db.Connection.Execute("UPDATE career_club SET balance = -1 WHERE club_id = @club", new { club = top[0] });
        game.Objectives();
        Assert.Equal(kept, game.BoardCharacterOf(top[0], season));
    }

    [Fact]
    public void A_broke_board_presses_the_books_harder_than_a_rich_one()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        var club = top[0];

        AskAgain(db, club);
        db.Connection.Execute("UPDATE career_club SET balance = -1 WHERE club_id = @club", new { club });
        var broke = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.Finance);

        AskAgain(db, club);
        db.Connection.Execute("""
            UPDATE career_club SET balance = (tv_income + commercial_income + gate_match * 19) * 4 WHERE club_id = @club
            """, new { club });
        var rich = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.Finance);

        Assert.Equal("must", broke.Weight);
        Assert.Equal("like", rich.Weight);
    }

    [Fact]
    public void A_board_that_develops_its_own_asks_for_minutes_for_them_and_judges_them()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        var club = top[0];

        // the best academy there is, and four young men of the club's own in the squad
        db.Connection.Execute("""
            INSERT INTO career_academy (club_id, rating) VALUES (@club, 95)
            ON CONFLICT (club_id) DO UPDATE SET rating = 95
            """, new { club });
        db.Connection.Execute("""
            UPDATE player SET birth_date = '2008-03-01'
            WHERE id IN (SELECT id FROM player WHERE club_id = @club AND youth = 0 ORDER BY id LIMIT 4)
            """, new { club });
        AskAgain(db, club);
        var asked = game.Objectives();

        var youth = Assert.Single(asked, o => o.Kind == CareerGame.ObjectiveKinds.Youth);
        Assert.True(youth.Target >= 90, $"asked for {youth.Target} minutes");
        Assert.Equal("must", youth.Weight);
        Assert.Contains("academy", youth.Detail, StringComparison.OrdinalIgnoreCase);

        // and at the season's end it is judged like any other ask
        SharedPhaseTests.PlayOut(game, club, db);
        var judged = game.Objectives(game.YourSeason(game.Require()) - 1).Concat(game.Objectives())
            .FirstOrDefault(o => o.Id == youth.Id);
        Assert.NotNull(judged);
        Assert.Contains(judged.Outcome, new[] { "met", "missed" });
        Assert.NotNull(judged.Result);
    }

    [Fact]
    public void A_row_written_before_weights_reads_as_what_it_was_worth_then()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);

        db.Connection.Execute("UPDATE career_objective SET weight = NULL");
        var asked = game.Objectives();
        Assert.Equal("must", asked.Single(o => o.Kind == CareerGame.ObjectiveKinds.League).Weight);
        Assert.All(asked.Where(o => o.Kind != CareerGame.ObjectiveKinds.League), o => Assert.Equal("should", o.Weight));
    }

    [Fact]
    public void A_hungry_board_waits_less_and_a_local_one_that_develops_its_own_waits_longer()
    {
        var hungry = new CareerGame.BoardCharacter(0, 0.8, 0, 1, 0, 0.2);
        var patient = new CareerGame.BoardCharacter(0.3, 0, 0.9, 0, 0.9, 0.8);
        Assert.Equal(-2, hungry.PatienceLean);
        Assert.Equal(2, patient.PatienceLean);
    }
}
