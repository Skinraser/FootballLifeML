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

    /// <summary>How many of his club's latest matches he could have played in are read: about three months of a season.</summary>
    const int PlayedRecent = 15;

    /// <summary>How long on a reserve's deal before he counts as stuck there.</summary>
    const int StuckAfter = 365;

    /// <summary>What a man stuck in the reserves for over a year counts as having played.</summary>
    const double Stuck = 0.3;

    /// <summary>
    /// How much a man has been playing, 0–1: his share of the minutes of his club's last
    /// <see cref="PlayedRecent"/> matches he could have played in, where the club's matches are
    /// written down in full (FullyRecorded); anywhere else the place his contract gives him — and a
    /// reserve who has been one for over a year as hardly playing. A free agent counts as playing:
    /// what he is short of is a club, and that is Unsigned.
    /// <para>
    /// Only matches since he joined the club count, and none he missed hurt or banned
    /// (career_absence): it used to be every match of the club's last year, so a man signed in
    /// January, or back from three months out, read as a squad player who never got a game. And it
    /// is his recent run, not the year: a man left out in the autumn who has played every week since
    /// is a man who plays.
    /// </para>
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
        // a man over the age limit in a reserve side has been dropped: his football is the first
        // team's, and what he plays down there is not it (docs/b-team-plan.md, part 6). A young man's
        // B team minutes are his football, and count as they are.
        if (IsLowerSide(club) && _conn.ExecuteScalar<string?>("SELECT birth_date FROM player WHERE id = @playerId", new { playerId }) is { } born
            && !UnderAgeLimit(born, d))
            club = FamilyRoot(club);
        if (FullyRecorded(club))
        {
            // from the day he came, if that was within the year: a transfer, or the start of a loan
            var joined = _conn.ExecuteScalar<string?>("""
                SELECT max(day) FROM (SELECT date AS day FROM transfer WHERE player_id = @playerId AND to_club_id = @club AND date <= @to
                                      UNION ALL SELECT started FROM loan WHERE player_id = @playerId AND club_id = @club)
                """, new { playerId, club, to = Iso(d) });
            var from = Iso(d.AddDays(-PlayedOver));
            if (joined != null && string.CompareOrdinal(joined, from) > 0) from = joined;
            var (matches, minutes) = _conn.QuerySingle<(long, long)>($"""
                WITH recent AS (
                    SELECT f.id FROM fixture f
                    WHERE f.home_goals IS NOT NULL AND f.date > @from AND f.date <= @to
                      AND (f.home_club_id = @club OR f.away_club_id = @club) AND {NotFriendly("f")}
                      AND f.id NOT IN (SELECT fixture_id FROM career_absence WHERE player_id = @playerId)
                    ORDER BY f.date DESC LIMIT @recent)
                SELECT (SELECT count(*) FROM recent),
                       (SELECT coalesce(sum(m.minute_off - m.minute_on), 0) FROM player_match m
                        WHERE m.player_id = @playerId AND m.club_id = @club AND m.fixture_id IN (SELECT id FROM recent))
                """, new { from, to = Iso(d), club, playerId, recent = PlayedRecent });
            if (matches >= PlayedLeast) return Math.Clamp(minutes / (matches * 90.0), 0, 1);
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
