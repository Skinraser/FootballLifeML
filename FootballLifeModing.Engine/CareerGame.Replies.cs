using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Answers take days (docs/transfer-deals-plan.md, 0b).
//
// A bid used to be answered inside the call that made it, so going back once more cost nothing but
// patience, and nothing could happen while you argued. Now an offer is SENT: it waits, whole, in
// career_sent until the day the other side answers, which is worked out when it goes and follows from
// why they would take long. On that day it is put to them exactly as an offer always was
// (CareerGame.Offer, Talk and Borrow), and what they say comes to the inbox as a warning that stops
// the calendar. His club answers first and the man himself a day later. Nothing is held from your
// budget while an offer waits: an offer you can no longer pay for falls through on the day.

/// <summary>An offer of yours the other side has, or has answered and is waiting on you for.</summary>
/// <param name="Kind">"offer", "renew", "loan", or "free" for terms that begin when his contract ends.</param>
/// <param name="Stage">Who it is with: "club" or "man".</param>
/// <param name="Due">The day they answer by.</param>
/// <param name="Status">"waiting", "answered" when it is your move, or "broken" while they will not talk about him.</param>
/// <param name="Asking">What his club said it wants, when it has said.</param>
/// <param name="WageAsked">What he said he wants a week, when he has said.</param>
/// <param name="Next">The day a new offer sent today would be answered by, when it is your move; the day they will talk again, once broken off.</param>
/// <param name="Talk">Where the talks stand, when there are any.</param>
/// <param name="Contract">The role and the clause you offered beside the wage.</param>
/// <param name="ClauseAsked">The release clause he said he would sign with.</param>
public sealed record SentView(long Id, string Kind, long PlayerId, string Player, string Position, int Age, string Level,
                              long? ClubId, string? Club, long Fee, long Wage, int Years, int? WageShare, long? OptionFee,
                              string Stage, string Sent, string Due, string Status, string? Answer, string? Message,
                              long? Asking, long? WageAsked, NegotiationView? Talk, string? Next = null, DealTerms? Terms = null, DealTerms? Ask = null,
                              ContractExtras? Contract = null, long? ClauseAsked = null);

public sealed partial class CareerGame
{
    /// <summary>What a call about an offer is doing: settling it on the spot, sending it, or giving one side's answer on its day.</summary>
    internal enum OfferStep { Now, Send, Club, Man }

    internal static class SentKinds
    {
        public const string Offer = "offer", Renew = "renew", Loan = "loan", Free = "free";
    }

    /// <summary>A side at least this keen answers the next day.</summary>
    const double AnswersFast = 0.6;

    /// <summary>With this many days of the window left, everybody answers the next day.</summary>
    const int HurriedDays = 3;

    /// <summary>How long a club that has said yes to a fee holds to it while you settle with the man.</summary>
    const int YesHolds = 21;

    sealed record SentRow(long Id, string Kind, long PlayerId, long Mine, long? ClubId, long Fee, long Wage, long Years,
                          long? WageShare, long? OptionFee, string Stage, string Sent, string Due, string Status,
                          string? Answer, string? Message, long? Asking, long? WageAsked);

    const string SentColumns = """
        id AS Id, kind AS Kind, player_id AS PlayerId, mine AS Mine, club_id AS ClubId, fee AS Fee, wage AS Wage, years AS Years,
        wage_share AS WageShare, option_fee AS OptionFee, stage AS Stage, sent AS Sent, due AS Due, status AS Status,
        answer AS Answer, message AS Message, asking AS Asking, wage_asked AS WageAsked
        """;

    // ---- sending ----

    /// <summary>Makes an offer for a player. His club has it from today, and answers on a day of its own.</summary>
    public OfferResult SendOffer(long playerId, long fee, long? wage = null, int? years = null, DealTerms? deal = null,
                                 ContractExtras? extras = null)
    {
        NothingSent(playerId);
        return Offer(playerId, fee, wage, years, LastDayOf(Require().Date) ? OfferStep.Now : OfferStep.Send, deal, extras);
    }

    /// <summary>Puts a new contract to one of yours: he sleeps on it.</summary>
    public OfferResult SendTerms(long playerId, long wage, int years, ContractExtras? extras = null)
    {
        NothingSent(playerId);
        var d = Require().Date;
        // a man whose deal is all but up has no tomorrow to answer on
        var ends = ParseDate(ContractOf(playerId)?.Ends);
        return Talk(playerId, wage, years, LastDayOf(d) || ends <= d.AddDays(1) ? OfferStep.Now : OfferStep.Send, extras);
    }

    /// <summary>Asks a club to lend you a player.</summary>
    public LoanResult SendLoan(long playerId, int wageShare, long? optionFee = null)
    {
        NothingSent(playerId);
        return Borrow(playerId, wageShare, optionFee, LastDayOf(Require().Date) ? OfferStep.Now : OfferStep.Send);
    }

    /// <summary>The last day of a window: there is no tomorrow to answer on, so everybody answers at once.</summary>
    static bool LastDayOf(DateOnly d) => SeasonCalendar.WindowEnds(d) == d;

    /// <summary>
    /// How many days a club takes to answer: the next day when it wants the deal, two as a rule,
    /// three when it would rather not. A fee it has to take to its board is a day more, and a rival it
    /// wants to hear from is two. Never past the window, and in its last days everybody hurries.
    /// </summary>
    internal int AnswerDays(TalkRow t, long fee, DateOnly d)
    {
        var left = DaysLeft(t.Kind, t.PlayerId, d);
        if (left <= HurriedDays) return 1;
        var days = t.Keen >= AnswersFast * 100 ? 1 : StanceOf(t, d).Firm ? 3 : 2;
        if (fee > 0 && t.ClubId is { } seller && fee > Budgets(seller).Transfer / 4) days++;
        if (t.RivalClubId != null) days += 2;
        return Math.Min(days, left);
    }

    /// <summary>One offer about a man at a time: the one they have has to be answered or withdrawn first.</summary>
    void NothingSent(long playerId)
    {
        if (WaitingOn(playerId) is { } w)
            throw new InvalidOperationException($"your last offer for {PlayerName(playerId)} is still being thought over; the answer comes by {DayLong(w.Due)}");
    }

    SentRow? WaitingOn(long playerId) => _conn.Rows<SentRow>(
        $"SELECT {SentColumns} FROM career_sent WHERE player_id = @playerId AND status = 'waiting' ORDER BY id DESC LIMIT 1",
        new { playerId }).FirstOrDefault();

    DateOnly Post(string kind, long playerId, long? club, long fee, long wage, int years, int? wageShare, long? optionFee,
                  string stage, int days, DateOnly d, DealTerms? deal = null, ContractExtras? extras = null)
    {
        var due = d.AddDays(days);
        using var tx = _conn.BeginTransaction();
        // an earlier answer you have now replied to is not waiting on you any more
        _conn.Execute("UPDATE career_sent SET status = 'closed' WHERE player_id = @playerId AND status = 'answered'", new { playerId }, tx);
        var id = _conn.ExecuteScalar<long>("""
            INSERT INTO career_sent (kind, player_id, mine, club_id, fee, wage, years, wage_share, option_fee, stage, sent, due, status)
            VALUES (@kind, @playerId, @mine, @club, @fee, @wage, @years, @wageShare, @optionFee, @stage, @sent, @due, 'waiting') RETURNING id
            """, new { kind, playerId, mine = MyClub(Require()), club, fee, wage, years, wageShare, optionFee, stage, sent = Iso(d), due = Iso(due) }, tx);
        KeepTerms(TermsOf.Sent, id, deal, tx: tx);
        KeepExtras(TermsOf.SentContract, id, extras, tx);
        tx.Commit();
        return due;
    }

    /// <summary>Whether his club has already said yes to this much, so that only he is left to talk to.</summary>
    /// <remarks>This much is counted as they count it: the same fee with less beside it is less.</remarks>
    bool SaidYes(long playerId, long seller, long fee, DealTerms deal, int years, DateOnly d)
    {
        var yes = _conn.Rows<(long Id, long Fee)>("""
            SELECT id, fee FROM career_sent
            WHERE kind = 'offer' AND player_id = @playerId AND club_id = @seller AND mine = @mine AND stage = 'man'
              AND sent >= @since AND status <> 'withdrawn'
            """, new { playerId, seller, mine = MyClub(Require()), since = Iso(d.AddDays(-YesHolds)) });
        if (yes.Count == 0) return false;
        var o = OutlookFor(playerId, seller, MyClub(Require())!.Value, years, d);
        var offered = DealCounting.Count(fee, deal, o).Total;
        // years of a contract are between you and him: both are counted over the same ones
        return yes.Any(x => DealCounting.Count(x.Fee, TermsKept(TermsOf.Sent, x.Id) ?? DealTerms.None, o).Total <= offered);
    }

    /// <summary>Takes back an offer they have not answered yet.</summary>
    public string WithdrawOffer(long id)
    {
        Require();
        var s = _conn.Rows<SentRow>($"SELECT {SentColumns} FROM career_sent WHERE id = @id AND status = 'waiting'", new { id }).FirstOrDefault()
                ?? throw new InvalidOperationException("that offer has already been answered");
        _conn.Execute("UPDATE career_sent SET status = 'withdrawn' WHERE id = @id", new { id });
        return $"You have withdrawn your offer for {PlayerName(s.PlayerId)}.";
    }

    // ---- the answers ----

    /// <summary>The offers whose answer is due today are put to them, and what they say comes to you.</summary>
    internal void AnswersComing(DateOnly d)
    {
        var due = _conn.Rows<SentRow>($"SELECT {SentColumns} FROM career_sent WHERE status = 'waiting' AND due <= @d ORDER BY due, id", new { d = Iso(d) });
        if (due.Count == 0) return;
        // a run of days writes the date only where it stops, and an answer is given on the day it is given
        var was = Require();
        _conn.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date = Iso(d) });
        try
        {
            foreach (var s in due) AnswerOne(s, d);
        }
        finally
        {
            _conn.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date = Iso(was.Date) });
        }
    }

    void AnswerOne(SentRow s, DateOnly d)
    {
        // it was your old club's offer, and it went with the job
        if (MyClub(Require()) != s.Mine) { Settle(s, "withdrawn", null, null); return; }
        var name = PlayerName(s.PlayerId);
        var mark = LastMessage();
        string answer, text;
        long? asking = null, wageAsked = null;
        DealTerms? ask = null;
        long? clause = null;
        try
        {
            var at = _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @PlayerId", s);
            if (s.Kind != SentKinds.Renew && at != s.ClubId)
                throw new InvalidOperationException(at is { } now ? $"he has joined {ClubName(now)}" : $"he has left {ClubName(s.ClubId!.Value)}");
            switch (s.Kind)
            {
                case SentKinds.Loan:
                    var lent = Borrow(s.PlayerId, (int)(s.WageShare ?? 0), s.OptionFee);
                    text = lent.Text;
                    answer = lent.Done ? "accepted"
                        : lent.Talk == null || TalkOn(lent.Talk.Kind, s.PlayerId) == null ? "broken"
                        : lent.Talk.Kind == TalkKinds.LoanOption ? "option" : "countered";
                    asking = lent.Talk?.Wants;
                    break;
                case SentKinds.Renew:
                    var said = Talk(s.PlayerId, s.Wage, (int)s.Years, ExtrasKept(TermsOf.SentContract, s.Id));
                    (answer, text, wageAsked, clause) = (said.Answer, said.Message, said.Terms?.Wage, said.Clause);
                    break;
                case SentKinds.Free:
                    var agreed = ForSummer(s.PlayerId, s.Wage, (int)s.Years, OfferStep.Now, ExtrasKept(TermsOf.SentContract, s.Id));
                    (answer, text) = (agreed.Answer, agreed.Message);
                    wageAsked = answer == "terms" ? agreed.Terms?.Wage : null;
                    break;
                default:
                    var step = s.Stage == "man" ? OfferStep.Man : LastDayOf(d) ? OfferStep.Now : OfferStep.Club;
                    var r = Offer(s.PlayerId, s.Fee, s.Wage, (int)s.Years, step, TermsKept(TermsOf.Sent, s.Id),
                        ExtrasKept(TermsOf.SentContract, s.Id));
                    ask = r.Ask;
                    if (r.Answer == "fee")
                    {
                        // his club says yes: now it is up to him, and he takes a day
                        _conn.Execute("UPDATE career_sent SET stage = 'man', due = @due, asking = @asking WHERE id = @Id",
                            new { s.Id, due = Iso(d.AddDays(1)), asking = r.Asking });
                        Send(d, "transfer", $"{ClubName(s.ClubId!.Value)} accept €{Money(s.Fee)} for {name}", r.Message, "player", s.PlayerId);
                        return;
                    }
                    (answer, text) = (r.Answer, r.Message);
                    asking = r.Asking > 0 ? r.Asking : null;
                    wageAsked = r.Answer == "terms" ? r.Terms?.Wage : null;
                    break;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            // something changed while it waited: the money is spent, the squad is full, he has gone
            answer = "lapsed";
            text = $"Your offer for {name} has fallen through: {e.Message}.";
        }
        var yours = answer is "countered" or "rejected" or "terms" or "option" or "clause";
        Settle(s with { Asking = asking ?? s.Asking, WageAsked = wageAsked }, yours ? "answered" : "closed", answer, text);
        KeepTerms(TermsOf.Asked, s.Id, ask);
        KeepExtras(TermsOf.AskedContract, s.Id, clause is { } fee ? new ContractExtras(Clause: fee) : null);
        // the answer is a warning, so the calendar stops on it and its card opens the talks where they stand
        var told = _conn.ExecuteScalar<long?>("SELECT max(id) FROM message WHERE id > @mark AND link_kind = 'player' AND link_id = @PlayerId",
            new { mark, s.PlayerId });
        if (told is { } id)
        {
            // they have named their terms, which is not a refusal: it is your move
            if (s.Kind == SentKinds.Loan && yours)
                _conn.Execute("""
                    UPDATE message SET subject = @subject,
                        data = CASE WHEN data IS NULL THEN NULL ELSE json_set(data, '$.stage', 'loanWants') END WHERE id = @id
                    """, new { subject = $"{ClubName(s.ClubId!.Value)} name their terms for {name}", id });
            _conn.Execute("""
                UPDATE message SET importance = @alert, body = @text,
                    data = CASE WHEN data IS NULL THEN NULL ELSE json_set(data, '$.sentId', @sent) END WHERE id = @id
                """, new { alert = Importance.Alert, text, sent = s.Id, id });
            if (_conn.ExecuteScalar<string?>("SELECT data FROM message WHERE id = @id", new { id }) != null) return;
        }
        var card = Reply(s, answer, asking, wageAsked, d);
        if (told is { } plain)
            _conn.Execute("UPDATE message SET data = @data WHERE id = @plain",
                new { plain, data = System.Text.Json.JsonSerializer.Serialize(card, CardJson) });
        else
            Send(d, s.Kind == SentKinds.Renew ? "contract" : "transfer", answer == "lapsed" ? $"{name}: your offer falls through" : $"{name} answers your offer",
                text, "player", s.PlayerId, Importance.Alert, data: card);
    }

    void Settle(SentRow s, string status, string? answer, string? text) => _conn.Execute("""
        UPDATE career_sent SET status = @status, answer = @answer, message = @text, asking = @Asking, wage_asked = @WageAsked WHERE id = @Id
        """, new { s.Id, status, answer, text, s.Asking, s.WageAsked });

    /// <summary>The card of an answer no message of its own came with.</summary>
    object Reply(SentRow s, string answer, long? asking, long? wageAsked, DateOnly d)
    {
        var stage = answer switch
        {
            "terms" or "clause" => "wants", "agreed" or "accepted" => s.Kind == SentKinds.Loan ? "loanIn" : "agreed",
            "countered" or "option" or "rejected" => s.Kind == SentKinds.Loan ? "loanWants" : "countered",
            "lapsed" => "lapsed", "declined" => "declined", _ => "talksOff",
        };
        var card = MoveCard(stage, s.PlayerId, s.ClubId, s.Mine, d, fee: s.Fee, wage: s.Wage, wageShare: (int?)s.WageShare,
            asking: stage == "wants" ? wageAsked : asking);
        var json = System.Text.Json.JsonSerializer.SerializeToNode(card, CardJson)!.AsObject();
        json["sentId"] = s.Id;
        return json;
    }

    // ---- what you see of them ----

    /// <summary>Your offers for other clubs' players: the ones waiting on you first, then by the day the answer comes.</summary>
    public IReadOnlyList<SentView> SentOffers()
    {
        if (Current is not { } c || MyClub(c) is not { } mine) return [];
        return _conn.Rows<SentRow>($"""
            SELECT {SentColumns} FROM career_sent
            WHERE mine = @mine AND kind <> 'renew' AND {StillOn} ORDER BY status = 'waiting', due, id
            """, new { mine }).Select(SeenOf).ToList();
    }

    /// <summary>
    /// The offer you have out for one man, or the answer waiting on you, or the one they ended the talks
    /// over while they still will not discuss him; null when there is none of these.
    /// </summary>
    public SentView? SentFor(long playerId)
    {
        if (Current is not { } c || MyClub(c) is not { } mine) return null;
        return _conn.Rows<SentRow>($"SELECT {SentColumns} FROM career_sent WHERE mine = @mine AND player_id = @playerId AND ({StillOn} OR (status = 'closed' AND answer = 'broken' AND due > @cold)) ORDER BY id DESC LIMIT 1",
            new { mine, playerId, cold = Iso(c.Date.AddDays(-TalkCoolOff)) }).Select(SeenOf).FirstOrDefault();
    }

    /// <summary>Waiting for them, or waiting for you with the talks still open.</summary>
    const string StillOn = """
        (career_sent.status = 'waiting' OR (career_sent.status = 'answered' AND EXISTS (
            SELECT 1 FROM career_bargain b WHERE b.player_id = career_sent.player_id AND b.status = 'open')))
        """;

    SentView SeenOf(SentRow s)
    {
        var p = Player(s.PlayerId);
        // the talk his answer was about: his wages once his club has said yes, otherwise theirs
        string[] kinds = s.Kind switch
        {
            SentKinds.Renew => [TalkKinds.Contract],
            SentKinds.Loan => s.Answer == "option" ? [TalkKinds.LoanOption, TalkKinds.Loan] : [TalkKinds.Loan],
            _ => s.Stage == "man" || s.Answer == "terms" ? [TalkKinds.Contract, TalkKinds.Transfer] : [TalkKinds.Transfer],
        };
        var talk = kinds.Select(k => TalkOn(k, s.PlayerId)).FirstOrDefault(t => t != null);
        var d = Require().Date;
        var broken = s.Status == "closed";
        var extras = ExtrasKept(TermsOf.SentContract, s.Id);
        var seen = talk == null ? null : ViewOf(talk);
        if (seen?.Kind == TalkKinds.Contract) seen = WithTerms(seen, AskFactor(p, extras, d));
        var next = broken ? Iso(ParseDate(s.Due)!.Value.AddDays(TalkCoolOff)) : s.Status != "answered" || talk == null ? null
            : Iso(d.AddDays(LastDayOf(d) ? 0 : talk.Kind == TalkKinds.Contract ? 1 : AnswerDays(talk, s.Kind == SentKinds.Offer ? s.Asking ?? s.Fee : 0, d)));
        return new SentView(s.Id, s.Kind, s.PlayerId, p.Name, p.Position, p.Age, p.LevelRead, s.ClubId,
            s.ClubId is { } k ? ClubName(k) : null, s.Fee, s.Wage, (int)s.Years, (int?)s.WageShare, s.OptionFee, s.Stage, s.Sent, s.Due,
            broken ? "broken" : s.Status, s.Answer, s.Message, s.Asking, s.WageAsked, seen, next,
            TermsKept(TermsOf.Sent, s.Id), TermsKept(TermsOf.Asked, s.Id), extras, ExtrasKept(TermsOf.AskedContract, s.Id)?.Clause);
    }

    static string DayLong(string iso) => DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture)
        .ToString("dddd d MMMM", System.Globalization.CultureInfo.InvariantCulture);
}
