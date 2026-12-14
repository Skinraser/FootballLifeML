using System.Runtime.CompilerServices;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The tests of a season were written before clubs asked for pre-season friendlies, and they run a
/// career from its first day expecting its first match to be the first that counts. Pre-season is
/// left out of their careers; FriendlyTests turns it on for its own (docs/pre-season.md).
/// </summary>
static class PreSeasonOff
{
    [ModuleInitializer]
    internal static void Init() => CareerGame.PreSeasonByDefault = false;
}
