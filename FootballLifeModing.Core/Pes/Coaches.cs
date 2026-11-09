namespace FootballLifeModing.Core.Pes;

/// <summary>
/// A manager for every added club (mkcoaches.add_coaches). A club names its manager in the first
/// dword of its Team.bin record; when Coach.bin has no such id the game shows a copy of its first
/// coach at every added club.
/// </summary>
public static class Coaches
{
    public sealed record Result(int Clubs, int Kept, int Shared, int Added, uint TemplateId);

    public static int ClubCountry(ReadOnlySpan<byte> team)
    {
        const int bit = TeamRec.NationalityBit, bits = TeamRec.NationalityBits;
        int lo = bit / 8, hi = (bit + bits + 7) / 8;
        ulong v = 0;
        for (var i = hi - 1; i >= lo; i--) v = (v << 8) | team[i];
        return (int)((v >> (bit % 8)) & ((1UL << bits) - 1));
    }

    /// <summary>
    /// Appends to <paramref name="coaches"/> one record per club with id ≥ <paramref name="minTeamId"/>
    /// whose manager id is missing. <paramref name="names"/> maps a team id to its manager's name;
    /// the rest are named by <paramref name="nameFormat"/> numbered by the club's place among the added ones.
    /// </summary>
    public static Result AddMissing(PesTable coaches, PesTable teams, uint minTeamId,
                                    Func<int, string>? nameFormat = null,
                                    IReadOnlyDictionary<uint, string>? names = null)
    {
        nameFormat ??= n => $"FL M{n:0000}";
        var have = new HashSet<uint>();
        for (var i = 0; i < coaches.Count; i++) have.Add(Bin.U32(coaches.Record(i), CoachRec.Id));

        // template: the last shipped coach no club employs, so a clone copies nobody's record
        var employed = new HashSet<uint>();
        for (var i = 0; i < teams.Count; i++) employed.Add(Bin.U32(teams.Record(i), TeamRec.Coach));
        var tplIndex = coaches.Count - 1;
        for (var i = coaches.Count - 1; i >= 0; i--)
            if (!employed.Contains(Bin.U32(coaches.Record(i), CoachRec.Id))) { tplIndex = i; break; }
        var tpl = coaches.CopyRecord(tplIndex);

        var newIds = new HashSet<uint>();
        int clubs = 0, kept = 0, shared = 0, added = 0;
        for (var i = 0; i < teams.Count; i++)
        {
            var rec = teams.Record(i);
            var teamId = Bin.U32(rec, TeamRec.Id);
            if (teamId < minTeamId) continue;
            clubs++;
            var coachId = Bin.U32(rec, TeamRec.Coach);
            if (have.Contains(coachId)) { kept++; continue; }
            if (!newIds.Add(coachId)) { shared++; continue; }   // two clubs naming one missing manager: one record

            var r = (byte[])tpl.Clone();
            Bin.PutU32(r, CoachRec.Id, coachId);
            var name = names != null && names.TryGetValue(teamId, out var n) && !string.IsNullOrWhiteSpace(n) ? n : nameFormat(clubs);
            var nm = Bin.Utf8Prefix(name, CoachRec.NameLen - 1);
            Array.Clear(r, CoachRec.Name1, CoachRec.NameLen);
            Array.Clear(r, CoachRec.Name2, CoachRec.NameLen);
            nm.CopyTo(r, CoachRec.Name1);
            nm.CopyTo(r, CoachRec.Name2);
            var bitsV = (Bin.U32(r, CoachRec.Bits) & ~0x1ffu) | (uint)ClubCountry(rec);
            Bin.PutU32(r, CoachRec.Bits, bitsV);
            coaches.Append(r);
            added++;
        }
        return new Result(clubs, kept, shared, added, Bin.U32(tpl, CoachRec.Id));
    }
}
