using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Terms agreed in the last six months of a contract (docs/transfer-deals-plan.md, 4).
//
// A man whose deal ends within six months may agree terms with another club without asking his own,
// and joins it for nothing when the deal is up. It is the same everywhere, between two clubs of one
// country too, and on any day, for nothing moves until his contract ends. What is agreed is a row of
// transfer_agreed of its own kind (AgreedKinds.Free), so everything that leaves a man alone because he
// has agreed a move leaves him alone too; he moves on the day his contract runs out, with the men
// leaving on a free (Expiries), not when a window opens.
//
// It is done to you as well: a man of yours you have been warned about, whom a bigger club has a place
// for, agrees with it. Nothing brings him back, but until he goes he is still yours to sell.

/// <summary>What the last six months of a man's contract mean for you.</summary>
/// <param name="Ends">The day his contract ends.</param>
/// <param name="Joins">The day he would join you.</param>
/// <param name="OwnClub">Where he stands with his own club about a new one.</param>
public sealed record SummerView(string Ends, string Joins, string OwnClub);

public sealed partial class CareerGame
{
    /// <summary>How long before his contract ends a man may agree terms elsewhere.</summary>
    const int FreeTalksMonths = 6;

    /// <summary>How long after you were warned about a man he agrees elsewhere at the soonest.</summary>
    const int WarnedDays = 14;

    static bool LastSixMonths(string? ends, DateOnly d) => ParseDate(ends) is { } e && e > d && e < d.AddMonths(FreeTalksMonths);

    /// <summary>The first day after a contract, when he is somebody else's.</summary>
    static DateOnly DayAfter(string ends) => OnDay(ends).AddDays(1);

    internal SummerView? SummerOf(long playerId, long club, string? ends, DateOnly d)
    {
        if (!LastSixMonths(ends, d) || LoanOf(playerId) != null || Retiring(playerId)) return null;
        var answer = _conn.ExecuteScalar<string?>("SELECT answer FROM career_renewal WHERE player_id = @playerId AND club_id = @club AND contract_ends = @ends",
            new { playerId, club, ends });
        return new SummerView(ends!, Iso(DayAfter(ends!)), answer switch
        {
            RenewalAnswers.Refused => "he has turned down a new contract",
            RenewalAnswers.Waits => "they have offered him a new contract, and he is thinking about it",
            _ => "they have not offered him a new contract",
        });
    }

    // ---- yours to agree ----

    /// <summary>Puts a contract to a man whose own is running out, to begin when it does: he answers tomorrow.</summary>
    public OfferResult SendForSummer(long playerId, long wage, int years, ContractExtras? extras = null)
    {
        NothingSent(playerId);
        var ends = ParseDate(ContractOf(playerId)?.Ends);
        return ForSummer(playerId, wage, years, ends <= Require().Date.AddDays(1) ? OfferStep.Now : OfferStep.Send, extras);
    }

    internal OfferResult ForSummer(long playerId, long wage, int years, OfferStep step, ContractExtras? extras = null)
    {
        extras?.Check();
        var c = Require();
        var mine = AtWork(c);
        var p = Player(playerId);
        if (p.Yours) throw new InvalidOperationException($"{p.Name} is already your player");
        NotAgreedYet(playerId, p.Name);
        if (p.Retired) throw new InvalidOperationException($"{p.Name} has retired");
        if (Retiring(playerId)) throw new InvalidOperationException($"{p.Name} has said this season is his last");
        if (p.ClubId is not { } club) throw new InvalidOperationException($"{p.Name} has no club, and can join you today");
        if (LoanOf(playerId) != null) throw new InvalidOperationException($"{p.Name} is on loan; he can't agree terms with you until it ends");
        if (!LastSixMonths(p.Contract?.Ends, c.Date))
            throw new InvalidOperationException($"{p.Name} can only agree terms with you in the last six months of his contract");
        var joins = DayAfter(p.Contract!.Ends);
        var terms = p.Terms!;
        if (years < 1 || years > terms.MaxYears)
            throw new ArgumentException($"{p.Name} will sign for 1 to {terms.MaxYears} season{(terms.MaxYears == 1 ? "" : "s")}");
        var money = Finance(mine);
        if (money.WageBill + Pending(mine).Wages + wage > money.WageBudget)
            throw new InvalidOperationException($"a wage of €{Money(wage)} a week would take you over your wage budget");
        if (step == OfferStep.Send)
        {
            if (Frozen(TalkKinds.Contract, playerId, c.Date) is { } sour)
                return new OfferResult("broken", sour.Asking,
                    $"{p.Name} walked away from talks with you and will not sit down again until {DayLong(Iso(DateOnly.Parse(sour.Touched).AddDays(TalkCoolOff)))}.", terms);
            var due = Post(SentKinds.Free, playerId, club, 0, wage, years, null, null, "man", 1, c.Date, extras: extras);
            return new OfferResult("sent", terms.Wage, $"{p.Name} has your offer and wants the night to think it over.", terms, null, Iso(due));
        }
        var (goes, unwilling) = Goes(playerId, p.Level, p.Age, ClubStrength(mine), Math.Max(wage, p.Contract.Wage), club, mine);
        if (!goes)
        {
            var no = $"{p.Name} {unwilling} and will not join you when his contract ends.";
            Send(c.Date, "transfer", $"{p.Name} turns you down", no, "player", playerId, data: MoveCard("declined", playerId, club, mine, c.Date, wage: wage));
            return new OfferResult("declined", 0, no, terms);
        }
        if (PayScale(mine).Floor(p.Value) is var least && wage < least)
            return new OfferResult("terms", least, $"{p.Name} will not sign for less than €{Money(least)} a week, the least your club pays a senior player.",
                terms with { Wage = Math.Max(least, terms.Wage) });
        if (WageTalk(playerId, p, wage, staying: false, out var answer, out var wants, out var talk, AskFactor(p, extras, c.Date)) is { } said)
            return new OfferResult(answer == Haggle.BrokenOff ? "broken" : "terms", wants, said, terms with { Wage = wants }, talk);

        Agree(playerId, club, mine, AgreedKinds.Free, 0, wage, years, extras?.Role ?? terms.Status, extras?.Clause, null, null, false, c.Date, on: joins);
        var done = $"{p.Name} has agreed €{Money(wage)} a week and joins you for free on {JoinsOn(joins)}, when his contract at {p.Club} ends.";
        Send(c.Date, "transfer", $"{p.Name} will join you on {JoinsOn(joins)}", done, "player", playerId,
            data: MoveCard("agreed", playerId, club, mine, c.Date, wage: wage, until: Iso(joins)));
        return new OfferResult("agreed", wage, done, terms);
    }

    // ---- the day it ends ----

    /// <summary>The men whose deals have just ended and who had agreed where they go next: each joins it, on what was agreed.</summary>
    internal void JoinAgreed(IEnumerable<(long Player, long Club)> ended, DateOnly d)
    {
        var mine = MyClub(Require());
        foreach (var (player, club) in ended)
        {
            if (AgreedOf(player) is not { Kind: AgreedKinds.Free } a || a.FromClubId != club) continue;
            Unagree(a);
            _conn.Execute("DELETE FROM career_suitor WHERE player_id = @player", new { player });
            Move(player, null, a.ToClubId, 0, a.Wage, (int)a.Years, a.Status ?? SquadStatus.Rotation, a.ReleaseClause, d);
            var name = PlayerName(player);
            if (mine == a.ToClubId)
            {
                PromiseRole(player, StatusIn(Squad(a.ToClubId, d), player, LevelOf(player), AgeOf(player, d)), a.Status, d);
                Send(d, "transfer", $"{name} joins you", $"{name}'s contract at {ClubName(club)} has run out, and he has joined you for free, "
                    + $"on the €{Money(a.Wage)} a week you agreed.", "player", player, importance: Importance.Stop,
                    data: MoveCard("signed", player, club, a.ToClubId, d, wage: a.Wage));
            }
            else if (mine == club)
                Send(d, "news", $"{name} joins {ClubName(a.ToClubId)}", $"{name} has left you at the end of his contract and joined {ClubName(a.ToClubId)}, as he agreed.",
                    "player", player, data: PeopleCard("neutral", [(player, a.ToClubId, "for free", null)], d));
        }
    }

    // ---- and done to you ----

    /// <summary>
    /// A Monday: a man of yours in his last six months agrees to join a bigger club that has a place for
    /// him and can pay him. Only one you have known about for a while: bigger clubs were named to you
    /// (<see cref="ClubsCircling"/>), or he told you he will not sign again. And only if he wants the move.
    /// </summary>
    internal void AgreeElsewhere(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return;
        var due = _conn.Rows<(long Id, string Ends, long Refused)>("""
            SELECT x.id, x.ends, x.refused FROM (
                SELECT p.id, k.ends, p.level,
                       EXISTS (SELECT 1 FROM career_renewal r WHERE r.player_id = p.id AND r.club_id = @mine AND r.contract_ends = k.ends
                               AND r.answer = @no AND r.talked_on <= @since) AS refused,
                       EXISTS (SELECT 1 FROM career_circled w WHERE w.player_id = p.id AND w.contract_ends = k.ends AND w.told <= @since) AS told
                FROM contract k JOIN player p ON p.id = k.player_id
                WHERE k.club_id = @mine AND p.club_id = @mine AND p.youth = 0 AND k.ends > @today AND k.ends < @far
                  AND p.id NOT IN (SELECT player_id FROM transfer_agreed) AND p.id NOT IN (SELECT player_id FROM loan)
                  AND p.id NOT IN (SELECT player_id FROM career_suitor WHERE club_id = @mine)
                  AND p.id NOT IN (SELECT player_id FROM career_sent WHERE status = 'waiting')
                  AND p.id NOT IN (SELECT player_id FROM career_clause_paid WHERE status = 'open')) x
            WHERE x.refused OR x.told ORDER BY x.level DESC
            """, new { mine, no = RenewalAnswers.Refused, since = Iso(d.AddDays(-WarnedDays)), today = Iso(d), far = Iso(d.AddMonths(FreeTalksMonths)) });
        foreach (var (id, ends, refused) in due)
        {
            if (Retiring(id)) continue;
            var p = Player(id);
            var paid = p.Contract?.Wage ?? 0;
            foreach (var (club, starts) in Interest(id, d, most: 3, free: true))
            {
                var strength = ClubStrength(club);
                var wage = Asks(id, p.Value, p.Level, p.Age, paid, staying: false, 0, club, d);
                var money = Budgets(club);
                if (money.Wage > 0 && WageBill(club, Squad(club, d)) + Pending(club).Wages + wage > money.Wage) continue;
                if (!Goes(id, p.Level, p.Age, strength, wage, mine, club).Goes) continue;
                if (refused == 0 && !Wishes.WantsMove(PersonOf(id), p.Level, ClubStrength(mine), strength, p.Age, wage, paid)) continue;
                var status = StatusIn(Squad(club, d), id, p.Level, p.Age);
                var years = Contracts.Years(p.Age, status);
                var joins = DayAfter(ends);
                Agree(id, mine, club, AgreedKinds.Free, 0, wage, years, status, Contracts.ReleaseClause(p.Value, status), null, null, false, d, on: joins);
                // and what he had asked you about a new one no longer wants an answer
                _conn.Execute("UPDATE career_conversation SET lapsed = 1, answered = @today WHERE about_player_id = @id AND topic = @topic AND answer IS NULL AND lapsed = 0",
                    new { id, topic = Topics.Contract, today = Iso(d) });
                var why = (refused != 0 ? "He had already told you he would not sign a new contract. " : "His contract has less than six months left and you had not agreed a new one. ")
                        + $"{ClubName(club)} are bigger than you{(starts ? " and he would start there" : "")}. He won't sign with you now, but he plays for you until his contract ends.";
                Send(d, "contract", $"{p.Name} will join {ClubName(club)} on a free",
                    $"{p.Name} has agreed to join {ClubName(club)}{Whereabouts(club)} on {JoinsOn(joins)}. {why}", "player", id, Importance.Alert,
                    data: new
                    {
                        card = "leaving", player = CardPlayerOf(id, d), club = CardClubOf(club), wage, years, ends, joins = Iso(joins), why,
                        league = _conn.ExecuteScalar<string?>("SELECT co.name FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @club", new { club }),
                        now = FeeValue(p.Value, ends, d), open = !WindowShut(d),
                    });
                break;
            }
        }
    }

    /// <summary>
    /// Whether a man of yours who has agreed to join a club at the end of his contract would go to this
    /// one now instead: that club itself, or one he likes better. Anybody else goes where he likes.
    /// </summary>
    bool WouldRather(long playerId, int level, int age, long buyer, DateOnly d)
    {
        if (AgreedOf(playerId) is not { Kind: AgreedKinds.Free } a || a.ToClubId == buyer) return true;
        var wage = Asks(playerId, Economy.Value(level, age), level, age, ContractOf(playerId)?.Wage ?? 0, staying: false, 0, buyer, d);
        return Prefers(playerId, level, age, a.FromClubId, (buyer, ClubStrength(buyer), wage), (a.ToClubId, ClubStrength(a.ToClubId), a.Wage));
    }
}
