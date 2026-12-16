using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// A copy of a save played on for so many months with a given structures folder, kept for
/// measuring the world's money afterwards (docs/broadcasting-other-leagues.md, step 3). The save
/// itself is only read. Skipped unless asked for:
///   FL26_TV_SAVE=path.fl26db FL26_TV_STRUCTURES=dir FL26_TV_OUT=copy.fl26db FL26_TV_MONTHS=24 dotnet test --filter TvSplitRunTests
/// </summary>
public class TvSplitRunTests
{
    [Fact]
    public void A_save_plays_on_with_the_given_structures()
    {
        if (Environment.GetEnvironmentVariable("FL26_TV_SAVE") is not { Length: > 0 } save) return;
        var structures = Environment.GetEnvironmentVariable("FL26_TV_STRUCTURES")!;
        var copy = Environment.GetEnvironmentVariable("FL26_TV_OUT")!;
        var months = int.TryParse(Environment.GetEnvironmentVariable("FL26_TV_MONTHS"), out var n) ? n : 24;

        if (File.Exists(copy)) File.Delete(copy);
        using (var src = new SqliteConnection($"Data Source={save};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }
        using var db = WorldDb.Open(copy);
        var game = new CareerGame(db, structures);
        var until = DateOnly.Parse(game.Info().Date).AddMonths(months).ToString("yyyy-MM-dd");
        for (var i = 0; i < 2000 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
        {
            if (game.Info().SeasonOver) { game.NextSeason(); continue; }
            var day = DateOnly.Parse(game.Info().Date);
            var to = day.AddDays(30).ToString("yyyy-MM-dd");
            game.SimulateTo(string.CompareOrdinal(to, until) < 0 ? to : until);
            if (DateOnly.Parse(game.Info().Date) == day) game.SimulateTo(day.AddDays(1).ToString("yyyy-MM-dd"));
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} {game.Info().Date}");
        }
    }
}
