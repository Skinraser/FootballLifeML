using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// What a league's file will actually play, shown before a ball is kicked. The hard case is a
/// season in stages whose groups take clubs from another division — Moldova's shape — so that is
/// what is built here. It is built rather than read from data/structures, which is edited.
/// </summary>
public class LeaguePreviewTests
{
    /// <summary>Two divisions: the lower plays two groups, then one group of each feed a mixed stage.</summary>
    static CountryStructure Country() => new()
    {
        Country = 1,
        Name = "Testland",
        Season = new SeasonDates { Starts = "2026-07-01", Ends = "2027-06-30" },
        Leagues =
        [
            new LeagueStructure { Id = "t-1", Name = "Top Flight", Level = 1, Clubs = 8, Rounds = 3 },
            new LeagueStructure
            {
                Id = "t-2", Name = "Second Flight", Level = 2, Clubs = 12, Rounds = 3,
                Phases = new SeasonPhases
                {
                    Kind = PhaseKinds.Stages,
                    Stages =
                    [
                        new SeasonStage
                        {
                            Name = "First phase",
                            Groups = [new StageGroup { Name = "Group A", Rounds = 3 }, new StageGroup { Name = "Group B", Rounds = 3 }],
                        },
                        new SeasonStage
                        {
                            Name = "Second phase",
                            Groups =
                            [
                                new StageGroup
                                {
                                    Name = "Promotion group", Rounds = 2,
                                    From =
                                    [
                                        new GroupEntry { Group = "Group A", Places = [1, 2] },
                                        new GroupEntry { Group = "Group B", Places = [1, 2] },
                                        new GroupEntry { League = "t-1", Places = [7, 8] },
                                    ],
                                },
                            ],
                        },
                    ],
                },
            },
        ],
    };

    [Fact]
    public void A_season_in_stages_reads_out_group_by_group()
    {
        var s = Country();
        var rows = LeagueRules.Preview(s, s.Leagues[1]);

        // twelve clubs dealt into two groups of six, each meeting three times
        Assert.Equal([6, 6], rows.Where(r => r.Stage == 1).Select(r => r.Clubs));
        Assert.All(rows.Where(r => r.Stage == 1), r => Assert.Equal(45, r.Matches));

        // the second phase takes two from each group and two from the division above
        var mixed = Assert.Single(rows.Where(r => r.Stage == 2));
        Assert.Equal(6, mixed.Clubs);
        Assert.Equal(30, mixed.Matches);
        Assert.Equal(10, mixed.PerClub);
        Assert.Contains("Top Flight", mixed.From);
        Assert.All(rows, r => Assert.Null(r.Note));
    }

    [Fact]
    public void A_group_that_takes_nobody_says_so()
    {
        var s = Country();
        // a stage added and not filled in: the thing a half-written file looks like
        s.Leagues[1].Phases!.Stages.Add(new SeasonStage { Name = "Third phase", Groups = [new StageGroup { Rounds = 1 }] });
        var bad = LeagueRules.Preview(s, s.Leagues[1]).Last();
        Assert.Equal(0, bad.Clubs);
        Assert.NotNull(bad.Note);

        // and a source that is not there is named rather than silently counted as nothing
        s.Leagues[1].Phases!.Stages[1].Groups[0].From.Add(new GroupEntry { League = "nowhere", Places = [1, 2] });
        Assert.Contains(LeagueRules.Preview(s, s.Leagues[1]), r => r.Note != null && r.Note.Contains("nowhere"));
    }
}
