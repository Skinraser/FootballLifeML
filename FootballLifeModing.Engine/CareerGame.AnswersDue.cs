using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// A bid or a loan request for one of your players waits a week for an answer and then lapses.
// The career stopped on the day it came in, and once its card was closed nothing brought it back:
// a run of days went straight past the last day to answer, and a €1.9M bid for a player you
// would have sold was gone. On the last day the question is put to you again, as a warning, so
// the calendar stops there with the card that answers it.
public sealed partial class CareerGame
{
    /// <summary>Puts every bid and loan request for your players whose last day to answer is today in front of you again.</summary>
    internal void RemindAnswersDue(DateOnly d)
    {
        if (Current is not { } c || MyClub(c) is not { } mine) return;
        var day = Iso(d);
        var bids = _conn.Rows<(long Id, string Date, long Player, long Buyer, long Fee)>("""
            SELECT o.id, o.date, o.player_id, o.buyer_club_id, o.fee FROM transfer_offer o JOIN player p ON p.id = o.player_id
            WHERE o.status = 'pending' AND o.expires = @day AND o.date < @day AND p.club_id = @mine
            """, new { day, mine });
        foreach (var b in bids)
            Send(d, "offer", $"Last day to answer {ClubName(b.Buyer)}'s bid for {PlayerName(b.Player)}",
                $"{ClubName(b.Buyer)} offered €{Money(b.Fee)} for {PlayerName(b.Player)} on {Day(b.Date)}, and the bid lapses tonight. "
                + "Accept, turn it down or ask for more on Transfers → Offers today.",
                "player", b.Player, Importance.Alert, data: CardOfOffer("offerId", b.Id));

        var loans = _conn.Rows<(long Id, string Date, long Player, long Club)>("""
            SELECT r.id, r.date, r.player_id, r.club_id FROM career_loan_request r JOIN player p ON p.id = r.player_id
            WHERE r.status = 'open' AND r.expires = @day AND r.date < @day AND p.club_id = @mine
            """, new { day, mine });
        foreach (var r in loans)
            Send(d, "offer", $"Last day to answer {ClubName(r.Club)} about {PlayerName(r.Player)}",
                $"{ClubName(r.Club)} asked on {Day(r.Date)} to take {PlayerName(r.Player)} on loan, and they look elsewhere after today. "
                + "Answer on Transfers → Loans.",
                "player", r.Player, Importance.Alert, data: CardOfOffer("requestId", r.Id));
    }

    /// <summary>The card the bid or the request first came with, so the reminder can be answered on the spot.</summary>
    JsonElement? CardOfOffer(string key, long id) =>
        _conn.ExecuteScalar<string?>($"""
            SELECT data FROM message WHERE kind = 'offer' AND json_extract(data, '$.{key}') = @id ORDER BY id LIMIT 1
            """, new { id }) is { } json
            ? JsonDocument.Parse(json).RootElement.Clone()
            : null;

    static string Day(string iso) =>
        DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture).ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture);
}
