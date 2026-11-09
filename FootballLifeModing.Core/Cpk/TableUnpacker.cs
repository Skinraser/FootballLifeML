using FootballLifeModing.Core.Pes;

namespace FootballLifeModing.Core.Cpk;

/// <summary>
/// Unpacks the game's database tables from its archives, later archives over earlier ones as the
/// game layers them (leaguebuilder.unpack_tables): download/data_s2526*.cpk, then the update's
/// download/data_extra*.cpk.
/// </summary>
public static class TableUnpacker
{
    public static List<string> Archives(string gameDir)
    {
        var d = Path.Combine(gameDir, "download");
        if (!Directory.Exists(d)) return [];
        static List<string> Sorted(string dir, string pattern) =>
            Directory.GetFiles(dir, pattern).OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).ToList();
        return [.. Sorted(d, "data_s2526*.cpk"), .. Sorted(d, "data_extra*.cpk")];
    }

    /// <summary>Returns the folder holding the unpacked tables (outDir/common/etc/pesdb).</summary>
    public static string Unpack(string gameDir, string outDir, Action<string>? log = null)
    {
        var cpks = Archives(gameDir);
        if (cpks.Count == 0)
            throw new BuildException($"no download/data_s2526*.cpk in {gameDir}: is that the game folder (the one with FL_2026.exe)?");
        foreach (var c in cpks)
        {
            var n = CpkReader.Extract(c, outDir, ["common/etc/pesdb/"]);
            log?.Invoke($"{Path.GetFileName(c)}: {n} tables");
        }
        var tables = Path.Combine(outDir, PesDb.RelativeDir);
        if (!PesDb.Exists(tables, "Team")) throw new BuildException("the archives held no Team.bin");
        return tables;
    }
}
