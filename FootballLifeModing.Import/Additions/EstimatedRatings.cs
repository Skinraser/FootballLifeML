using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Import.Additions;

/// <summary>
/// Sets the level of the players whose ratings are estimated (added from the web, see
/// <see cref="AdditionsImporter"/>) from the rated players around them. Each estimated player gets
/// his club's rated level, pulled towards his league's rated level by <see cref="Prior"/> players'
/// worth: a club with a full rated squad sets its own level, a club with two rated players moves
/// part of the way, and a club with none takes the league's. A whole league estimated at the level
/// of its one rated club (the Philippines at Kaya's) came out flat and too strong that way.
/// Players whose abilities were edited by hand are left alone, and so is a league with no rated
/// players at all.
/// </summary>
public static class EstimatedRatings
{
    /// <summary>How many rated players' worth the league's level counts for against the club's own.</summary>
    public const int Prior = 5;

    static readonly string[] AbilityColumns = Schemas.Abilities.Select(Schemas.ColumnOf).ToArray();

    sealed record Row(long Id, string Name, string BirthDate, long Position, long ClubId, long? CompetitionId);

    /// <summary>Re-rates the estimated players of the given clubs (all of them when null). Returns how many changed.</summary>
    public static int Rerate(WorldDb db, IReadOnlyCollection<long>? clubIds = null, SqliteTransaction? outer = null)
    {
        var conn = db.Connection;
        var tx = outer ?? conn.BeginTransaction();
        try
        {
            var leagues = conn.Query<(long Id, double Level)>("""
                SELECT c.competition_id, avg(p.level) FROM player p JOIN club c ON c.id = p.club_id
                WHERE p.ratings_estimated = 0 AND c.competition_id IS NOT NULL GROUP BY c.competition_id
                """, transaction: tx).ToDictionary(r => r.Id, r => r.Level);
            var clubs = conn.Query<(long Id, long N, double Sum)>("""
                SELECT club_id, count(*), sum(level) FROM player WHERE ratings_estimated = 0 AND club_id IS NOT NULL GROUP BY club_id
                """, transaction: tx).ToDictionary(r => r.Id, r => (r.N, r.Sum));
            var edited = conn.Query<long>($"""
                SELECT DISTINCT entity_id FROM edit_log WHERE entity = 'player' AND undone = 0
                AND field IN ({string.Join(", ", AbilityColumns.Select(c => $"'{c}'"))})
                """, transaction: tx).ToHashSet();
            var players = conn.Query<Row>("""
                SELECT p.id AS Id, p.name AS Name, p.birth_date AS BirthDate, p.registered_position AS Position,
                       p.club_id AS ClubId, c.competition_id AS CompetitionId
                FROM player p JOIN club c ON c.id = p.club_id WHERE p.ratings_estimated = 1
                """, transaction: tx).Where(p => clubIds == null || clubIds.Contains(p.ClubId)).ToList();

            var today = DateOnly.FromDateTime(DateTime.Today);
            var set = string.Join(", ", AbilityColumns.Select(c => $"{c} = @{c}"));
            var changed = 0;
            foreach (var p in players)
            {
                if (edited.Contains(p.Id) || p.CompetitionId is not { } league || !leagues.TryGetValue(league, out var leagueLevel)) continue;
                var (n, sum) = clubs.GetValueOrDefault(p.ClubId);
                var level = (int)Math.Round((sum + Prior * leagueLevel) / (n + Prior));
                var position = Schemas.Positions[(int)p.Position];
                var values = PlayerEstimate.Abilities(position, level, PlayerItem.AgeAt(p.BirthDate, today), $"{p.Name}|{p.BirthDate}");
                var args = new DynamicParameters();
                foreach (var (c, v) in values) args.Add(c, v);
                args.Add("id", p.Id);
                args.Add("level", PlayerLevel.Of(c => c == "registered_position" ? p.Position : values[c]));
                changed += conn.Execute($"""
                    UPDATE player SET {set}, level = @level WHERE id = @id
                    AND ({string.Join(" OR ", AbilityColumns.Select(c => $"{c} IS NOT @{c}"))})
                    """, args, tx);
            }
            if (outer == null) tx.Commit();
            return changed;
        }
        finally
        {
            if (outer == null) tx.Dispose();
        }
    }
}
