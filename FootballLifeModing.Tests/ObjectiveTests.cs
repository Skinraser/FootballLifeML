using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// What the board asks of you, and the one rule that matters: it is written down once and read
/// back as it was written. Before this the demand was recomputed from the squad every time a
/// screen asked, so a January signing could make your own objective harder and the target shown
/// all season was not the one the season was judged against (docs/objectives.md).
/// </summary>
public class ObjectiveTests
{
    const string Championship = "Championship group";

    [Fact]
    public void The_board_asks_for_something_the_day_the_season_begins()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 11);

        var asked = game.Objectives();
        var league = Assert.Single(asked, o => o.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Null(league.Outcome);
        // the point of the rewrite: a number you can act on, and a sentence saying what it means
        Assert.True(league.Target >= 1, "the objective has no place to aim at");
        Assert.NotEqual("", league.Text);
        Assert.True(league.Detail.Length > 20, $"an objective with no explanation: '{league.Detail}'");
        Assert.Contains("strongest", league.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Signing_a_better_squad_does_not_move_the_objective()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 3);

        var before = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);

        // the whole squad becomes the best in the league by a street. Under the old behaviour the
        // board's demand was read off the squad as it stands, so this alone moved the target.
        db.Connection.Execute(
            "UPDATE player SET offensive_awareness = 99, ball_control = 99, finishing = 99, defensive_awareness = 99 WHERE club_id = @club",
            new { club = top[0] });

        var after = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.Target, after.Target);
        Assert.Equal(before.Text, after.Text);
    }

    [Fact]
    public void A_league_that_splits_supersedes_the_old_ask_and_says_why()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the strongest of the top flight, so the season ends in the championship group rather
        // than in the shared group the bottom two drop into — that one belongs to the division
        // below, and a club in it is still judged on the whole league's table
        var best = top[^1];
        game.Start("Manager", best, seed: 5);
        var opening = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        SharedPhaseTests.PlayOut(game, best);

        var all = game.Objectives();
        var mine = game.Table(SharedPhaseTests.Id(db, "Top Flight")).First(r => r.ClubId == best);
        var group = mine.Group;
        Assert.True(group is { Length: > 0 }, "the strongest club did not reach the championship group, so nothing was split");

        // the opening ask is kept, marked superseded, and a new one names the group
        var old = Assert.Single(all, o => o.Id == opening.Id);
        Assert.Equal(CareerGame.ObjectiveOutcomes.Superseded, old.Outcome);
        var now = all.Single(o => o.Kind == CareerGame.ObjectiveKinds.League
                                  && o.Outcome != CareerGame.ObjectiveOutcomes.Superseded);
        Assert.NotEqual(opening.Id, now.Id);
        Assert.Contains(group, now.Text, StringComparison.Ordinal);
        // and the change was told to you rather than happening quietly
        Assert.NotNull(now.Reason);
        Assert.Contains(game.Inbox(), m => m.Kind == "board" && m.Subject.Contains("asked again", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Every_objective_is_answered_when_the_season_is_written_up()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // a club from the middle of the league: this world's weakest is so far below the rest that
        // it loses every match and its manager is sacked in May, and a manager who has gone has no
        // season of his to write up
        var club = top[top.Count / 2 - 1];
        game.Start("Manager", club, seed: 9);
        SharedPhaseTests.PlayOut(game, club);

        var answered = game.Objectives()
            .Where(o => o.Outcome != CareerGame.ObjectiveOutcomes.Superseded).ToList();
        Assert.NotEmpty(answered);
        Assert.All(answered, o =>
        {
            Assert.True(o.Outcome is CareerGame.ObjectiveOutcomes.Met or CareerGame.ObjectiveOutcomes.Missed,
                $"{o.Name}: '{o.Text}' was never answered");
            Assert.NotNull(o.ResultText);
        });

        // and the league's answer agrees with where the club actually finished
        var league = answered.Single(o => o.Kind == CareerGame.ObjectiveKinds.League);
        var place = db.Connection.ExecuteScalar<long>("SELECT position FROM career_season WHERE club_id = @club",
            new { club });
        Assert.Equal((int)place, league.Result);
        Assert.Equal(place <= league.Target ? CareerGame.ObjectiveOutcomes.Met : CareerGame.ObjectiveOutcomes.Missed,
                     league.Outcome);
    }

    [Fact]
    public void Losing_a_final_is_not_winning_the_cup()
    {
        var (tmp, db, structures, _, clubs) = WorldSeasonTests.World(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the strongest club in the country, so the board asks for the trophy itself
        var mine = clubs[^1];
        game.Start("Manager", mine, seed: 8);

        var cup = game.Objectives().SingleOrDefault(o => o.Kind == CareerGame.ObjectiveKinds.Cup);
        Assert.NotNull(cup);
        Assert.StartsWith("Win the", cup.Text, StringComparison.Ordinal);
        // the trophy is ONE PAST the last round: a club that loses the final has played every
        // round there is, so reaching the last round cannot be the same as winning it
        Assert.Equal(3, cup.Target);

        // beaten in the final: every round played, no trophy
        db.Connection.Execute("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id, away_club_id,
                                        home_goals, away_goals, winner_club_id)
            VALUES (@season, 'test-cup', 'final', 2, 0, @date, @club, @other, 0, 1, @other)
            """, new { season = WorldSeasonTests.Season, date = $"{WorldSeasonTests.Season + 1}-05-22", club = mine, other = clubs[0] });

        var (reached, what) = game.CupReached(WorldSeasonTests.Season, "test-cup", mine);
        Assert.Equal(2, reached);
        Assert.Contains("went out in the final", what, StringComparison.OrdinalIgnoreCase);
        Assert.True(reached < cup.Target, "a beaten finalist was credited with the cup");
    }

    [Fact]
    public void A_cup_run_is_judged_the_day_it_ends_not_at_the_write_up()
    {
        var (tmp, db, structures, _, clubs) = WorldSeasonTests.World(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[^1];
        game.Start("Manager", mine, seed: 8);
        var cup = game.Objectives().Single(o => o.Kind == CareerGame.ObjectiveKinds.Cup);
        var day = DateOnly.Parse($"{WorldSeasonTests.Season}-09-20");

        // through the first round, as it was drawn: the run is still going and nothing is judged
        Assert.Equal(1, db.Connection.Execute("""
            UPDATE career_cup_tie SET home_goals = 2, away_goals = 0, winner_club_id = @club
            WHERE season = @season AND cup = 'test-cup' AND round_no = 0 AND (home_club_id = @club OR away_club_id = @club)
            """, new { season = WorldSeasonTests.Season, club = mine }));
        game.JudgeLateObjectives(day);
        Assert.Null(game.Objectives().Single(o => o.Id == cup.Id).Outcome);

        // out in the second: judged that day, with the board's word on it, long before the season ends
        db.Connection.Execute("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id, away_club_id,
                                        home_goals, away_goals, winner_club_id)
            VALUES (@season, 'test-cup', 'second', 1, 0, @date, @club, @other, 0, 1, @other)
            """, new { season = WorldSeasonTests.Season, date = $"{WorldSeasonTests.Season}-09-20", club = mine, other = clubs[1] });
        game.JudgeLateObjectives(day);
        var judged = game.Objectives().Single(o => o.Id == cup.Id);
        Assert.Equal(CareerGame.ObjectiveOutcomes.Missed, judged.Outcome);
        Assert.Equal(1, judged.Result);
        Assert.Contains(game.Inbox(), m => m.Kind == "board" && m.Subject.Contains(cup.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void The_season_is_judged_against_what_was_asked_not_against_the_squad_as_it_ends()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 21);
        // the board is held: a sacking writes a different summary, and whether a seeded season ends
        // in one turns on everything else the world did, the transfer lists included
        SharedPhaseTests.PlayOut(game, top[0], keepTheJob: db);

        var league = game.Objectives()
            .Single(o => o.Kind == CareerGame.ObjectiveKinds.League && o.Outcome != CareerGame.ObjectiveOutcomes.Superseded);
        var summary = db.Connection.ExecuteScalar<string>("SELECT summary FROM career_season WHERE club_id = @club",
            new { club = top[0] });
        // the write-up quotes the objective word for word, so the two can never drift apart
        Assert.Contains(league.Text, summary, StringComparison.Ordinal);
    }
}
