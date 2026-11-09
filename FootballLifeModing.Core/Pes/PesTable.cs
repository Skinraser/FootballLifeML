namespace FootballLifeModing.Core.Pes;

/// <summary>
/// One unpacked pesdb table: fixed-size records back to back. Records are only ever appended or
/// changed in place, never removed, because the game and the modules key on what is there.
/// </summary>
public sealed class PesTable
{
    byte[] _data;
    int _length;

    public string Name { get; }
    public int RecordSize { get; }
    /// <summary>The 3 flag bytes of the WESYS header the table came with (Coach.bin keeps its own).</summary>
    public byte[] Flags { get; }

    public PesTable(string name, int recordSize, byte[] data, byte[]? flags = null)
    {
        if (data.Length % recordSize != 0)
            throw new InvalidDataException($"{name}.bin is {data.Length} bytes, not a whole number of {recordSize}-byte records");
        Name = name;
        RecordSize = recordSize;
        _data = data;
        _length = data.Length;
        Flags = flags ?? Wesys.DefaultFlags;
    }

    public int Count => _length / RecordSize;
    public ReadOnlySpan<byte> Bytes => _data.AsSpan(0, _length);

    public Span<byte> Record(int index)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        return _data.AsSpan(index * RecordSize, RecordSize);
    }

    public byte[] CopyRecord(int index) => Record(index).ToArray();

    public int Append(ReadOnlySpan<byte> record)
    {
        if (record.Length != RecordSize) throw new ArgumentException($"{Name}: record of {record.Length} bytes, expected {RecordSize}");
        if (_length + RecordSize > _data.Length)
            Array.Resize(ref _data, Math.Max(_data.Length * 2, _length + RecordSize));
        record.CopyTo(_data.AsSpan(_length));
        _length += RecordSize;
        return Count - 1;
    }

    public PesTable Clone() => new(Name, RecordSize, Bytes.ToArray(), Flags);

    public byte[] Pack(byte[]? flags = null) => Wesys.Pack(Bytes, flags ?? Flags);
}
