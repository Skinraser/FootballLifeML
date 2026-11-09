namespace FootballLifeModing.Core.Pes;

/// <summary>
/// The game's database tables (common/etc/pesdb/*.bin) and their record sizes, as the exe's
/// lazy table loader lays them out (pesdb.py TABLES / REC).
/// </summary>
public static class PesDb
{
    public const string RelativeDir = "common/etc/pesdb";

    public static readonly IReadOnlyDictionary<string, int> RecordSizes = new Dictionary<string, int>
    {
        ["Ball"] = 140, ["BallCondition"] = 8, ["Boots"] = 304, ["Coach"] = 100, ["CoachDeleteList"] = 4,
        ["Competition"] = 36, ["CompetitionEntry"] = 12, ["CompetitionKind"] = 88,
        ["CompetitionRegulation"] = 2352, ["Country"] = 1420, ["Derby"] = 12, ["Glove"] = 204,
        ["MyclubCoach"] = 192, ["MyclubTactics"] = 12, ["MyclubTacticsFromation"] = 12, ["Player"] = 312,
        ["PlayerAssignment"] = 16, ["PlayerDeleteList"] = 4, ["SpecialPlayerAssignment"] = 16,
        ["Stadium"] = 392, ["StadiumOrder"] = 8, ["StadiumOrderInConfederation"] = 8, ["StadiumWeight"] = 8,
        ["Tactics"] = 12, ["TacticsFormation"] = 12, ["Team"] = 1532, ["PlayerWeekno"] = 12, ["TeamWeekno"] = 8,
    };

    /// <summary>The tables a world needs from the shipped game to be built.</summary>
    public static readonly string[] Required = ["Team", "Coach", "Competition", "CompetitionRegulation", "CompetitionEntry", "Player", "PlayerAssignment"];

    public static string PathOf(string dir, string table) => Path.Combine(dir, table + ".bin");

    public static bool Exists(string dir, string table) => File.Exists(PathOf(dir, table));

    /// <summary>Loads a table that may or may not be WESYS-wrapped, keeping its header flags.</summary>
    public static PesTable Load(string dir, string table)
    {
        var path = PathOf(dir, table);
        if (!File.Exists(path))
            throw new FileNotFoundException($"{table}.bin not found in {dir}. Unpack the game's tables first.", path);
        var raw = File.ReadAllBytes(path);
        var plain = Wesys.IsWrapped(raw) ? Wesys.Unpack(raw) : raw;
        return new PesTable(table, RecordSizes[table], plain, Wesys.Flags(raw));
    }

    public static void Save(string dir, PesTable table, byte[]? flags = null)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(PathOf(dir, table.Name), table.Pack(flags));
    }

    /// <summary>The folder that holds the tables: either the folder itself or its common/etc/pesdb.</summary>
    public static string? FindTablesDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        foreach (var d in new[] { dir, Path.Combine(dir, RelativeDir) })
            if (Exists(d, "CompetitionRegulation")) return d;
        return null;
    }
}
