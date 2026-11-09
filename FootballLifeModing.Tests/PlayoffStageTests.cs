using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// A play-off read as its rounds. A file that writes the rounds out says for each one where its
/// winners and its losers go; a file with one of the fixed formats says the same thing shorter,
/// and both have to come out as the same list of stages.
/// </summary>
public class PlayoffStageTests
{
    [Fact]
    public void A_fixed_format_reads_as_the_rounds_it_has_always_played()
    {
        var p = new Playoff
        {
            For = "promotion", To = "test-1", Places = [2, 5], Format = "semis2-final1", Final = "2027-06-02",
        };
        var stages = PlayoffStages.Of(p);

        Assert.Equal(["po-semi", "po-final"], stages.Select(s => s.Id));
        Assert.Equal(["Semi-finals", "Final"], stages.Select(s => s.Name));
        Assert.Equal([2, 1], stages.Select(s => s.Legs));
        // the first round takes the league's places; the final takes the semi-finals' winners
        Assert.Equal([2, 5], stages[0].From.Single().Places);
        Assert.Equal(("po-semi", StageOutcome.Winners), (stages[1].From.Single().Stage, stages[1].From.Single().Of));
        // one place is settled, in the last round, and nobody else moves
        Assert.Equal([null, "test-1"], stages.Select(s => s.WinnersTo));
        Assert.All(stages, s => Assert.Null(s.LosersTo));
        Assert.Equal("2027-06-02", stages[1].Date);
    }

    [Fact]
    public void A_pool_from_several_groups_and_leagues_is_one_field()
    {
        var p = new Playoff
        {
            For = "promotion", To = "mol-1", Places = [2, 6], Group = "Phase II Group 1", Format = "knockout",
            Join =
            [
                new GroupEntry { Group = "Phase II Group 2", Places = [1, 5] },
                new GroupEntry { League = "mol-1", Places = [7, 8] },
            ],
        };
        Assert.Equal(5 + 5 + 2, PlayoffStages.Entrants(p));
        var stages = PlayoffStages.Of(p);
        Assert.Equal(4, stages.Count);                       // twelve clubs need four rounds
        Assert.Equal(3, stages[0].From.Count);               // all three runs enter at the first
    }

    [Fact]
    public void Written_out_stages_say_where_the_winners_and_the_losers_each_go()
    {
        var p = new Playoff
        {
            Stages =
            [
                new PlayoffStage
                {
                    Id = "r1", Name = "First round", Legs = 1,
                    From = [new StageSource { Places = [17, 18] },
                            new StageSource { League = "t-2", Places = [3, 4] }],
                    WinnersTo = "final", LosersTo = "t-2",
                },
                new PlayoffStage
                {
                    Id = "final", Name = "Final", Legs = 2,
                    From = [new StageSource { Stage = "r1", Of = StageOutcome.Winners }],
                    WinnersTo = "t-1", LosersTo = "t-2",
                },
            ],
        };
        var stages = PlayoffStages.Of(p);
        Assert.Same(p.Stages, stages);

        // four clubs in, two lost in the first round, and of the two left one goes up and one down
        var leaving = PlayoffStages.Leaving(p);
        Assert.Equal(3, leaving["t-2"]);
        Assert.Equal(1, leaving["t-1"]);
        // the places taken off the tables are the four that entered, not the ones passed on
        Assert.Equal(4, PlayoffStages.Entrants(p));
    }

    /// <summary>
    /// A file can name its rounds in a circle. Reading it must come back with an answer rather
    /// than following the circle until the stack runs out, which takes the whole app down.
    /// </summary>
    [Fact]
    public void Rounds_that_point_at_each_other_are_reported_not_followed()
    {
        var p = new Playoff
        {
            Stages =
            [
                new PlayoffStage { Id = "a", Name = "Round 1", From = [new StageSource { Stage = "b", Of = StageOutcome.Winners }] },
                new PlayoffStage { Id = "b", Name = "Round 2", From = [new StageSource { Stage = "a", Of = StageOutcome.Winners }] },
            ],
        };
        var stages = PlayoffStages.Of(p);
        var byId = stages.ToDictionary(st => st.Id);

        // it answers at all, which is the point, and the circle contributes nobody
        Assert.Equal(0, PlayoffStages.Size(stages[0], byId, stages));
        Assert.Equal(["Round 1", "Round 2"], PlayoffStages.Circular(p));

        // a bracket that only looks backwards is not circular
        var fine = new Playoff
        {
            Stages =
            [
                new PlayoffStage { Id = "a", Name = "Round 1", From = [new StageSource { Places = [1, 4] }] },
                new PlayoffStage { Id = "b", Name = "Final", From = [new StageSource { Stage = "a", Of = StageOutcome.Winners }] },
            ],
        };
        Assert.Empty(PlayoffStages.Circular(fine));
        Assert.Equal(2, PlayoffStages.Size(PlayoffStages.Of(fine)[1],
            PlayoffStages.Of(fine).ToDictionary(st => st.Id), PlayoffStages.Of(fine)));
    }
}
