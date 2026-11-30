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

    // The game puts the same slots of a test club on the pitch whoever is in them, in its own
    // 3-5-2 (seen in two matches): the keeper's slot first, then the ten outfield ones, and the
    // slots its substitutes came from
    static readonly (int Slot, int Position)[] Lineup =
    [
        (0, Positions.GK), (13, Positions.CB), (5, Positions.CB), (10, Positions.CB), (23, Positions.DMF), (19, Positions.CMF),
        (9, Positions.CMF), (24, Positions.LMF), (27, Positions.RMF), (14, Positions.CF), (11, Positions.CF),
    ];
    static readonly int[] BenchSlots = [22, 16, 6, 15];

    // where each position stands (x across, y up the pitch), by position number: how far a man is moved
    static readonly (int X, int Y)[] Spots =
        [(50, 6), (50, 24), (14, 28), (86, 28), (50, 44), (50, 54), (16, 60), (84, 60), (50, 66), (16, 78), (84, 78), (50, 76), (50, 84)];

    /// <summary>
    /// Which of a club's slots each man goes into, so that the eleven we start are the eleven the
    /// game starts: our keeper in its keeper's slot, the other ten in the places nearest their
    /// own, then the bench and the rest. A slot with nobody for it is null.
    /// </summary>
    public static MatchSquadPlayer?[] Arrange(MatchSquad squad, int size)
    {
        var slots = new MatchSquadPlayer?[size];
        var men = squad.Players.Take(size).ToList();
        if (size <= Lineup.Max(l => l.Slot))
        {
            men.CopyTo(slots!);
            return slots;
        }

        var eleven = men.Take(Lineup.Length).ToList();
        var keeper = eleven.FirstOrDefault(p => p.Position == Positions.Names[Positions.GK]) ?? eleven.FirstOrDefault();
        if (keeper != null) slots[Lineup[0].Slot] = keeper;
        var outfield = eleven.Where(p => p != keeper).ToList();
        var places = Nearest(outfield);
        for (var i = 0; i < outfield.Count; i++) slots[Lineup[1 + places[i]].Slot] = outfield[i];

        var starting = Lineup.Select(l => l.Slot).ToHashSet();
        var free = new Queue<int>(BenchSlots.Concat(Enumerable.Range(0, size).Where(i => !starting.Contains(i) && !BenchSlots.Contains(i))));
        foreach (var p in men.Skip(Lineup.Length)) slots[free.Dequeue()] = p;
        return slots;
    }

    /// <summary>An outfield place for each man, none shared, with the least movement in all.</summary>
    static int[] Nearest(List<MatchSquadPlayer> men)
    {
        var places = Lineup.Length - 1;
        // best[taken] = the least it costs to give the first men (as many as places taken) exactly those places
        var best = Enumerable.Repeat(int.MaxValue, 1 << places).ToArray();
        var from = new int[1 << places];
        best[0] = 0;
        var end = 0;
        for (var taken = 0; taken < best.Length; taken++)
        {
            var next = int.PopCount(taken);
            if (best[taken] == int.MaxValue) continue;
            if (next == men.Count)
            {
                if (int.PopCount(end) != men.Count || best[taken] < best[end]) end = taken;
                continue;
            }
            var own = Spots[Array.IndexOf(Positions.Names, men[next].Position)];
            for (var place = 0; place < places; place++)
            {
                if ((taken & (1 << place)) != 0) continue;
                var spot = Spots[Lineup[1 + place].Position];
                var cost = best[taken] + (own.X - spot.X) * (own.X - spot.X) + (own.Y - spot.Y) * (own.Y - spot.Y);
                var with = taken | (1 << place);
                if (cost >= best[with]) continue;
                best[with] = cost;
                from[with] = place;
            }
        }
        var result = new int[men.Count];
        for (var i = men.Count - 1; i >= 0; i--)
        {
            result[i] = from[end];
            end &= ~(1 << from[end]);
        }
        return result;
    }

    // of the game's 25 ability slots, the ones only a goalkeeper is good at, and where the physical ones start
    static readonly int[] KeeperSlots = [2, 14, 15, 16, 17];
    const int FirstPhysicalSlot = 18;
    const int AbilitySlots = 25, Unused = 40;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="crestOf">A club's crest picture (a png), when there is one, for the runner to put on its slot.</param>
    public static string Write(long fixtureId, GameLinkConfig config, MatchPlan plan, Func<long, string?>? crestOf = null)
    {
        object Side(MatchSquad squad, List<uint> slots)
        {
            var size = Math.Min(SideSize, slots.Count);
            // the runner's clubs start fixed slots; the link's own slot clubs take the squad in order
            var men = config.Runner != null ? Arrange(squad, size)
                : Enumerable.Range(0, size).Select(i => i < squad.Players.Count ? squad.Players[i] : null).ToArray();
            return new
            {
                name = squad.Club,
                crest = crestOf?.Invoke(squad.ClubId),
                // a slot left unwritten keeps whoever the game had in it, so a short squad is
                // filled out with stand-ins
                players = men.Select((p, i) =>
                {
                    var name = p?.Name ?? "Reserve";
                    var position = p == null ? Positions.CMF : Array.IndexOf(Positions.Names, p.Position);
                    return new { id = slots[i], name, @short = ShortName(name), pos = position, abil = Abilities(position, p?.Level ?? Unused) };
                }).ToList(),
            };
        }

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
