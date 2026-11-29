using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// Clubs too thin to field a side. The source data has a real squad for the clubs anyone has
// written about and little or nothing for the rest: more than half the world's clubs come with
// fewer than sixteen players, and six thousand of them with fewer than eleven, which is a team
// that cannot take the field. Those clubs bring through their own youth until they can.
//
// A made-up player is copied from a real one of the same position and country, his abilities
// moved to the level his club plays at and a few points below it for his age. Copying rather
// than inventing keeps him consistent with himself — a keeper's hands, a full-back's pace, the
// skills and the physique that go with them — which is what the match sim reads when it plays
// out its duels.
public sealed partial class CareerGame
{
    /// <summary>
    /// The squad every club is filled to, at career start and each summer, and below which it sells
    /// or lends nobody: a side, a bench and cover for injuries (twenty, the user's choice, 2026-11-26).
    /// </summary>
    public const int MinSquad = 20;

    /// <summary>The keepers no club is ever left with fewer than: one to play and one in case.</summary>
    public const int MinKeepers = 2;

    /// <summary>What a squad of <see cref="MinSquad"/> holds, in the order the places are filled.</summary>
    static readonly (int Position, int Wanted)[] YouthShape =
    [
        (Positions.GK, 2), (Positions.CB, 3), (Positions.LB, 1), (Positions.RB, 1),
        (Positions.DMF, 1), (Positions.CMF, 2), (Positions.LMF, 1), (Positions.RMF, 1), (Positions.AMF, 1),
        (Positions.CF, 2), (Positions.LWF, 1), (Positions.RWF, 1),
    ];

    /// <summary>The columns a made-up player is copied from his template, all but who he is.</summary>
    static readonly string[] CopiedColumns =
        Schemas.Player.Fields.Select(f => f.Column)
            .Where(c => c is not ("name" or "birth_date" or "birth_date_approx" or "nation_id" or "club_id"
                               or "generated" or "ratings_estimated" or "registered_position"))
            .ToArray();

    static readonly string[] AbilityColumnNames = Schemas.Abilities.Select(Schemas.ColumnOf).ToArray();

    /// <summary>
    /// Brings youth players through at every club of a league that cannot field a side, up to
    /// <see cref="MinSquad"/>. Returns how many were brought through.
    /// </summary>
    /// <param name="on">The day they join, which is what their age is counted from.</param>
    /// <param name="inCompetition">One league only; the whole world when none is given.</param>
    internal int FillThinSquads(DateOnly on, long? inCompetition = null)
    {
        var thin = _conn.Rows<(long Club, long? Nation, long Competition, long Have)>($"""
            SELECT c.id, c.nation_id, c.competition_id, count(p.id)
            FROM club c LEFT JOIN player p ON p.club_id = c.id AND p.youth = 0
            WHERE c.competition_id IS NOT NULL {(inCompetition == null ? "" : "AND c.competition_id = @inCompetition")}
            GROUP BY c.id HAVING count(p.id) < @min OR coalesce(sum(p.registered_position = 0), 0) < @keepers
            """, new { min = MinSquad, inCompetition, keepers = MinKeepers }).Where(t => Turning(t.Club)).ToList();
        if (thin.Count == 0) return 0;

        var have = Held(thin.Select(t => t.Club).ToList());
        var levels = LeagueLevels(thin.Select(t => t.Competition).Distinct().ToList());
        var seed = Current?.Seed ?? 0;
        var made = 0;
        // a club with a good head of youth brings better players through than its level says, and
        // one with nobody doing the job brings through next to nothing. Worked out before the
        // transaction opens, because a connection with one gives a command without it nothing.
        var lifts = thin.ToDictionary(t => t.Club, t => (StaffAt(t.Club).With(StaffRole.Youth) - 50) / 12);

        using var tx = _conn.BeginTransaction();
        // the pools read as they go, so they take the transaction with them: a connection with
        // one open gives a command without it nothing
        var names = new NamePool(_conn, tx);
        using var templates = new TemplatePool(db, tx);
        foreach (var club in thin)
        {
            var squad = have.GetValueOrDefault(club.Club) ?? [];
            // the level his club plays at: what its own players are, or what its league is when
            // it has none to go by
            var around = squad.Count > 0 ? (int)Math.Round(squad.Average(p => (double)p.Level)) : levels.GetValueOrDefault(club.Competition, 55);
            around += lifts.GetValueOrDefault(club.Club);
            var rng = Seeded.Rng(seed, 21, club.Club);
            var count = squad.Count;
            // and a club left without the keepers to play a season brings one through whatever its
            // numbers: a centre-back in goal concedes seven a match (CareerGame.WorldMarket)
            var keepers = squad.Count(p => p.Position == Positions.GK);
            foreach (var position in Wanted(squad, Math.Max((int)(MinSquad - club.Have), MinKeepers - keepers)))
            {
                // a full squad still takes the keepers it lacks, and nothing else
                if (count >= MinSquad && (position != Positions.GK || keepers >= MinKeepers)) break;
                if (BringThrough(club.Club, club.Nation, position, around, on, names, templates, rng, tx) == null) continue;
                if (position == Positions.GK) keepers++;
                count++;
                made++;
            }
        }
        tx.Commit();
        return made;
    }

    /// <summary>The positions a club needs, in order: its shape's gaps first, then wherever it is thinnest.</summary>
    static IEnumerable<int> Wanted(List<(long Id, long Level, long Position)> squad, int places)
    {
        var held = squad.GroupBy(p => (int)p.Position).ToDictionary(g => g.Key, g => g.Count());
        var given = 0;
        foreach (var (position, wanted) in YouthShape)
        for (var n = held.GetValueOrDefault(position); n < wanted && given < places; n++, given++)
            yield return position;
        // a club that already has its shape but is still short fills out the middle of the park
        for (; given < places; given++) yield return YouthShape[(given + 4) % YouthShape.Length].Position;
    }

    /// <summary>One youth player, copied from a real one of his position and moved to his club's level.</summary>
    long? BringThrough(long club, long? nation, int position, int around, DateOnly on,
                       NamePool names, TemplatePool templates, Random rng, SqliteTransaction tx)
    {
        // young and not yet what he will be: a few points under his club, and the youngest the
        // furthest under it
        var age = 16 + rng.Next(4);
        var level = Math.Clamp(around - (20 - age) - rng.Next(0, 5), 40, 99);
        return MakeBoy(club, nation, position, age, level, on, names, templates, rng, tx, academy: false);
    }

    /// <summary>
    /// A made-up boy of this age and about this level, copied from a real player of his position so
    /// his abilities hang together. In the academy (CareerGame.Intake) or straight into the squad
    /// (a club too thin to field a side, <see cref="FillThinSquads"/>), or no club at all: a boy of a
    /// country with no league plays local football (<see cref="NationIntake"/>).
    /// </summary>
    long? MakeBoy(long? club, long? nation, int position, int age, int level, DateOnly on,
                  NamePool names, TemplatePool templates, Random rng, SqliteTransaction tx, bool academy)
    {
        var template = templates.For(position, nation, rng);
        if (template == null) return null;
        var move = level - (int)PlayerLevel.Of(c => Convert.ToInt64(template[c] ?? 0L, CultureInfo.InvariantCulture));

        var values = new Dictionary<string, object?>
        {
            ["name"] = names.Next(nation, rng),
            // counted back from the day he joins, so he really is the age he is given
            ["birth_date"] = Iso(on.AddYears(-age).AddDays(-rng.Next(0, 330))),
            ["birth_date_approx"] = true,
            ["nation_id"] = nation,
            ["club_id"] = club,
            ["generated"] = true,
            ["ratings_estimated"] = true,
            ["registered_position"] = (long)position,
        };
        foreach (var column in CopiedColumns) values[column] = template[column];
        // the template's own flag is not his: whether he is in the academy is decided here
        values["youth"] = academy;
        foreach (var column in AbilityColumnNames)
            values[column] = (long)Math.Clamp(Convert.ToInt64(template[column] ?? 40L, CultureInfo.InvariantCulture) + move + rng.Next(-2, 3), 40, 99);
        return db.Insert(Schemas.Player, values, tx);
    }

    /// <summary>What each of these clubs already holds: every player's level and position.</summary>
    Dictionary<long, List<(long Id, long Level, long Position)>> Held(List<long> clubs) =>
        _conn.Rows<(long Club, long Id, long Level, long Position)>(
                "SELECT club_id, id, level, registered_position FROM player WHERE club_id IN @clubs", new { clubs })
            .GroupBy(p => p.Club)
            .ToDictionary(g => g.Key, g => g.Select(p => (p.Id, p.Level, p.Position)).ToList());

    /// <summary>The level each of these leagues is played at, read off the players it does have.</summary>
    Dictionary<long, int> LeagueLevels(List<long> competitions) =>
        _conn.Rows<(long Competition, double Level)>("""
            SELECT c.competition_id, avg(p.level) FROM club c JOIN player p ON p.club_id = c.id
            WHERE c.competition_id IN @competitions GROUP BY c.competition_id
            """, new { competitions })
            .ToDictionary(x => x.Competition, x => (int)Math.Round(x.Level));

    /// <summary>
    /// Names to give made-up players, taken apart from the real players of their country: a
    /// Moldovan youth player is called what Moldovans are called. A country with too few real
    /// players to go on borrows the world's names.
    /// </summary>
    sealed class NamePool(SqliteConnection conn, SqliteTransaction tx)
    {
        readonly Dictionary<long, (List<string> First, List<string> Last)> _byNation = [];
        (List<string> First, List<string> Last)? _world;

        public string Next(long? nation, Random rng)
        {
            var pool = nation is { } n ? Of(n) : null;
            if (pool is not { First.Count: > 0, Last.Count: > 0 }) pool = World();
            if (pool is not { First.Count: > 0, Last.Count: > 0 }) return "Youth Player";
            var (first, last) = pool.Value;
            return $"{first[rng.Next(first.Count)]} {last[rng.Next(last.Count)]}";
        }

        (List<string> First, List<string> Last)? Of(long nation)
        {
            if (_byNation.TryGetValue(nation, out var held)) return held;
            var made = Split(conn.Query<string>(
                "SELECT name FROM player WHERE nation_id = @nation AND name LIKE '% %' LIMIT 400", new { nation }, tx));
            // too few names of its own to tell one made-up player from another
            if (made.First.Count < 8 || made.Last.Count < 8) return _byNation[nation] = (([], []));
            return _byNation[nation] = made;
        }

        (List<string> First, List<string> Last) World() =>
            _world ??= Split(conn.Query<string>("SELECT name FROM player WHERE name LIKE '% %' LIMIT 2000", transaction: tx));

        static (List<string> First, List<string> Last) Split(IEnumerable<string> names)
        {
            var first = new HashSet<string>();
            var last = new HashSet<string>();
            foreach (var name in names)
            {
                var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                first.Add(parts[0]);
                last.Add(parts[^1]);
            }
            return (first.ToList(), last.ToList());
        }
    }

    /// <summary>
    /// A real player of each position to copy, from the same country where there is one. Read
    /// once and held, since one template serves every youth player made from it.
    /// </summary>
    sealed class TemplatePool(WorldDb db, SqliteTransaction tx) : IDisposable
    {
        readonly Dictionary<(int Position, long? Nation), List<IReadOnlyDictionary<string, object?>>> _held = [];

        // asked once for every position of every country an intake reaches, thousands of times a
        // summer, so the statement is compiled once
        WorldDb.RowQuery? _ofNation, _ofAnyone;

        public IReadOnlyDictionary<string, object?>? For(int position, long? nation, Random rng)
        {
            var mine = Of(position, nation);
            if (mine.Count > 0) return mine[rng.Next(mine.Count)];
            var anyone = Of(position, null);
            return anyone.Count > 0 ? anyone[rng.Next(anyone.Count)] : null;
        }

        List<IReadOnlyDictionary<string, object?>> Of(int position, long? nation)
        {
            if (_held.TryGetValue((position, nation), out var held)) return held;
            // `+level` keeps SQLite off the level index: through it, the first eight of a position
            // by id meant reading and sorting every player of 55 to 80, over a second each time,
            // where walking the players in order finds them in the first few hundred
            const string Templates = "registered_position = @position AND +level BETWEEN 55 AND 80";
            var rows = nation == null
                ? (_ofAnyone ??= db.Query(Schemas.Player, $"{Templates} ORDER BY id LIMIT 8", tx, "@position")).Run((long)position)
                : (_ofNation ??= db.Query(Schemas.Player, $"{Templates} AND nation_id = @nation ORDER BY id LIMIT 8", tx, "@position", "@nation"))
                    .Run((long)position, nation);
            return _held[(position, nation)] = rows.Select(r => (IReadOnlyDictionary<string, object?>)r).ToList();
        }

        public void Dispose()
        {
            _ofNation?.Dispose();
            _ofAnyone?.Dispose();
        }
    }
}
