using Dapper;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Data;

public static class SqlExtensions
{
    public static long QuerySingleLong(this SqliteConnection conn, string sql, object? args = null) =>
        conn.ExecuteScalar<long>(sql, args);

    /// <summary>
    /// Dapper's Query, except that no rows is an empty list. With no rows SQLite can't tell the
    /// type of a computed column (count(*), …), it comes back as a blob, and Dapper then finds no
    /// record constructor to match.
    /// </summary>
    /// <summary>
    /// Many ids as one parameter, for <c>IN (SELECT value FROM json_each(@ids))</c>. Dapper turns
    /// <c>IN @ids</c> into a parameter per id, and Microsoft.Data.Sqlite finds each by name among all
    /// the others, so a list of thousands costs its square: the summer's retirements spent six
    /// seconds of its seven doing that for twenty thousand men.
    /// </summary>
    public static string IdList(IEnumerable<long> ids) => "[" + string.Join(",", ids) + "]";

    public static List<T> Rows<T>(this SqliteConnection conn, string sql, object? args = null, SqliteTransaction? transaction = null)
    {
        using var reader = conn.ExecuteReader(sql, args, transaction);
        if (!reader.Read()) return [];
        var parse = reader.GetRowParser<T>();
        var rows = new List<T>();
        do rows.Add(parse(reader)); while (reader.Read());
        return rows;
    }
}
