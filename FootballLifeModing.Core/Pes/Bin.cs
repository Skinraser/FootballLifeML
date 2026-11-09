using System.Buffers.Binary;
using System.Text;

namespace FootballLifeModing.Core.Pes;

/// <summary>Little-endian field access and the NUL-padded UTF-8 strings the pesdb tables use.</summary>
public static class Bin
{
    public static ushort U16(ReadOnlySpan<byte> b, int off) => BinaryPrimitives.ReadUInt16LittleEndian(b[off..]);
    public static uint U32(ReadOnlySpan<byte> b, int off) => BinaryPrimitives.ReadUInt32LittleEndian(b[off..]);

    public static void PutU16(Span<byte> b, int off, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b[off..], (ushort)v);
    public static void PutU32(Span<byte> b, int off, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b[off..], v);

    /// <summary>The text up to the first NUL, as pesdb.cstr reads it.</summary>
    public static string CStr(ReadOnlySpan<byte> b)
    {
        var end = b.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? b : b[..end]);
    }

    /// <summary>
    /// Writes <paramref name="text"/> into a field of <paramref name="size"/> bytes, NUL-padded,
    /// cut to size - 1 bytes and never inside a multi-byte letter (mkleague.put).
    /// </summary>
    public static void PutStr(Span<byte> b, int off, string text, int size)
    {
        var v = Utf8Prefix(text, size - 1);
        var field = b.Slice(off, size);
        field.Clear();
        v.CopyTo(field);
    }

    /// <summary>
    /// The longest UTF-8 prefix of at most <paramref name="max"/> bytes that ends on a whole letter,
    /// the same as Python's encode()[:max].decode("utf-8", "ignore").encode().
    /// </summary>
    public static byte[] Utf8Prefix(string text, int max)
    {
        var all = Encoding.UTF8.GetBytes(text);
        if (all.Length <= max) return all;
        var n = max;
        // step back over continuation bytes, then drop a lead byte whose letter was cut
        while (n > 0 && (all[n] & 0xC0) == 0x80) n--;
        return all[..n];
    }
}
