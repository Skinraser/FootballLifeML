using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// Every league's season read as stages, whichever way its file says it (SeasonStages).
/// </summary>
public class SeasonStagesTests
{
    static LeagueStructure League(int rounds = 2, SeasonPhases? phases = null) =>
        new() { Id = "x-1", Name = "X", Clubs = 12, Rounds = rounds, Phases = phases };

    [Fact]
    public void A_plain_league_is_one_stage_played_as_one_table()
    {
        var stages = SeasonStages.Of(League(rounds: 2));
        var stage = Assert.Single(stages);
        Assert.True(stage.OneTable());
        Assert.Equal(2, Assert.Single(stage.Groups).Rounds);
        // its matches carry no phase, the way a plain league's always have
        Assert.Null(SeasonStages.PhaseOf(stage, stage.Groups[0], firstStage: true));
    }

    [Fact]
    public void A_split_season_reads_as_a_regular_phase_and_the_groups_after_it()
    {
        var league = League(rounds: 3, phases: new SeasonPhases
        {
            Kind = PhaseKinds.Split,
            Carry = PhaseCarry.Halved,
            Groups =
            [
                new PhaseGroup { Name = "Championship group", Places = [1, 6], Rounds = 2 },
                new PhaseGroup { Name = "Relegation group", Places = [7, 12], Rounds = 2 },
            ],
        });
        var stages = SeasonStages.Of(league);

        Assert.Equal(2, stages.Count);
        // the first is everyone playing everyone, as often as the league says
        Assert.True(stages[0].OneTable());
        Assert.Equal(3, stages[0].Groups[0].Rounds);
        // the second is the groups, each taking its run of places off the table before
        Assert.Equal(PhaseCarry.Halved, stages[1].Carry);
        Assert.Equal(["Championship group", "Relegation group"], stages[1].Groups.Select(g => g.Name));
        var championship = Assert.Single(stages[1].Groups[0].From);
        Assert.Null(championship.League);
        Assert.Equal([1, 6], championship.Places);
        Assert.Equal("Championship group", SeasonStages.PhaseOf(stages[1], stages[1].Groups[0], firstStage: false));
    }

    [Fact]
    public void A_group_that_borrows_clubs_keeps_the_league_it_borrows_them_from()
    {
        var league = League(phases: new SeasonPhases
        {
            Kind = PhaseKinds.Split,
            Groups =
            [
                new PhaseGroup
                {
                    Name = "Promotion group", Places = [1, 2], Rounds = 2,
                    Join = [new PhaseJoin { League = "x-2", Places = [7, 8] }],
                },
            ],
        });
        var from = SeasonStages.Of(league)[1].Groups[0].From;

        Assert.Equal(2, from.Count);
        Assert.Null(from[0].League);
        Assert.Equal([1, 2], from[0].Places);
        Assert.Equal("x-2", from[1].League);
        Assert.Equal([7, 8], from[1].Places);
    }

    [Fact]
    public void A_file_that_names_its_stages_is_taken_as_it_is()
    {
        var league = League(phases: new SeasonPhases
        {
            Kind = PhaseKinds.Stages,
            Stages =
            [
                new SeasonStage
                {
                    Name = "Phase I",
                    Groups = [new StageGroup { Name = "Group A", Rounds = 3 }, new StageGroup { Name = "Group B", Rounds = 3 }],
                },
                new SeasonStage
                {
                    Name = "Phase II", Carry = PhaseCarry.None,
                    Groups =
                    [
                        new StageGroup
                        {
                            Name = "Phase II Group 1", Rounds = 2,
                            From =
                            [
                                new GroupEntry { Group = "Group A", Places = [1, 2] },
                                new GroupEntry { Group = "Group B", Places = [1, 2] },
                                new GroupEntry { League = "x-0", Places = [7, 8] },
                            ],
                        },
                    ],
                },
            ],
        });
        var stages = SeasonStages.Of(league);

        Assert.Equal(2, stages.Count);
        // a first stage of two groups is not one table, so its matches are named by their group
        Assert.False(stages[0].OneTable());
        Assert.Equal("Group A", SeasonStages.PhaseOf(stages[0], stages[0].Groups[0], firstStage: true));
        Assert.Equal(3, stages[1].Groups[0].From.Count);
    }

    [Fact]
    public void A_season_played_in_tournaments_is_not_stages()
    {
        var league = League(phases: new SeasonPhases
        {
            Kind = PhaseKinds.Tournaments,
            Tournaments = [new SeasonTournament { Name = "Apertura" }, new SeasonTournament { Name = "Clausura" }],
        });
        Assert.Empty(SeasonStages.Of(league));
    }

    [Fact]
    public void Every_league_of_every_country_file_reads_as_stages()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../data/structures");
        var countries = new StructureStore(dir).LoadAll().Select(f => f.Structure).ToList();
        Assert.NotEmpty(countries);
        foreach (var league in countries.SelectMany(c => c.Leagues))
        {
            var stages = SeasonStages.Of(league);
            if (league.Phases is { Kind: PhaseKinds.Tournaments }) { Assert.Empty(stages); continue; }
            Assert.NotEmpty(stages);
            // every group of every stage after the first says where its clubs come from
            foreach (var group in stages.Skip(1).SelectMany(s => s.Groups))
                Assert.NotEmpty(group.From);
            // and no group is empty of meetings
            Assert.All(stages.SelectMany(s => s.Groups), g => Assert.True(g.Rounds >= 1, $"{league.Id}: a group meets {g.Rounds} times"));
        }
    }
}
