using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A competition for countries is played on its own cycle — the Euro every four years, the Nations
/// League every two — as its file sets it, not every year.
/// </summary>
public class NationalCycleTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static long[] EditionsPlayed(int? every)
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var folder = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(folder);
        body.Competitions[0].Every = every;
        BodyStore.Save(folder, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // the day of the cup's first match, in each of the next four years
        for (var y = Season + 1; y <= Season + 4; y++) game.PlayNationalCupDay(new DateOnly(y, 1, 7));
        return db.Connection.Query<long>(
            "SELECT DISTINCT edition FROM career_cont_match WHERE competition = 'little-cup' ORDER BY edition").ToArray();
    }

    [Fact]
    public void A_cup_played_every_two_years_skips_the_years_between()
    {
        var first = Season + 1;
        Assert.Equal([first, first + 2], EditionsPlayed(2));
    }

    [Fact]
    public void A_cup_with_no_cycle_is_played_every_year()
    {
        var first = Season + 1;
        // the edition of the career's own first year is played on the way in, from 1 January
        Assert.Equal([Season, first, first + 1, first + 2, first + 3], EditionsPlayed(null));
    }

    [Fact]
    public void An_edition_running_over_three_calendar_years_is_played_to_its_end()
    {
        // like South American qualifying: begun in one year, its last rounds two years on
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var folder = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(folder);
        var cup = body.Competitions[0];
        cup.Every = 4;
        var late = Season + 3;
        cup.Stages.Single(s => s.Id == "lc-sf").Dates = [$"{late}-01-30"];
        cup.Stages.Single(s => s.Id == "lc-f").Dates = [$"{late}-02-05"];
        BodyStore.Save(folder, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        foreach (var day in new[] { 7, 12, 17 }) game.PlayNationalCupDay(new DateOnly(Season + 1, 1, day));
        game.PlayNationalCupDay(new DateOnly(late, 1, 30));
        game.PlayNationalCupDay(new DateOnly(late, 2, 5));

        var final = db.Connection.Query<(long Edition, long? Goals)>(
            "SELECT edition, home_goals FROM career_cont_match WHERE competition = 'little-cup' AND stage = 'lc-f'").ToList();
        Assert.Equal(Season + 1, Assert.Single(final).Edition);
        Assert.NotNull(final[0].Goals);
        Assert.Equal(2, Cycle.Span(cup));
    }

    static CompetitionDef Comp(string id, int year, int? every) => new()
    {
        Id = id, Name = id, Kind = "national_team", Every = every,
        Stages = [new StageDef { Id = id + "-s", Dates = [$"{year}-06-10"] }],
    };

    [Fact]
    public void An_edition_is_played_only_on_its_cycle()
    {
        var euro = Comp("euro", 2028, 4);
        Assert.True(Cycle.Plays(euro, 2028));
        Assert.True(Cycle.Plays(euro, 2032));
        Assert.True(Cycle.Plays(euro, 2024));
        Assert.False(Cycle.Plays(euro, 2029));
        Assert.False(Cycle.Plays(euro, 2030));
        Assert.Equal(2028, Cycle.NextFrom(euro, 2026));
        Assert.Equal(2032, Cycle.NextFrom(euro, 2029));
    }

    [Fact]
    public void Two_competitions_paired_across_cycles_must_meet()
    {
        var unl = Comp("unl", 2026, 2);
        // the Euro play-offs of 2028 read the 2026 Nations League, those of 2032 the 2030 one
        Assert.Null(Cycle.Mismatch(Comp("euro-po", 2028, 4), unl, null));
        // World Cup qualifying from 2029 reads the Nations League a year before: 2028, then 2032
        Assert.Null(Cycle.Mismatch(Comp("wcq", 2029, 4), unl, 1));
        // two years before 2029 is 2027, a year with no Nations League
        Assert.NotNull(Cycle.Mismatch(Comp("wcq", 2029, 4), unl, 2));
        // a cup played every two years can't take what one played every four gives
        Assert.NotNull(Cycle.Mismatch(Comp("gold", 2027, 2), Comp("cnl", 2026, 4), null));
    }
}
