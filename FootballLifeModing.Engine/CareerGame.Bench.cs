using Dapper;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// The substitutes: the twelve you name to sit behind the XI (FL26 expects twelve), for your club and for your country.
/// They are kept with the XI (career_lineup, career_nation_lineup), in the places from
/// <see cref="BenchFrom"/> on, so whatever takes a man out of the XI — a sale, a loan, an injury in
/// training — takes him off the bench too. A place you left empty, or whose man is hurt or banned
/// on the day, goes to the best of the rest, a keeper first when there is none: exactly the bench
/// the career picked on its own before you could name one.
/// </summary>
public sealed partial class CareerGame
{
    /// <summary>The first of the bench's places in the lineup tables; the XI's are 0–10.</summary>
    const int BenchFrom = 100;

    List<long> SavedBench(bool nation) => TodaysPick(nation)?.Bench ?? _conn.Query<long>(
        $"SELECT player_id FROM {(nation ? "career_nation_lineup" : "career_lineup")} WHERE slot >= {BenchFrom} ORDER BY slot").ToList();

    /// <summary>
    /// The bench for a match: the men you named, while they are fit and not in the XI; the places
    /// left go to a keeper (when none is named) and then the best of the rest. It is listed by
    /// position, as the tactics list them, from the keeper forwards.
    /// </summary>
    static List<SquadPlayer> FillBench(Lineup xi, IReadOnlyList<SquadPlayer> squad, IReadOnlyList<long> named)
    {
        var inXi = xi.Filled.Select(x => x.Player.Id).ToHashSet();
        var byId = squad.ToDictionary(p => p.Id);
        var bench = named.Distinct().Select(byId.GetValueOrDefault)
            .Where(p => p is { Available: true } && !inXi.Contains(p.Id)).Take(BenchSize).ToList();
        var taken = bench.Select(p => p!.Id).ToHashSet();
        var rest = squad.Where(p => p.Available && !inXi.Contains(p.Id) && !taken.Contains(p.Id))
            .OrderByDescending(p => p.Level - p.Fatigue).ToList();
        if (bench.Count < BenchSize && bench.All(p => p!.Position != Positions.GK)
            && rest.FirstOrDefault(p => p.Position == Positions.GK) is { } keeper)
            bench.Add(keeper);
        bench.AddRange(rest.Where(p => p.Position != Positions.GK).Take(BenchSize - bench.Count));
        // the bench reads like the tactics: from the keeper forwards, the better man first in a position
        return bench.OrderBy(p => p!.Position).ThenByDescending(p => p!.Level).ToList()!;
    }

    /// <summary>Names the bench (ids in order; null leaves a place to be filled on the day).</summary>
    void SaveBench(bool nation, IReadOnlyList<long?> bench, IReadOnlyCollection<long> squad)
    {
        if (bench.Count > BenchSize) throw new ArgumentException($"the bench has {BenchSize} places");
        var ids = bench.OfType<long>().ToList();
        if (ids.Any(id => !squad.Contains(id))) throw new ArgumentException("only your own players can be named");
        if (ids.Distinct().Count() != ids.Count) throw new ArgumentException("a player can only sit in one place");
        var table = nation ? "career_nation_lineup" : "career_lineup";
        using var tx = _conn.BeginTransaction();
        _conn.Execute($"DELETE FROM {table} WHERE slot >= {BenchFrom}", transaction: tx);
        _conn.Execute($"INSERT INTO {table} (slot, player_id) VALUES (@slot, @player)",
            bench.Select((p, i) => (p, i)).Where(x => x.p != null).Select(x => new { slot = BenchFrom + x.i, player = x.p }), tx);
        tx.Commit();
    }

    /// <summary>A man moved into the XI leaves the bench, so nobody is named twice.</summary>
    void OffTheBenchIfPlaying(bool nation)
    {
        var table = nation ? "career_nation_lineup" : "career_lineup";
        _conn.Execute($"""
            DELETE FROM {table} WHERE slot >= {BenchFrom}
              AND player_id IN (SELECT player_id FROM {table} WHERE slot < {BenchFrom})
            """);
    }

    void ClearBench(bool nation) =>
        _conn.Execute($"DELETE FROM {(nation ? "career_nation_lineup" : "career_lineup")} WHERE slot >= {BenchFrom}");
}
