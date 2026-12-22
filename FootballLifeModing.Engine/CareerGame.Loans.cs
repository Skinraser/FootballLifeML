using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// Loans (docs/loans.md). A loan moves player.club_id to the club he will play for, exactly as a
// transfer does, so squads, line-ups, fixtures, growth and the match engine need to know nothing
// about loans at all. What the loan row adds is who still owns him, when he goes back, what share
// of his wages each club pays, and what he may be bought for at the end of it.
//
// His contract stays with the club that owns him — he is still their player — which is why
// ContractOf and ContractsAt look for the owner rather than the club he is turning out for.
public sealed partial class CareerGame
{
    /// <summary>A club with this many players lends nobody out: it would be left unable to field a side.</summary>
    const int LendFloor = MinSquad + 2;
    /// <summary>A club with this many players borrows nobody.</summary>
    const int BorrowFull = 22;
    /// <summary>How far below his club's first eleven a player has to be before it will let him go out.</summary>
    const int SurplusBelow = 4;

    internal sealed record LoanRow(long PlayerId, long OwnerClubId, long ClubId, string Started, string Until,
                                   long WageShare, long? OptionFee, long Obligation, long? OptionTaken = null, long? OptionWage = null,
                                   long Fee = 0);

    const string LoanColumns = """
        player_id AS PlayerId, owner_club_id AS OwnerClubId, club_id AS ClubId, started AS Started, until AS Until,
        wage_share AS WageShare, option_fee AS OptionFee, obligation AS Obligation,
        option_taken AS OptionTaken, option_wage AS OptionWage, coalesce(fee, 0) AS Fee
        """;

    internal LoanRow? LoanOf(long playerId) =>
        _conn.Rows<LoanRow>($"SELECT {LoanColumns} FROM loan WHERE player_id = @playerId", new { playerId }).FirstOrDefault();

    /// <summary>The day a loan agreed today runs to: the end of the season being played.</summary>
    /// A loan agreed in June, in the summer window, runs through the season to come: it used to be
    /// read as the end of the season just finishing, and went back on 30 June a fortnight later.
    DateOnly LoanEnd(DateOnly d) => SeasonCalendar.End(d.Month >= 6 ? d.Year : d.Year - 1);

    /// <summary>The end of a loan to a club: the end of ITS season, 31 December in a calendar-year country.</summary>
    DateOnly LoanEnd(DateOnly d, long borrower) => OnCalendarYear(borrower) ? new DateOnly(d.Year, 12, 31) : LoanEnd(d);

    // ---- what you can do ----

    /// <summary>
    /// Borrows a player from his club until the end of the season. His club answers first — it
    /// will not let a man it relies on go, nor one it has no cover for — and then he does: a
    /// player only goes out on loan to play, so he wants a club where he would get a game.
    /// </summary>
    /// <param name="wageShare">The share of his wages you offer to pay, as a percentage.</param>
    /// <param name="optionFee">What you may buy him for when the loan ends, if his club agrees to one.</param>
    public LoanResult Borrow(long playerId, int wageShare, long? optionFee = null) => Borrow(playerId, wageShare, optionFee, OfferStep.Club);

    LoanResult Borrow(long playerId, int wageShare, long? optionFee, OfferStep step)
    {
        var c = Require();
        var at = AtWork(c);
        // the talk is any day; the move waits for a window (CareerGame.Agreed)
        if (wageShare is < 0 or > 100) throw new ArgumentException("the share of his wages must be between 0 and 100");
        var p = Player(playerId);
        if (p.Yours) throw new InvalidOperationException($"{p.Name} is already your player");
        NotAgreedYet(playerId, p.Name);
        if (p.Retired) throw new InvalidOperationException($"{p.Name} has retired");
        if (p.ClubId is not { } owner) throw new InvalidOperationException($"{p.Name} has no club to be loaned from; sign him instead");
        if (LoanOf(playerId) != null) throw new InvalidOperationException($"{p.Name} is already out on loan");
        var mine = Squad(at, c.Date);
        // full is a question about the FIRST TEAM, as it is for a signing (CareerGame.Market): a
        // club whose source data lists its youth and reserves as well — Brentford come with
        // sixty-five names — was told it was full on the first day and could never borrow anyone
        var xi = BestXi(at, mine).Strength;
        if (mine.Count(q => q.Level >= xi - FirstTeamBelow) >= BorrowFull)
            throw new InvalidOperationException("your squad is full; let someone go before you borrow anyone");

        var wage = ContractOf(playerId)?.Wage ?? Economy.Wage(p.Value);
        var money = Finance(at);
        var share = Economy.Round(wage * wageShare / 100.0);
        if (money.WageBill + Pending(at).Wages + share > money.WageBudget)
            throw new InvalidOperationException($"paying €{Money(share)} a week of his wages would take you over your wage budget");

        if (MovedThisWindow(playerId, c.Date))
            return Refused(playerId, p.Name, p.Club!, $"{p.Name} only joined {p.Club} in this window; they will not lend him until the next one.");
        if (Lends(owner, playerId, p.Level, p.Age, c.Date) is { } no) return Refused(playerId, p.Name, p.Club!, no);
        // he goes out to play: a club where he would sit on the bench is no use to him, and that
        // is his answer, not his club's, so it is settled before any money is discussed
        var position = PositionOf(playerId);
        if (mine.Count(q => q.Position == position && q.Level > p.Level) >= 2)
            return Refused(playerId, p.Name, p.Club!, $"{p.Name} wants to play, and he would not get a game with you.");

        // and now the share of his wages, which is a conversation rather than a threshold
        // (docs/negotiation.md): what they ask for is not always the least they would take
        if (Frozen(TalkKinds.Loan, playerId, c.Date) is { } cold)
        {
            var days = TalkCoolOff - (c.Date.DayNumber - DateOnly.Parse(cold.Touched).DayNumber);
            return new LoanResult(false,
                $"{p.Club} broke off talks over {p.Name} and will not discuss him again for {days} day{(days == 1 ? "" : "s")}.");
        }
        var (keen, why) = LendKeenness(owner, playerId, p.Level, p.Age, c.Date);
        var talk = BeginTalk(TalkKinds.Loan, playerId, owner, null, LoanTerms.WageShare(LendWhy(playerId, p.Age), p.Age, p.Level), keen,
            LoanGiveaway, playerId * 3 + 2, why, c.Date);
        if (step == OfferStep.Send)
        {
            if (optionFee is <= 0) throw new ArgumentException("an option to buy needs a fee");
            var due = Post(SentKinds.Loan, playerId, owner, 0, wage, 0, wageShare, optionFee, "club", AnswerDays(talk, 0, c.Date), c.Date);
            return new LoanResult(false, $"{p.Club} have your request.", ViewOf(talk), Iso(due));
        }
        var (answer, want) = Push(talk, wageShare, c.Date);
        if (answer != Haggle.Agreed)
        {
            var said = answer switch
            {
                Haggle.Rejected => $"{p.Club} will not let {p.Name} go for {wageShare}% of his wages. They want {want}%, "
                                 + $"and another offer like that will end it \u2014 {talk.Why}.",
                Haggle.Countered => $"{p.Club} want you to pay {want}% of {p.Name}'s wages"
                                  + (want < talk.Asking ? $", down from the {talk.Asking}% they opened at. " : ". ")
                                  + $"{Capital(talk.Why)}.",
                _ => $"{p.Club} have broken off talks over {p.Name}. They will not discuss him again for {TalkCoolOff} days.",
            };
            return Refused(playerId, p.Name, p.Club!, said, ViewOf(TalkOn(TalkKinds.Loan, playerId) ?? talk));
        }

        // and an option to buy him when it ends, if you asked for one: the fee is argued with his club
        // like any fee, in a talk of its own (docs/loans.md, "An option to buy")
        if (optionFee is { } option)
        {
            if (option <= 0) throw new ArgumentException("an option to buy needs a fee");
            if (Frozen(TalkKinds.LoanOption, playerId, c.Date) != null)
                return new LoanResult(false, $"{p.Club} will not talk about an option on {p.Name} for now. Ask for the loan without one.");
            var price = OptionPrice(owner, playerId, p.Level, p.Age, c.Date);
            var optionTalk = BeginTalk(TalkKinds.LoanOption, playerId, owner, null, price, keen,
                SellGiveaway, playerId * 3 + 1, why, c.Date);
            var (optionAnswer, optionWant) = Push(optionTalk, option, c.Date);
            if (optionAnswer != Haggle.Agreed)
            {
                var said = optionAnswer switch
                {
                    Haggle.Rejected => $"{p.Club} would lend {p.Name} for {wageShare}% of his wages, but not with an option to buy him "
                                     + $"for €{Money(option)}. They want €{Money(optionWant)}, and another offer like that will end it.",
                    Haggle.Countered => $"{p.Club} would lend {p.Name} for {wageShare}% of his wages, with an option to buy him "
                                      + $"for €{Money(optionWant)}" + (optionWant < optionTalk.Asking ? $", down from €{Money(optionTalk.Asking)}." : "."),
                    _ => $"{p.Club} have broken off talks over an option on {p.Name}. Ask for the loan without one, or come back "
                       + $"in {TalkCoolOff} days.",
                };
                return Refused(playerId, p.Name, p.Club!, said, ViewOf(TalkOn(TalkKinds.LoanOption, playerId) ?? optionTalk));
            }
            CloseTalk(TalkKinds.LoanOption, playerId);
        }

        CloseTalk(TalkKinds.Loan, playerId);
        if (WindowShut(c.Date))
        {
            var moves = Agree(playerId, owner, at, AgreedKinds.Loan, 0, wage, 0, null, null, wageShare, optionFee, false, c.Date);
            var waits = $"{p.Club} have agreed to lend you {p.Name}: he joins on {JoinsOn(moves)}, when the window opens, with you "
                       + $"paying {wageShare}% of his wages" + (optionFee is { } o ? $" and an option to buy him for €{Money(o)}." : ".");
            Send(c.Date, "transfer", $"{p.Name}: loan agreed", waits, "player", playerId);
            return new LoanResult(true, waits);
        }
        Lend(playerId, owner, at, wage, wageShare, optionFee, obligation: false, c.Date);
        var text = $"{p.Name} has joined on loan from {p.Club} until {Iso(LoanEnd(c.Date))}, with you paying {wageShare}% of his wages"
                 + (optionFee is { } agreed ? $" and an option to buy him for €{Money(agreed)} when it ends." : ".");
        Send(c.Date, "transfer", $"{p.Name} joins on loan", text, "player", playerId,
            data: MoveCard("loanIn", playerId, owner, at, c.Date, wage: wage, wageShare: wageShare, until: Iso(LoanEnd(c.Date))));
        return new LoanResult(true, text);
    }

    /// <summary>
    /// Sends one of your players out on loan: a club of the world that wants a player like him
    /// and would play him takes him until the end of the season. Returns who took him, or why
    /// nobody did.
    /// </summary>
    /// <param name="wageShare">The share of his wages you want the other club to pay.</param>
    public LoanResult SendOut(long playerId, int wageShare)
    {
        var c = Require();
        var at = AtWork(c);
        if (wageShare is < 0 or > 100) throw new ArgumentException("the share of his wages must be between 0 and 100");
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        NotAgreedYet(playerId, p.Name);
        if (LoanOf(playerId) != null) throw new InvalidOperationException($"{p.Name} is already out on loan");
        var mine = Squad(at, c.Date);
        if (mine.Count <= LendFloor)
            return new LoanResult(false, $"Your squad is down to {mine.Count}; you cannot lend anyone out and still field a side.");

        var wage = ContractOf(playerId)?.Wage ?? Economy.Wage(p.Value);
        var takers = WhoWouldTake(p.Id, p.Level, p.Age, PositionOf(playerId), wage, wageShare, c.Date);
        if (takers.Count == 0)
            return new LoanResult(false, $"No club will take {p.Name} on loan with you keeping {100 - wageShare}% of his wages.");
        var club = takers[0];
        if (WindowShut(c.Date))
        {
            var moves = Agree(playerId, at, club, AgreedKinds.Loan, 0, wage, 0, null, null, wageShare, null, false, c.Date);
            var agreed = $"{ClubName(club)} will take {p.Name} on loan from {JoinsOn(moves)}, when the window opens; they pay {wageShare}% of his wages.";
            Send(c.Date, "transfer", $"{p.Name}: loan agreed", agreed, "player", playerId);
            return new LoanResult(true, agreed);
        }
        Lend(playerId, at, club, wage, wageShare, null, obligation: false, c.Date);
        var text = $"{p.Name} has gone to {ClubName(club)} on loan until {Iso(LoanEnd(c.Date))}; they pay {wageShare}% of his wages.";
        Send(c.Date, "transfer", $"{p.Name} out on loan", text, "player", playerId,
            data: MoveCard("loanOut", playerId, at, club, c.Date, wage: wage, wageShare: wageShare, until: Iso(LoanEnd(c.Date))));
        return new LoanResult(true, text);
    }

    /// <summary>Brings one of your players back from his loan early. Only while a window is open.</summary>
    public LoanResult Recall(long playerId)
    {
        var c = Require();
        if (SeasonCalendar.Window(c.Date) == null) throw new InvalidOperationException("the transfer window is closed");
        var loan = LoanOf(playerId) ?? throw new InvalidOperationException("he is not out on loan");
        if (loan.OwnerClubId != AtWork(c)) throw new InvalidOperationException("he is not your player");
        var name = PlayerName(playerId);
        var at = ClubName(loan.ClubId);
        End(loan, c.Date, bought: false, outcome: LoanOutcomes.Recalled);
        var text = $"{name} has been recalled from his loan at {at}.";
        Send(c.Date, "transfer", $"{name} recalled", text, "player", playerId,
            data: MoveCard("recalled", playerId, loan.ClubId, loan.OwnerClubId, c.Date));
        return new LoanResult(true, text);
    }

    /// <summary>Your players out on loan, and the players you have in on loan.</summary>
    public LoansView Loans()
    {
        var c = Require();
        var rows = _conn.Rows<(long Player, string Name, long Level, string BirthDate, long Position, long Owner, string OwnerName,
                               long Club, string ClubName, string Until, long Share, long? Option, long? Taken, long Obligation)>($"""
            SELECT l.player_id, p.name, p.level, p.birth_date, p.registered_position, l.owner_club_id, o.name,
                   l.club_id, t.name, l.until, l.wage_share, l.option_fee, l.option_taken, l.obligation
            FROM loan l JOIN player p ON p.id = l.player_id JOIN club o ON o.id = l.owner_club_id JOIN club t ON t.id = l.club_id
            WHERE l.owner_club_id = @club OR l.club_id = @club
            ORDER BY p.name
            """, new { club = MyClub(c) });
        List<LoanView> Of(bool out_) => rows
            .Where(r => out_ ? r.Owner == MyClub(c) : r.Club == MyClub(c))
            .Select(r => new LoanView(r.Player, r.Name, Positions.Names[(int)r.Position], (int)r.Level,
                PlayerItem.AgeAt(r.BirthDate, c.Date), out_ ? r.ClubName : r.OwnerName, r.Until, (int)r.Share, r.Option,
                r.Taken is { } t ? t == 1 : null, r.Obligation != 0))
            .ToList();
        return new LoansView(Of(true), Of(false));
    }

    // ---- the deal itself ----

    /// <summary>
    /// Why a club will not lend a player out, or null when it will. It answers by its own reasons
    /// (Sim/LoanTerms.cs), as it does with the world's clubs: a young man outside its side goes out to
    /// play; an older one only when its plan has no place for him or it needs the money — there is
    /// no age past which nobody is lent, so a man of 28 his club wants off its bill can be borrowed.
    /// </summary>
    string? Lends(long owner, long playerId, int level, int age, DateOnly d)
    {
        var squad = Squad(owner, d);
        if (squad.Count <= LendFloor) return $"{ClubName(owner)} are too short of players to let anyone go.";
        var xi = squad.OrderByDescending(p => p.Level).Take(11).ToList();
        if (xi.Any(p => p.Id == playerId)) return $"{PlayerName(playerId)} is in {ClubName(owner)}'s side; they will not lend him out.";
        if (age <= LoanTerms.DevelopmentAge)
            return level > xi.Min(p => p.Level) - SurplusBelow / 2 ? $"{ClubName(owner)} count on {PlayerName(playerId)} and want him with them." : null;
        return LendWhy(playerId, age) == LendReason.Development
            ? $"{ClubName(owner)} have a place for {PlayerName(playerId)} in their plans; they lend out only the men they can do without."
            : null;
    }

    /// <summary>
    /// Why his club would let him go on loan, as far as you can be told: the money it is short of, a
    /// man its plan has no place for, or a young man to play (Sim/LoanTerms.cs). Read off its list.
    /// </summary>
    LendReason LendWhy(long playerId, int age) =>
        _conn.ExecuteScalar<string?>("SELECT reason FROM career_world_listed WHERE player_id = @playerId", new { playerId }) switch
        {
            ListingReasons.Money => LendReason.Money,
            ListingReasons.Surplus when age > LoanTerms.DevelopmentAge => LendReason.Relief,
            _ => LendReason.Development,
        };


    /// <summary>The clubs that would take this player on loan and give him a game.</summary>
    List<long> WhoWouldTake(long playerId, int level, int age, int position, long wage, int wageShare, DateOnly d)
    {
        var share = Economy.Round(wage * wageShare / 100.0);
        // a club that would play him: short of players, with nobody better in his position, and
        // able to pay its share of his wages. Its academy boys are not its squad. Clubs of the
        // world, best fit first: his own country before abroad, then the side nearest his level —
        // the first of them is the one that takes him (it used to be one of them at random)
        var mine = MyClub(Require()) ?? 0;
        var home = _conn.ExecuteScalar<long?>(
            "SELECT co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @mine", new { mine });
        return _conn.Rows<long>("""
            SELECT k.club_id FROM career_club k
            JOIN club c ON c.id = k.club_id JOIN competition co ON co.id = c.competition_id
            JOIN (SELECT club_id, count(*) AS held, avg(level) AS side,
                         sum(CASE WHEN registered_position = @position AND level >= @level THEN 1 ELSE 0 END) AS better
                  FROM player WHERE club_id IS NOT NULL AND coalesce(youth, 0) = 0 GROUP BY club_id) s ON s.club_id = c.id
            WHERE c.id <> @mine AND c.kind = 0
              AND s.held < @full AND s.better = 0
              AND k.wage_budget - k.wage_bill >= @share
              AND c.id NOT IN (SELECT club_id FROM loan)
            ORDER BY (co.nation_id IS @home) DESC, abs(s.side - @level), c.id
            LIMIT 40
            """, new { position, level, mine, home, full = BorrowFull, share }).ToList();
    }

    /// <summary>Puts a loan in place: he moves, the row is written, and both clubs' wage bills change.</summary>
    /// <param name="fee">What the borrower pays the owner for the loan, on the day (docs/loans.md, "The rest of the world").</param>
    void Lend(long playerId, long owner, long to, long wage, int wageShare, long? optionFee, bool obligation, DateOnly d,
              SqliteTransaction? outer = null, long fee = 0)
    {
        using var own = outer == null ? _conn.BeginTransaction() : null;
        var tx = outer ?? own!;
        var share = Economy.Round(wage * wageShare / 100.0);
        db.Update(Schemas.Player, playerId, new Dictionary<string, object?> { ["club_id"] = to }, "career", tx);
        _conn.Execute("""
            INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share, option_fee, obligation, fee)
            VALUES (@playerId, @owner, @to, @started, @until, @wageShare, @optionFee, @obligation, @fee)
            ON CONFLICT(player_id) DO UPDATE SET owner_club_id = excluded.owner_club_id, club_id = excluded.club_id,
                started = excluded.started, until = excluded.until, wage_share = excluded.wage_share,
                option_fee = excluded.option_fee, obligation = excluded.obligation, fee = excluded.fee
            """, new
            {
                playerId, owner, to, started = Iso(d), until = Iso(LoanEnd(d, to)), wageShare, optionFee,
                obligation = obligation ? 1 : 0, fee,
            }, tx);
        // a loan fee is paid on the day, through the books as a fee is, half of it to the lender's
        // transfer budget; no transfer row, because he has not been sold (CareerGame.Finances, MoveMoney)
        if (fee > 0) MoveMoney(owner, to, fee, 0, 0, (fee / 2, 0L), tx);
        _conn.Execute("DELETE FROM career_lineup WHERE player_id = @playerId", new { playerId }, tx);
        AddToWageBill(to, share, tx);
        AddToWageBill(owner, -share, tx);
        own?.Commit();
    }

    /// <summary>How a loan ended, as <c>loan_past</c> keeps it.</summary>
    internal static class LoanOutcomes
    {
        public const string Returned = "returned", Recalled = "recalled", Option = "option", Obligation = "obligation";
    }

    /// <summary>The loan, kept once it is over: who, where, when, and how it ended.</summary>
    void KeepPast(LoanRow loan, DateOnly d, string outcome, SqliteTransaction? tx = null) =>
        _conn.Execute("""
            INSERT INTO loan_past (player_id, owner_club_id, club_id, started, ended, wage_share, option_fee, obligation, outcome, fee)
            VALUES (@PlayerId, @OwnerClubId, @ClubId, @Started, @ended, @WageShare, @OptionFee, @Obligation, @outcome, @Fee)
            """, new { loan.PlayerId, loan.OwnerClubId, loan.ClubId, loan.Started, ended = Iso(d), loan.WageShare,
                       loan.OptionFee, loan.Obligation, outcome, loan.Fee }, tx);

    /// <summary>A loan is over: he goes back, or the club he was at buys him.</summary>
    void End(LoanRow loan, DateOnly d, bool bought, SqliteTransaction? outer = null, string outcome = LoanOutcomes.Returned)
    {
        var wage = ContractOf(loan.PlayerId)?.Wage
                   ?? Economy.Wage(Economy.Value(LevelOf(loan.PlayerId), AgeOf(loan.PlayerId, d)));
        var share = Economy.Round(wage * loan.WageShare / 100.0);
        if (bought && loan.OptionFee is { } fee)
        {
            // he is bought by the club he spent the season at: the loan ends and a transfer is made
            KeepPast(loan, d, loan.Obligation != 0 ? LoanOutcomes.Obligation : LoanOutcomes.Option);
            _conn.Execute("DELETE FROM loan WHERE player_id = @player", new { player = loan.PlayerId });
            AddToWageBill(loan.ClubId, -share);
            AddToWageBill(loan.OwnerClubId, share);
            var squad = Squad(loan.ClubId, d);
            var level = LevelOf(loan.PlayerId);
            var age = AgeOf(loan.PlayerId, d);
            var rng = Seeded.Rng(Require().Seed, 25, loan.PlayerId);
            var status = StatusIn(squad, loan.PlayerId, level, age);
            Move(loan.PlayerId, loan.OwnerClubId, loan.ClubId, fee,
                loan.OptionWage ?? Asks(loan.PlayerId, Economy.Value(level, age), level, age, wage, staying: false, 0, loan.ClubId, d),
                Contracts.Years(age, status), status,
                Contracts.ReleaseClause(Economy.Value(level, age), status), d);
            return;
        }
        using var own = outer == null ? _conn.BeginTransaction() : null;
        var tx = outer ?? own!;
        db.Update(Schemas.Player, loan.PlayerId, new Dictionary<string, object?> { ["club_id"] = loan.OwnerClubId }, "career", tx);
        KeepPast(loan, d, outcome, tx);
        _conn.Execute("DELETE FROM loan WHERE player_id = @player", new { player = loan.PlayerId }, tx);
        _conn.Execute("DELETE FROM career_lineup WHERE player_id = @player", new { player = loan.PlayerId }, tx);
        AddToWageBill(loan.ClubId, -share, tx);
        AddToWageBill(loan.OwnerClubId, share, tx);
        own?.Commit();
    }

    /// <summary>
    /// Every loan that has run its course goes back to the club that owns the player. Run from
    /// the summer (CareerGame.People), before anything counts a squad for the new season.
    /// </summary>
    public int ReturnLoans(DateOnly d)
    {
        var over = _conn.Rows<LoanRow>($"SELECT {LoanColumns} FROM loan WHERE until <= @day", new { day = Iso(d) })
            .Where(l => Turning(l.ClubId)).ToList();
        var mine = Current is { } now ? MyClub(now) : null;
        foreach (var loan in over)
            End(loan, d, bought: loan.OptionFee != null
                                 && (loan.Obligation != 0 || loan.OptionTaken == 1
                                     // a club of the world answers its option on the day: you answered yours (TakeOption)
                                     || loan.ClubId != mine && loan.OptionTaken == null && TakesOption(loan, d)));
        if (Current is { } c && MyClub(c) is { } at && over.FirstOrDefault(l => l.OwnerClubId == at) != null)
            Send(d, "transfer", "Loans end",
                $"{over.Count(l => l.OwnerClubId == at)} of your players are back from their loans: " +
                string.Join(", ", over.Where(l => l.OwnerClubId == at).Select(l => PlayerName(l.PlayerId))) + ".", importance: Importance.Stop,
                data: PeopleCard("neutral", over.Where(l => l.OwnerClubId == at)
                    .Select(l => (l.PlayerId, (long?)l.ClubId, (string?)$"back from {ClubName(l.ClubId)}", (int?)null)), d));
        return over.Count;
    }

    // ---- the rest of the world ----

    /// <summary>How many of a club's men are within <see cref="FirstTeamBelow"/> of its eleven.</summary>
    static int FirstTeam(Trader club)
    {
        if (club.Squad.Count == 0) return 0;
        var eleven = club.Squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
        return club.Squad.Count(p => p.Level >= eleven - FirstTeamBelow);
    }

    // ---- what the rest of the career needs to know ----

    /// <summary>
    /// What each club pays of the wages of the players on loan at it, and what it still pays of
    /// the wages of the ones it has sent out. A loan splits a wage; this is how the split lands
    /// on the two clubs' bills (docs/economy.md).
    /// </summary>
    internal List<(long PlayerId, long Owner, long Club, double Share)> LoanShares() =>
        _conn.Rows<(long Player, long Owner, long Club, long Share)>("SELECT player_id, owner_club_id, club_id, wage_share FROM loan")
            .Select(l => (l.Player, l.Owner, l.Club, l.Share / 100.0)).ToList();

    void AddToWageBill(long club, long by, SqliteTransaction? tx = null) =>
        _conn.Execute("""
            UPDATE career_club SET wage_bill = max(0, wage_bill + @by),
                                   running_cost = max(0, wage_bill + @by) * @running / 100
            WHERE club_id = @club
            """, new { club, by, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);

    int PositionOf(long playerId) =>
        (int)_conn.ExecuteScalar<long>("SELECT registered_position FROM player WHERE id = @playerId", new { playerId });

    int LevelOf(long playerId) => (int)_conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @playerId", new { playerId });

    int AgeOf(long playerId, DateOnly d) =>
        PlayerItem.AgeAt(_conn.ExecuteScalar<string>("SELECT birth_date FROM player WHERE id = @playerId", new { playerId }), d);

    string PlayerName(long playerId) =>
        _conn.ExecuteScalar<string>("SELECT name FROM player WHERE id = @playerId", new { playerId });

    LoanResult Refused(long playerId, string name, string club, string why, NegotiationView? talk = null)
    {
        Send(Require().Date, "transfer", $"Loan refused: {name}", why, "player", playerId,
            data: MoveCard("loanRefused", playerId, _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId }),
                           MyClub(Require()), Require().Date));
        return new LoanResult(false, why, talk);
    }
}
