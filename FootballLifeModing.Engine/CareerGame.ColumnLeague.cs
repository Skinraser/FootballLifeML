using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// A column league: the AFC Champions League Elite's league stage. Each region's clubs are seeded
// into pots and drawn into a grid, one pot per row, so every column holds one club of each pot.
// A club hosts the column to its right and visits the column to its left, wrapping round, so it
// plays two clubs of every pot, four at home and four away, and never the clubs of its own column
// or the one opposite.

public sealed partial class CareerGame
{
    /// <summary>
    /// A column league's matches: the grid the file sets for its own edition (the real draw), or a
    /// grid drawn from the seeded pots.
    /// </summary>
    List<ContMatch> ColumnLeagueMatches(BodyStructure body, CompetitionDef competition, StageDef stage, int edition,
                                        List<long> pool, List<DateOnly> dates, Random rng)
    {
        var seeded = ColumnSeeding(body, competition, stage, edition, pool);
        var rows = Math.Max(1, Math.Min(stage.Pots ?? 4, pool.Count));
        var columns = (pool.Count + rows - 1) / rows;
        var grid = FirstGrid(competition, stage, edition, seeded, rows, columns)
                   ?? DrawGrid(seeded, rows, columns, stage.DrawRules.Contains("grid_columns"), rng);
        return GridMatches(grid, dates, rng);
    }

    /// <summary>
    /// The clubs best seed first. Each association's clubs go in their slot order, with the
    /// title holder moved to the top of its association's; then the first club of every
    /// association in the ranking's order, then the second of every one, and so on. Clubs that
    /// came through a preliminary stage hold no slot here and come last, strongest first.
    /// </summary>
    internal List<(long Club, string? Country)> ColumnSeeding(BodyStructure body, CompetitionDef competition, StageDef stage,
                                                             int edition, List<long> pool)
    {
        var places = _conn.Rows<(long Club, string Country, string Slot, long Ord)>("""
            SELECT club_id, country, slot, ord FROM career_cont_place
            WHERE edition = @edition AND body = @body AND competition = @competition AND club_id IS NOT NULL
            """, new { edition, body = body.Id, competition = competition.Id })
            .Where(p => pool.Contains(p.Club))
            .GroupBy(p => p.Club).Select(g => g.First()).ToList();
        var holder = competition.Entry.Holders.Count > 0 ? HolderOf(competition.Entry.Holders[0].Of, edition) : null;
        var order = LiveOrder(body, competition.Entry.Ranking, stage.Region, edition: edition);
        int RankOf(string country) => order.FindIndex(c => string.Equals(c, country, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? i : int.MaxValue;
        static int SlotOf(string slot) => int.TryParse(slot, out var n) ? n : 100;

        var ranked = places
            .GroupBy(p => p.Country, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.OrderBy(p => p.Club == holder ? 0 : 1).ThenBy(p => SlotOf(p.Slot)).ThenBy(p => p.Ord)
                .Select((p, i) => (p.Club, Country: (string?)g.Key, Within: i, Rank: RankOf(g.Key))))
            .OrderBy(x => x.Within).ThenBy(x => x.Rank)
            .Select(x => (x.Club, x.Country)).ToList();
        var placed = ranked.Select(x => x.Club).ToHashSet();
        var strengths = Strengths(pool);
        var rest = pool.Where(c => !placed.Contains(c)).OrderByDescending(c => strengths.GetValueOrDefault(c))
            .Select(c => (c, CountryOfClub(c))).ToList();
        return ranked.Concat(rest).ToList();
    }

    string? CountryOfClub(long club) => _conn.ExecuteScalar<string?>(
        "SELECT n.code FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.id = @club", new { club });

    /// <summary>
    /// The grid of the file's own edition, as the real draw made it: one line per column, club
    /// names top to bottom (<see cref="StageDef.FirstGroups"/>). A named club that is not in the
    /// field leaves its cell to one that is, from the same pot where possible.
    /// </summary>
    List<List<long?>>? FirstGrid(CompetitionDef competition, StageDef stage, int edition,
                                 List<(long Club, string? Country)> seeded, int rows, int columns)
    {
        if (stage.FirstGroups.Count == 0 || YearOf(competition) != edition) return null;
        var ids = seeded.Select(s => s.Club).ToList();
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club WHERE id IN @ids", new { ids })
            .ToDictionary(x => x.Id, x => x.Name.Trim());
        var grid = Enumerable.Range(0, columns).Select(_ => Enumerable.Repeat<long?>(null, rows).ToList()).ToList();
        var used = new HashSet<long>();
        for (var c = 0; c < Math.Min(columns, stage.FirstGroups.Count); c++)
            for (var r = 0; r < Math.Min(rows, stage.FirstGroups[c].Count); r++)
            {
                var wanted = stage.FirstGroups[c][r].Trim();
                var club = names.FirstOrDefault(n => !used.Contains(n.Key) && string.Equals(n.Value, wanted, StringComparison.OrdinalIgnoreCase)).Key;
                if (club == 0) continue;
                grid[c][r] = club;
                used.Add(club);
            }
        // the clubs the file did not name take the empty cells: the best seed the highest row
        var left = new Queue<long>(ids.Where(c => !used.Contains(c)));
        for (var r = 0; r < rows && left.Count > 0; r++)
            for (var c = 0; c < columns && left.Count > 0; c++)
                if (grid[c][r] == null) grid[c][r] = left.Dequeue();
        return grid;
    }

    /// <summary>
    /// A grid drawn from the pots: the seeded clubs cut into rows, each row drawn into the
    /// columns. With grid_columns, clubs of one association never land in neighbouring columns
    /// (so they never meet) and at most three share a column; a draw that can't be made so is
    /// made without it.
    /// </summary>
    internal static List<List<long?>> DrawGrid(List<(long Club, string? Country)> seeded, int rows, int columns, bool apart, Random rng)
    {
        var grid = Enumerable.Range(0, columns).Select(_ => Enumerable.Repeat<long?>(null, rows).ToList()).ToList();
        var country = seeded.ToDictionary(s => s.Club, s => s.Country);
        var pots = Enumerable.Range(0, rows).Select(r => seeded.Skip(r * columns).Take(columns).Select(s => s.Club).ToList()).ToList();

        bool Fits(long club, int column)
        {
            if (!apart || country[club] is not { } code) return true;
            var mates = 0;
            for (var c = 0; c < columns; c++)
            {
                var same = grid[c].Count(x => x is { } o && string.Equals(country[o], code, StringComparison.OrdinalIgnoreCase));
                if (same == 0) continue;
                var gap = Math.Abs(c - column);
                if (columns > 2 && (gap == 1 || gap == columns - 1)) return false;
                if (c == column) mates = same;
            }
            return mates < 3;
        }
        bool Place(int row, int index, List<long> order)
        {
            if (index == order.Count) return row + 1 == rows || PlaceRow(row + 1);
            foreach (var column in Enumerable.Range(0, columns).OrderBy(_ => rng.Next()))
            {
                if (grid[column][row] != null || !Fits(order[index], column)) continue;
                grid[column][row] = order[index];
                if (Place(row, index + 1, order)) return true;
                grid[column][row] = null;
            }
            return false;
        }
        bool PlaceRow(int row) => row >= rows || Place(row, 0, pots[row].OrderBy(_ => rng.Next()).ToList());

        if (!PlaceRow(0))
        {
            // no draw keeps the associations apart: the plain draw instead
            apart = false;
            foreach (var col in grid) for (var r = 0; r < rows; r++) col[r] = null;
            PlaceRow(0);
        }
        return grid;
    }

    /// <summary>
    /// The matches a grid makes: every club of a column hosts every club of the column to its
    /// right. The pairings of neighbouring columns are split into matchdays on which every club
    /// plays once, the hosting pairs and the visiting pairs taking turns, so a club is at home
    /// and away by turns.
    /// </summary>
    internal static List<ContMatch> GridMatches(List<List<long?>> grid, List<DateOnly> dates, Random rng)
    {
        var columns = grid.Count;
        var rows = columns == 0 ? 0 : grid[0].Count;
        var list = new List<ContMatch>();
        if (columns < 2 || rows == 0) return list;
        // the column pairs (c hosts c+1), split into two sets that each use every column once:
        // even columns hosting, then odd ones (an odd number of columns can't be split so, and
        // plays its last pair on matchdays of its own)
        var even = Enumerable.Range(0, columns / 2).Select(i => 2 * i).ToList();
        var odd = Enumerable.Range(0, columns / 2).Select(i => 2 * i + 1).ToList();
        var sets = new List<List<int>> { even, odd };
        if (columns % 2 == 1) sets.Add([columns - 1]);
        var shifts = sets.Select(_ => Enumerable.Range(0, rows).OrderBy(_ => rng.Next()).ToList()).ToList();
        var matchday = 0;
        for (var k = 0; k < rows; k++)
            foreach (var (set, s) in sets.Select((set, s) => (set, s)))
            {
                matchday++;
                var date = dates.Count == 0 ? default : dates[Math.Min(matchday - 1, dates.Count - 1)];
                foreach (var c in set)
                {
                    var right = (c + 1) % columns;
                    for (var r = 0; r < rows; r++)
                        if (grid[c][r] is { } home && grid[right][(r + shifts[s][k]) % rows] is { } away)
                            list.Add(new ContMatch(0, matchday, 0, 1, date, home, away));
                }
            }
        return list;
    }
}
