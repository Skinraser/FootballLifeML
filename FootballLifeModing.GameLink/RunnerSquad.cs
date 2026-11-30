using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.GameLink;

/// <summary>
/// SiderAddons\career\squad.json: the exported match for the match runner (tools/game-bridge),
/// which writes the squads into the running game and brings the result back. Player ids are the
/// slot ids, so the result file it delivers maps back to ours like the Sider module's would.
/// </summary>
public static class RunnerSquad
{
    /// <summary>The runner writes this many players a side.</summary>
    public const int SideSize = 30;

    // of the game's 25 ability slots, the ones only a goalkeeper is good at, and where the physical ones start
    static readonly int[] KeeperSlots = [2, 14, 15, 16, 17];
    const int FirstPhysicalSlot = 18;
    const int AbilitySlots = 25, Unused = 40;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="crestOf">A club's crest picture (a png), when there is one, for the runner to put on its slot.</param>
    public static string Write(long fixtureId, GameLinkConfig config, MatchPlan plan, Func<long, string?>? crestOf = null)
    {
        object Side(MatchSquad squad, List<uint> slots) => new
        {
            name = squad.Club,
            crest = crestOf?.Invoke(squad.ClubId),
            // a slot left unwritten keeps whoever the game had in it, so a short squad is filled
            // out with men too weak to be picked
            players = Enumerable.Range(0, Math.Min(SideSize, slots.Count)).Select(i =>
            {
                var p = i < squad.Players.Count ? squad.Players[i] : null;
                var name = p?.Name ?? "Reserve";
                var position = p == null ? Positions.CMF : Array.IndexOf(Positions.Names, p.Position);
                return new { id = slots[i], name, @short = ShortName(name), pos = position, abil = Abilities(position, p?.Level ?? Unused) };
            }).ToList(),
        };

        var json = JsonSerializer.Serialize(new
        {
            version = 1,
            fixture = fixtureId.ToString(CultureInfo.InvariantCulture),
            home_team = config.HomeTeam,
            away_team = config.AwayTeam,
            results_dir = config.ResultsDir,
            written_at = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
            home = Side(plan.Home, config.HomePlayers),
            away = Side(plan.Away, config.AwayPlayers),
        }, Json);
        File.WriteAllText(config.SquadFile, json);
        return config.SquadFile;
    }

    static string ShortName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.ToUpperInvariant() ?? name;

    /// <summary>
    /// A stand-in until the game's ability slots are mapped to ours: the player's level in every
    /// slot his job uses, and a low value in the rest.
    /// </summary>
    static int[] Abilities(int position, int level)
    {
        var keeper = position == Positions.GK;
        var value = Math.Clamp(level, Unused, 99);
        return Enumerable.Range(0, AbilitySlots)
            .Select(i => i >= FirstPhysicalSlot || KeeperSlots.Contains(i) == keeper ? value : Unused).ToArray();
    }
}
