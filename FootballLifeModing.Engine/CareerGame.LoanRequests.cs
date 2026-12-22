using Dapper;
using Microsoft.Data.Sqlite;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Clubs asking YOU for a player on loan (docs/loans.md).
//
// Every loan used to start with you. You could go and borrow somebody, or go and find a club to
// take one of yours, but nobody ever came and asked — so a promising eighteen-year-old sat in
// your reserves until you remembered he was there and went looking for a club yourself.
//
// Now they come. A club short in his position that would actually play him asks, and says what
// share of his wages it will pay; you answer yes or no. And, as with the transfer list, you can
// say a player is available, which is what turns one request a season into a steady trickle.
public sealed partial class CareerGame
{

    /// <summary>How long a club waits for your answer.</summary>
    const int LoanAskDays = 7;

    /// <summary>The shares a club will try, best for you first: it offers the most it can carry.</summary>
    static readonly int[] Shares = [100, 80, 60, 40, 25];

    internal sealed record LoanRequestRow(long Id, string Date, long PlayerId, long ClubId, long WageShare,
                                          string Status, string Expires);

    const string LoanRequestColumns = "id AS Id, date AS Date, player_id AS PlayerId, club_id AS ClubId, " +
                                      "wage_share AS WageShare, status AS Status, expires AS Expires";

    /// <param name="WageShare">What they will pay of his wages, as a percentage.</param>
    /// <param name="Offered">Whether you had said he could go out.</param>
    public sealed record LoanRequestView(long Id, long PlayerId, string Player, string Position, int Age, int Level,
                                         long Wage, long ClubId, string Club, string Where, int WageShare,
                                         string Date, string Expires, bool Offered);

    /// <param name="Offered">The players you have said can go out on loan, whether or not anybody has asked.</param>
    public sealed record LoanAskingView(IReadOnlyList<LoanRequestView> Requests, IReadOnlyList<SquadRow> Offered);

    // ---- saying he can go ----

    /// <summary>Says a player may go out on loan, which is what brings clubs to ask for him.</summary>
    public string OfferOnLoan(long playerId)
    {
        var c = Require();
        AtWork(c);
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        if (LoanOf(playerId) != null) throw new InvalidOperationException($"{p.Name} is already out on loan");
        _conn.Execute("INSERT OR IGNORE INTO career_loanable (player_id, listed) VALUES (@playerId, @day)",
            new { playerId, day = Iso(c.Date) });
        return $"{p.Name} is available for loan. Clubs short in his position will come and ask.";
    }

    /// <summary>Takes him back off the loan list.</summary>
    public string KeepHim(long playerId)
    {
        var c = Require();
        AtWork(c);
        _conn.Execute("DELETE FROM career_loanable WHERE player_id = @playerId", new { playerId });
        return $"{PlayerName(playerId)} is no longer available for loan.";
    }

    /// <summary>A player who has left, or gone out, is no longer yours to offer.</summary>
    internal void NotLoanable(long playerId, SqliteTransaction? tx = null) =>
        _conn.Execute("DELETE FROM career_loanable WHERE player_id = @playerId", new { playerId }, tx);

    // ---- what is on the table ----

    /// <summary>The clubs asking for one of yours, and the players you have said can go.</summary>
    public LoanAskingView LoanAsking()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return new LoanAskingView([], []);
        var squad = SquadList(club).ToDictionary(p => p.Id);
        var offered = _conn.Rows<long>("SELECT player_id FROM career_loanable").ToHashSet();
        var requests = _conn.Rows<LoanRequestRow>(
                $"SELECT {LoanRequestColumns} FROM career_loan_request WHERE status = 'open' ORDER BY id DESC")
            .Where(r => squad.ContainsKey(r.PlayerId))
            .Select(r =>
            {
                var p = squad[r.PlayerId];
                return new LoanRequestView(r.Id, p.Id, p.Name, p.Position, p.Age, p.Level, p.Wage, r.ClubId,
                    ClubName(r.ClubId), Whereabouts(r.ClubId).TrimStart(), (int)r.WageShare, r.Date, r.Expires,
                    offered.Contains(p.Id));
            })
            .ToList();
        return new LoanAskingView(requests,
            offered.Where(squad.ContainsKey).Select(id => squad[id]).OrderBy(p => p.Age).ToList());
    }

    /// <summary>Lets him go to the club that asked, on the terms it asked on.</summary>
    public LoanResult AcceptLoanRequest(long requestId)
    {
        var c = Require();
        var at = AtWork(c);
        var r = Request(requestId);
        if (r.Status != "open") throw new InvalidOperationException("that request is no longer open");
        var p = Player(r.PlayerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player any more");
        if (LoanOf(r.PlayerId) != null) throw new InvalidOperationException($"{p.Name} is already out on loan");
        var squad = Squad(at, c.Date);
        if (squad.Count <= LendFloor)
            return new LoanResult(false, $"Your squad is down to {squad.Count}; you cannot lend anyone out and still field a side.");

        var wage = ContractOf(r.PlayerId)?.Wage ?? Economy.Wage(p.Value);
        Lend(r.PlayerId, at, r.ClubId, wage, (int)r.WageShare, null, obligation: false, c.Date);
        Close(requestId, "accepted");
        var text = $"{p.Name} has gone to {ClubName(r.ClubId)} on loan until {Iso(LoanEnd(c.Date))}; "
                 + $"they pay {r.WageShare}% of his wages.";
        Send(c.Date, "transfer", $"{p.Name} out on loan", text, "player", r.PlayerId,
            data: MoveCard("loanOut", r.PlayerId, at, r.ClubId, c.Date, wage: wage, wageShare: (int)r.WageShare, until: Iso(LoanEnd(c.Date))));
        return new LoanResult(true, text);
    }

    /// <summary>
    /// Asks a club that wants one of yours on loan to pay more of his wages than it offered.
    /// <para>
    /// A request used to be take it or leave it: a club said 60% and 61% was not a thing you
    /// could say back. Now it has a ceiling of its own — what its wage budget actually leaves it
    /// room for, and how much it wants him — and between its opening offer and that ceiling it
    /// will move, a little at a time, until you have had the most it can carry or it gives up and
    /// looks elsewhere (docs/negotiation.md).
    /// </para>
    /// </summary>
    /// <param name="wageShare">The share of his wages you want them to pay.</param>
    public LoanResult CounterLoanRequest(long requestId, int wageShare)
    {
        var c = Require();
        AtWork(c);
        var r = Request(requestId);
        if (r.Status != "open") throw new InvalidOperationException("that request is no longer open");
        if (wageShare is < 0 or > 100) throw new ArgumentException("the share of his wages must be between 0 and 100");
        if (wageShare <= r.WageShare)
            throw new InvalidOperationException($"ask for more than the {r.WageShare}% {ClubName(r.ClubId)} already offered");
        var p = Player(r.PlayerId);

        // the talk is held in what YOU keep paying, because that is the number the club on the
        // other side wants high — and then everything about haggling runs the usual way round
        // they have already named a share before you said a word, so that first word is a round
        // they have spent: pushing them has to move them, or it is not a negotiation at all
        var talk = TalkOn(TalkKinds.LoanOut, r.PlayerId) ?? BeginTalk(TalkKinds.LoanOut, r.PlayerId, r.ClubId, requestId,
            100 - r.WageShare, Keenness(r, p), LoanGiveaway, requestId * 7 + 3, WhyTheyWantHim(r, p), c.Date,
            alreadySaid: 1);
        var (answer, keeps) = Push(talk, 100 - wageShare, c.Date);
        var theirs = 100 - keeps;

        switch (answer)
        {
            case Haggle.Agreed:
                _conn.Execute("UPDATE career_loan_request SET wage_share = @share WHERE id = @id",
                    new { id = requestId, share = wageShare });
                CloseTalk(TalkKinds.LoanOut, r.PlayerId);
                return new LoanResult(true,
                    $"{ClubName(r.ClubId)} will pay {wageShare}% of {p.Name}'s wages. Accept the request to send him.");
            case Haggle.Rejected:
            case Haggle.Countered:
                // whatever they say they can do, the request itself has to say it too: a screen
                // showing 40% beside a message quoting 57% is two different answers to one question
                var moved = theirs > r.WageShare;
                if (moved)
                    _conn.Execute("UPDATE career_loan_request SET wage_share = @share WHERE id = @id",
                        new { id = requestId, share = theirs });
                var text = answer == Haggle.Rejected
                    ? $"{ClubName(r.ClubId)} cannot pay anything like {wageShare}% of {p.Name}'s wages. "
                      + (moved ? $"They can go to {theirs}%, and pushing them again will send them elsewhere."
                               : $"They are at {theirs}% and that is the end of it.")
                    : moved
                        ? $"{ClubName(r.ClubId)} will not go to {wageShare}% of {p.Name}'s wages, but they raise their "
                          + $"offer to {theirs}%. {Capital(talk.Why)}."
                        : $"{ClubName(r.ClubId)} will not improve on {theirs}% of {p.Name}'s wages. {Capital(talk.Why)}.";
                if (moved)
                    Send(c.Date, "offer", $"{ClubName(r.ClubId)} improve their loan offer for {p.Name}", text, "player", p.Id,
                        data: LoanCard(r, theirs, "improved", c.Date));
                return new LoanResult(false, text, Seen(r.PlayerId, talk));
            default:
                Close(requestId, "withdrawn");
                var gone = $"{ClubName(r.ClubId)} will not pay {wageShare}% of {p.Name}'s wages. They have looked elsewhere.";
                Send(c.Date, "transfer", $"{ClubName(r.ClubId)} withdraw their loan request", gone, "player", p.Id,
                    data: LoanCard(r, r.WageShare, "withdrawn", c.Date));
                return new LoanResult(false, gone);
        }
    }

    /// <summary>
    /// How much more of his wages a club asking for him could be talked into: what its wage
    /// budget actually leaves it room for, against what it opened with. A club with nothing spare
    /// opened with everything it had, and no amount of asking invents money it does not have.
    /// </summary>
    double Keenness(LoanRequestRow r, PlayerCard p)
    {
        var wage = ContractOf(r.PlayerId)?.Wage ?? Economy.Wage(p.Value);
        var spare = _conn.ExecuteScalar<long?>(
            "SELECT max(0, wage_budget - wage_bill) FROM career_club WHERE club_id = @club", new { club = r.ClubId }) ?? 0;
        if (wage <= 0) return 0.5;
        // the most of his wages their budget would stand, against what they are offering now
        var could = Math.Clamp(spare * 100.0 / wage, 0, 100);
        var room = could - r.WageShare;
        // what they will keep paying, as a share of what they could be talked down to: room to
        // move IS the keenness, because a club with none cannot be moved however keen it is
        return Math.Clamp(room / 40.0, 0, 1) * (p.Age <= 20 ? 1.0 : 0.8);
    }

    /// <summary>The talk as it stands now, after this round of it.</summary>
    NegotiationView Seen(long playerId, TalkRow talk) => ViewOf(TalkOn(TalkKinds.LoanOut, playerId) ?? talk);

    string WhyTheyWantHim(LoanRequestRow r, PlayerCard p) =>
        p.Age <= 19 ? "they want a young player they can give a season to"
        : _conn.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @club", new { club = r.ClubId }) < BorrowFull - 4
            ? "they are short of players and need a body"
            : "they like him, but they have other options";

    /// <summary>Turns the club down. He stays where he is.</summary>
    public LoanResult DeclineLoanRequest(long requestId)
    {
        var r = Request(requestId);
        if (r.Status != "open") throw new InvalidOperationException("that request is no longer open");
        Close(requestId, "declined");
        return new LoanResult(true, $"You have turned {ClubName(r.ClubId)} down over {PlayerName(r.PlayerId)}.");
    }

    LoanRequestRow Request(long id) =>
        _conn.Rows<LoanRequestRow>($"SELECT {LoanRequestColumns} FROM career_loan_request WHERE id = @id", new { id })
            .FirstOrDefault() ?? throw new InvalidOperationException("no such request");

    void Close(long id, string status) =>
        _conn.Execute("UPDATE career_loan_request SET status = @status WHERE id = @id", new { id, status });

    // ---- who asks ----

    /// <summary>
    /// A Monday in a window: a club short in his position asks for a young player of yours who is
    /// not getting a game, or one you have said can go — that is what saying so is for. It only
    /// ever happens for a man who is not in your side, because a club asking for your best player
    /// would be asking for a transfer, not a loan. Each man is asked about once a window. It used
    /// to be a roll, one Monday in five (one in two for a man you offered), for one of them.
    /// </summary>
    internal void LoanRequests(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return;
        var rng = Seeded.Rng(c.Seed, 27, d.DayNumber);
        var squad = Squad(mine, d);
        if (squad.Count <= LendFloor) return;
        var strength = squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
        var asked = _conn.Rows<long>("SELECT player_id FROM career_loan_request WHERE status = 'open' OR date >= @since",
            new { since = SettlingSince(d) }).ToHashSet();
        var starts = Starts(d);
        var lent = _conn.Rows<long>("SELECT player_id FROM loan").ToHashSet();
        var offered = _conn.Rows<long>("SELECT player_id FROM career_loanable").ToHashSet();

        // a man who is not in your side: there is no age past which nobody would take him
        // (docs/world-market-plan.md, item 3), as the world's clubs lend their older men too
        var spare = squad
            .Where(p => p.Level <= strength - SurplusBelow)
            .Where(p => !asked.Contains(p.Id) && !lent.Contains(p.Id))
            .ToList();
        // one you have offered, or a young one who is not getting a game: a club that needs a man in
        // his position hears about him
        foreach (var pick in spare.Where(p => offered.Contains(p.Id)
                                              || p.Age <= LoanTerms.DevelopmentAge && starts.GetValueOrDefault(p.Id) < NotPlaying))
            AskFor(pick, d, rng);
    }

    /// <summary>The club short in his position that would pay the most of his wages asks for him, if there is one.</summary>
    void AskFor(SquadPlayer pick, DateOnly d, Random rng)
    {
        var wage = ContractOf(pick.Id)?.Wage ?? Economy.Wage(Economy.Value(pick.Level, pick.Age));
        // the club offers the most of his wages it can carry, which is the best answer you could
        // have got by going and asking yourself
        foreach (var share in Shares)
        {
            var takers = WhoWouldTake(pick.Id, pick.Level, pick.Age, pick.Position, wage, share, d);
            if (takers.Count == 0) continue;
            var club = takers[0];
            _conn.Execute("""
                INSERT INTO career_loan_request (date, player_id, club_id, wage_share, status, expires)
                VALUES (@date, @player, @club, @share, 'open', @expires)
                """, new { date = Iso(d), player = pick.Id, club, share, expires = Iso(d.AddDays(LoanAskDays)) });
            Send(d, "offer", $"{ClubName(club)} want {pick.Name} on loan",
                $"{ClubName(club)}{Whereabouts(club)} are short in his position and would take {pick.Name} until the "
                + $"end of the season, paying {share}% of his wages. He is {pick.Age} and not in your side; a season "
                + "of football would do him more good than a year of yours. Answer on Transfers → Loans within "
                + $"{LoanAskDays} days.",
                "player", pick.Id, Importance.Alert,
                data: new { card = "loan", requestId = _conn.ExecuteScalar<long>("SELECT last_insert_rowid()"), club = CardClubOf(club), player = CardPlayerOf(pick.Id, d), wageShare = share, wage,
                            by = Iso(d.AddDays(LoanAskDays)) });
            return;
        }
    }

    /// <summary>A request nobody answered. The club gives up and looks elsewhere.</summary>
    internal void ExpireLoanRequests(DateOnly day)
    {
        var late = _conn.Rows<LoanRequestRow>(
            $"SELECT {LoanRequestColumns} FROM career_loan_request WHERE status = 'open' AND expires < @day",
            new { day = Iso(day) });
        foreach (var r in late)
        {
            Close(r.Id, "expired");
            Send(day, "transfer", $"{ClubName(r.ClubId)} have looked elsewhere",
                 $"{ClubName(r.ClubId)} waited for an answer about {PlayerName(r.PlayerId)} and have taken somebody else.",
                 data: LoanCard(r, r.WageShare, "expired", day));
        }
    }
}
