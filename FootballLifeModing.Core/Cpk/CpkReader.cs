using System.Buffers.Binary;
using System.Text;

namespace FootballLifeModing.Core.Cpk;

public sealed record CpkFile(string Path, long Offset, long Size, long ExtractSize);

/// <summary>
/// Reads CRI .cpk archives the way FL26 Mod Studio's cpkread.py does: the @UTF header table, the
/// TOC table, and CRILAYLA-compressed entries.
/// </summary>
public static class CpkReader
{
    /// <summary>Every file in the archive's table of contents, with its absolute offset.</summary>
    public static List<CpkFile> List(Stream f)
    {
        f.Position = 0;
        var hdr = ReadExactly(f, 16);
        if (Encoding.ASCII.GetString(hdr, 0, 4) != "CPK ") throw new InvalidDataException("not a CPK archive");
        var cpk = ParseUtf(ReadExactly(f, (int)BinaryPrimitives.ReadUInt64LittleEndian(hdr.AsSpan(8)) + 8))[0];
        var tocOff = Convert.ToInt64(cpk["TocOffset"]);
        var content = cpk.TryGetValue("ContentOffset", out var ca) && ca != null ? Convert.ToInt64(ca) : 0;
        f.Position = tocOff;
        var t = ReadExactly(f, 16);
        var rows = ParseUtf(ReadExactly(f, (int)BinaryPrimitives.ReadUInt64LittleEndian(t.AsSpan(8)) + 8));
        var baseOff = content != 0 ? Math.Min(tocOff, content) : tocOff;
        return rows.Select(r =>
        {
            var dir = r.GetValueOrDefault("DirName") as string ?? "";
            var name = r.GetValueOrDefault("FileName") as string ?? "";
            return new CpkFile(dir.Length > 0 ? dir + "/" + name : name, baseOff + Convert.ToInt64(r["FileOffset"]),
                               Convert.ToInt64(r["FileSize"]), Convert.ToInt64(r["ExtractSize"]));
        }).ToList();
    }

    public static byte[] Read(Stream f, CpkFile e)
    {
        f.Position = e.Offset;
        var d = ReadExactly(f, (int)e.Size);
        if (e.ExtractSize > e.Size && d.Length >= 8 && Encoding.ASCII.GetString(d, 0, 8) == "CRILAYLA")
            d = Crilayla(d);
        return d;
    }

    /// <summary>Writes every file whose path contains one of <paramref name="parts"/> (all when none); returns how many.</summary>
    public static int Extract(string cpkPath, string outDir, IReadOnlyCollection<string> parts, Action<string>? log = null)
    {
        using var f = File.OpenRead(cpkPath);
        var n = 0;
        foreach (var e in List(f))
        {
            if (parts.Count > 0 && !parts.Any(p => e.Path.Contains(p, StringComparison.Ordinal))) continue;
            var d = Read(f, e);
            var op = Path.Combine(outDir, e.Path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(op)!);
            File.WriteAllBytes(op, d);
            n++;
            log?.Invoke($"{d.Length} {e.Path}");
        }
        return n;
    }

    /// <summary>A CRI @UTF table as rows of column name to value.</summary>
    public static List<Dictionary<string, object?>> ParseUtf(byte[] data)
    {
        if (Encoding.ASCII.GetString(data, 0, 4) != "@UTF") throw new InvalidDataException("not a CRI table");
        var size = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4));
        var b = data.AsSpan(8, size).ToArray();
        var rowsOff = (int)BE32(b, 0);
        var stringsOff = (int)BE32(b, 4);
        var nCols = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(16));
        var rowLen = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(18));
        var nRows = (int)BE32(b, 20);

        string Str(uint o)
        {
            var start = stringsOff + (int)o;
            var end = Array.IndexOf(b, (byte)0, start);
            return Encoding.UTF8.GetString(b, start, end - start);
        }

        var cols = new List<(string Name, int Storage, int Type, object? Const)>();
        var p = 24;
        for (var c = 0; c < nCols; c++)
        {
            var flags = b[p];
            var name = Str(BE32(b, p + 1));
            p += 5;
            int storage = flags & 0xf0, type = flags & 0x0f;
            object? constant = null;
            if (storage == 0x30) constant = ReadValue(b, ref p, type, Str);
            cols.Add((name, storage, type, constant));
        }
        var rows = new List<Dictionary<string, object?>>();
        for (var r = 0; r < nRows; r++)
        {
            p = rowsOff + r * rowLen;
            var row = new Dictionary<string, object?>();
            foreach (var (name, storage, type, constant) in cols)
                row[name] = storage switch
                {
                    0x30 => constant,
                    0x10 => null,
                    _ => ReadValue(b, ref p, type, Str),
                };
            rows.Add(row);
        }
        return rows;
    }

    static object ReadValue(byte[] b, ref int p, int type, Func<uint, string> str)
    {
        var s = b.AsSpan(p);
        (object v, int n) = type switch
        {
            0 => ((object)b[p], 1),
            1 => ((sbyte)b[p], 1),
            2 => (BinaryPrimitives.ReadUInt16BigEndian(s), 2),
            3 => (BinaryPrimitives.ReadInt16BigEndian(s), 2),
            4 => (BinaryPrimitives.ReadUInt32BigEndian(s), 4),
            5 => (BinaryPrimitives.ReadInt32BigEndian(s), 4),
            6 => (BinaryPrimitives.ReadUInt64BigEndian(s), 8),
            7 => (BinaryPrimitives.ReadInt64BigEndian(s), 8),
            8 => (BinaryPrimitives.ReadSingleBigEndian(s), 4),
            0xa => (str(BinaryPrimitives.ReadUInt32BigEndian(s)), 4),
            0xb => ((BinaryPrimitives.ReadUInt64BigEndian(s), BinaryPrimitives.ReadUInt32BigEndian(s[8..])), 12),
            _ => throw new InvalidDataException($"@UTF column type {type:x}"),
        };
        p += n;
        return v;
    }

    /// <summary>
    /// CRILAYLA: the first 0x100 bytes are stored plain after the compressed block; the rest is
    /// decoded back to front, bit by bit from the end of the block.
    /// </summary>
    public static byte[] Crilayla(byte[] src)
    {
        var usize = (int)BinaryPrimitives.ReadUInt32LittleEndian(src.AsSpan(8));
        var hsize = (int)BinaryPrimitives.ReadUInt32LittleEndian(src.AsSpan(12));
        var headLen = Math.Min(0x100, src.Length - (16 + hsize));
        var dest = new byte[usize];
        int pos = 16 + hsize - 1, pool = 0, count = 0;

        int Bits(int n)
        {
            var v = 0;
            while (n > 0)
            {
                if (count == 0) { pool = src[pos--]; count = 8; }
                var t = Math.Min(n, count);
                v = (v << t) | ((pool >> (count - t)) & ((1 << t) - 1));
                count -= t;
                n -= t;
            }
            return v;
        }

        int[] vle = [2, 3, 5, 8];
        var o = usize - 1;
        while (o >= 0)
        {
            if (Bits(1) != 0)
            {
                int reference = Bits(13) + 3, lvl = 0, len = 3;
                while (true)
                {
                    var v = Bits(lvl < 4 ? vle[lvl] : 8);
                    len += v;
                    if (lvl < 3)
                    {
                        if (v != (1 << vle[lvl]) - 1) break;
                        lvl++;
                    }
                    else if (v != 255) break;
                }
                for (var i = 0; i < len; i++) { dest[o] = dest[o + reference]; o--; }
            }
            else dest[o--] = (byte)Bits(8);
        }
        var result = new byte[headLen + usize];
        Array.Copy(src, 16 + hsize, result, 0, headLen);
        dest.CopyTo(result, headLen);
        return result;
    }

    static uint BE32(byte[] b, int off) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(off));

    static byte[] ReadExactly(Stream f, int n)
    {
        var buf = new byte[n];
        f.ReadExactly(buf);
        return buf;
    }
}
