using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// A competition whose format changes, with both formats in one file (docs/structures-next-format.md):
// the 2026-27 Nations League is four leagues, 2028-29 three of 18. The file's competition is the
// format being played; its Next is the one after, played from the edition its own year names. A
// career moves on to it once the last edition of the old one is over and the next to begin is the
// new one's — never in the middle of an edition — and the old one's rules move the countries of
// that last edition into the new one's leagues.
public sealed partial class CareerGame
{
    /// <summary>
    /// The first day the formats the competitions were read in could be different: the day after an
    /// edition that may be a format's last is over. Null: nothing waits on the date.
    /// </summary>
    DateOnly? _formatsRecheck;

    void RecheckFormatsOn(DateOnly day) => _formatsRecheck = _formatsRecheck is { } had && had < day ? had : day;

    /// <summary>A body with each of its competitions in the format a career is playing now.</summary>
    BodyStructure WithFormats(BodyStructure body)
    {
        // the structures are shared by every request at once (BodyStore.LoadAllShared): a slot is
        // written only when its format has really moved on, since writing one — even the same
        // object back — breaks every other request reading the list at that moment
        for (var i = 0; i < body.Competitions.Count; i++)
            if (FormatNow(body.Competitions[i]) is var now && !ReferenceEquals(now, body.Competitions[i]))
                body.Competitions[i] = now;
        return body;
    }

    /// <summary>The format of a competition this career is playing, or about to begin: its file's, or a Next it has reached.</summary>
    CompetitionDef FormatNow(CompetitionDef competition)
    {
        var now = competition;
        while (now.Next is { } next && MovesOn(now, next))
        {
            // the next format is the same competition: what it does not say again, it keeps
            // (its id and kind are the competition's own, whatever the file says: a kind left out
            // would read as a club competition)
            next.Id = now.Id;
            next.Kind = now.Kind;
            if (next.Name.Length == 0) next.Name = now.Name;
            if (next.Short.Length == 0) next.Short = now.Short;
            next.Every ??= now.Every;
            next.PastWinners ??= now.PastWinners;
            next.Before = now;
            now = next;
        }
        return now;
    }

    /// <summary>
    /// Whether a career has moved on from one format to the next: an edition of the next has begun;
    /// or the last edition of this one is over and the one to begin after it is the next's; or, with
    /// no edition begun at all, this one's own edition is already over by the career's date.
    /// </summary>
    bool MovesOn(CompetitionDef now, CompetitionDef next)
    {
        if (YearOf(next) is not { } from) return false;
        var c = Current;
        if (c == null) { RecheckFormatsOn(DateOnly.MinValue); return false; }
        var id = now.Id.Length > 0 ? now.Id : next.Id;
        var last = _conn.ExecuteScalar<long?>("SELECT max(edition) FROM career_cont_entry WHERE competition = @id", new { id });
        if (last is not { } begun)
        {
            var own = now.Stages.SelectMany(s => StageDates(s, 0)).DefaultIfEmpty(DateOnly.MaxValue).Max();
            if (own < c.Date) return true;
            RecheckFormatsOn(own.AddDays(1));
            return false;
        }
        // an edition of the new format's years begun in the old one (a career already under way when
        // the file was given its next format) is the old one's to finish
        if (begun >= from && !PlayedOutside(next, (int)begun, id)) return true;
        if (begun + (now.Every ?? 1) < from) return false;
        // the last edition of this format is over: won, or every match of it played by its last day
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_won WHERE competition = @id AND edition = @begun",
                new { id, begun }) > 0) return true;
        var shift = (int)begun - (YearOf(now) ?? (int)begun);
        var ends = now.Stages.SelectMany(s => StageDates(s, shift)).DefaultIfEmpty(DateOnly.MaxValue).Max();
        var open = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_match WHERE competition = @id AND edition = @begun AND home_goals IS NULL",
            new { id, begun });
        if (ends < c.Date && open == 0) return true;
        RecheckFormatsOn(ends < c.Date ? c.Date.AddDays(1) : ends.AddDays(1));
        return false;
    }

    /// <summary>
    /// The format an edition was played in: the one now, unless the edition is older than its year or
    /// was entered in leagues it does not have (the 2026-27 Nations League's League D), in which case
    /// the one before it.
    /// </summary>
    CompetitionDef FormatOf(CompetitionDef competition, int edition)
    {
        var format = competition;
        while (format.Before is { } before && (edition < (YearOf(format) ?? int.MinValue) || PlayedOutside(format, edition, competition.Id)))
            format = before;
        return format;
    }

    /// <summary>
    /// Whether an edition was not played in a format: it has entries in stages the format does not
    /// have, or a group stage drawn into more groups than the format's. The second is how an edition
    /// drawn in the old format with no League D left shows (a career whose file was given its next
    /// format after drawing 2028-29 in four groups of the old one: 18, 18 and 19 in four groups each).
    /// </summary>
    bool PlayedOutside(CompetitionDef format, int edition, string id)
    {
        if (_conn.Rows<string>("SELECT DISTINCT stage FROM career_cont_entry WHERE competition = @id AND edition = @edition", new { id, edition })
            .Any(stage => format.Stages.All(s => s.Id != stage)))
            return true;
        var drawn = _conn.Query<(string Stage, long Groups)>(
            "SELECT stage, max(grp) FROM career_cont_match WHERE competition = @id AND edition = @edition AND grp IS NOT NULL GROUP BY stage",
            new { id, edition });
        return drawn.Any(d => format.Stages.FirstOrDefault(s => s.Id == d.Stage) is { Groups: { } groups } && d.Groups > groups);
    }

    // ---- a group of pot rivals ----

    /// <summary>
    /// The matches of one group of pot rivals (<see cref="StageDef.PotRivals"/>): <paramref name="clubs"/>
    /// in the order the draw filled the group, a pot at a time, so the first two are one pot's, the
    /// next two the next's. Each plays the other of its pot home and away and the other four once,
    /// three at home and three away, on six match days. A group of any other size plays everybody
    /// once, on the last match days it needs.
    /// </summary>
    internal static IEnumerable<(int Round, DateOnly Date, long Home, long Away)> PotRivalMatches(
        IReadOnlyList<long> clubs, Random rng, IReadOnlyList<DateOnly> dates)
    {
        if (clubs.Count != 6)
        {
            var rounds = clubs.Count % 2 == 0 ? clubs.Count - 1 : clubs.Count;
            var days = dates.Skip(Math.Max(0, dates.Count - rounds)).ToList();
            foreach (var f in RoundRobin(clubs, 1, rng, days)) yield return (f.Round, f.Date, f.Home, f.Away);
            yield break;
        }
        // which of each pot's two is "0": drawn, so a pot's better team is not always at home first
        var t = new long[6];
        for (var pot = 0; pot < 3; pot++)
        {
            var swap = rng.Next(2) == 1;
            t[pot * 2] = clubs[pot * 2 + (swap ? 1 : 0)];
            t[pot * 2 + 1] = clubs[pot * 2 + (swap ? 0 : 1)];
        }
        // the pot pairs are 0-1, 2-3, 4-5; the other twelve meetings fall into four match days of
        // three, and each team is at home in two of its four, as in two of its six in all with the pot
        int[][][] cross =
        [
            [[0, 2], [5, 1], [3, 4]],
            [[3, 0], [1, 4], [2, 5]],
            [[2, 1], [4, 0], [5, 3]],
            [[1, 3], [0, 5], [4, 2]],
        ];
        int[][] first = [[0, 1], [2, 3], [4, 5]];
        int[][] second = [[1, 0], [3, 2], [5, 4]];
        // the pot meetings open and close it; the four others between them in a drawn order
        var order = new List<int[][]> { first };
        order.AddRange(cross.OrderBy(_ => rng.Next()));
        order.Add(second);
        var used = dates.Skip(Math.Max(0, dates.Count - order.Count)).ToList();
        for (var r = 0; r < order.Count; r++)
        {
            var date = r < used.Count ? used[r] : used.Count > 0 ? used[^1].AddDays(7 * (r - used.Count + 1)) : default;
            foreach (var m in order[r]) yield return (r + 1, date, t[m[0]], t[m[1]]);
        }
    }
}
