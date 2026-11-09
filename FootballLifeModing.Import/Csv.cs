using System.Text;

namespace FootballLifeModing.Import;

/// <summary>A small RFC 4180 reader: comma separated, double-quoted fields, "" for a quote inside one.</summary>
public static class Csv
{
    public static IEnumerable<Dictionary<string, string>> Read(Stream stream)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        string[]? header = null;
        foreach (var fields in Records(reader))
        {
            if (header == null)
            {
                header = fields.ToArray();
                continue;
            }
            if (fields.Count == 1 && fields[0].Length == 0) continue;
            var row = new Dictionary<string, string>(header.Length);
            for (var i = 0; i < header.Length; i++) row[header[i]] = i < fields.Count ? fields[i] : "";
            yield return row;
        }
    }

    static IEnumerable<List<string>> Records(TextReader r)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        int c;
        while ((c = r.Read()) != -1)
        {
            var ch = (char)c;
            if (quoted)
            {
                if (ch == '"')
                {
                    if (r.Peek() == '"') { sb.Append('"'); r.Read(); }
                    else quoted = false;
                }
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && r.Peek() == '\n') r.Read();
                fields.Add(sb.ToString());
                sb.Clear();
                yield return fields;
                fields = [];
            }
            else sb.Append(ch);
        }
        if (sb.Length > 0 || fields.Count > 0)
        {
            fields.Add(sb.ToString());
            yield return fields;
        }
    }
}
