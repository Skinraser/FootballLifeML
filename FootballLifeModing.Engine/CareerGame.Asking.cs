using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a player asks a week (Contracts.Demand): his rating and age, the money where he plays (or,
// for a free agent, where men of his level play), a little of the paying club's league, how long he has been without a club, and how
// much he has been playing. The career reads the last two off the save.
public sealed partial class CareerGame
{
    Dictionary<int, double>? _marketScales;

    /// <summary>
    /// What a man of this level is paid where men of his level play: the middle of the pay scales
    /// (PayScale) of the clubs the world's senior players of about his level are at. A 66 is a
    /// first-team man in Hungary and a reserve in Germany, and this is the league he can expect a
    /// club to price him at; the club that wants him only moves it part of the way (Contracts.Priced).
    /// </summary>
    internal double MarketScale(int level)
    {
        _marketScales ??= MarketScales();
        if (_marketScales.Count == 0) return 0;
        if (_marketScales.TryGetValue(level, out var s)) return s;
        // past the ends of what anybody is rated, the nearest level there is
        var nearest = _marketScales.Keys.MinBy(k => Math.Abs(k - level));
        return _marketScales[nearest];
    }

    /// <summary>How many levels either side of his own are counted into a level's market.</summary>
    const int MarketBand = 1;

    /// <summary>The fewest men a level's market is read from; fewer, and the band widens.</summary>
    const int MarketLeast = 30;

    Dictionary<int, double> MarketScales()
    {
        var men = _conn.Rows<(long Level, long Club)>("""
            SELECT p.level, p.club_id FROM contract c JOIN player p ON p.id = c.player_id
            WHERE c.status <> 'youth' AND c.club_id = p.club_id AND p.club_id IS NOT NULL
            """);
        var byLevel = men.GroupBy(m => (int)m.Level).ToDictionary(g => g.Key, g => g.Select(m => PayScale(m.Club).Scale).ToList());
        if (byLevel.Count == 0) return [];
        var result = new Dictionary<int, double>();
        for (var level = byLevel.Keys.Min(); level <= byLevel.Keys.Max(); level++)
        {
            var band = MarketBand;
            List<double> scales;
            do
            {
                scales = [];
                for (var l = level - band; l <= level + band; l++)
                    if (byLevel.TryGetValue(l, out var at)) scales.AddRange(at);
                band++;
            } while (scales.Count < MarketLeast && band <= 10);
            if (scales.Count == 0) continue;
            scales.Sort();
            result[level] = scales[scales.Count / 2];
        }
        return result;
    }

    /// <summary>Within how long his minutes are counted, and how many of his club's matches make them worth reading.</summary>
    const int PlayedOver = 365, PlayedLeast = 5;

    /// <summary>How long on a reserve's deal before he counts as stuck there.</summary>
    const int StuckAfter = 365;

    /// <summary>What a man stuck in the reserves for over a year counts as having played.</summary>
    const double Stuck = 0.3;

    /// <summary>
    /// How much a man has been playing, 0–1: his share of his club's minutes over the last year,
    /// where the club's matches are written down in full (FullyRecorded); anywhere else the place
    /// his contract gives him — and a reserve who has been one for over a year as hardly playing.
    /// A free agent counts as playing: what he is short of is a club, and that is Unsigned.
    /// </summary>
    internal double PlayedShare(long playerId, DateOnly d)
    {
        // read once a day: a club looking down a list of suitors asks the same of him many times
        if (_playedOn != d) { _played.Clear(); _playedOn = d; }
        if (_played.TryGetValue(playerId, out var known)) return known;
        return _played[playerId] = ReadPlayedShare(playerId, d);
    }

    readonly Dictionary<long, double> _played = [];
    DateOnly _playedOn;

    double ReadPlayedShare(long playerId, DateOnly d)
    {
        if (ContractOf(playerId) is not { } k) return 1;
        var club = _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId }) ?? k.ClubId;
        if (FullyRecorded(club))
        {
            var range = new { from = Iso(d.AddDays(-PlayedOver)), to = Iso(d), club, playerId };
            var matches = _conn.ExecuteScalar<long>($"""
                SELECT count(*) FROM fixture f WHERE home_goals IS NOT NULL AND date > @from AND date <= @to
                  AND (home_club_id = @club OR away_club_id = @club) AND {NotFriendly("f")}
                """, range);
            if (matches >= PlayedLeast)
            {
                var minutes = _conn.ExecuteScalar<long?>($"""
                    SELECT sum(m.minute_off - m.minute_on) FROM player_match m JOIN fixture f ON f.id = m.fixture_id
                    WHERE m.player_id = @playerId AND m.club_id = @club AND f.date > @from AND f.date <= @to AND {NotFriendly("f")}
                    """, range) ?? 0;
                return Math.Clamp(minutes / (matches * 90.0), 0, 1);
            }
        }
        if (k.Status == SquadStatus.Backup && DateOnly.TryParse(k.Starts, out var since) && d.DayNumber - since.DayNumber > StuckAfter)
            return Stuck;
        return SquadStatus.Playing(k.Status);
    }

    /// <summary>
    /// The money he is priced at before the club that wants him moves it: what his own club's
    /// league pays, where he has one — a man earning in Georgia knows what Georgia pays — and for a
    /// free agent, what men of his level are paid where they play (<see cref="MarketScale"/>).
    /// </summary>
    internal double MarketOf(long playerId, int level) =>
        _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId }) is { } club
            ? PayScale(club).Scale
            : MarketScale(level);

    /// <summary>What he asks to join this club, or to stay at it (Contracts.Demand), from everything the save knows of him.</summary>
    internal long Asks(long playerId, long value, int level, int age, long currentWage, bool staying, int months, long paying,
                       DateOnly d, bool star = false) =>
        Contracts.Demand(value, currentWage, staying, age, months, star, PayScale(paying), MarketOf(playerId, level), PlayedShare(playerId, d));
}
