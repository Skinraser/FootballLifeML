using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

public class WorldCalendarTests
{
    internal static string RepoDir(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine([dir!, .. parts]);
    }

    static List<CalendarCompetition> All()
    {
        var countries = new StructureStore(RepoDir("data", "structures")).LoadAll().Select(f => f.Structure).ToList();
        var bodies = new BodyStore(RepoDir("data", "structures", "confederations")).LoadAll().Select(f => f.Structure).ToList();
        return WorldCalendar.All(countries, bodies);
    }

    [Fact]
    public void Every_country_and_body_puts_its_competitions_on_the_timeline()
    {
        var all = All();
        Assert.Contains(all, c => c is { Id: "eng-1", Kind: WorldCalendar.League, Scope: "England" });
        Assert.Contains(all, c => c is { Id: "eng-fa", Kind: WorldCalendar.Cup });
        Assert.Contains(all, c => c.Id == "uefa/ucl" && c.Kind == WorldCalendar.Continental);
        // every competition has a start, an end in that order, and at least one stage
        Assert.All(all, c =>
        {
            Assert.NotEmpty(c.Stages);
            Assert.True(c.Starts <= c.Ends, $"{c.Id}: {c.Starts} > {c.Ends}");
        });
    }

    [Fact]
    public void A_league_is_underway_between_its_first_and_last_matchday()
    {
        var premier = All().Single(c => c.Id == "eng-1");
        Assert.Equal(38, premier.Stages.Count);   // 20 clubs, twice
        Assert.Equal(CompetitionState.Upcoming, premier.StateOn(premier.Starts.AddDays(-1)));
        Assert.Equal(CompetitionState.Underway, premier.StateOn(premier.Starts));
        Assert.Equal(CompetitionState.Underway, premier.StateOn(premier.Ends));
        Assert.Equal(CompetitionState.Finished, premier.StateOn(premier.Ends.AddDays(1)));
        Assert.Equal("Matchday 1", premier.StageOn(premier.Starts)!.Name);
        Assert.Equal("Matchday 38", premier.StageOn(premier.Ends)!.Name);
    }

    [Fact]
    public void A_cup_runs_from_its_first_round_to_its_final()
    {
        var fa = All().Single(c => c.Id == "eng-fa");
        Assert.Equal("Final", fa.Stages[^1].Name);
        Assert.Equal(fa.Stages[^1].To, fa.Ends);
        // between two rounds the cup is still underway, on the round just played
        var between = fa.Stages[0].To.AddDays(1);
        Assert.Equal(CompetitionState.Underway, fa.StateOn(between));
        Assert.Equal(fa.Stages[0].Name, fa.StageOn(between)!.Name);
        Assert.Equal(fa.Stages[1].Name, fa.NextStage(between)!.Name);
    }

    [Fact]
    public void A_later_season_shifts_the_whole_edition_on_by_whole_years()
    {
        var premier = All().Single(c => c.Id == "eng-1");
        var later = premier.Shift(3);
        Assert.Equal(premier.Starts.Year + 3, later.Starts.Year);
        Assert.Equal(premier.Ends.Year + 3, later.Ends.Year);
        Assert.Equal(premier.Stages.Count, later.Stages.Count);
        Assert.Equal(WorldCalendar.AddYears(premier.Stages[5].From, 3), later.Stages[5].From);
    }

    [Fact]
    public void Something_is_being_played_somewhere_on_an_ordinary_autumn_Saturday()
    {
        var all = All();
        var season = WorldCalendar.BaseSeason(StructureStore.Load(RepoDir("data", "structures", "england.json")))!.Value;
        var day = new DateOnly(season, 10, 17);
        var underway = all.Where(c => c.StateOn(day) == CompetitionState.Underway).ToList();
        Assert.True(underway.Count > 20, $"only {underway.Count} competitions underway on {day}");
    }

    [Fact]
    public void A_leap_day_moves_to_28_February_in_a_common_year()
    {
        Assert.Equal(new DateOnly(2027, 2, 28), WorldCalendar.AddYears(new DateOnly(2028, 2, 29), -1));
        Assert.Equal(new DateOnly(2032, 2, 29), WorldCalendar.AddYears(new DateOnly(2028, 2, 29), 4));
    }
}
