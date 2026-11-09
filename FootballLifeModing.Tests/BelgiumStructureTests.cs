using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// Belgium, which is three different season shapes in one country: a plain top flight, a second
/// tier fed by two leagues it does not name one by one, and a level played side by side by an
/// ACFF league and a VV league, each of which splits in two halfway through.
/// </summary>
public class BelgiumStructureTests
{
    static CountryStructure Belgium() => StructureStore.Load(StructureTests.RepoFile("data", "structures", "belgium.json"));

    [Fact]
    public void The_top_flight_is_a_plain_eighteen_with_no_play_offs_left()
    {
        var top = Belgium().Leagues.Single(l => l.Id == "bel-1");
        // the championship play-off era ended after 2025/26: everyone plays everyone twice, and
        // the table as it stands decides the title
        Assert.Equal(18, top.Clubs);
        Assert.Equal(2, top.Rounds);
        Assert.Null(top.Phases);
        Assert.Empty(top.Playoffs);
        Assert.Single(SeasonStages.Of(top));
        Assert.True(SeasonStages.Of(top)[0].OneTable(), "the top flight splits after all");
        // and the bottom two go down, the U23 exemption having been abolished
        var down = top.Relegation.Single();
        Assert.Equal("bel-2", down.To);
        Assert.Equal([17, 18], down.Places);
    }

    [Fact]
    public void Level_three_is_two_leagues_side_by_side_and_the_tier_above_names_the_level()
    {
        var belgium = Belgium();
        // the second tier sends its bottom two down to "bel-3", which is no league of the file:
        // it is the level, and the engine reads the leagues whose ids are the level with a letter
        // added (CareerGame.Movement.GroupsOf), so a club goes to whichever of the two it belongs in
        var second = belgium.Leagues.Single(l => l.Id == "bel-2");
        var down = second.Relegation.Single();
        Assert.Equal("bel-3", down.To);
        Assert.DoesNotContain(belgium.Leagues, l => l.Id == "bel-3");

        var third = belgium.Leagues.Where(l => l.Id.StartsWith("bel-3") && l.Id.Length > "bel-3".Length).ToList();
        Assert.Equal(["bel-3a", "bel-3b"], third.Select(l => l.Id));
        Assert.All(third, l => Assert.Equal(3, l.Level));
        // the pyramid stops there: the data has nothing below them
        Assert.All(third, l => Assert.True(l.Bottom, $"{l.Id} says there is a level under it"));
        // each sends its champion up, which is the two places the second tier makes room for
        Assert.All(third, l => Assert.Equal("bel-2", l.Promotion.Single().To));
        Assert.All(third, l => Assert.Equal([1, 1], l.Promotion.Single().Places));
        Assert.Equal(down.Places.Count == 2 ? down.Places[1] - down.Places[0] + 1 : 0, third.Count);
    }

    [Fact]
    public void The_acff_league_splits_in_two_after_everyone_has_played_everyone()
    {
        var acff = Belgium().Leagues.Single(l => l.Id == "bel-3a");
        Assert.Equal(12, acff.Clubs);
        Assert.Equal(2, acff.Rounds);
        Assert.Equal(PhaseKinds.Split, acff.Phases!.Kind);
        // twenty-two matches, then six clubs each way for five more
        Assert.Equal(["Promotion group", "Relegation group"], acff.Phases.Groups.Select(g => g.Name));
        Assert.Equal([1, 6], acff.Phases.Groups[0].Places);
        Assert.Equal([7, 12], acff.Phases.Groups[1].Places);
        Assert.All(acff.Phases.Groups, g => Assert.Equal(1, g.Rounds));
        // the clubs take their points with them — Belgium halves nothing — and nothing else
        Assert.Equal(PhaseCarry.Full, acff.Phases.Carry);
        Assert.All(acff.Phases.Groups, g => { Assert.Null(g.Carry); Assert.False(g.Among); });

        // read as stages it is the regular phase and the two groups, in that order
        var stages = SeasonStages.Of(acff);
        Assert.Equal(["Regular phase", "Second phase"], stages.Select(st => st.Name));
        Assert.True(stages[0].OneTable(), "the first phase is not one table");
        Assert.Equal(["Promotion group", "Relegation group"], stages[1].Groups.Select(g => g.Name));
    }

    [Fact]
    public void Its_sister_league_is_bigger_and_does_not_split_at_all()
    {
        var vv = Belgium().Leagues.Single(l => l.Id == "bel-3b");
        // the two halves of level three are not the same shape: sixteen clubs playing straight
        // through, against twelve that split. They are parallel in level, not in format.
        Assert.Equal(16, vv.Clubs);
        Assert.Null(vv.Phases);
        Assert.Single(SeasonStages.Of(vv));
    }

    [Fact]
    public void The_two_leagues_of_level_three_are_the_two_licences_and_every_club_holds_one()
    {
        var belgium = Belgium();
        // tier three was split in 2024-25 by the licence a club holds, Flemish or Francophone, so
        // a club relegated into it joins its own wing however much room the other one has
        var byRegion = belgium.Leagues.Where(l => l.Region is { Length: > 0 }).ToDictionary(l => l.Id, l => l.Region);
        Assert.Equal(new Dictionary<string, string?> { ["bel-3a"] = "ffa", ["bel-3b"] = "vv" }, byRegion);
        Assert.Equal(["ffa", "vv"], belgium.Regions.Select(r => r.Id).Order());

        // every club of the top three levels is in one of the two, since any of them can fall
        // this far, and no club is in both
        var placed = belgium.Regions.SelectMany(r => r.Clubs).ToList();
        Assert.Equal(placed.Count, placed.Distinct().Count());
        // the wings the two level-three leagues are already made of
        var ffa = belgium.Regions.Single(r => r.Id == "ffa").Clubs;
        var vv = belgium.Regions.Single(r => r.Id == "vv").Clubs;
        Assert.Contains("RWDM Brussels", ffa);
        Assert.Contains("KAS Eupen", ffa);          // German-speaking, but a Francophone licence
        Assert.Contains("Jong KAA Gent", vv);       // the one the room rule used to send the wrong way
        Assert.Contains("R Antwerp FC", vv);
    }

    [Fact]
    public void The_whole_file_passes_its_own_check()
    {
        var belgium = Belgium();
        var clubs = belgium.Leagues.SelectMany(l => l.Source.Select(s => (Source: s, l.Clubs)))
            .ToDictionary(x => x.Source, x => (long)x.Clubs);
        Assert.Empty(StructureCheck.Problems(belgium, clubs).Select(x => x.Message));
    }

    [Fact]
    public void Each_league_is_its_own_row_on_the_calendar_and_none_of_them_plays_a_play_off()
    {
        var rows = WorldCalendar.Of(Belgium());
        Assert.Equal(["bel-1", "bel-2", "bel-3a", "bel-3b"],
            rows.Where(r => r.Kind == WorldCalendar.League).Select(r => r.Id).Order());
        Assert.Empty(rows.Where(r => r.Kind == WorldCalendar.Playoff));
        // the cup, and the super cup as a row of its own kind
        Assert.Equal(["bel-cup"], rows.Where(r => r.Kind == WorldCalendar.Cup).Select(r => r.Id));
        Assert.Equal(["bel-sc"], rows.Where(r => r.Kind == WorldCalendar.SuperCup).Select(r => r.Id));
    }
}
