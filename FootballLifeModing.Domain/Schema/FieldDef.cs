namespace FootballLifeModing.Domain.Schema;

public enum FieldKind
{
    Text,
    Int,
    Date,
    Bool,
    /// <summary>An int stored as the index of <see cref="FieldDef.Choices"/>.</summary>
    Choice,
    /// <summary>An int id of another entity (<see cref="FieldDef.RefEntity"/>), null for none.</summary>
    Ref,
}

/// <summary>
/// One editable property of an entity. A <see cref="Hidden"/> one is kept and used by the app
/// but never shown in the database app. The column, its field and the import
/// mapping all come from this, so a field is declared once.
/// </summary>
public sealed record FieldDef(
    string Column,
    string Label,
    string Group,
    FieldKind Kind,
    int Min = 0,
    int Max = 0,
    bool Nullable = false,
    bool ReadOnly = false,
    string[]? Choices = null,
    string? RefEntity = null,
    string? SourceHeader = null,
    bool Hidden = false)
{
    /// <summary>The value to store for a field left empty: null where allowed, else the lowest legal value.</summary>
    public object? Empty => Nullable ? null : Kind switch
    {
        FieldKind.Text or FieldKind.Date => "",
        FieldKind.Bool => false,
        _ => Min,
    };

    /// <summary>Checks a value against the field's kind and range; returns the problem, or null.</summary>
    public string? Validate(object? value)
    {
        if (value is null) return Nullable ? null : $"{Label} can't be empty";
        switch (Kind)
        {
            case FieldKind.Int or FieldKind.Choice:
                if (value is not long and not int) return $"{Label} must be a whole number";
                var n = Convert.ToInt64(value);
                var max = Kind == FieldKind.Choice ? Choices!.Length - 1 : Max;
                if (Max != 0 || Kind == FieldKind.Choice)
                    if (n < Min || n > max) return $"{Label} must be between {Min} and {max}";
                return null;
            case FieldKind.Date:
                return value is string s && (s.Length == 0 && Nullable || DateOnly.TryParseExact(s, "yyyy-MM-dd", out _))
                    ? null : $"{Label} must be a date (yyyy-mm-dd)";
            case FieldKind.Text:
                return value is string t && (t.Length > 0 || Nullable) ? null : $"{Label} can't be empty";
            default:
                return null;
        }
    }
}

/// <summary>An entity kind: its table and its fields, in the order the database shows them.</summary>
public sealed record EntitySchema(string Name, string Table, string Title, IReadOnlyList<FieldDef> Fields)
{
    public FieldDef Field(string column) => Fields.First(f => f.Column == column);
    public IEnumerable<string> Groups => Fields.Select(f => f.Group).Distinct();
}
