using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Rumours and sagas (docs/news-and-stories.md). A rumour is never made up: it is a bid that has
// been made, or a club that has let it be known it wants a man (career_suitor). Whether it comes
// true is the market's business, not the paper's. One of your men in the papers three times in
// three weeks is a saga: one inbox card, kept up to date in place, and a line on his profile,
// until he goes or the window shuts with him still yours.
public sealed partial class CareerGame
{
    public static class RumourSources
    {
        public const string Bid = "bid", Wants = "wants";
    }

    const int SagaRumours = 3, SagaDays = 21;

    /// <summary>Monday: the week's rumours, from bids and suitors, and the sagas they make.</summary>
    internal void RumoursWeek(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        var nearWindow = SeasonCalendar.Window(d) != null || SeasonCalendar.Window(d.AddDays(21)) != null;
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @mine", new { mine });
        // bids made this week: for your men, men in your country, and men the world knows
        var bids = _conn.Rows<(long Player, long? From, long To, long Level, long? Nation)>("""
            SELECT o.player_id, p.club_id, o.buyer_club_id, p.level, cl.nation_id FROM transfer_offer o
            JOIN player p ON p.id = o.player_id LEFT JOIN club cl ON cl.id = p.club_id
            WHERE o.date >= @since
            """, new { since = Iso(d.AddDays(-7)) });
        foreach (var b in bids.Where(b => b.From == mine || b.Nation == nation && b.Level >= 68 || b.Level >= 82))
            Rumour(d, b.Player, b.From, b.To, RumourSources.Bid, b.From == mine);
        // clubs known to want a man, while a window is open or near
        if (nearWindow)
        {
            var wants = _conn.Rows<(long Player, long? From, long To, long Level, long? Nation)>("""
                SELECT s.player_id, p.club_id, s.suitor_id, p.level, cl.nation_id FROM career_suitor s
                JOIN player p ON p.id = s.player_id LEFT JOIN club cl ON cl.id = p.club_id
                """);
            foreach (var w in wants.Where(w => w.From == mine || w.Nation == nation && w.Level >= 70 || w.Level >= 84).Take(12))
                Rumour(d, w.Player, w.From, w.To, RumourSources.Wants, w.From == mine);
        }
        Sagas(d, mine);
    }

    /// <summary>A rumour, written once: the same man and the same club are not news again inside a month.</summary>
    void Rumour(DateOnly d, long player, long? from, long to, string source, bool yours)
    {
        if (from == to) return;
        if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_rumour WHERE player_id = @player AND to_club_id = @to AND date > @since
                  AND (source = @source OR source = 'bid')
                """, new { player, to, source, since = Iso(d.AddDays(-30)) }) > 0) return;
        _conn.Execute("""
            INSERT INTO career_rumour (date, player_id, from_club_id, to_club_id, source, yours) VALUES (@day, @player, @from, @to, @source, @yours)
            """, new { day = Iso(d), player, from, to, source, yours = yours ? 1 : 0 });
    }

    /// <summary>The rumours an edition prints: yours first, then the biggest names.</summary>
    List<object> RumoursForPaper(DateOnly from, DateOnly to) =>
        _conn.Rows<(long Player, string Name, long? From, long To, string Source, long Yours, long Level)>("""
            SELECT r.player_id, p.name, r.from_club_id, r.to_club_id, r.source, r.yours, p.level FROM career_rumour r
            JOIN player p ON p.id = r.player_id WHERE r.date >= @from AND r.date <= @to
            ORDER BY r.yours DESC, r.source = 'bid' DESC, p.level DESC LIMIT @most
            """, new { from = Iso(from), to = Iso(to), most = Paper.Rumours })
            .Select(r => (object)new
            {
                source = r.Source, tag = r.Source == RumourSources.Bid ? "Bid made" : "Wants him", yours = r.Yours == 1,
                playerId = r.Player,
                headline = r.Source == RumourSources.Bid ? $"{ClubName(r.To)} bid for {r.Name}" : $"{ClubName(r.To)} want {r.Name}",
                text = r.From is { } f ? $"{r.Name}, {ClubName(f)}." : $"{r.Name} is a free agent.",
            }).ToList();

    // ---- sagas ----

    void Sagas(DateOnly d, long mine)
    {
        // a man of yours in the papers three times in three weeks
        var hot = _conn.Rows<(long Player, long Count, long Clubs)>("""
            SELECT r.player_id, count(*), count(DISTINCT r.to_club_id) FROM career_rumour r JOIN player p ON p.id = r.player_id
            WHERE r.from_club_id = @mine AND p.club_id = @mine AND r.date > @since GROUP BY r.player_id
            """, new { mine, since = Iso(d.AddDays(-SagaDays)) });
        foreach (var h in hot)
        {
            var saga = _conn.Rows<(string State, long? Message, string? Closed)>(
                "SELECT state, message_id, closed FROM career_saga WHERE player_id = @p", new { p = h.Player }).FirstOrDefault();
            if (saga.State == null || saga.Closed != null)
            {
                if (h.Count < SagaRumours) continue;
                _conn.Execute("""
                    INSERT INTO career_saga (player_id, club_id, opened, state) VALUES (@p, @mine, @day, @state)
                    ON CONFLICT(player_id) DO UPDATE SET club_id = @mine, opened = @day, state = @state, closed = NULL, ending = NULL, message_id = NULL
                    """, new { p = h.Player, mine, day = Iso(d), state = h.Clubs >= 2 ? "hot" : "open" });
                Send(d, "news", $"The {PlayerName(h.Player)} saga", $"{PlayerName(h.Player)} is in the papers every week.", "player", h.Player,
                    Importance.Normal, data: SagaCard(h.Player));
                var id = _conn.ExecuteScalar<long>("SELECT max(id) FROM message");
                _conn.Execute("UPDATE career_saga SET message_id = @id WHERE player_id = @p", new { id, p = h.Player });
                // a man in a saga with you is a man the papers ask you about (CareerGame.Press)
                continue;
            }
            _conn.Execute("UPDATE career_saga SET state = @state WHERE player_id = @p", new { p = h.Player, state = h.Clubs >= 2 ? "hot" : "open" });
            UpdateSagaCard(h.Player);
        }
        // the window has shut with him still yours: the saga is over
        if (SeasonCalendar.Window(d) == null)
            foreach (var p in _conn.Rows<(long Player, string Opened)>("SELECT player_id, opened FROM career_saga WHERE closed IS NULL"))
                if (SeasonCalendar.Window(DateOnly.Parse(p.Opened)) is not null || DateOnly.Parse(p.Opened).AddDays(45) < d)
                {
                    CloseSaga(p.Player, d, PlayerAt(p.Player) == mine ? "The window shut, and he is still yours." : "He has gone.");
                    if (PlayerAt(p.Player) == mine)
                        NewsItem(d, "saga", "club", 55, $"{PlayerName(p.Player)} stays", "The window has shut on the saga.", mine, player: p.Player, yours: true);
                }
    }

    /// <summary>A man of yours has moved: his saga ends with where he went.</summary>
    internal void SagaMoved(long player, long? from, long to, DateOnly d)
    {
        if (from == null) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_saga WHERE player_id = @player AND closed IS NULL AND club_id = @from",
                new { player, from }) == 0) return;
        CloseSaga(player, d, $"Sold to {ClubName(to)}.");
    }

    void CloseSaga(long player, DateOnly d, string ending)
    {
        _conn.Execute("UPDATE career_saga SET state = 'over', closed = @day, ending = @ending WHERE player_id = @player",
            new { player, day = Iso(d), ending });
        UpdateSagaCard(player);
    }

    void UpdateSagaCard(long player)
    {
        var id = _conn.ExecuteScalar<long?>("SELECT message_id FROM career_saga WHERE player_id = @player", new { player });
        if (id is not { } m) return;
        _conn.Execute("UPDATE message SET data = @data, read = 0 WHERE id = @m",
            new { m, data = JsonSerializer.Serialize(SagaCard(player), CardJson) });
    }

    /// <summary>The saga card: every step with its date and source, where it stands, and the assistant's read.</summary>
    object SagaCard(long player)
    {
        var steps = SagaSteps(player);
        var s = _conn.Rows<(string State, string? Ending, long Club)>("SELECT state, ending, club_id FROM career_saga WHERE player_id = @player",
            new { player }).FirstOrDefault();
        var bid = _conn.Rows<(long Id, long Buyer, long Fee)>(
            "SELECT id, buyer_club_id, fee FROM transfer_offer WHERE player_id = @player AND status = 'pending' ORDER BY fee DESC LIMIT 1",
            new { player }).FirstOrDefault();
        var clubs = steps.Select(x => x.Club).Distinct().Count();
        return new
        {
            card = "saga", playerId = player, player = CardPlayerOf(player, Current?.Date ?? DateOnly.MinValue),
            state = s.State ?? "open", stateText = s.State == "over" ? "Over" : clubs >= 2 ? $"Hot · {Number(clubs)} clubs" : "Open",
            ending = s.Ending,
            steps = steps.Select(x => new { date = x.Date, source = x.Source, text = x.Text }).ToList(),
            bidId = bid.Id == 0 ? (long?)null : bid.Id,
            read = s.State == "over" ? null
                : bid.Id != 0 ? $"{ClubName(bid.Buyer)} have put €{Money(bid.Fee)} on the table. Answer it, or the papers will answer for you."
                : "Nothing has been bid yet. Until something is, it is talk.",
        };
    }

    static string Number(int n) => n switch { 2 => "two", 3 => "three", 4 => "four", _ => n.ToString(CultureInfo.InvariantCulture) };

    List<(string Date, string Source, string Text, long Club)> SagaSteps(long player) =>
        _conn.Rows<(string Date, string Source, long To)>(
                "SELECT date, source, to_club_id FROM career_rumour WHERE player_id = @player ORDER BY date, id", new { player })
            .Select(r => (r.Date, r.Source == RumourSources.Bid ? "Bid made" : "Wants him",
                r.Source == RumourSources.Bid ? $"{ClubName(r.To)} bid for him." : $"{ClubName(r.To)} let it be known they want him.", r.To))
            .ToList();

    /// <summary>"In the papers", for a player's profile: his saga if there is one, else the rumours of the last two months.</summary>
    public PapersView? InThePapers(long player)
    {
        var c = Current;
        if (c == null) return null;
        var saga = _conn.Rows<(string State, string? Ending, string Opened)>("SELECT state, ending, opened FROM career_saga WHERE player_id = @player",
            new { player }).FirstOrDefault();
        var since = saga.Opened ?? Iso(c.Date.AddDays(-60));
        var steps = SagaSteps(player).Where(s => string.CompareOrdinal(s.Date, since) >= 0).ToList();
        if (steps.Count == 0) return null;
        return new PapersView(saga.State, saga.Ending, steps.Select(s => new PapersStep(s.Date, s.Source, s.Text)).ToList());
    }

    public sealed record PapersStep(string Date, string Source, string Text);

    /// <param name="Saga">open, hot or over; null when it is only rumours.</param>
    public sealed record PapersView(string? Saga, string? Ending, List<PapersStep> Steps);
}
