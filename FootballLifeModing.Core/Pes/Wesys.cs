using System.IO.Compression;
using System.Text;

namespace FootballLifeModing.Core.Pes;

/// <summary>
/// The wrapper every pesdb table sits in: 3 flag bytes, "WESYS", the compressed and the plain
/// size (u32 LE each), then a zlib stream (pesdb.wesys_pack / wesys_unpack).
/// </summary>
public static class Wesys
{
    public const int HeaderSize = 16;
    public static readonly byte[] DefaultFlags = [0x00, 0x01, 0x01];
    static readonly byte[] Magic = "WESYS"u8.ToArray();

    public static bool IsWrapped(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && data.Slice(3, 5).SequenceEqual(Magic);

    public static byte[] Unpack(ReadOnlySpan<byte> data)
    {
        if (!IsWrapped(data))
            throw new InvalidDataException("not a WESYS file: " + Encoding.ASCII.GetString(data[..Math.Min(8, data.Length)]));
        var csz = (int)Bin.U32(data, 8);
        var usz = (int)Bin.U32(data, 12);
        using var z = new ZLibStream(new MemoryStream(data.Slice(HeaderSize, csz).ToArray()), CompressionMode.Decompress);
        var plain = new byte[usz];
        z.ReadExactly(plain);
        return plain;
    }

    /// <summary>The flag bytes of a wrapped file, to write a changed copy back with the same ones.</summary>
    public static byte[] Flags(ReadOnlySpan<byte> data) => IsWrapped(data) ? data[..3].ToArray() : DefaultFlags;

    public static byte[] Pack(ReadOnlySpan<byte> plain, byte[]? flags = null)
    {
        var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
            z.Write(plain);
        var c = ms.ToArray();
        var outp = new byte[HeaderSize + c.Length];
        (flags ?? DefaultFlags).AsSpan(0, 3).CopyTo(outp);
        Magic.CopyTo(outp, 3);
        Bin.PutU32(outp, 8, (uint)c.Length);
        Bin.PutU32(outp, 12, (uint)plain.Length);
        c.CopyTo(outp, HeaderSize);
        return outp;
    }
}
