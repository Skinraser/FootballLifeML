using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a player himself wants (docs/contracts.md, part 5; the rule is Sim/Wishes.cs). A man at a club
// that does not play him, or that he has outgrown, asks to leave, and the club lets him or refuses as
// its situation decides — a man refused will not sign again there (CareerGame.Renewals). And a man
// whose club has agreed a fee goes only if he wants to: not down to a club far below him, not for less
// money than he earns, and, if he is loyal, not away from a club that still wants him. The same goes
// for a man you are signing.
public sealed partial class CareerGame
{
    /// <summary>
    /// Whether a man goes to a club that has agreed a fee for him, and if not why not. His club still
    /// wants him unless it has put him up for sale or let him go when he asked.
    /// </summary>
    /// <param name="buyer">The club he would go to, which may be home to him (<see cref="Homecoming"/>).</param>
    internal (bool Goes, string Why) Goes(long player, int level, int age, double buyerStrength, long offered, long? from, long buyer)
    {
        var c = Require();
        var paid = from is null ? 0 : ContractOf(player)?.Wage ?? 0;
        var wantedHome = from is { } club && !LetGo(player, club);
        var homecoming = age >= Wishes.VeteranAge ? Homecoming(player, buyer) : Wishes.Elsewhere;
        return Wishes.AcceptsMove(Personality.Of(c.Seed, player), level, buyerStrength, age, offered, paid, wantedHome,
            homecoming, GroundGap(buyer, from), Away(player, from, buyer));
    }

    /// <summary>
    /// Where a move takes a man (Wishes.AwayPull): within the country he plays in, or a free agent's
    /// own; abroad; or to another confederation. Going to the country he is from is going home.
    /// </summary>
    int Away(long player, long? from, long buyer)
    {
        var (to, at, his) = _conn.QueryFirstOrDefault<(long? To, long? At, long? His)>("""
            SELECT (SELECT co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @buyer),
                   (SELECT co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @from),
                   (SELECT nation_id FROM player WHERE id = @player)
            """, new { player, from, buyer });
        var here = at ?? his;
        if (to == null || here == null || to == here || to == his) return Wishes.SameCountry;
        if (_confederationOf.Count == 0) ReadConfederations();
        return _confederationOf.GetValueOrDefault(to.Value) == _confederationOf.GetValueOrDefault(here.Value) ? Wishes.Abroad : Wishes.FarAbroad;
    }

    /// <summary>
    /// What a club is to a man: the club he started at — the first he is known to have left, or the
    /// academy he came out of — a club of the country he plays for, or neither.
    /// </summary>
    internal int Homecoming(long player, long club)
    {
        if (FirstClubs(Require().Date).TryGetValue(player, out var first) && first == club) return Wishes.HisClub;
        return _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM player p, club c JOIN competition co ON co.id = c.competition_id
            WHERE p.id = @player AND c.id = @club AND co.nation_id = p.nation_id
            """, new { player, club }) > 0 ? Wishes.HisCountry : Wishes.Elsewhere;
    }

    /// <summary>Whether a club has made it known it will let a man go: listed by it, by you, or granted his request.</summary>
    bool LetGo(long player, long club) =>
        _conn.ExecuteScalar<long>("""
            SELECT (SELECT count(*) FROM career_world_listed WHERE player_id = @player AND club_id = @club)
                 + (SELECT count(*) FROM career_listed WHERE player_id = @player)
                 + (SELECT count(*) FROM career_world_request WHERE player_id = @player AND club_id = @club AND granted = 1)
            """, new { player, club }) > 0;

    /// <summary>
    /// What a buying club offers a man a week: what he asks to move, if its wage room allows it, and
    /// otherwise what room it has — never under what it would pay a man of his kind, or under what a
    /// free agent long without a club has come down to asking. Whether that is enough for him is his
    /// to say (<see cref="Goes"/>).
    /// </summary>
    /// <param name="months">How long a free agent has been without a club (<see cref="MonthsFree"/>); 0 for a man with one.</param>
    /// <param name="club">The buying club, whose league's money is a little of what he asks (<see cref="PayScale"/>).</param>
    long WageOffered(long playerId, int level, long value, string status, long paid, long room, int age, int months, long club, DateOnly d)
    {
        var scale = PayScale(club);
        var asks = Asks(playerId, value, level, age, paid, staying: false, months, club, d);
        return asks <= room ? asks : Math.Max(Math.Max(Economy.Round(Contracts.Wage(value, status, scale) * Contracts.Unsigned(months)), scale.Floor(value)), room);
    }

    /// <summary>
    /// The first club each man is known to have left, read in one pass over the moves and kept for
    /// the day: asked for every veteran a club looks at, it was a scan of every move ever made for
    /// each of them, and that grows by fifty thousand moves a season.
    /// </summary>
    Dictionary<long, long> FirstClubs(DateOnly d)
    {
        if (_firstClubsOn == d && _firstClubs != null) return _firstClubs;
        var first = new Dictionary<long, long>();
        foreach (var (player, club) in _conn.Rows<(long Player, long Club)>(
                     "SELECT player_id, from_club_id FROM transfer WHERE from_club_id IS NOT NULL ORDER BY date, id"))
            first.TryAdd(player, club);
        _firstClubsOn = d;
        return _firstClubs = first;
    }

    Dictionary<long, long>? _firstClubs;
    DateOnly _firstClubsOn;

    /// <summary>
    /// Whole months a man has been without a club: since he last left one, or, if he has had none
    /// since the career began, since it began.
    /// </summary>
    int MonthsFree(long player, DateOnly d)
    {
        var since = _conn.ExecuteScalar<string?>(
            "SELECT max(date) FROM transfer WHERE player_id = @player AND to_club_id IS NULL", new { player }) ?? Require().StartedAt;
        return DateOnly.TryParse(since, out var s) ? Math.Max(0, (d.Year - s.Year) * 12 + d.Month - s.Month - (d.Day < s.Day ? 1 : 0)) : 0;
    }

    /// <summary>The level of a club's eleven as the season has it kept (CareerGame.Matches).</summary>
    double ClubStrength(long club) =>
        _conn.ExecuteScalar<double?>("SELECT strength FROM career_strength WHERE club_id = @club", new { club }) ?? DefaultStrength;
}
