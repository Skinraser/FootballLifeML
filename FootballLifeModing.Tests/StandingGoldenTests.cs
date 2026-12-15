using System.Text.Json;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Writes every reading of you off a real save to a JSON file, so that a change meant to move
/// nothing can be checked against the same save before and after (docs/manager-standing.md, step 1).
/// Runs only when FL26_GOLDEN_SAVE names a copy of a save and FL26_GOLDEN_OUT the file to write.
/// </summary>
public class StandingGoldenTests
{
    [Fact]
    public void Writes_the_readings_of_you_off_a_save()
    {
        var save = Environment.GetEnvironmentVariable("FL26_GOLDEN_SAVE");
        var output = Environment.GetEnvironmentVariable("FL26_GOLDEN_OUT");
        if (string.IsNullOrEmpty(save) || string.IsNullOrEmpty(output)) return;
        using var db = WorldDb.Open(save);
        var structures = Path.Combine(Path.GetDirectoryName(save)!, Path.GetFileNameWithoutExtension(save) + ".structures");
        var game = new CareerGame(db, Directory.Exists(structures) ? structures : null);
        File.WriteAllText(output, JsonSerializer.Serialize(game.StandingReadings(), new JsonSerializerOptions { WriteIndented = true }));
        if (Environment.GetEnvironmentVariable("FL26_WORLD_OUT") is { Length: > 0 } world)
            File.WriteAllText(world, JsonSerializer.Serialize(game.WorldReadings(40), new JsonSerializerOptions { WriteIndented = true }));
    }
}
