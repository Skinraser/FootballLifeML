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
    internal (bool Goes, string Why) Goes(long player, int level, int age, double buyerStrength, long offered, long? from)
    {
        var c = Require();
        var paid = from is null ? 0 : ContractOf(player)?.Wage ?? 0;
        var wantedHome = from is { } club && !LetGo(player, club);
        return Wishes.AcceptsMove(Personality.Of(c.Seed, player), level, buyerStrength, age, offered, paid, wantedHome);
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
    /// otherwise what room it has — never under what it would pay a man of his kind. Whether that is
    /// enough for him is his to say (<see cref="Goes"/>).
    /// </summary>
    static long WageOffered(long value, string status, long paid, long room)
    {
        var asks = Contracts.Demand(value, status, paid, staying: false);
        return asks <= room ? asks : Math.Max(Contracts.Wage(value, status), room);
    }

    /// <summary>The level of a club's eleven as the season has it kept (CareerGame.Matches).</summary>
    double ClubStrength(long club) =>
        _conn.ExecuteScalar<double?>("SELECT strength FROM career_strength WHERE club_id = @club", new { club }) ?? DefaultStrength;
}
