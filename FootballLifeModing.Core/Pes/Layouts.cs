namespace FootballLifeModing.Core.Pes;

// Field offsets of the records a world touches. Every offset here is taken from the FL26 Mod
// Studio tools (mkleague.py, mkworld.py, mkcoaches.py, mkplayers.py, mkflags.py, leaguebuilder.py),
// which read them out of FL_2026.exe and the shipped tables.

/// <summary>Competition.bin, 36 bytes.</summary>
public static class CompetitionRec
{
    public const int Size = 36;
    public const int Region = 3;   // region byte, see Regions.Encode
    public const int Id = 5;       // competition id, one byte
    public const int Flag = 6;
    public const int Code = 8;     // code string, e.g. ENGLAND_D1_LEAGUE, to the record's end
}

/// <summary>CompetitionRegulation.bin, 2352 bytes: the rulebook of a competition.</summary>
public static class RegulationRec
{
    public const int Size = 2352;
    public const int Below = 0x00;     // u16: the regulation this one relegates into, 0 = none
    public const int Id = 0x02;        // u16: regulation id
    public const int Above = 0x04;     // u16: the regulation one division up
    public const int CompetitionId = 0x08;
    public const int Type = 0x09;      // 4 = league, 9 = split total
    public const int Teams = 0x0b;     // low 6 bits: number of clubs
    public const int Rules = 0x10;     // u32: legs in bits 12-14, division in bits 15-17
    public const int Name = 0x14;      // name slots 0..9
    public const int NameRun2 = 0x4b2; // name slots 10..19
    public const int NameSlot = 0x73;
    public const int NameSlots = 20;

    public const int TypeLeague = 4;
    public const int TypeSplitTotal = 9;
    public const int LegsShift = 12, LegsMask = 7;
    public const int TierShift = 15, TierMask = 7;

    public static int NameAt(int slot) => slot < 10 ? Name + slot * NameSlot : NameRun2 + (slot - 10) * NameSlot;
}

/// <summary>CompetitionEntry.bin, 12 bytes per club in a competition.</summary>
public static class EntryRec
{
    public const int Size = 12;
    public const int Team = 0x00;      // u32
    public const int EntryId = 0x04;   // u32, unique
    public const int CompetitionId = 0x08;
    public const int Order = 0x09;     // position in the competition, from 1
}

/// <summary>Team.bin, 1532 bytes.</summary>
public static class TeamRec
{
    public const int Size = 1532;
    public const int Coach = 0x00;     // u32: the manager's Coach.bin id (mkworld calls it T_ALT)
    public const int Id = 0x08;        // u32: team id
    public const int Name = 0x170, NameLen = 0x46;
    public const int Abbr = 0x372, AbbrLen = 3;
    public const int NationalityBit = 562, NationalityBits = 9;
}

/// <summary>Coach.bin, 100 bytes.</summary>
public static class CoachRec
{
    public const int Size = 100;
    public const int Id = 0x00;
    public const int Bits = 0x04;      // low 9 bits: nationality
    public const int Name1 = 0x08, Name2 = 0x36, NameLen = 46;
}

/// <summary>Player.bin, 312 bytes.</summary>
public static class PlayerRec
{
    public const int Size = 312;
    public const int Id = 0x08;
    public const int Name = 0x44, NameLen = 0x3d, NameSlots = 4;
}

/// <summary>PlayerAssignment.bin, 16 bytes: one player in one squad.</summary>
public static class AssignmentRec
{
    public const int Size = 16;
    public const int EntryId = 0x00, Player = 0x04, Team = 0x08, Pack = 0x0c; // pack: order << 10 | shirt number
}

/// <summary>Country.bin, 1420 bytes.</summary>
public static class CountryRec
{
    public const int Size = 1420;
    public const int EnglishName = 288;
    public const int NameLen = 70;
    public static int FlagId(ReadOnlySpan<byte> r) => (int)((Bin.U32(r, 0) >> 10) & 0x1ff);
}
