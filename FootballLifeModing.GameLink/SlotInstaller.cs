using FootballLifeModing.Core.Pes;
using FootballLifeModing.Core.Sider;
using FootballLifeModing.Data;

namespace FootballLifeModing.GameLink;

/// <summary>
/// Puts the career into the game once: two slot clubs, Career Home and Career Away, each with
/// <see cref="SlotSize"/> reserved players, in a livecpk root the app owns (so the shipped
/// files are never touched); the Sider module; and the folder the two sides swap files in.
/// Before every match the exporter rewrites the slots with that fixture's two clubs.
/// </summary>
public static class SlotInstaller
{
    public const string RootName = "_FL26Career";
    public const string ModuleName = "fl26career";
    public const int SlotSize = 40;
    public static readonly (string Name, string Abbr)[] Slots = [("Career Home", "CHO"), ("Career Away", "CAW")];

    public sealed record Report(GameLinkConfig Config, List<string> Log, List<string> Warnings);

    /// <param name="gameDir">The FL26 folder (with SiderAddons) or the Sider folder itself.</param>
    /// <param name="tablesDir">The game's unpacked pesdb tables (Team, Player, PlayerAssignment), or a folder holding common\etc\pesdb.</param>
    public static Report Install(WorldDb db, string gameDir, string tablesDir)
    {
        var sider = SiderSetup.Find(gameDir);
        var source = PesDb.FindTablesDir(tablesDir) ?? (PesDb.Exists(tablesDir, "Team") ? tablesDir : null)
                     ?? throw new BuildException($"no Team.bin in {tablesDir} or its {PesDb.RelativeDir}: unpack the game's tables first");
        var log = new List<string>();
        var warnings = new List<string>();
        var teams = PesDb.Load(source, "Team");
        var players = PesDb.Load(source, "Player");
        var assignments = PesDb.Load(source, "PlayerAssignment");

        var squads = SquadsOf(assignments);
        // a shipped club with a full squad is the model for both slots: its record, and its players' records
        var proto = squads.Where(s => s.Value.Count >= SlotSize).Select(s => s.Key).Order().FirstOrDefault();
        if (proto == 0) throw new BuildException($"no club in the tables has {SlotSize} players to copy");
        var teamIndex = Index(teams, TeamRec.Id);
        var playerIndex = Index(players, PlayerRec.Id);
        if (!teamIndex.ContainsKey(proto)) throw new BuildException($"club {proto} has players but no Team.bin record");

        if (players.Count + 2 * SlotSize > Squads.ShippedPlayerCap && players.Count <= Squads.ShippedPlayerCap)
            warnings.Add($"Player.bin will hold {players.Count + 2 * SlotSize} players, over the shipped cap of {Squads.ShippedPlayerCap}: FL26 needs Mod Studio's fl26caps module for that");

        var nextTeam = teamIndex.Keys.Max() + 1;
        var nextPlayer = playerIndex.Keys.Max() + 1;
        uint nextEntry = 0;
        for (var i = 0; i < assignments.Count; i++) nextEntry = Math.Max(nextEntry, Bin.U32(assignments.Record(i), AssignmentRec.EntryId));
        nextEntry++;

        var ids = new List<(uint Team, List<uint> Players)>();
        var model = squads[proto].Take(SlotSize).ToList();
        foreach (var (name, abbr) in Slots)
        {
            var team = teams.CopyRecord(teamIndex[proto]);
            var teamId = nextTeam++;
            Bin.PutU32(team, TeamRec.Id, teamId);
            Bin.PutStr(team, TeamRec.Name, name, TeamRec.NameLen);
            PutAbbr(team, abbr);
            teams.Append(team);

            var squad = new List<uint>();
            for (var order = 0; order < model.Count; order++)
            {
                var record = players.CopyRecord(playerIndex[model[order].Player]);
                var pid = nextPlayer++;
                Bin.PutU32(record, PlayerRec.Id, pid);
                for (var k = 0; k < PlayerRec.NameSlots; k++)
                    Bin.PutStr(record, PlayerRec.Name + k * PlayerRec.NameLen, $"{abbr} {order + 1:00}", PlayerRec.NameLen);
                players.Append(record);
                var entry = new byte[AssignmentRec.Size];
                Bin.PutU32(entry, AssignmentRec.EntryId, nextEntry++);
                Bin.PutU32(entry, AssignmentRec.Player, pid);
                Bin.PutU32(entry, AssignmentRec.Team, teamId);
                Bin.PutU32(entry, AssignmentRec.Pack, Pack(order, order + 1));
                assignments.Append(entry);
                squad.Add(pid);
            }
            ids.Add((teamId, squad));
            log.Add($"{name}: team {teamId}, players {squad[0]}–{squad[^1]}");
        }

        var root = sider.RootDir(RootName);
        var target = Path.Combine(root, PesDb.RelativeDir);
        foreach (var t in new[] { teams, players, assignments }) PesDb.Save(target, t);
        log.Add($"tables written to {target}");
        sider.EnsureCpkRoot(RootName);
        sider.InstallModule(ModuleName, ModuleSource());
        log.AddRange(sider.Log);
        warnings.Add("Abilities aren't written yet: the slot players keep the copied club's abilities until the Player.bin ability layout is filled in (IPlayerRecordWriter)");
        warnings.Add("Check in FL26 that Career Home and Career Away can be picked in Kick Off; they may need a competition entry");

        var config = new GameLinkConfig(gameDir, sider.SiderDir, RootName, ids[0].Team, ids[1].Team, ids[0].Players, ids[1].Players,
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Directory.CreateDirectory(config.ImportedDir);
        config.Save(db);
        return new Report(config, log, warnings);
    }

    /// <summary>The three-letter short name, which fills its field with no NUL after it.</summary>
    public static void PutAbbr(Span<byte> team, string abbr)
    {
        var field = team.Slice(TeamRec.Abbr, TeamRec.AbbrLen);
        field.Clear();
        Bin.Utf8Prefix(abbr.ToUpperInvariant(), TeamRec.AbbrLen).CopyTo(field);
    }

    /// <summary>A player's place in his squad: order in the high bits, shirt number in the low ten.</summary>
    public static uint Pack(int order, int shirt) => (uint)(order << 10 | shirt & 0x3ff);

    static Dictionary<uint, int> Index(PesTable table, int idOffset)
    {
        var index = new Dictionary<uint, int>();
        for (var i = 0; i < table.Count; i++) index[Bin.U32(table.Record(i), idOffset)] = i;
        return index;
    }

    static SortedDictionary<uint, List<(uint Player, uint Pack)>> SquadsOf(PesTable assignments)
    {
        var squads = new SortedDictionary<uint, List<(uint, uint)>>();
        for (var i = 0; i < assignments.Count; i++)
        {
            var r = assignments.Record(i);
            var team = Bin.U32(r, AssignmentRec.Team);
            if (!squads.TryGetValue(team, out var list)) squads[team] = list = [];
            list.Add((Bin.U32(r, AssignmentRec.Player), Bin.U32(r, AssignmentRec.Pack)));
        }
        return squads;
    }

    /// <summary>The Sider module, shipped inside this assembly.</summary>
    public static string ModuleSource()
    {
        using var s = typeof(SlotInstaller).Assembly.GetManifestResourceStream(ModuleName + ".lua")
                      ?? throw new InvalidOperationException("the fl26career.lua module isn't built into the app");
        return new StreamReader(s).ReadToEnd();
    }
}
