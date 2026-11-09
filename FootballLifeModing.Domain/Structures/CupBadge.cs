namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// The id a cup's badge is kept under. A cup lives in a structure file and has no row in the
/// database, so there is no id of ours to file its picture by: this makes a steady one out of the
/// cup's own id ("eng-fa"), the same number every time, so data/badges/cups/&lt;id&gt;.png is still
/// found on the next run. It is a hash, so it is only as unique as a hash is — 48 bits over a few
/// thousand cups, which is far too many to collide by accident.
/// </summary>
public static class CupBadge
{
    /// <summary>The badge store's folder for them, beside nations, competitions and clubs.</summary>
    public const string Kind = "cups";

    public static long IdOf(string cupId)
    {
        // FNV-1a, so a one-letter difference in the id is a different number
        var hash = 14695981039346656037UL;
        foreach (var ch in cupId)
        {
            hash ^= ch;
            hash *= 1099511628211UL;
        }
        return (long)(hash & 0xffff_ffff_ffffUL);
    }
}
