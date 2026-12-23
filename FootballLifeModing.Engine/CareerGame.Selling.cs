using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Putting a player up for sale (docs/selling.md).
//
// Until this there was no way to say you did not want somebody. You could RELEASE him — give him
// away and pay off his contract — or you could wait for a club to happen to bid, which it did
// about once a month for one player in your whole squad. A manager with four strikers and no
// right back had no move to make.
//
// So: a transfer list. You name a price, and clubs that want a player of his kind come to you
// rather than the other way round. Price him at what a club would have asked for him and he goes
// quickly; price him high and you wait, or nobody comes at all. The bid itself arrives through
// the same door as any other (transfer_offer), so accepting, rejecting and haggling are what they
// always were.
public sealed partial class CareerGame
{
    /// <summary>The chance, each Monday of a window, that somebody comes in for a listed player.</summary>

    /// <summary>The most a club will stretch to for a player who is openly for sale.</summary>
    const double ListedCeiling = 1.3;

    /// <summary>Over this much of what he is worth and nobody comes at all.</summary>
    const double Fanciful = 2.2;

    /// <param name="Asking">What you want for him.</param>
    /// <param name="Interest">Whether a club has a bid on the table for him right now.</param>
    public sealed record ListedView(long PlayerId, string Name, string Position, int Age, int Level, long Value,
                                    long Wage, long Asking, long Suggested, string Listed, bool Interest);

    /// <param name="Suggested">What a club would ask for a player of his kind: the price that sells.</param>
    public sealed record SellingView(IReadOnlyList<ListedView> Listed);

    /// <summary>The players you have put up for sale.</summary>
    public SellingView Selling()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return new SellingView([]);
        var bids = _conn.Rows<long>("SELECT player_id FROM transfer_offer WHERE status = 'pending'").ToHashSet();
        var rows = _conn.Rows<(long Player, long Asking, string Listed)>(
            "SELECT player_id, asking, listed FROM career_listed");
        if (rows.Count == 0) return new SellingView([]);
        var squad = SquadList(club).ToDictionary(p => p.Id);
        return new SellingView(rows
            .Where(r => squad.ContainsKey(r.Player))
            .Select(r =>
            {
                var p = squad[r.Player];
                return new ListedView(p.Id, p.Name, p.Position, p.Age, p.Level, p.Value, p.Wage, r.Asking,
                    SuggestedAsking(club, p.Id, p.Level, p.Age, c.Date), r.Listed, bids.Contains(p.Id));
            })
            .OrderByDescending(x => x.Value)
            .ToList());
    }

    /// <summary>
    /// What a club would ask for a player of his kind, which is the price that actually sells:
    /// half as much again for one of your three best, a tenth over his value for anybody else.
    /// It is the same rule every other club in the world answers a bid with
    /// (<see cref="TransferRules.Answer"/>), so the number is not one you have to guess at.
    /// </summary>
    internal long SuggestedAsking(long club, long playerId, int level, int age, DateOnly at) =>
        TransferRules.Answer(0, FeeValue(Economy.Value(level, age), ContractOf(playerId)?.Ends, at), KeyPlayer(club, playerId, at)).Asking;

    /// <param name="Suggested">What a club would ask for him: the price that sells.</param>
    /// <param name="Worth">What he is worth as a fee, with his contract counted.</param>
    /// <param name="Ceiling">Over this and nobody comes at all.</param>
    /// <param name="Asking">What you are asking now, when he is already up for sale.</param>
    public sealed record SaleQuote(long PlayerId, long Suggested, long Worth, long Ceiling, long? Asking);

    /// <summary>What the sale screen starts from: the price that sells, his worth, and the price nobody pays.</summary>
    public SaleQuote QuoteSale(long playerId)
    {
        var c = Require();
        var club = AtWork(c);
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        var worth = FeeValue(Economy.Value(p.Level, p.Age), p.Contract?.Ends, c.Date);
        var asking = _conn.Rows<long>("SELECT asking FROM career_listed WHERE player_id = @playerId", new { playerId }).Cast<long?>().FirstOrDefault();
        return new SaleQuote(playerId, SuggestedAsking(club, playerId, p.Level, p.Age, c.Date), worth, (long)(worth * Fanciful), asking);
    }

    /// <summary>Puts a player up for sale at a price. Naming no price takes the one a club would ask.</summary>
    public string ListForTransfer(long playerId, long? asking = null)
    {
        var c = Require();
        var club = AtWork(c);
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        if (Retiring(playerId)) throw new InvalidOperationException($"{p.Name} has said this season is his last; nobody will buy him");
        if (LoanOf(playerId) is { } loan)
            throw new InvalidOperationException(loan.OwnerClubId == club
                ? $"{p.Name} is out on loan at {ClubName(loan.ClubId)}; recall him before you sell him"
                : $"{p.Name} is only on loan from {ClubName(loan.OwnerClubId)}; he isn't yours to sell");
        var want = asking is > 0 ? asking.Value : SuggestedAsking(club, playerId, p.Level, p.Age, c.Date);
        _conn.Execute("""
            INSERT INTO career_listed (player_id, asking, listed) VALUES (@playerId, @want, @day)
            ON CONFLICT(player_id) DO UPDATE SET asking = excluded.asking
            """, new { playerId, want, day = Iso(c.Date) });
        var worth = FeeValue(Economy.Value(p.Level, p.Age), p.Contract?.Ends, c.Date);
        return want > worth * Fanciful
            ? $"{p.Name} is listed at €{Money(want)}. Nobody will come near that for a player worth €{Money(worth)}."
            : $"{p.Name} is listed at €{Money(want)}. Clubs that want a player of his kind will come to you.";
    }

    /// <summary>Takes him back off the list.</summary>
    public string Unlist(long playerId)
    {
        var c = Require();
        AtWork(c);
        var p = Player(playerId);
        _conn.Execute("DELETE FROM career_listed WHERE player_id = @playerId", new { playerId });
        return $"{p.Name} is off the transfer list.";
    }

    /// <summary>A player who has left, or been sold, is nobody's to sell any more.</summary>
    internal void Unlisted(long playerId, Microsoft.Data.Sqlite.SqliteTransaction? tx = null)
    {
        _conn.Execute("DELETE FROM career_listed WHERE player_id = @playerId", new { playerId }, tx);
        // and off any other club's list (CareerGame.Listing)
        _conn.Execute("DELETE FROM career_world_listed WHERE player_id = @playerId", new { playerId }, tx);
    }

    // ---- who comes for them ----

    /// <summary>
    /// A Monday in a window: for each player you have listed, a club that has a place for him comes
    /// in, if there is one — a listed player is one the world knows is available, which is the whole
    /// point of listing him. It used to be a roll, under one Monday in two, for one of them.
    ///
    /// What they offer is YOUR price, where your price is one a club would pay. Ask more than a
    /// club would stretch to and you get a lowball you can refuse; ask far more and nobody comes.
    /// </summary>
    void BidsForListed(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return;
        var pending = _conn.Rows<long>("SELECT player_id FROM transfer_offer WHERE status = 'pending'").ToHashSet();
        var lent = _conn.Rows<long>("SELECT player_id FROM loan").ToHashSet();
        var agreed = _conn.Rows<long>("SELECT player_id FROM transfer_agreed WHERE kind <> 'free'").ToHashSet();
        var listed = _conn.Rows<(long Player, long Asking)>("SELECT player_id, asking FROM career_listed")
            .Where(x => !pending.Contains(x.Player) && !lent.Contains(x.Player) && !agreed.Contains(x.Player))
            .ToDictionary(x => x.Player, x => x.Asking);
        if (listed.Count == 0) return;
        // a club you turned down this window does not come back for the same man
        var turned = _conn.Rows<(long Player, long Buyer)>(
            "SELECT player_id, buyer_club_id FROM transfer_offer WHERE date >= @since AND status IN ('rejected', 'expired', 'withdrawn')",
            new { since = SettlingSince(d) }).ToHashSet();
        foreach (var want in Squad(mine, d).Where(p => listed.ContainsKey(p.Id)))
        {
            var rng = Seeded.Rng(c.Seed, 26, want.Id * 100_000 + d.DayNumber);
            var asking = listed[want.Id];
            var value = FeeValue(Economy.Value(want.Level, want.Age), ContractOf(want.Id)?.Ends, d);
            // what the club that comes will put on the table: your price when it is a price anybody
            // would pay, and otherwise a try-on you are free to refuse
            long bid;
            if (asking <= value * ListedCeiling) bid = asking;
            // a try-on: nine tenths of what he is worth
            else if (asking <= value * Fanciful) bid = Economy.Round(value * 0.9);
            else continue;

            if (Buyer(mine, want, bid, d, turned) is not { } buyer) continue;
            _conn.Execute("""
                INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires)
                VALUES (@date, @player, @buyer, @bid, 'pending', @expires)
                """, new { date = Iso(d), player = want.Id, buyer, bid, expires = Iso(OfferExpires(d)) });
            var offerId = _conn.ExecuteScalar<long>("SELECT last_insert_rowid()");
            var parts = BidInParts(offerId, buyer, bid);
            Send(d, "offer", $"{ClubName(buyer)} bid for {want.Name}",
                $"{ClubName(buyer)}{Whereabouts(buyer)} have come in for {want.Name}, who is on the transfer list at "
                + $"€{Money(asking)}. They offer €{Money(bid)}{InParts(bid, parts, d)}"
                + (bid < asking ? ", which is under what you are asking. " : ". ")
                + AnswerBy(d),
                "player", want.Id, Importance.Alert,
                data: new { card = "bid", offerId, buyer = CardClubOf(buyer), player = CardPlayerOf(want.Id, d), fee = bid, value,
                            asking = (long?)asking, by = Iso(OfferExpires(d)) });
        }
    }

    /// <summary>
    /// A club anywhere in the world that wants this player and can find the money: one whose eleven
    /// puts him in its band and that has a place for him (<see cref="ListedPlace"/>). The biggest of
    /// them is the one that comes, as it is for a bid out of the blue.
    /// </summary>
    long? Buyer(long mine, SquadPlayer p, long fee, DateOnly d, HashSet<(long Player, long Buyer)> turned)
    {
        var able = _conn.Rows<(long Club, double Strength)>("""
            SELECT s.club_id, s.strength FROM career_strength s JOIN career_club k ON k.club_id = s.club_id
            JOIN club c ON c.id = s.club_id
            WHERE @level >= s.strength - 3 AND @level <= s.strength + 5 AND s.club_id <> @mine
              AND k.transfer_budget >= @fee AND c.kind = 0 AND c.parent_club_id IS NULL AND c.competition_id IS NOT NULL
            ORDER BY s.strength DESC LIMIT @suitors
            """, new { level = p.Level, mine, fee, suitors = Suitors * 3 });
        foreach (var (club, _) in able)
        {
            if (turned.Contains((p.Id, club))) continue;
            var squad = Squad(club, d).Select(x => (x.Position, x.Level)).ToList();
            if (ListedPlace(squad, Formations.ByName(ShapeOf(club)), p.Position, p.Level) && WouldRather(p.Id, p.Level, p.Age, club, d)) return club;
        }
        return null;
    }
}
