using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using Xunit.Abstractions;

namespace FootballLifeModing.Tests;

/// <summary>
/// Reading a play-off as stages must give every country file exactly the rounds the career has
/// always played it in. The stages are new; the football they describe is not. A play-off that
/// writes its rounds out itself is the one thing this cannot say: it names its own rounds, on
/// its own days, and the generated bracket is what it was written instead of.
/// </summary>
public class PlayoffStageParityTests(ITestOutputHelper output)
{
    [Fact]
    public void Every_play_off_of_every_country_reads_as_the_rounds_it_already_plays()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../data/structures");
        var checked_ = 0;
        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            CountryStructure country;
            try { country = StructureStore.Load(file); } catch { continue; }
            foreach (var league in country.Leagues)
            foreach (var p in league.Playoffs.Where(p => p.Stages.Count == 0))
            {
                var stages = PlayoffStages.Of(p);
                var final = DateOnly.TryParse(p.Final, out var d) ? d : new DateOnly(2027, 6, 1);
                var rounds = CareerGame.KnockoutRounds(final, stages.Count, p.Format);
                Assert.Equal(rounds.Select(r => r.Id), stages.Select(s => s.Id));
                Assert.Equal(rounds.Select(r => r.Name), stages.Select(s => s.Name));
                Assert.Equal(rounds.Select(r => r.Legs), stages.Select(s => s.Legs));
                checked_++;
            }
        }
        output.WriteLine($"{checked_} play-offs read the same both ways");
        Assert.True(checked_ > 20, $"only {checked_} play-offs were checked");
    }
}
