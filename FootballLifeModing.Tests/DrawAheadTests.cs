using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// An edition's opening stage is drawn ahead of its first match day — three months for national
/// teams, the season's turn for clubs, or the day its file names — so its matches are in the calendar
/// long before they are played, not created on the day (CareerGame.Continental, DrawOpeningStagesAhead).
/// </summary>
public class DrawAheadTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    // the little cup's groups begin on 7 January (NationalCupTests.World)
    static DateOnly FirstMatch => new(Season + 1, 1, 7);

    static long GroupMatches(WorldDb db, bool unplayedOnly = false) => db.Connection.ExecuteScalar<long>(
        $"SELECT count(*) FROM career_cont_match WHERE competition = 'little-cup' AND stage = 'lc-gs' AND edition = @e {(unplayedOnly ? "AND home_goals IS NULL" : "")}",
        new { e = Season + 1 });

    [Fact]
    public void A_national_group_stage_is_drawn_three_months_before_its_first_match()
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        var drawDay = FirstMatch.AddDays(-CareerGame.NationalDrawLeadDays);
        game.PlayNationalCupDay(drawDay.AddDays(-1));
        Assert.Equal(0, GroupMatches(db));

        game.PlayNationalCupDay(drawDay);
        // two groups of four meeting once: all twelve matches are there, none played, on their own days
        Assert.Equal(12, GroupMatches(db, unplayedOnly: true));
        var first = db.Connection.ExecuteScalar<string>(
            "SELECT min(date) FROM career_cont_match WHERE competition = 'little-cup' AND stage = 'lc-gs' AND edition = @e",
            new { e = Season + 1 });
        Assert.Equal(FirstMatch.ToString("yyyy-MM-dd"), first);

        // and the first match day plays them, without drawing the stage again
        game.PlayNationalCupDay(FirstMatch);
        Assert.Equal(12, GroupMatches(db));
        Assert.Equal(8, GroupMatches(db, unplayedOnly: true));
    }

    [Fact]
    public void A_draw_date_in_the_file_is_the_day_it_is_drawn()
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var folder = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(folder);
        body.Competitions[0].Stages.Single(s => s.Id == "lc-gs").DrawDate = $"{Season + 1}-01-02";
        BodyStore.Save(folder, body);
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);

        game.PlayNationalCupDay(FirstMatch.AddDays(-CareerGame.NationalDrawLeadDays));
        game.PlayNationalCupDay(new DateOnly(Season + 1, 1, 1));
        Assert.Equal(0, GroupMatches(db));
        game.PlayNationalCupDay(new DateOnly(Season + 1, 1, 2));
        Assert.Equal(12, GroupMatches(db, unplayedOnly: true));
    }

    [Fact]
    public void Your_countrys_group_is_on_your_fixture_list_from_the_draw()
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var drawDay = FirstMatch.AddDays(-CareerGame.NationalDrawLeadDays);
        // the day before makes the national teams
        game.PlayNationalCupDay(drawDay.AddDays(-1));
        var team = db.Connection.ExecuteScalar<long>(
            "SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = @kind AND n.code = 'N7'",
            new { kind = Schemas.ClubKindNation });
        db.Connection.Execute("UPDATE career SET nation_club_id = @team WHERE id = 1", new { team });

        game.PlayNationalCupDay(drawDay);

        // a group of four meeting once: three matches, all of them still to come
        var mine = game.YourCupFixtures(team).Where(f => f.HomeGoals == null).ToList();
        Assert.Equal(3, mine.Count);
        Assert.All(mine, f => Assert.True(string.CompareOrdinal(f.Date, FirstMatch.ToString("yyyy-MM-dd")) >= 0));
        // and the inbox says who you have
        Assert.Contains(game.Inbox(), m => m.Subject == "Little Cup: the draw" && m.Body.Contains("Group"));
    }

    [Fact]
    public void The_draw_day_comes_from_the_lead_the_file_and_the_seasons_turn()
    {
        var stage = new StageDef();
        // a national stage: three months ahead
        Assert.Equal(new DateOnly(2028, 12, 21),
            CareerGame.DrawDayOf(stage, new DateOnly(2029, 3, 21), 0, CareerGame.NationalDrawLeadDays, club: false));
        // a club stage: as soon as it can be, the season's turn of its own half of the year
        Assert.Equal(new DateOnly(2027, 1, 1),
            CareerGame.DrawDayOf(stage, new DateOnly(2027, 2, 4), 0, CareerGame.NationalDrawLeadDays, club: true));
        Assert.Equal(new DateOnly(2027, 7, 1),
            CareerGame.DrawDayOf(stage, new DateOnly(2027, 9, 8), 0, CareerGame.NationalDrawLeadDays, club: true));
        // and a file's day never back across 1 July: the places are next season's
        Assert.Equal(new DateOnly(2027, 7, 1),
            CareerGame.DrawDayOf(new StageDef { DrawDate = "2027-06-15" }, new DateOnly(2027, 7, 8), 0, CareerGame.NationalDrawLeadDays, club: true));
        // the file's day, moved to the edition
        var dated = new StageDef { DrawDate = "2026-12-05" };
        Assert.Equal(new DateOnly(2030, 12, 5),
            CareerGame.DrawDayOf(dated, new DateOnly(2031, 3, 20), 4, CareerGame.NationalDrawLeadDays, club: false));
        // and never after the first match day
        var late = new StageDef { DrawDate = "2027-04-01" };
        Assert.Equal(new DateOnly(2027, 3, 20),
            CareerGame.DrawDayOf(late, new DateOnly(2027, 3, 20), 0, CareerGame.NationalDrawLeadDays, club: false));
    }
}
