using FootballLifeModing.Domain.Schema;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Data;

/// <summary>
/// Inserts many records of one entity through one prepared command, inside the caller's
/// transaction. Values are in the order of the schema's fields.
/// </summary>
public sealed class BulkWriter : IDisposable
{
    readonly SqliteCommand _cmd;
    readonly SqliteParameter _id;
    readonly SqliteParameter[] _values;
    readonly SqliteParameter[] _extra;

    /// <param name="extra">Integer columns written after the schema's fields (e.g. a player's level).</param>
    public BulkWriter(WorldDb db, SqliteTransaction tx, EntitySchema schema, params string[] extra)
    {
        _cmd = db.Connection.CreateCommand();
        _cmd.Transaction = tx;
        var cols = schema.Fields.Select(f => f.Column).Concat(extra).ToList();
        _cmd.CommandText = $"INSERT INTO {schema.Table} (id, {string.Join(", ", cols)}) VALUES ($id, {string.Join(", ", cols.Select((_, i) => "$p" + i))})";
        _id = _cmd.Parameters.Add("$id", SqliteType.Integer);
        var all = cols.Select((_, i) => _cmd.Parameters.Add("$p" + i, SqliteType.Integer)).ToArray();
        _values = all[..schema.Fields.Count];
        _extra = all[schema.Fields.Count..];
        foreach (var (p, f) in _values.Zip(schema.Fields))
            p.SqliteType = f.Kind is FieldKind.Text or FieldKind.Date ? SqliteType.Text : SqliteType.Integer;
        _cmd.Prepare();
    }

    public void Write(long id, object?[] values, params object?[] extra)
    {
        _id.Value = id;
        for (var i = 0; i < _values.Length; i++) _values[i].Value = values[i] ?? DBNull.Value;
        for (var i = 0; i < _extra.Length; i++) _extra[i].Value = extra[i] ?? DBNull.Value;
        _cmd.ExecuteNonQuery();
    }

    public void Dispose() => _cmd.Dispose();
}

/// <summary>Inserts rows into a fixed table and column list (source links, import issues).</summary>
public sealed class RowWriter : IDisposable
{
    readonly SqliteCommand _cmd;
    readonly SqliteParameter[] _p;

    public RowWriter(WorldDb db, SqliteTransaction tx, string table, params string[] columns)
    {
        _cmd = db.Connection.CreateCommand();
        _cmd.Transaction = tx;
        _cmd.CommandText = $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", columns.Select((_, i) => "$p" + i))})";
        _p = columns.Select((_, i) => _cmd.Parameters.Add(new SqliteParameter("$p" + i, null))).ToArray();
        _cmd.Prepare();
    }

    public void Write(params object?[] values)
    {
        for (var i = 0; i < _p.Length; i++) _p[i].Value = values[i] ?? DBNull.Value;
        _cmd.ExecuteNonQuery();
    }

    public void Dispose() => _cmd.Dispose();
}
