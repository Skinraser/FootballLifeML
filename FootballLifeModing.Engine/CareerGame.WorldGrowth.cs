using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// Growth, decline and retirement for every player of the world outside your league
/// (docs/youth-and-potential.md). Your own league has its own pass (<see cref="GrowthStep"/>), with
/// a report, your coaching plan and every ability change in the edit log. Out in the world the same
/// rules are applied in bulk: the same potential, the same minutes-played curve, the same coaching
/// factor and the same chance of retiring — but no report and no edit log, because two hundred
/// thousand players changing twice a season would bury both.
///
/// Before this the world outside your league never changed. Neuer was still 83 at forty-four,
/// Yamal never grew, and four seasons on every big club fielded the identical XI.
/// </summary>
public sealed partial class CareerGame
{
    /// <summary>How many players are read and written at a time.</summary>
    const int WorldGrowthBatch = 900;

    static readonly string[] GrowthColumns = OutfieldColumns.Concat(KeeperColumns).Distinct().ToArray();

    /// <summary>Half a season of growth or decline for every player at a club outside your league, and every boy in its academy.</summary>
    internal void WorldGrowthStep(DateOnly d)
    {
        var c = Require();
        const string elsewhere = "p.club_id IS NOT NULL AND (c.competition_id IS NULL OR c.competition_id <> @mine)";
        var seniors = Players(elsewhere, new { mine = c.CompetitionId }, d);
        var boys = Players(elsewhere, new { mine = c.CompetitionId }, d, youth: true);
        if (seniors.Count + boys.Count == 0) return;
        var growth = _conn.Rows<(long Id, long Potential, double Fraction)>("SELECT player_id, potential, fraction FROM player_growth")
            .ToDictionary(g => g.Id, g => (g.Potential, g.Fraction));
        var playing = WorldPlayingTime(d, seniors);
        WarmStaff();
        var rows = new List<object>();
        var changes = new List<(long Id, int Change)>();
        foreach (var (p, academy) in seniors.Select(p => (p, false)).Concat(boys.Select(p => (p, true))))
        {
            var g = growth.TryGetValue(p.Id, out var known) ? known : (PotentialOf(p.Id, p.Level, p.Age, p.ClubId), 0);
            // a boy plays for the youth team, which keeps him; first-team minutes make him
            var minutes = academy ? Growth.Enough : playing(p);
            var lost = Growth.Wasted(p.Level, (int)g.Potential, p.Age, minutes);
            if (lost >= 0.5) g.Potential = Math.Max(p.Level, g.Potential - (long)Math.Round(lost));
            var factor = TrainingRules.GrowthFactor(StaffAt(p.ClubId), p.Position == Positions.GK, Emphasis.Balanced, Intensity.Normal, p.Position, p.Age);
            var step = Growth.Step(p.Level, (int)g.Potential, p.Age, minutes, Seeded.Rng(c.Seed, 4, p.Id * 100_000 + d.DayNumber));
            var total = g.Fraction + (step > 0 ? step * factor : step / factor);
            var change = (int)Math.Truncate(total);
            var fraction = total - change;
            if (change > 0 && p.Level + change > g.Potential)
            {
                change = Math.Max(0, (int)g.Potential - p.Level);
                fraction = 0;
            }
            if (change != 0) changes.Add((p.Id, change));
            rows.Add(new { id = p.Id, potential = g.Potential, fraction, level = p.Level });
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO player_growth (player_id, potential, fraction, season_start_level) VALUES (@id, @potential, @fraction, @level)
            ON CONFLICT(player_id) DO UPDATE SET potential = excluded.potential, fraction = excluded.fraction
            """, rows, tx);
        ChangeAbilitiesInBulk(changes, tx);
        tx.Commit();
    }

    /// <summary>
    /// Moves many players' levels at once, by the same rule as <see cref="ChangeAbilities"/>: every
    /// ability he is judged by, and on the way down his pace and stamina a little more. The level is
    /// worked out again from the abilities, as an edit through the database would.
    /// </summary>
    void ChangeAbilitiesInBulk(IReadOnlyList<(long Id, int Change)> changes, Microsoft.Data.Sqlite.SqliteTransaction tx)
    {
        var columns = string.Join(", ", GrowthColumns);
        var sets = string.Join(", ", GrowthColumns.Select(col => $"{col} = @{col}"));
        foreach (var batch in changes.Chunk(WorldGrowthBatch))
        {
            var by = batch.ToDictionary(x => x.Id, x => x.Change);
            var updates = new List<DynamicParameters>();
            using (var r = _conn.ExecuteReader($"SELECT id, registered_position, {columns} FROM player WHERE id IN @ids",
                       new { ids = by.Keys.ToList() }, tx))
            {
                while (r.Read())
                {
                    var id = r.GetInt64(0);
                    var change = by[id];
                    var keeper = r.GetInt64(1) == Positions.GK;
                    var moved = keeper ? KeeperColumns : OutfieldColumns;
                    var values = new Dictionary<string, long> { ["registered_position"] = r.GetInt64(1) };
                    for (var i = 0; i < GrowthColumns.Length; i++)
                    {
                        var col = GrowthColumns[i];
                        var now = r.IsDBNull(i + 2) ? 40 : r.GetInt64(i + 2);
                        if (moved.Contains(col))
                            now = Math.Clamp(now + change + (change < 0 && Physical.Contains(col) ? -1 : 0), 40, 99);
                        values[col] = now;
                    }
                    var args = new DynamicParameters();
                    args.Add("id", id);
                    foreach (var col in GrowthColumns) args.Add(col, values[col]);
                    args.Add("level", PlayerLevel.Of(col => values.GetValueOrDefault(col, 40)));
                    updates.Add(args);
                }
            }
            foreach (var args in updates)
                _conn.Execute($"UPDATE player SET {sets}, level = @level WHERE id = @id", args, tx);
        }
    }

    /// <summary>
    /// Each player's share of his club's minutes since the last growth step, by the rule your own
    /// league uses: a quarter of the growth for never playing, all of it for playing every week.
    /// <para>
    /// Only a club whose matches are written down in full can be read off them. Everywhere else the
    /// world keeps a player's line only when something happened to him — a goal, a card, an injury
    /// (<see cref="Worth"/>) — so most of the minutes played are not there to count, and reading them
    /// had nearly every player abroad down as never playing: the young lost their ceilings and the
    /// whole world got older. Those clubs' men are counted by their place in the squad instead,
    /// which is what your own league does before a ball is kicked.
    /// </para>
    /// </summary>
    Func<SquadPlayer, double> WorldPlayingTime(DateOnly d, IReadOnlyList<SquadPlayer> seniors)
    {
        var place = seniors.GroupBy(p => p.ClubId)
            .SelectMany(g => g.OrderByDescending(p => p.Level).Select((p, rank) => (p.Id, Played: SquadStatus.Playing(SquadStatus.Of(rank, p.Age)))))
            .ToDictionary(x => x.Id, x => x.Played);
        var from = d.Month == 1 ? SeasonCalendar.Start(d.Year - 1) : new DateOnly(d.Year, 1, 1);
        var range = new { from = Iso(from), to = Iso(d) };
        var minutes = _conn.Rows<(long Player, long Minutes)>("""
            SELECT m.player_id, sum(m.minute_off - m.minute_on) FROM fixture f JOIN player_match m ON m.fixture_id = f.id
            WHERE f.date >= @from AND f.date <= @to AND f.home_goals IS NOT NULL GROUP BY m.player_id
            """, range).ToDictionary(x => x.Player, x => x.Minutes);
        var matches = _conn.Rows<(long Club, long Matches)>("""
            SELECT club, count(*) FROM (
                SELECT home_club_id AS club FROM fixture WHERE home_goals IS NOT NULL AND date >= @from AND date <= @to
                UNION ALL SELECT away_club_id FROM fixture WHERE home_goals IS NOT NULL AND date >= @from AND date <= @to)
            GROUP BY club
            """, range).ToDictionary(x => x.Club, x => x.Matches);
        return p => !FullyRecorded(p.ClubId) ? place.GetValueOrDefault(p.Id, SquadStatus.Playing(SquadStatus.Rotation))
            : matches.TryGetValue(p.ClubId, out var n) && n > 0
            ? 0.25 + 0.75 * Math.Min(1, minutes.GetValueOrDefault(p.Id) / (n * 90.0) * 1.25)
            : SquadStatus.Playing(SquadStatus.Rotation);
    }

    /// <summary>The summer's retirements out in the world, by the same chance as in your league.</summary>
    void WorldRetirements(DateOnly d)
    {
        var c = Require();
        var old = Players("p.club_id IS NOT NULL AND (c.competition_id IS NULL OR c.competition_id <> @mine)",
            new { mine = c.CompetitionId }, d).Where(p => p.Age >= 34).ToList();
        var gone = new List<(string Name, long Club, int Level)>();
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var p in old)
            {
                if (!Growth.Retires(p.Age, p.Level, Seeded.Rng(c.Seed, 6, p.Id * 10_000 + d.Year))) continue;
                LeaveClub(p.Id, p.ClubId, d, tx);
                _conn.Execute("""
                    INSERT INTO player_growth (player_id, potential, season_start_level, retired) VALUES (@id, @level, @level, 1)
                    ON CONFLICT(player_id) DO UPDATE SET retired = 1
                    """, new { id = p.Id, level = p.Level }, tx);
                gone.Add((p.Name, p.ClubId, p.Level));
            }
            tx.Commit();
        }
        // the famous ones make the news; a world of them would not fit in a message
        var known = gone.Where(g => g.Level >= 78).OrderByDescending(g => g.Level).Take(10)
            .Select(g => $"{g.Name} ({ClubName(g.Club)})").ToList();
        if (known.Count > 0) Send(d, "news", "Retiring around the world", string.Join(", ", known) + ".");
    }
}
