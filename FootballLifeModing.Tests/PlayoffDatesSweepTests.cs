using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// Every country's play-offs have room to be played: a bracket is laid out a week apart
/// counting back from its final, so a final too close to the league's last match puts the
/// first round before the table that seeds it is finished, and that round is never drawn.
/// </summary>
public class PlayoffDatesSweepTests
{
    [Fact]
    public void No_countrys_play_off_would_start_before_its_league_has_finished()
    {
        var dir = StructureTests.RepoFile("data", "structures");
        var wrong = new List<string>();
        foreach (var file in new StructureStore(dir).LoadAll())
        foreach (var l in file.Structure.Leagues)
        foreach (var po in l.Playoffs.Where(p => p.Stages.Count == 0))
        {
            if (!DateOnly.TryParse(po.Final, out var final) || !DateOnly.TryParse(l.Dates.Last, out var last)) continue;
            var rounds = PlayoffStages.Of(po).Count;
            if (rounds > 0 && final.AddDays(-7 * (rounds - 1)) <= last)
                wrong.Add($"{file.Structure.Name} {l.Id}: {rounds} rounds ending {po.Final}, last match {l.Dates.Last}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
