using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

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
        // and the men of a country with no league, who play local football (CareerGame.NationIntake)
        var local = LocalFootballers(d);
        if (seniors.Count + boys.Count + local.Count == 0) return;
        var growth = _conn.Rows<(long Id, long Potential, double Fraction)>("SELECT player_id, potential, fraction FROM player_growth")
            .ToDictionary(g => g.Id, g => (g.Potential, g.Fraction));
        var atClubs = WorldPlayingTime(d, seniors);
        Func<SquadPlayer, double> playing = p => p.ClubId == 0 ? LocalPlaying : atClubs(p);
        WarmStaff();
        WarmFacilities();
        var rows = new List<object>();
        var changes = new List<(long Id, int Change, int Age, double Ageing)>();
        foreach (var (p, academy) in seniors.Concat(local).Select(p => (p, false)).Concat(boys.Select(p => (p, true))))
        {
            var g = growth.TryGetValue(p.Id, out var known) ? known : (PotentialOf(p.Id, p.Level, p.Age, p.ClubId), 0);
            // a boy plays for the youth team, which keeps him; first-team minutes make him
            var minutes = academy ? Growth.Enough : playing(p);
            var lost = Growth.Wasted(p.Level, (int)g.Potential, p.Age, minutes);
            if (lost >= 0.5) g.Potential = Math.Max(p.Level, g.Potential - (long)Math.Round(lost));
            // and nobody could become more than his age still allows (Growth.Reachable)
            g.Potential = Math.Min(g.Potential, Growth.Reachable((int)g.Potential, p.Level, p.Age));
            var factor = TrainingRules.GrowthFactor(StaffAt(p.ClubId), p.Position == Positions.GK, Emphasis.Balanced, Intensity.Normal, p.Position, p.Age);
            var who = Personality.Of(c.Seed, p.Id);
            var step = Growth.Step(p.Level, (int)g.Potential, p.Age, minutes, Seeded.Rng(c.Seed, 4, p.Id * 100_000 + d.DayNumber),
                (who.ProfessionalismShare + who.DeterminationShare) / 2);
            // the club's training ground: how fast he improves, and how much of his coaches counts (docs/facilities-plan.md)
            var grows = p.ClubId == 0 ? factor
                : TrainingRules.GrowthFactor(StaffAt(p.ClubId), p.Position == Positions.GK, Emphasis.Balanced, Intensity.Normal, p.Position, p.Age,
                      StaffShareAt(p.ClubId, Sim.Facilities.Training)) * GroundGrowth(p.ClubId);
            var total = g.Fraction + (step > 0 ? step * grows : step / factor);
            var change = (int)Math.Truncate(total);
            var fraction = total - change;
            if (change > 0 && p.Level + change > g.Potential)
            {
                change = Math.Max(0, (int)g.Potential - p.Level);
                fraction = 0;
            }
            // and from 28 his abilities age, each on its own clock, as fast as his minutes, his
            // professionalism and his coaching let them (Sim/Ageing.cs)
            var ageing = p.Age >= 28
                ? Ageing.Pace(minutes, who.ProfessionalismShare) / factor
                : 0;
            if (change != 0 || ageing > 0) changes.Add((p.Id, change, p.Age, ageing));
            rows.Add(new { id = p.Id, potential = g.Potential, fraction, level = p.Level });
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO player_growth (player_id, potential, fraction, season_start_level) VALUES (@id, @potential, @fraction, @level)
            ON CONFLICT(player_id) DO UPDATE SET potential = excluded.potential, fraction = excluded.fraction
            """, rows, tx);
        ChangeAbilitiesInBulk(changes, Seeded.Rng(c.Seed, 9, d.DayNumber), tx);
        NotePeaks(tx);
        _conn.Execute("""
            INSERT INTO player_peak (player_id, peak) SELECT id, level FROM player WHERE id IN (SELECT value FROM json_each(@ids))
            ON CONFLICT(player_id) DO UPDATE SET peak = max(peak, excluded.peak)
            """, new { ids = SqlExtensions.IdList(local.Select(p => p.Id)) }, tx);
        tx.Commit();
    }

    /// <summary>
    /// The best each player at a club has been while the career has watched him (player_peak): a
    /// man well below it who no longer plays is thinking about stopping (Ageing.Retires).
    /// </summary>
    void NotePeaks(Microsoft.Data.Sqlite.SqliteTransaction tx) =>
        _conn.Execute("""
            INSERT INTO player_peak (player_id, peak) SELECT id, level FROM player WHERE club_id IS NOT NULL
            ON CONFLICT(player_id) DO UPDATE SET peak = max(peak, excluded.peak)
            """, transaction: tx);

    /// <summary>
    /// Moves many players' levels at once, by the same rule as <see cref="ChangeAbilities"/>: every
    /// ability he is judged by up by what he has climbed, and from 28 each ability down by what its
    /// own clock takes (<see cref="Ageing.Loss"/>). The level is worked out again from the
    /// abilities, as an edit through the database would.
    /// </summary>
    /// <param name="rolls">Where the part of a point each ability loses is decided.</param>
    void ChangeAbilitiesInBulk(IReadOnlyList<(long Id, int Change, int Age, double Ageing)> changes, Random rolls,
                               Microsoft.Data.Sqlite.SqliteTransaction tx)
    {
        var columns = string.Join(", ", GrowthColumns);
        var sets = string.Join(", ", GrowthColumns.Select(col => $"{col} = @{col}"));
        // one statement, prepared once and given each player's values in turn: a hundred thousand
        // players change in a summer, and handing each its own command through Dapper was most of
        // the season turn's time
        using var update = _conn.CreateCommand();
        update.Transaction = tx;
        update.CommandText = $"UPDATE player SET {sets}, level = @level WHERE id = @id";
        var slots = GrowthColumns.Select(col => update.Parameters.Add("@" + col, SqliteType.Integer)).ToArray();
        var levelSlot = update.Parameters.Add("@level", SqliteType.Integer);
        var idSlot = update.Parameters.Add("@id", SqliteType.Integer);
        update.Prepare();
        foreach (var batch in changes.Chunk(WorldGrowthBatch))
        {
            var by = batch.ToDictionary(x => x.Id);
            var updates = new List<(long Id, long[] Values, long Level)>();
            // in id order, as the IN list always read them: the rolls are taken in this order
            using (var r = _conn.ExecuteReader(
                       $"SELECT id, registered_position, {columns} FROM player WHERE id IN (SELECT value FROM json_each(@ids)) ORDER BY id",
                       new { ids = SqlExtensions.IdList(by.Keys) }, tx))
            {
                while (r.Read())
                {
                    var id = r.GetInt64(0);
                    var (_, change, age, ageing) = by[id];
                    var keeper = r.GetInt64(1) == Positions.GK;
                    var moved = keeper ? KeeperColumns : OutfieldColumns;
                    var values = new Dictionary<string, long> { ["registered_position"] = r.GetInt64(1) };
                    for (var i = 0; i < GrowthColumns.Length; i++)
                    {
                        var col = GrowthColumns[i];
                        var now = r.IsDBNull(i + 2) ? 40 : r.GetInt64(i + 2);
                        var lost = ageing > 0 ? Ageing.Loss(col, age, ageing, rolls.NextDouble()) : 0;
                        if (moved.Contains(col) || lost > 0)
                            now = Math.Clamp(now + (moved.Contains(col) ? change : 0) - lost, 40, 99);
                        values[col] = now;
                    }
                    updates.Add((id, GrowthColumns.Select(col => values[col]).ToArray(),
                                 PlayerLevel.Of(col => values.GetValueOrDefault(col, 40))));
                }
            }
            foreach (var (id, values, level) in updates)
            {
                for (var i = 0; i < slots.Length; i++) slots[i].Value = values[i];
                levelSlot.Value = level;
                idSlot.Value = id;
                update.ExecuteNonQuery();
            }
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
    internal void WorldRetirements(DateOnly d)
    {
        var c = Require();
        var men = Players("p.club_id IS NOT NULL AND (c.competition_id IS NULL OR c.competition_id <> @mine)",
            new { mine = c.CompetitionId }, d);
        men = men.Where(m => m.ClubId is { } club && Turning(club)).ToList();
        // local football turns with the summer, as the world's free agents do
        var local = Turning(0) ? LocalFootballers(d) : [];
        if (men.Count + local.Count == 0) return;
        var atClubs = WorldPlayingTime(d, men);
        var gone = RetireAmong(men.Concat(local).ToList(), p => p.ClubId == 0 ? LocalPlaying : atClubs(p), d);
        // the famous ones make the news; a world of them would not fit in a message
        var known = gone.Where(g => g.Level >= 78 && g.Club != 0).OrderByDescending(g => g.Level).Take(10)
            .Select(g => $"{g.Name} ({ClubName(g.Club)})").ToList();
        if (known.Count > 0) Send(d, "news", "Retiring around the world", string.Join(", ", known) + ".",
            data: PeopleCardOf("neutral", gone.Where(g => g.Level >= 78 && g.Club != 0).OrderByDescending(g => g.Level).Take(10)
                .Select(g => (Retired(g), (long?)g.Club, (string?)g.Why))));
    }
}
