using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A country's own boys (docs/national-teams.md, "Keeping a country's players"). An academy's intake
// is of its own country, so a country renews itself only as far as its players are at its own clubs.
// Most countries' are not: 169 of the 215 with a side have fewer than half their men at home, and in
// 129 most are free agents — the ones whose league the database does not have, Bonaire's, Martinique's,
// Anguilla's. Their men retired abroad and were replaced by that country's boys, and their free agents
// never grew, aged or stopped, so a side was the same men ten years older.
//
// So two things. A country with no league of its own plays local football: its free agents grow, age
// and retire as a man at a club does, playing every week. And at the end of its season every country
// with a side takes in boys of its own for what it is short of against its size on the career's first
// day, never less than NationFloor: at its own clubs' academies where it has a league, and into local
// football where it has none.
//
// A country's size is everyone of its nationality who has not stopped, whatever his age. Counting only
// the men of 35 or under had every man turning 36 make his country short while he still played, and
// the academies replace only the men who stop: about 4,000 boys too many a year on the real world.
public sealed partial class CareerGame
{
    /// <summary>The fewest players a country with a side keeps, so injuries still leave it twenty-three.</summary>
    internal const int NationFloor = 30;

    /// <summary>How much a man in local football plays: every week, as a regular.</summary>
    static readonly double LocalPlaying = SquadStatus.Playing(SquadStatus.Regular);

    /// <summary>The countries whose league the database does not have: no club of theirs plays in one.</summary>
    List<long> LeaguelessNations() => _conn.Rows<long>("""
        SELECT n.id FROM nation n
        WHERE NOT EXISTS (SELECT 1 FROM club c WHERE c.nation_id = n.id AND c.kind = 0 AND c.competition_id IS NOT NULL)
        """);

    /// <summary>
    /// The men of a country with no league who have no club: they play local football. At club 0,
    /// as a free agent is in a national pool.
    /// </summary>
    internal List<SquadPlayer> LocalFootballers(DateOnly d)
    {
        var local = LeaguelessNations();
        return local.Count == 0
            ? []
            : Players("""
                p.club_id IS NULL AND p.nation_id IN @local
                AND coalesce((SELECT g.retired FROM player_growth g WHERE g.player_id = p.id), 0) = 0
                """, new { local }, d, free: true);
    }

    /// <summary>
    /// Keeps each country's size on the day it is first seen: its players who have not stopped,
    /// never less than <see cref="NationFloor"/>. A country already kept keeps its figure.
    /// </summary>
    internal void RecordNationSizes() =>
        _conn.Execute("""
            INSERT OR IGNORE INTO career_nation_size (nation_id, players)
            SELECT c.nation_id, max(@floor, (SELECT count(*) FROM player p
                                              LEFT JOIN player_growth g ON g.player_id = p.id
                                              WHERE p.nation_id = c.nation_id AND coalesce(g.retired, 0) = 0))
            FROM club c WHERE c.kind = @kind AND c.nation_id IS NOT NULL
            """, new { floor = NationFloor, kind = Schemas.ClubKindNation });

    /// <summary>
    /// Every country with a side takes in boys of its own for what it is short of against its size
    /// (<see cref="RecordNationSizes"/>): into its own clubs' academies where it has a league, the
    /// better academies taking more; into local football as free agents where it has none. Each
    /// country at the end of its own clubs' season, after their academies' intake; one with no
    /// league with the summer.
    /// </summary>
    /// <returns>How many boys came in.</returns>
    internal int NationIntake(DateOnly d)
    {
        var c = Require();
        RecordNationSizes();
        var shortOf = _conn.Rows<(long Nation, long Short)>("""
            SELECT s.nation_id, s.players - (SELECT count(*) FROM player p
                                             LEFT JOIN player_growth g ON g.player_id = p.id
                                             WHERE p.nation_id = s.nation_id AND coalesce(g.retired, 0) = 0)
            FROM career_nation_size s
            """)
            .Where(x => x.Short > 0).ToList();
        if (shortOf.Count == 0) return 0;
        var clubs = _conn.Rows<(long Club, long Nation)>("""
                SELECT id, nation_id FROM club
                WHERE competition_id IS NOT NULL AND kind = 0 AND coalesce(parent_club_id, 0) = 0 AND nation_id IN @nations
                """, new { nations = shortOf.Select(x => x.Nation).ToList() })
            .GroupBy(x => x.Nation).ToDictionary(g => g.Key, g => g.Select(x => x.Club).ToList());
        // a country turns with its clubs; one with no league with the summer, as local football does
        shortOf = shortOf.Where(x => clubs.TryGetValue(x.Nation, out var own) ? Turning(own[0]) : Turning(0)).ToList();
        if (shortOf.Count == 0) return 0;
        var nations = shortOf.Select(x => x.Nation).ToList();
        // each country's young by position, so its boys come where it will be short
        var young = _conn.Rows<(long Nation, long Position, long Count)>("""
                SELECT nation_id, registered_position, count(*) FROM player
                WHERE nation_id IN @nations AND birth_date > @born GROUP BY nation_id, registered_position
                """, new { nations, born = Iso(d.AddYears(-22)) })
            .GroupBy(x => x.Nation)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => (int)x.Position, x => (int)x.Count));
        var talent = NationTalents(d);
        WarmStaff();
        var rated = AcademyRatings();
        var made = 0;
        using var tx = _conn.BeginTransaction();
        var names = new NamePool(_conn, tx);
        var templates = new TemplatePool(_conn, db, tx);
        foreach (var (nation, count) in shortOf)
        {
            var rng = Seeded.Rng(c.Seed, 33, nation * 10_000 + d.Year);
            var home = clubs.GetValueOrDefault(nation) ?? [];
            var academies = home.ToDictionary(x => x, x => Math.Max(1, (int)Math.Round(rated.TryGetValue(x, out var r) ? r : AcademyOf(x))));
            var held = young.GetValueOrDefault(nation) ?? [];
            var countryTalent = talent.GetValueOrDefault(nation, 50);
            for (var i = 0; i < count; i++)
            {
                long? club = home.Count == 0 ? null : Weighted(academies, rng);
                // local football has no academy: the country's own talent is what raises him
                var academy = club is { } at ? academies[at] : countryTalent;
                var age = 16 + rng.Next(2);
                var position = Shortest(held);
                var head = club is { } coached ? StaffAt(coached).With(StaffRole.Youth) : 50;
                var target = Intake.StartLevel(age, academy, head, rng);
                if (MakeBoy(club, nation, position, age, target, d, names, templates, rng, tx, academy: club != null) is not { } id) continue;
                held[position] = held.GetValueOrDefault(position) + 1;
                var level = (int)_conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id }, tx);
                var potential = Math.Max(level, Growth.Potential(level, age, Intake.Odds(countryTalent, academy), Seeded.Rng(c.Seed, 5, id)));
                _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)",
                    new { id, potential, level }, tx);
                made++;
            }
        }
        tx.Commit();
        return made;
    }

    static long Weighted(Dictionary<long, int> weights, Random rng)
    {
        var roll = rng.NextDouble() * weights.Values.Sum();
        foreach (var (key, weight) in weights)
            if ((roll -= weight) < 0) return key;
        return weights.Keys.Last();
    }
}
