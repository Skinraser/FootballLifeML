using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

/// <summary>
/// One move of a man's: a transfer (<c>Kind</c> "transfer", or "free" when nobody was paid), a
/// release ("released", nobody to go to), or a loan ("loan", with the day it ended and how). A loan
/// still running has no <c>Outcome</c>.
/// </summary>
public sealed record PlayerMoveView(string Date, long? FromId, string? From, long? ToId, string? To, long Fee, string Kind,
                                    string? Until = null, string? Outcome = null);

/// <summary>A club's season in the market: what it paid and took in, and how many men came and went.</summary>
public sealed record ClubSeasonMarket(int Season, long Spent, long Received, int In, int Out);

/// <summary>A club's market since the career began: every season's totals, and its record buy and sale.</summary>
public sealed record ClubMarketHistory(long ClubId, string Club, long Spent, long Received, int In, int Out,
                                       PlayerMoveView? RecordBuy, string? RecordBuyName, PlayerMoveView? RecordSale, string? RecordSaleName,
                                       IReadOnlyList<ClubSeasonMarket> Seasons);

// The market's history (docs/world-market-plan.md, item 8): a man's moves and a club's all-time
// business, read from what the career already keeps — every transfer, and every loan, running or
// ended (loan_past, item 7). No screen showed more than one window before, and a player's profile
// none of his moves.
public sealed partial class CareerGame
{
    /// <summary>Every move a man has made in the career, oldest first: transfers, releases and loans.</summary>
    public List<PlayerMoveView> PlayerMoves(long playerId)
    {
        Require();
        var rows = _conn.Rows<(string Date, long? From, string? FromName, long? To, string? ToName, long Fee, string Kind, string? Until, string? Outcome)>("""
            SELECT t.date, t.from_club_id, f.name, t.to_club_id, o.name, t.fee,
                   CASE WHEN t.to_club_id IS NULL THEN 'released' WHEN t.fee > 0 THEN 'transfer' ELSE 'free' END, NULL, NULL
            FROM transfer t LEFT JOIN club f ON f.id = t.from_club_id LEFT JOIN club o ON o.id = t.to_club_id
            WHERE t.player_id = @playerId
            UNION ALL
            SELECT l.started, l.owner_club_id, f.name, l.club_id, o.name, 0, 'loan', l.until, NULL
            FROM loan l JOIN club f ON f.id = l.owner_club_id JOIN club o ON o.id = l.club_id WHERE l.player_id = @playerId
            UNION ALL
            SELECT l.started, l.owner_club_id, f.name, l.club_id, o.name, 0, 'loan', l.ended, l.outcome
            FROM loan_past l JOIN club f ON f.id = l.owner_club_id JOIN club o ON o.id = l.club_id WHERE l.player_id = @playerId
            ORDER BY 1
            """, new { playerId });
        // a loan that ended in a sale is the transfer that follows it, and is shown once as each
        return rows.Select(r => new PlayerMoveView(r.Date, r.From, r.FromName, r.To, r.ToName, r.Fee, r.Kind, r.Until, r.Outcome)).ToList();
    }

    /// <summary>A club's market since the career began: by season, with its record buy and sale.</summary>
    public ClubMarketHistory ClubMarket(long clubId)
    {
        Require();
        var name = _conn.ExecuteScalar<string?>("SELECT name FROM club WHERE id = @clubId", new { clubId })
                   ?? throw new KeyNotFoundException($"no club {clubId}");
        // a season of the market runs from the summer window to the end of the winter one: June to May
        var moves = _conn.Rows<(string Date, long Player, long? From, long? To, long Fee)>("""
            SELECT date, player_id, from_club_id, to_club_id, fee FROM transfer WHERE to_club_id = @clubId OR from_club_id = @clubId
            UNION ALL SELECT started, player_id, owner_club_id, club_id, 0 FROM loan WHERE club_id = @clubId OR owner_club_id = @clubId
            UNION ALL SELECT started, player_id, owner_club_id, club_id, 0 FROM loan_past WHERE club_id = @clubId OR owner_club_id = @clubId
            """, new { clubId });
        static int SeasonOf(string date) => int.Parse(date[..4]) - (int.Parse(date.Substring(5, 2)) >= 6 ? 0 : 1);
        var seasons = moves.GroupBy(m => SeasonOf(m.Date)).OrderBy(g => g.Key)
            .Select(g => new ClubSeasonMarket(g.Key,
                g.Where(m => m.To == clubId).Sum(m => m.Fee), g.Where(m => m.From == clubId).Sum(m => m.Fee),
                g.Count(m => m.To == clubId), g.Count(m => m.From == clubId)))
            .ToList();
        PlayerMoveView? Record(bool buying, out string? who)
        {
            var best = moves.Where(m => (buying ? m.To : m.From) == clubId && m.Fee > 0).OrderByDescending(m => m.Fee).FirstOrDefault();
            who = best.Date == null ? null : PlayerName(best.Player);
            return best.Date == null ? null
                : new PlayerMoveView(best.Date, best.From, best.From is { } f ? ClubName(f) : null, best.To,
                    best.To is { } t ? ClubName(t) : null, best.Fee, "transfer");
        }
        var buy = Record(true, out var buyName);
        var sale = Record(false, out var saleName);
        return new ClubMarketHistory(clubId, name, seasons.Sum(s => s.Spent), seasons.Sum(s => s.Received),
            seasons.Sum(s => s.In), seasons.Sum(s => s.Out), buy, buyName, sale, saleName, seasons);
    }
}
