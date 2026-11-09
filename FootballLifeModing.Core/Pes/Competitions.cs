using System.Text;

namespace FootballLifeModing.Core.Pes;

/// <summary>
/// The three competition tables together, and the one operation a world needs on them: append a
/// league, copied from a shipped one (mkleague.add_league).
/// </summary>
public sealed class Competitions
{
    public PesTable Competition { get; }
    public PesTable Regulation { get; }
    public PesTable Entry { get; }

    public Competitions(PesTable competition, PesTable regulation, PesTable entry)
    {
        Competition = competition;
        Regulation = regulation;
        Entry = entry;
    }

    public static Competitions Load(string dir) =>
        new(PesDb.Load(dir, "Competition"), PesDb.Load(dir, "CompetitionRegulation"), PesDb.Load(dir, "CompetitionEntry"));

    public Competitions Clone() => new(Competition.Clone(), Regulation.Clone(), Entry.Clone());

    /// <summary>The prototype every new league is copied from, as in mkworld.</summary>
    public const string DefaultPrototype = "ENGLAND_D1_LEAGUE";

    // A database mod can rename a competition's code; the id stays, so a code is looked up by
    // name first and by its shipped id second (GitHub #54 of the Mod Studio project).
    static readonly Dictionary<string, int> ShippedCid = new()
    {
        ["ENGLAND_D1_LEAGUE"] = 9, ["ITALY_D1_LEAGUE"] = 10, ["SPAIN_D1_LEAGUE"] = 11, ["FRANCE_D1_LEAGUE"] = 12,
        ["NETHERLANDS_D1_LEAGUE"] = 13, ["PORTUGAL_D1_LEAGUE"] = 14, ["GERMANY_D1_LEAGUE"] = 39,
        ["ENGLAND_D2_LEAGUE"] = 66, ["SPAIN_D2_LEAGUE"] = 67, ["FRANCE_D2_LEAGUE"] = 68, ["ITALY_D2_LEAGUE"] = 69,
    };

    public static string CodeOf(ReadOnlySpan<byte> row)
    {
        var tail = row[CompetitionRec.Code..];
        var end = tail.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? tail : tail[..end]);
    }

    public int? FindCode(string code)
    {
        for (var i = 0; i < Competition.Count; i++)
            if (CodeOf(Competition.Record(i)) == code) return i;
        if (ShippedCid.TryGetValue(code, out var cid))
            for (var i = 0; i < Competition.Count; i++)
                if (Competition.Record(i)[CompetitionRec.Id] == cid) return i;
        return null;
    }

    public HashSet<int> CompetitionIds()
    {
        var s = new HashSet<int>();
        for (var i = 0; i < Competition.Count; i++) s.Add(Competition.Record(i)[CompetitionRec.Id]);
        return s;
    }

    public HashSet<int> RegulationIds()
    {
        var s = new HashSet<int>();
        for (var i = 0; i < Regulation.Count; i++) s.Add(Bin.U16(Regulation.Record(i), RegulationRec.Id));
        return s;
    }

    public int? RegulationIndex(int regId)
    {
        for (var i = 0; i < Regulation.Count; i++)
            if (Bin.U16(Regulation.Record(i), RegulationRec.Id) == regId) return i;
        return null;
    }

    /// <summary>
    /// Appends one league: a Competition row and a CompetitionRegulation row copied from
    /// <paramref name="prototypeCode"/>, and one CompetitionEntry per club.
    /// </summary>
    /// <param name="regionByte">The raw Competition.bin +3 byte (see <see cref="Regions.Encode"/>).</param>
    public void AddLeague(int cid, int regId, byte regionByte, string name, string code,
                          IReadOnlyList<uint> teams, string prototypeCode = DefaultPrototype, int? tier = null)
    {
        if (CompetitionIds().Contains(cid)) throw new BuildException($"competition id {cid} is taken");
        if (RegulationIds().Contains(regId)) throw new BuildException($"regulation id {regId} is taken");
        var src = FindCode(prototypeCode) ?? throw new BuildException($"no competition row coded {prototypeCode} to copy");

        var c = Competition.CopyRecord(src);
        var srcCid = c[CompetitionRec.Id];
        c[CompetitionRec.Region] = regionByte;
        c[CompetitionRec.Id] = (byte)cid;
        Bin.PutStr(c, CompetitionRec.Code, code, CompetitionRec.Size - CompetitionRec.Code);
        Competition.Append(c);

        // the regulation to copy is the one that belongs to that same competition
        var rsrc = -1;
        for (var i = 0; i < Regulation.Count; i++)
            if (Regulation.Record(i)[RegulationRec.CompetitionId] == srcCid) { rsrc = i; break; }
        if (rsrc < 0) throw new BuildException($"no regulation of competition {srcCid} ({prototypeCode}) to copy");
        var g = Regulation.CopyRecord(rsrc);
        // +0x00 is the division this one relegates into; zero means nothing below, right for a new league
        Bin.PutU16(g, RegulationRec.Below, 0);
        Bin.PutU16(g, RegulationRec.Id, regId);
        g[RegulationRec.CompetitionId] = (byte)cid;
        g[RegulationRec.Teams] = (byte)((g[RegulationRec.Teams] & 0xc0) | (teams.Count & 0x3f));
        if (tier is { } t) SetTier(g, t);
        PutNames(g, name);
        Regulation.Append(g);

        uint eid = 0;
        for (var i = 0; i < Entry.Count; i++) eid = Math.Max(eid, Bin.U32(Entry.Record(i), EntryRec.EntryId));
        for (var k = 0; k < teams.Count; k++)
        {
            var e = new byte[EntryRec.Size];
            Bin.PutU32(e, EntryRec.Team, teams[k]);
            Bin.PutU32(e, EntryRec.EntryId, eid + 1 + (uint)k);
            e[EntryRec.CompetitionId] = (byte)cid;
            e[EntryRec.Order] = (byte)(k + 1);
            Entry.Append(e);
        }
    }

    /// <summary>The name in all 20 language slots; writing only the first leaves the prototype's name on screen.</summary>
    public static void PutNames(Span<byte> reg, string name)
    {
        for (var k = 0; k < RegulationRec.NameSlots; k++)
            Bin.PutStr(reg, RegulationRec.NameAt(k), name, RegulationRec.NameSlot);
    }

    public static string NameOf(ReadOnlySpan<byte> reg) => Bin.CStr(reg.Slice(RegulationRec.Name, RegulationRec.NameSlot));

    /// <summary>
    /// The division (1 = top). The file field has 3 bits, but the game keeps only 1..3 unless
    /// Mod Studio's experimental fl26rank.lua is installed.
    /// </summary>
    public static void SetTier(Span<byte> reg, int tier)
    {
        if (tier is < 1 or > 7) throw new BuildException($"tier {tier} is not 1..7");
        var v = Bin.U32(reg, RegulationRec.Rules);
        v = (v & ~((uint)RegulationRec.TierMask << RegulationRec.TierShift)) | ((uint)tier << RegulationRec.TierShift);
        Bin.PutU32(reg, RegulationRec.Rules, v);
    }

    public static int GetTier(ReadOnlySpan<byte> reg) =>
        (int)((Bin.U32(reg, RegulationRec.Rules) >> RegulationRec.TierShift) & RegulationRec.TierMask);

    public static void SetLegs(Span<byte> reg, int legs)
    {
        var v = Bin.U32(reg, RegulationRec.Rules);
        v = (v & ~((uint)RegulationRec.LegsMask << RegulationRec.LegsShift)) | ((uint)legs << RegulationRec.LegsShift);
        Bin.PutU32(reg, RegulationRec.Rules, v);
    }

    public static int GetLegs(ReadOnlySpan<byte> reg) =>
        (int)((Bin.U32(reg, RegulationRec.Rules) >> RegulationRec.LegsShift) & RegulationRec.LegsMask);

    /// <summary>
    /// Makes <paramref name="childRegId"/> the division under <paramref name="parentRegId"/>, the way
    /// leaguebuilder.build links them: the child takes the parent's calendar shape, then its own
    /// division, and the link is written both ways.
    /// </summary>
    public void LinkDivisions(int parentRegId, int childRegId, int childTier)
    {
        var pi = RegulationIndex(parentRegId) ?? throw new BuildException($"no regulation {parentRegId} to put a division under");
        var ci = RegulationIndex(childRegId) ?? throw new BuildException($"no regulation {childRegId}");
        var parent = Regulation.Record(pi);
        var child = Regulation.Record(ci);
        Bin.PutU32(child, RegulationRec.Rules, Bin.U32(parent, RegulationRec.Rules));
        SetTier(child, childTier);
        Bin.PutU16(child, RegulationRec.Above, parentRegId);
        Bin.PutU16(parent, RegulationRec.Below, childRegId);
    }
}

/// <summary>Region ids and the Competition.bin byte they are stored in (mkleague.enc_region / dec_region).</summary>
public static class Regions
{
    /// <summary>
    /// Bits 3..7 hold the region and bit 0 its sixth bit, which the game reads only with
    /// Mod Studio's fl26reg64.lua; ids 0..31 are just id * 8.
    /// </summary>
    public static byte Encode(int regionId)
    {
        if (regionId is < 0 or >= 64) throw new BuildException($"region {regionId} is outside 0..63");
        return (byte)(((regionId & 0x1f) << 3) | ((regionId >> 5) & 1));
    }

    public static int Decode(byte b) => ((b >> 3) & 0x1f) | ((b & 1) << 5);
}

public sealed class BuildException(string message) : Exception(message);
