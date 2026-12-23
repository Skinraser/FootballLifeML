using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Asking to leave, and what you say to keep him (docs/dressing-room.md).
//
// A player who has had enough of watching asks for a move. You can let him go, which settles him
// and puts him on the market, or turn him down — and turning him down is only bearable if you
// give him something to hold you to. A promise has a day by which it has to be true, and the
// career checks it on that day whatever you have done since. Breaking one costs far more than
// refusing him ever did, which is the whole point of being able to make one.
public sealed partial class CareerGame
{
    public static class RequestStatus
    {
        public const string Open = "open";
        public const string Granted = "granted";
        public const string Refused = "refused";
    }

    public static class PromiseKinds
    {
        /// <summary>That he will play as much as a man of his standing expects to.</summary>
        public const string PlayingTime = "playing_time";

        /// <summary>That he will be let go in the next window.</summary>
        public const string Sell = "sell";

        /// <summary>That he will be offered a new contract (docs/conversations.md).</summary>
        public const string Contract = "contract";

        /// <summary>The place in the side he signed for, above the one his level gives him (CareerGame.ContractExtras).</summary>
        public const string Role = "role";
    }

    public static class PromiseStatus
    {
        public const string Open = "open";
        public const string Kept = "kept";
        public const string Broken = "broken";
    }

    /// <summary>What a promise is worth when it comes true, and what breaking it costs.</summary>
    const double PromiseKept = 14, PromiseBroken = -32, RequestRefused = -9, RequestGranted = 12;

    /// <summary>How long you have to make a promise good: a promise with no end is not one.</summary>
    const int PromiseDays = 90;

    internal sealed record RequestRow(long PlayerId, string Asked, string Status, string? Answered);

    internal sealed record PromiseRow(long Id, long PlayerId, string Kind, string Made, string Due, string Status, string? Detail);

    // ---- asking ----

    /// <summary>
    /// The players who have asked to leave and are waiting on an answer. A request stays open
    /// until you give him one, however long the career runs on.
    /// </summary>
    internal List<RequestRow> OpenRequests() => _conn.Rows<RequestRow>(
        "SELECT player_id AS PlayerId, asked AS Asked, status AS Status, answered AS Answered FROM career_request WHERE status = @open",
        new { open = RequestStatus.Open }).ToList();

    /// <summary>
    /// A player unhappy enough to say so asks for a move — but only once, and only if he is not
    /// already asking. A loyal man asks later than a mercenary one, which is what loyalty is for.
    /// </summary>
    /// <param name="playing">The men getting the minutes their standing expects now: still sore, but
    /// mending, and nobody asks to leave a side he has just got back into.</param>
    void AskForMoves(Row c, DateOnly d, long club, IReadOnlyDictionary<long, double> moods, IReadOnlySet<long> playing)
    {
        var asking = _conn.Rows<long>("SELECT player_id FROM career_request").ToHashSet();
        var squad = Squad(club, d);
        foreach (var p in squad)
        {
            if (asking.Contains(p.Id) || playing.Contains(p.Id)) continue;
            var morale = moods.GetValueOrDefault(p.Id, Morale.Settled);
            var who = PersonOf(p.Id);
            // the more loyal he is the further he has to fall before he says it out loud
            if (morale >= Morale.Unrest - 10 * who.LoyaltyShare) continue;
            var rng = Seeded.Rng(c.Seed, 78, p.Id * 1000 + d.DayNumber);
            if (rng.NextDouble() >= 0.35 + 0.4 * who.AmbitionShare) continue;
            _conn.Execute("""
                INSERT INTO career_request (player_id, asked, status) VALUES (@id, @asked, @open)
                ON CONFLICT(player_id) DO NOTHING
                """, new { id = p.Id, asked = Iso(d), open = RequestStatus.Open });
            Send(d, "dressing-room", $"{p.Name} has asked to leave",
                $"{p.Name} has asked for a move. He is {Morale.Word(morale)} and the staff call him {who.Read()}. " +
                "Let him go, or turn him down — and if you turn him down, promise him something and keep it.",
                "player", p.Id, Importance.Alert, data: DressingCard("asked", [p.Id], d));
        }
    }

    /// <summary>Lets him go: he settles at once, and the club will listen to offers for him.</summary>
    public string GrantRequest(long playerId)
    {
        var c = Require();
        AtWork(c);
        var request = _conn.Rows<RequestRow>(
            "SELECT player_id AS PlayerId, asked AS Asked, status AS Status, answered AS Answered FROM career_request WHERE player_id = @playerId",
            new { playerId }).FirstOrDefault();
        if (request is not { Status: RequestStatus.Open }) throw new InvalidOperationException("he has not asked to leave");
        _conn.Execute("UPDATE career_request SET status = @granted, answered = @day WHERE player_id = @playerId",
            new { granted = RequestStatus.Granted, day = Iso(c.Date), playerId });
        MoraleWord(playerId, RequestGranted);
        var name = PlayerName(playerId);
        var text = $"{name} can go. He is on the list, and the club will listen to what it is offered for him.";
        Send(c.Date, "dressing-room", $"{name} is free to leave", text, "player", playerId, data: DressingCard("granted", [playerId], c.Date));
        return text;
    }

    /// <summary>
    /// Turns him down. It costs him some of what is left of his mood, and it costs more the more
    /// ambitious he is — unless you give him a promise to hold you to.
    /// </summary>
    /// <param name="promise">
    /// What you tell him to keep him: <see cref="PromiseKinds"/>, or null to simply say no.
    /// </param>
    public string RefuseRequest(long playerId, string? promise = null)
    {
        var c = Require();
        AtWork(c);
        var request = _conn.Rows<RequestRow>(
            "SELECT player_id AS PlayerId, asked AS Asked, status AS Status, answered AS Answered FROM career_request WHERE player_id = @playerId",
            new { playerId }).FirstOrDefault();
        if (request is not { Status: RequestStatus.Open }) throw new InvalidOperationException("he has not asked to leave");
        if (promise != null && promise != PromiseKinds.PlayingTime && promise != PromiseKinds.Sell)
            throw new ArgumentException($"'{promise}' isn't something to promise him");

        _conn.Execute("UPDATE career_request SET status = @refused, answered = @day WHERE player_id = @playerId",
            new { refused = RequestStatus.Refused, day = Iso(c.Date), playerId });
        var name = PlayerName(playerId);
        if (promise == null)
        {
            MoraleWord(playerId, RequestRefused);
            var no = $"{name} has been told he is staying, and he has taken it as well as that is ever taken.";
            Send(c.Date, "dressing-room", $"{name} is staying", no, "player", playerId, data: DressingCard("staying", [playerId], c.Date));
            return no;
        }

        var due = Iso(Due(c.Date, promise));
        _conn.Execute("""
            INSERT INTO career_promise (player_id, kind, made, due, status, detail)
            VALUES (@playerId, @kind, @made, @due, @open, @detail)
            """, new
        {
            playerId, kind = promise, made = Iso(c.Date), due, open = PromiseStatus.Open,
            detail = promise == PromiseKinds.PlayingTime ? "to play as much as his standing expects" : "to let him go in the next window",
        });
        // a promise holds him where he is: he is not happy, but he is waiting to see
        MoraleWord(playerId, RequestRefused / 3);
        var text = promise == PromiseKinds.PlayingTime
            ? $"{name} stays, on your word that he will play. He will know by {due} whether that was worth anything."
            : $"{name} stays for now, on your word that he can go in the next window. That falls due on {due}.";
        Send(c.Date, "dressing-room", $"{name} has your word", text, "player", playerId,
            data: DressingCard("promised", [playerId], c.Date, new
            {
                kind = promise, made = Iso(c.Date), due,
                detail = promise == PromiseKinds.PlayingTime ? "to play as much as his standing expects" : "to let him go in the next window",
            }));
        return text;
    }

    /// <summary>The day a promise falls due: the next window for a promise to sell, a season's quarter otherwise.</summary>
    DateOnly Due(DateOnly made, string kind)
    {
        if (kind != PromiseKinds.Sell) return made.AddDays(PromiseDays);
        // the end of the next window that opens after today, which is when letting him go
        // stopped being something you could still do
        for (var d = made.AddDays(1); d <= made.AddDays(400); d = d.AddDays(1))
            if (SeasonCalendar.Window(d) != null && SeasonCalendar.Window(d.AddDays(1)) == null)
                return d;
        return made.AddDays(PromiseDays);
    }

    // ---- keeping it, or not ----

    /// <summary>
    /// Every promise that has come due, judged on the day it came due and not before. A promise to
    /// play him is kept if he has had the minutes his standing expects since you made it; a
    /// promise to sell him is kept if he is no longer yours.
    /// </summary>
    void JudgePromises(Row c, DateOnly d, long club)
    {
        var due = _conn.Rows<PromiseRow>("""
            SELECT id AS Id, player_id AS PlayerId, kind AS Kind, made AS Made, due AS Due, status AS Status, detail AS Detail
            FROM career_promise WHERE status = @open AND due <= @day
            """, new { open = PromiseStatus.Open, day = Iso(d) }).ToList();
        if (due.Count == 0) return;
        var squad = Squad(club, d);
        var shares = PlayingShares(club, YourSeason(c), squad.Select(p => p.Id).ToList());
        foreach (var promise in due)
        {
            var mine = squad.FirstOrDefault(p => p.Id == promise.PlayerId);
            // a place in the side is judged on his recent run, once he has had one; gone, it is nobody's
            if (promise.Kind == PromiseKinds.Role)
            {
                if (mine == null) { _conn.Execute("DELETE FROM career_promise WHERE id = @Id", promise); continue; }
                if (MatchesPlayed(club, YourSeason(c)) < PlayedLeast) continue;
            }
            // a promise about playing time cannot be judged on a season nobody has played
            if (promise.Kind == PromiseKinds.PlayingTime && MatchesPlayed(club, YourSeason(c)) < MatchesBeforeItCounts) continue;
            var kept = promise.Kind switch
            {
                // gone is kept: he asked to go and he went, however he went
                PromiseKinds.Sell => mine == null,
                // a new contract signed since the day you said it, whatever its terms
                PromiseKinds.Contract => mine != null
                     && string.CompareOrdinal(ContractOf(mine.Id)?.Starts ?? "", promise.Made) >= 0,
                PromiseKinds.Role => PlayedShare(promise.PlayerId, d) >= Morale.Expected(StatusOf(club, promise.PlayerId, d)) * 0.8,
                // still here and playing as much as his standing asks
                _ => mine != null
                     && shares.GetValueOrDefault(mine.Id) >= Morale.Expected(StatusOf(club, mine.Id, d)) * 0.8,
            };
            _conn.Execute("UPDATE career_promise SET status = @status WHERE id = @id",
                new { status = kept ? PromiseStatus.Kept : PromiseStatus.Broken, id = promise.Id });
            // a player who has left takes his feelings with him; there is nobody to tell
            if (mine == null && !kept) continue;
            if (mine == null) continue;
            MoraleWord(promise.PlayerId, kept ? PromiseKept : PromiseBroken);
            Send(d, "dressing-room",
                kept ? $"You kept your word to {mine.Name}" : $"You broke your word to {mine.Name}",
                kept
                    ? $"{mine.Name} was promised {promise.Detail}, and it came true. He will remember that."
                    : $"{mine.Name} was promised {promise.Detail}, and it did not come true. He is furious, and the dressing room knows.",
                "player", promise.PlayerId, kept ? Importance.Stop : Importance.Alert,
                data: DressingCard(kept ? "kept" : "broken", [promise.PlayerId], d,
                    new { kind = promise.Kind, made = promise.Made, due = promise.Due, detail = promise.Detail }));
        }
    }

    /// <summary>What you have told your players, newest first — what is still open, and what became of the rest.</summary>
    /// <param name="Due">The day it has to be true by.</param>
    public sealed record PromiseView(long Id, long PlayerId, string Player, string Kind, string Detail, string Made, string Due, string Status);

    public List<PromiseView> Promises()
    {
        var c = Current;
        if (c == null || MyClub(c) == null) return [];
        return _conn.Rows<(long Id, long PlayerId, string Player, string Kind, string? Detail, string Made, string Due, string Status)>("""
            SELECT k.id, k.player_id, p.name, k.kind, k.detail, k.made, k.due, k.status
            FROM career_promise k JOIN player p ON p.id = k.player_id ORDER BY k.made DESC, k.id DESC
            """)
            .Select(r => new PromiseView(r.Id, r.PlayerId, r.Player, r.Kind, r.Detail ?? "", r.Made, r.Due, r.Status))
            .ToList();
    }
}
