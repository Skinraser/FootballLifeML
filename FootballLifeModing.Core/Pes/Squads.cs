namespace FootballLifeModing.Core.Pes;

/// <summary>
/// Placeholder squads for the added clubs (mkplayers.py): a shipped squad cloned whole, so every
/// new squad keeps a legal spread of positions, a goalkeeper and its shirt numbers, and renamed.
/// Without players a new league runs its calendar and forfeits every match.
/// </summary>
public static class Squads
{
    /// <summary>The shipped player cap is 30,001; Mod Studio's fl26caps patch set raises it to 51,729.</summary>
    public const int ShippedPlayerCap = 30001;
    public const int PatchedPlayerCap = 51729;

    public sealed record Result(int Clubs, int ClubsWanted, int PerClub, uint PrototypeClub, int PlayersTotal);

    public static Result Fill(PesTable players, PesTable assignments, IReadOnlyList<uint> newClubs,
                              int perClub, int playerCap, Func<int, string>? nameFormat = null)
    {
        nameFormat ??= n => $"FL P{n:00000}";

        // the prototype squad: the shipped club with the lowest id that has at least perClub players
        var byClub = new SortedDictionary<uint, List<(uint Pid, uint Pack)>>();
        for (var i = 0; i < assignments.Count; i++)
        {
            var r = assignments.Record(i);
            var team = Bin.U32(r, AssignmentRec.Team);
            if (!byClub.TryGetValue(team, out var list)) byClub[team] = list = [];
            list.Add((Bin.U32(r, AssignmentRec.Player), Bin.U32(r, AssignmentRec.Pack)));
        }
        var proto = byClub.FirstOrDefault(kv => kv.Value.Count >= perClub);
        if (proto.Value == null) throw new BuildException($"no shipped club has {perClub} players to copy");
        var squad = proto.Value.Take(perClub).ToList();

        var index = new Dictionary<uint, int>();
        for (var i = 0; i < players.Count; i++) index[Bin.U32(players.Record(i), PlayerRec.Id)] = i;

        var room = playerCap - players.Count;
        var fit = Math.Max(0, room / perClub);
        var clubs = newClubs.Take(fit).ToList();
        if (clubs.Count == 0 && newClubs.Count > 0)
            throw new BuildException($"the player cap {playerCap} leaves no room for even one squad of {perClub}");

        var pid = index.Keys.Max() + 1;
        uint eid = 0;
        for (var i = 0; i < assignments.Count; i++) eid = Math.Max(eid, Bin.U32(assignments.Record(i), AssignmentRec.EntryId));
        eid++;

        var made = 0;
        foreach (var club in clubs)
        {
            foreach (var (srcPid, pack) in squad)
            {
                var r = players.CopyRecord(index[srcPid]);
                Bin.PutU32(r, PlayerRec.Id, pid);
                var nm = nameFormat(made + 1);
                for (var k = 0; k < PlayerRec.NameSlots; k++)
                    Bin.PutStr(r, PlayerRec.Name + k * PlayerRec.NameLen, nm, PlayerRec.NameLen);
                players.Append(r);

                var e = new byte[AssignmentRec.Size];
                Bin.PutU32(e, AssignmentRec.EntryId, eid);
                Bin.PutU32(e, AssignmentRec.Player, pid);
                Bin.PutU32(e, AssignmentRec.Team, club);
                Bin.PutU32(e, AssignmentRec.Pack, pack);
                assignments.Append(e);
                pid++;
                eid++;
                made++;
            }
        }
        return new Result(clubs.Count, newClubs.Count, perClub, proto.Key, players.Count);
    }
}
