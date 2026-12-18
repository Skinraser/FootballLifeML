using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Facilities that matter (docs/facilities-plan.md): every club keeps three levels from 1 to 10,
/// measured against the world's average; the training ground only speeds learning up or slows it
/// down; positions are next door, two steps away or far; and the board is asked for a level.
/// </summary>
public class FacilityLevelTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
        return (tmp, db, game, clubs[2]);
    }

    [Fact]
    public void A_level_at_the_world_average_changes_nothing_and_the_ends_are_the_ends()
    {
        Assert.Equal(0, Facilities.Scale(4.2, 4.2, -0.09, 0.15), 6);
        Assert.Equal(-0.09, Facilities.Scale(1, 4.2, -0.09, 0.15), 6);
        Assert.Equal(0.15, Facilities.Scale(10, 4.2, -0.09, 0.15), 6);
        Assert.Equal(1.0, Facilities.Growth(4, 4), 6);
        Assert.Equal(1.4, Facilities.Learning(10, 4), 6);
        Assert.Equal(0.7, Facilities.Learning(1, 4), 6);
        Assert.Equal(40, Facilities.Treated(40, 4, 4));
        Assert.Equal(2, Facilities.TreatedAtOnce(1));
        Assert.Equal(9, Facilities.TreatedAtOnce(10));
    }

    [Fact]
    public void Clubs_start_where_their_prestige_puts_them()
    {
        // a big Premier League club, a mid-table Bundesliga club, Moldova's top flight, San Marino
        Assert.Equal(8, Facilities.StartLevel(Facilities.Training, 97, false, 0, 0));
        Assert.Equal(8, Facilities.StartLevel(Facilities.Training, 120, false, 0, 0));
        Assert.Equal(6, Facilities.StartLevel(Facilities.Training, 85, false, 0, 0));
        Assert.Equal(3, Facilities.StartLevel(Facilities.Training, 67, false, 0, 0));
        Assert.Equal(1, Facilities.StartLevel(Facilities.Training, 45, false, 0, 0));
        // a club in debt has let its buildings go a little; its academy decides its youth facilities
        Assert.Equal(5, Facilities.StartLevel(Facilities.Medical, 85, true, 0, 0));
        Assert.Equal(7, Facilities.StartLevel(Facilities.Youth, 85, true, 8, 0));
        // money moves the medical centre, never the training ground
        Assert.Equal(7, Facilities.StartLevel(Facilities.Medical, 85, false, 0, 1.0));
        Assert.Equal(5, Facilities.StartLevel(Facilities.Medical, 85, false, 0, -1.0));
        Assert.Equal(6, Facilities.StartLevel(Facilities.Training, 85, false, 0, 1.0));
    }

    [Fact]
    public void Building_costs_more_and_takes_longer_the_higher_it_goes()
    {
        Assert.InRange(Facilities.Cost(5, 30), 5_500_000, 6_500_000);
        Assert.InRange(Facilities.Cost(9, 30), 23_000_000, 27_000_000);
        Assert.Equal(3, Facilities.Months(5));
        Assert.Equal(6, Facilities.Months(8));
        Assert.Equal(12, Facilities.Months(10));
        Assert.Equal(0, Facilities.Upkeep(1, 10_000_000));
        Assert.Equal(600_000, Facilities.Upkeep(10, 10_000_000));
    }

    [Fact]
    public void Positions_are_next_door_two_steps_away_or_far()
    {
        Assert.Equal(1, Learning.Steps(Positions.LB, Positions.RB));
        Assert.Equal(1, Learning.Steps(Positions.CB, Positions.DMF));
        Assert.Equal(2, Learning.Steps(Positions.CB, Positions.CMF));
        Assert.Equal(2, Learning.Steps(Positions.LB, Positions.LWF));
        Assert.True(Learning.Steps(Positions.CB, Positions.CF) >= 3);
        Assert.Null(Learning.Steps(Positions.GK, Positions.CB));
        Assert.Equal("next door", Learning.Distance(1));
        Assert.Equal("two steps away", Learning.Distance(2));
        Assert.Equal("far", Learning.Distance(4));
    }

    [Fact]
    public void The_ground_only_speeds_learning_up_or_slows_it_down()
    {
        var abilities = new Dictionary<string, int> { ["finishing"] = 80, ["kicking_power"] = 80 };
        var drive = Learning.SkillNamed("Long Range Drive")!;
        var average = Learning.SkillTime(drive, abilities, 24, 60, 0.5, 1)!.Value;
        var best = Learning.SkillTime(drive, abilities, 24, 60, 0.5, 1.4)!.Value;
        Assert.Equal(average / 1.4, best, 6);
        // the time is his: a man well above what it needs learns sooner, and past 31 nothing
        var better = Learning.SkillTime(drive, new Dictionary<string, int> { ["finishing"] = 95, ["kicking_power"] = 95 }, 24, 60, 0.5, 1)!.Value;
        Assert.True(better < average);
        Assert.Null(Learning.SkillTime(drive, abilities, 32, 60, 0.5, 1.4));
        // and the ground never blocks a skill: what stops one is the man
        Assert.Equal("needs Finishing 75", Learning.Missing(Learning.SkillNamed("Penalty Specialist")!, Positions.CF,
            new Dictionary<string, int> { ["finishing"] = 70, ["place_kicking"] = 80 }));
        Assert.Equal("not for a goalkeeper", Learning.Missing(drive, Positions.GK, abilities));
        Assert.Equal("quick to learn", Learning.Effort(1));
        Assert.Equal("a long project", Learning.Effort(3));
    }

    [Fact]
    public void Every_club_keeps_three_levels_and_the_page_names_what_they_do()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        var rows = db.Connection.Query<(long Club, string Kind, long Level)>("SELECT club_id, kind, level FROM club_facility").ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.InRange(r.Level, 1, 10));
        Assert.Equal(rows.Count, rows.Select(r => r.Club).Distinct().Count() * 3);
        var view = game.FacilitiesOf();
        Assert.Equal(3, view.Facilities.Count);
        var ground = view.Facilities.Single(f => f.Kind == Facilities.Training);
        Assert.Contains(ground.Benefits, b => b.Name == "Players learn new skills");
        Assert.Contains(ground.Ranking, r => r.Yours);
        Assert.All(view.Facilities.Single(f => f.Kind == Facilities.Medical).Benefits, b => Assert.False(string.IsNullOrEmpty(b.Now)));
    }

    [Fact]
    public void The_board_answers_once_and_holds_to_it()
    {
        var (tmp, db, game, _) = Career();
        using var _t = tmp;
        using var _d = db;
        var first = game.AskForLevel(Facilities.Medical);
        var again = game.AskForLevel(Facilities.Medical);
        Assert.False(again.Yes);
        Assert.Contains(first.Yes ? "works already agreed" : "not long ago", again.Said);
        if (first.Yes)
        {
            var medical = first.Facilities.Facilities.Single(f => f.Kind == Facilities.Medical);
            Assert.NotNull(medical.Works);
            Assert.True(first.Facilities.Busy);
            // and nothing else is started while it is built, the ground included
            Assert.Contains("works already agreed", game.AskForLevel(Facilities.Youth).Said);
        }
    }

    [Fact]
    public void A_skill_learned_in_full_is_written_into_the_player()
    {
        var (tmp, db, game, club) = Career();
        using var _t = tmp;
        using var _d = db;
        var day = game.Current!.Date;
        // somebody of yours good enough with the ball to learn something
        db.Connection.Execute("UPDATE player SET dribbling = 85, ball_control = 85, low_pass = 85 WHERE club_id = @club", new { club });
        var (player, skill) = db.Connection.Query<long>("SELECT id FROM player WHERE club_id = @club", new { club })
            .Select(id => (id, game.LearningOf(id).Skills.FirstOrDefault(s => s.Missing == null)?.Name))
            .FirstOrDefault(x => x.Item2 != null);
        Assert.NotNull(skill);
        var view = game.SetLearning(player, skill, null);
        Assert.Equal(skill, view.Skill);
        db.Connection.Execute("UPDATE player_learning SET skill_done = 0.999 WHERE player_id = @player", new { player });
        game.LearnMonth(day.AddMonths(1));
        var column = Schemas.SkillColumn(skill!);
        Assert.Equal(1, db.Connection.ExecuteScalar<long>($"SELECT {column} FROM player WHERE id = @player", new { player }));
        Assert.Null(game.LearningOf(player).Skill);
    }
}
