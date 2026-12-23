using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Deals agreed out of a window (docs/world-market-plan.md, item 13).
//
// A manager talks, bids and agrees all year; only the move itself waits for a window, as a
// registration does in football. Every deal of yours used to be refused out of one — "the transfer
// window is closed" — the bid, the loan, the answer to a club's bid. Now a deal agreed in March is
// written down with everything settled, the player plays on for his club, and he moves on the day
// the next window opens. The fee is held from the buyer's transfer budget from the day it is
// agreed, so the same money cannot be promised twice. A free agent is nobody's: he joins the day he
// agrees, in a window or out of one.
public sealed partial class CareerGame
{
    internal static class AgreedKinds
    {
        /// <summary>Free: agreed in the last six months of his contract, and he moves when it ends (CareerGame.PreContracts).</summary>
        public const string Transfer = "transfer", Loan = "loan", Free = "free";
    }

    internal sealed record AgreedRow(long PlayerId, long FromClubId, long ToClubId, string Kind, long Fee, long Wage, long Years,
                                     string? Status, long? ReleaseClause, long? WageShare, long? OptionFee, long Obligation,
                                     string AgreedOn, string MovesOn);

    const string AgreedColumns = """
        player_id AS PlayerId, from_club_id AS FromClubId, to_club_id AS ToClubId, kind AS Kind, fee AS Fee, wage AS Wage,
        years AS Years, status AS Status, release_clause AS ReleaseClause, wage_share AS WageShare, option_fee AS OptionFee,
        obligation AS Obligation, agreed_on AS AgreedOn, moves_on AS MovesOn
        """;

    /// <summary>The deal a man has agreed and is waiting to move on, if he has one.</summary>
    internal AgreedRow? AgreedOf(long playerId) =>
        _conn.Rows<AgreedRow>($"SELECT {AgreedColumns} FROM transfer_agreed WHERE player_id = @playerId", new { playerId }).FirstOrDefault();

    /// <summary>Whether no window is open today, so a deal agreed now waits for the next one.</summary>
    static bool WindowShut(DateOnly d) => SeasonCalendar.Window(d) == null;

    /// <summary>What a club has promised in deals that have not moved yet: the fees it holds, and the wages to come.</summary>
    internal (long Fees, long Wages) Pending(long club) => _conn.Rows<(long Fees, long Wages)>("""
            SELECT coalesce(sum(fee - coalesce((SELECT later FROM career_deal_terms WHERE of = 'agreed' AND ref_id = player_id), 0)), 0),
                   coalesce(sum(CASE WHEN kind = 'transfer' THEN wage ELSE wage * coalesce(wage_share, 0) / 100 END), 0)
            FROM transfer_agreed WHERE to_club_id = @club
            """, new { club }).First();

    /// <summary>Puts a deal down to move when the next window opens, and holds its fee from the buyer's budget.</summary>
    internal DateOnly Agree(long playerId, long from, long to, string kind, long fee, long wage, int years, string? status,
                            long? releaseClause, int? wageShare, long? optionFee, bool obligation, DateOnly d, DealTerms? terms = null, DateOnly? on = null)
    {
        var moves = on ?? SeasonCalendar.NextWindowOpens(d);
        using var tx = _conn.BeginTransaction();
        // sold before the contract he was leaving at the end of has run: that is the move he makes
        _conn.Execute("DELETE FROM transfer_agreed WHERE player_id = @playerId AND kind = @free", new { playerId, free = AgreedKinds.Free }, tx);
        _conn.Execute("""
            INSERT INTO transfer_agreed (player_id, from_club_id, to_club_id, kind, fee, wage, years, status, release_clause,
                                         wage_share, option_fee, obligation, agreed_on, moves_on)
            VALUES (@playerId, @from, @to, @kind, @fee, @wage, @years, @status, @releaseClause, @wageShare, @optionFee,
                    @obligation, @agreed, @moves)
            """, new
        {
            playerId, from, to, kind, fee, wage, years, status, releaseClause, wageShare, optionFee,
            obligation = obligation ? 1 : 0, agreed = Iso(d), moves = Iso(moves),
        }, tx);
        // only what is paid on the day he moves is held: later parts come off later budgets (CareerGame.DealClauses)
        var held = terms?.Now(fee) ?? fee;
        KeepTerms(TermsOf.Agreed, playerId, terms, fee - held, tx);
        _conn.Execute("UPDATE career_club SET transfer_budget = transfer_budget - @held WHERE club_id = @to", new { held, to }, tx);
        // nothing anybody was still arguing about him matters now: he has agreed
        CloseTalks(playerId, tx);
        _conn.Execute("UPDATE transfer_offer SET status = 'gone' WHERE player_id = @playerId AND status = 'pending'", new { playerId }, tx);
        tx.Commit();
        return moves;
    }

    /// <summary>A deal that will not happen after all: the fee held for it goes back to the buyer.</summary>
    void Unagree(AgreedRow a)
    {
        _conn.Execute("DELETE FROM transfer_agreed WHERE player_id = @PlayerId", a);
        var later = _conn.ExecuteScalar<long?>("SELECT later FROM career_deal_terms WHERE of = 'agreed' AND ref_id = @PlayerId", a) ?? 0;
        _conn.Execute("UPDATE career_club SET transfer_budget = transfer_budget + @held WHERE club_id = @ToClubId", new { held = a.Fee - later, a.ToClubId });
        KeepTerms(TermsOf.Agreed, a.PlayerId, null);
    }

    /// <summary>
    /// The first day of a window, and every day of it: the deals agreed for it are made. A man no
    /// longer at the club that agreed to let him go — retired, released, gone some other way — is
    /// nobody's to move, and the deal is off.
    /// </summary>
    internal void CompleteAgreed(DateOnly d)
    {
        if (WindowShut(d)) return;
        var due = _conn.Rows<AgreedRow>($"SELECT {AgreedColumns} FROM transfer_agreed WHERE moves_on <= @d", new { d = Iso(d) });
        var mine = Current is { } c ? MyClub(c) : null;
        foreach (var a in due)
        {
            var at = _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @PlayerId", a);
            var lent = LoanOf(a.PlayerId) != null;
            // he goes when his contract ends, with the men leaving on a free (JoinAgreed)
            if (a.Kind == AgreedKinds.Free && at == a.FromClubId) continue;
            var terms = TermsKept(TermsOf.Agreed, a.PlayerId);
            Unagree(a);
            var name = PlayerName(a.PlayerId);
            if (at != a.FromClubId || lent)
            {
                if (mine == a.ToClubId || mine == a.FromClubId)
                    Send(d, "transfer", $"{name}: the deal is off", $"{name} is no longer at {ClubName(a.FromClubId)}, so the deal agreed on "
                        + $"{a.AgreedOn} cannot go through.", "player", a.PlayerId);
                continue;
            }
            if (a.Kind == AgreedKinds.Loan)
            {
                Lend(a.PlayerId, a.FromClubId, a.ToClubId, a.Wage, (int)(a.WageShare ?? 0), a.OptionFee, a.Obligation != 0, d);
                if (mine == a.ToClubId || mine == a.FromClubId)
                    Send(d, "transfer", $"{name} joins {ClubName(a.ToClubId)} on loan",
                        $"The window is open: {name} has moved on the loan agreed on {a.AgreedOn}, until {Iso(LoanEnd(d, a.ToClubId))}.",
                        "player", a.PlayerId,
                        data: MoveCard(mine == a.ToClubId ? "loanIn" : "loanOut", a.PlayerId, a.FromClubId, a.ToClubId, d,
                            wage: a.Wage, wageShare: (int)(a.WageShare ?? 0), until: Iso(LoanEnd(d, a.ToClubId))));
                continue;
            }
            Move(a.PlayerId, a.FromClubId, a.ToClubId, a.Fee, a.Wage, (int)a.Years, a.Status ?? SquadStatus.Rotation, a.ReleaseClause, d, terms);
            // a place promised him above his level is a promise from the day he comes (CareerGame.ContractExtras)
            if (mine == a.ToClubId) PromiseRole(a.PlayerId, StatusIn(Squad(a.ToClubId, d), a.PlayerId, LevelOf(a.PlayerId), AgeOf(a.PlayerId, d)), a.Status, d);
            if (mine == a.ToClubId || mine == a.FromClubId)
                Send(d, "transfer", mine == a.ToClubId ? $"{name} signs" : $"{name} sold",
                    $"The window is open: {name} has joined {ClubName(a.ToClubId)} from {ClubName(a.FromClubId)} for €{Money(a.Fee)}, "
                    + $"as agreed on {a.AgreedOn}.", "player", a.PlayerId,
                    data: MoveCard(mine == a.ToClubId ? "signed" : "sold", a.PlayerId, a.FromClubId, a.ToClubId, d, fee: a.Fee, wage: a.Wage));
        }
    }

    /// <summary>The man is spoken for: he has agreed a move that waits for the window.</summary>
    void NotAgreedYet(long playerId, string name)
    {
        if (AgreedOf(playerId) is { } a)
            throw new InvalidOperationException(
                $"{name} has already agreed to join {ClubName(a.ToClubId)}; he moves on {a.MovesOn}");
    }

    /// <summary>
    /// Whether a man moved in the window that is open, and so stays where he went until the next
    /// one, as the world's clubs already hold him (<see cref="SettlingSince"/>). Out of a window
    /// nobody is settling: a deal agreed now moves in the next one.
    /// </summary>
    bool MovedThisWindow(long playerId, DateOnly d) =>
        !WindowShut(d) && _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM transfer WHERE player_id = @playerId AND date >= @since", new { playerId, since = SettlingSince(d) }) > 0;

    /// <summary>"He joins on 1 June": what is said of a deal agreed out of a window.</summary>
    static string JoinsOn(DateOnly moves) =>
        moves.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
}
