namespace FootballLifeModing.Domain.Structures;

/// <summary>A ranking row with its total and place worked out.</summary>
public sealed record RankedRow(int Rank, RankingRow Row, double Total, bool Floored = false);

/// <summary>Works out a ranking's totals and order from its table, as the body would publish it.</summary>
public static class RankingTable
{
    /// <summary>
    /// Every row with its total (the values times their column's weights, cut or rounded to the
    /// ranking's decimals), best first. Ties go to the better value in the latest column, then the
    /// one before, and rows still level share a rank.
    /// </summary>
    public static List<RankedRow> Ranked(RankingDef r) => Ranked(r, null);

    /// <summary>
    /// The same, with the body's other rankings at hand: a UEFA club coefficient is never below
    /// a share (20%) of its association's coefficient.
    /// </summary>
    public static List<RankedRow> Ranked(BodyStructure b, RankingDef r) => Ranked(r, Floor(b, r));

    /// <summary>The same, with each row's least total given by its association's code (null: none).</summary>
    public static List<RankedRow> Ranked(RankingDef r, Func<string, double>? floor)
    {
        var rows = r.Table.Select((row, i) =>
        {
            var sum = Total(r, row);
            var min = floor?.Invoke(row.Code) ?? 0;
            return (row, i, total: Math.Max(sum, min), floored: min > sum);
        }).ToList();
        rows.Sort((a, b) =>
        {
            var c = b.total.CompareTo(a.total);
            for (var col = r.Columns.Count - 1; c == 0 && col >= 0; col--)
                c = Value(b.row, col).CompareTo(Value(a.row, col));
            return c != 0 ? c : a.i.CompareTo(b.i);
        });
        var ranked = new List<RankedRow>();
        for (var i = 0; i < rows.Count; i++)
        {
            var level = i > 0 && rows[i].total == rows[i - 1].total
                        && Enumerable.Range(0, r.Columns.Count).All(col => Value(rows[i].row, col) == Value(rows[i - 1].row, col));
            ranked.Add(new RankedRow(level ? ranked[i - 1].Rank : i + 1, rows[i].row, rows[i].total, rows[i].floored));
        }
        return ranked;
    }

    /// <summary>The association codes in rank order: what an access list's ranks count with.</summary>
    public static List<string> Order(RankingDef r) => Ranked(r).Select(x => x.Row.Code).ToList();

    /// <summary>The least a row can have, by its association's code, or null when the formula has no floor.</summary>
    public static Func<string, double>? Floor(BodyStructure b, RankingDef r)
    {
        if (r.Method != "uefa_club" || !r.Points.TryGetValue("association_floor", out var share)) return null;
        var associations = b.Rankings.FirstOrDefault(x => x.Method == "uefa_association");
        if (associations == null) return null;
        var totals = associations.Table.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => Total(associations, g.First()));
        return code => totals.TryGetValue(code, out var t) ? Cut(t * share, r) : 0;
    }

    public static double Total(RankingDef r, RankingRow row)
    {
        if (row.Values.All(v => v == null)) return row.Total ?? 0;
        var sum = row.Values.Select((v, i) => (v ?? 0) * (i < r.Columns.Count ? r.Columns[i].Weight : 1)).Sum();
        return Cut(sum, r);
    }

    /// <summary>A value to the ranking's decimals, cut or rounded.</summary>
    static double Cut(double value, RankingDef r)
    {
        if (r.Decimals is not { } d) return value;
        var scale = Math.Pow(10, d);
        // a small nudge so that 2.9999999 from floating point isn't cut to 2.999
        return r.Truncate ? Math.Floor(value * scale + 1e-6) / scale : Math.Round(value, d, MidpointRounding.AwayFromZero);
    }

    static double Value(RankingRow row, int col) => col < row.Values.Count ? row.Values[col] ?? 0 : 0;
}
