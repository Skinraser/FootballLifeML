using System.Buffers.Binary;
using System.Text;
using FootballLifeModing.Core.Cpk;

namespace FootballLifeModing.Tests;

/// <summary>
/// The reader against archives written here: the game's own .cpk files are not available to the
/// tests, so these check the layout cpkread.py reads, not real CRI output.
/// </summary>
public class CpkTests
{
    [Fact]
    public void Lists_and_extracts_plain_and_crilayla_files()
    {
        using var tmp = new TempDir();
        var team = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("TEAMDATA", 200)));
        var other = Enumerable.Range(0, 700).Select(i => (byte)(i % 13)).ToArray();
        var cpk = Path.Combine(tmp.Path, "data_s2526.cpk");
        CpkWriter.Write(cpk, [("common/etc/pesdb", "Team.bin", team, true), ("common/render", "x.ftex", other, false)]);

        using (var f = File.OpenRead(cpk))
        {
            var list = CpkReader.List(f);
            Assert.Equal(["common/etc/pesdb/Team.bin", "common/render/x.ftex"], list.Select(e => e.Path));
            Assert.True(list[0].Size < list[0].ExtractSize);   // stored compressed
            Assert.Equal(team, CpkReader.Read(f, list[0]));
            Assert.Equal(other, CpkReader.Read(f, list[1]));
        }
        var n = CpkReader.Extract(cpk, tmp.Sub("out"), ["common/etc/pesdb/"]);
        Assert.Equal(1, n);
        Assert.Equal(team, File.ReadAllBytes(Path.Combine(tmp.Path, "out", "common", "etc", "pesdb", "Team.bin")));
    }

    [Fact]
    public void Unpacker_layers_later_archives_over_earlier_ones()
    {
        using var tmp = new TempDir();
        var dl = tmp.Sub("game/download");
        CpkWriter.Write(Path.Combine(dl, "data_s2526.cpk"), [("common/etc/pesdb", "Team.bin", [1, 1, 1], false)]);
        CpkWriter.Write(Path.Combine(dl, "data_s2526a.cpk"), [("common/etc/pesdb", "Team.bin", [2, 2, 2], false)]);
        CpkWriter.Write(Path.Combine(dl, "data_extra.cpk"), [("common/etc/pesdb", "Coach.bin", [3], false)]);

        Assert.Equal(["data_s2526.cpk", "data_s2526a.cpk", "data_extra.cpk"],
                     TableUnpacker.Archives(Path.Combine(tmp.Path, "game")).Select(Path.GetFileName));
        var dir = TableUnpacker.Unpack(Path.Combine(tmp.Path, "game"), tmp.Sub("tables"));
        Assert.Equal([2, 2, 2], File.ReadAllBytes(Path.Combine(dir, "Team.bin")));
        Assert.Equal([3], File.ReadAllBytes(Path.Combine(dir, "Coach.bin")));
    }
}

/// <summary>Writes a minimal CRI archive: a CPK header table, a TOC table, and the files.</summary>
static class CpkWriter
{
    public static void Write(string path, IEnumerable<(string Dir, string Name, byte[] Data, bool Compress)> files)
    {
        const long tocAt = 0x800, contentAt = 0x1000;
        var content = new MemoryStream();
        var rows = new List<object[]>();
        foreach (var (dir, name, data, compress) in files)
        {
            var stored = compress ? Crilayla.Compress(data) : data;
            var at = contentAt + content.Length;
            content.Write(stored);
            while (content.Length % 0x10 != 0) content.WriteByte(0);
            rows.Add([dir, name, (uint)stored.Length, (uint)data.Length, (ulong)(at - tocAt)]);
        }
        var toc = Utf(["DirName", "FileName", "FileSize", "ExtractSize", "FileOffset"], [0xa, 0xa, 4, 4, 6], rows);
        var header = Utf(["TocOffset", "ContentOffset"], [6, 6], [[(ulong)tocAt, (ulong)contentAt]]);

        var outp = new byte[contentAt + content.Length];
        "CPK "u8.CopyTo(outp);
        BinaryPrimitives.WriteUInt64LittleEndian(outp.AsSpan(8), (ulong)(header.Length - 8));
        header.CopyTo(outp, 16);
        "TOC "u8.CopyTo(outp.AsSpan((int)tocAt));
        BinaryPrimitives.WriteUInt64LittleEndian(outp.AsSpan((int)tocAt + 8), (ulong)(toc.Length - 8));
        toc.CopyTo(outp, tocAt + 16);
        content.ToArray().CopyTo(outp, contentAt);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, outp);
    }

    static byte[] Utf(string[] names, int[] types, List<object[]> rows)
    {
        var strings = new MemoryStream();
        var offsets = new Dictionary<string, uint>();
        uint Str(string s)
        {
            if (offsets.TryGetValue(s, out var o)) return o;
            o = (uint)strings.Length;
            strings.Write(Encoding.UTF8.GetBytes(s + "\0"));
            return offsets[s] = o;
        }
        Str("<NULL>");
        var cols = new MemoryStream();
        foreach (var (n, t) in names.Zip(types))
        {
            cols.WriteByte((byte)(0x50 | t));
            cols.Write(BE((uint)Str(n)));
        }
        var rowData = new MemoryStream();
        foreach (var r in rows)
            for (var c = 0; c < r.Length; c++)
                rowData.Write(r[c] switch
                {
                    string s => BE(Str(s)),
                    uint u => BE(u),
                    ulong u => BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(u)),
                    _ => throw new ArgumentException(),
                });
        var rowLen = rows.Count > 0 ? (int)rowData.Length / rows.Count : 0;
        var rowsOff = 24 + (int)cols.Length;
        var stringsOff = rowsOff + (int)rowData.Length;
        var body = new MemoryStream();
        body.Write(BE((uint)rowsOff));
        body.Write(BE((uint)stringsOff));
        body.Write(BE((uint)(stringsOff + strings.Length)));
        body.Write(BE(0));
        body.Write([(byte)(names.Length >> 8), (byte)names.Length, (byte)(rowLen >> 8), (byte)rowLen]);
        body.Write(BE((uint)rows.Count));
        body.Write(cols.ToArray());
        body.Write(rowData.ToArray());
        body.Write(strings.ToArray());
        var outp = new MemoryStream();
        outp.Write("@UTF"u8);
        outp.Write(BE((uint)body.Length));
        outp.Write(body.ToArray());
        return outp.ToArray();
    }

    static byte[] BE(uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, v);
        return b;
    }
}

/// <summary>A CRILAYLA encoder for the tests: literals and short back references (length 3..5).</summary>
static class Crilayla
{
    public static byte[] Compress(byte[] data)
    {
        const int head = 0x100;
        var dest = data[head..];
        var bits = new List<bool>();
        void Put(int v, int n)
        {
            for (var i = n - 1; i >= 0; i--) bits.Add(((v >> i) & 1) != 0);
        }
        var o = dest.Length - 1;
        while (o >= 0)
        {
            // the decoder fills dest from the end: a reference copies from dest[o + ref], already written
            var found = 0;
            for (var r = 3; r <= 3 + 8191 && o + r < dest.Length && found == 0; r++)
            {
                var len = 0;
                while (len < 5 && o - len >= 0 && dest[o - len] == dest[o - len + r]) len++;
                if (len >= 3) { found = r; Put(1, 1); Put(r - 3, 13); Put(len - 3, 2); o -= len; }
            }
            if (found == 0) { Put(0, 1); Put(dest[o], 8); o--; }
        }
        // bits are read from the block's last byte backwards, high bit first
        var bytes = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
            if (bits[i]) bytes[i / 8] |= (byte)(0x80 >> (i % 8));
        Array.Reverse(bytes);

        var outp = new byte[16 + bytes.Length + head];
        "CRILAYLA"u8.CopyTo(outp);
        BinaryPrimitives.WriteUInt32LittleEndian(outp.AsSpan(8), (uint)dest.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(outp.AsSpan(12), (uint)bytes.Length);
        bytes.CopyTo(outp, 16);
        data.AsSpan(0, head).CopyTo(outp.AsSpan(16 + bytes.Length));
        return outp;
    }
}
