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
    /// <summary>The oldest a player a club will take on loan: a loan is for a young man's football.</summary>
    const int LoanAge = 23;
    /// <summary>How far below his club's first eleven a player has to be before it will let him go out.</summary>
    const int SurplusBelow = 4;
    /// <summary>The chance, on a day of a window its country trades, that a club sends a player out.</summary>
    const double LendChance = 0.22;

    internal sealed record LoanRow(long PlayerId, long OwnerClubId, long ClubId, string Started, string Until,
                                   long WageShare, long? OptionFee, long Obligation);

    const string LoanColumns = """
        player_id AS PlayerId, owner_club_id AS OwnerClubId, club_id AS ClubId, started AS Started, until AS Until,
        wage_share AS WageShare, option_fee AS OptionFee, obligation AS Obligation
        """;

    internal LoanRow? LoanOf(long playerId) =>
        _conn.Rows<LoanRow>($"SELECT {LoanColumns} FROM loan WHERE player_id = @playerId", new { playerId }).FirstOrDefault();

    /// <summary>The day a loan agreed today runs to: the end of the season being played.</summary>
    DateOnly LoanEnd(DateOnly d) => SeasonCalendar.End(d.Month >= 7 ? d.Year : d.Year - 1);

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
    public LoanResult Borrow(long playerId, int wageShare, long? optionFee = null)
    {
        var c = Require();
        var at = AtWork(c);
        if (SeasonCalendar.Window(c.Date) == null) throw new InvalidOperationException("the transfer window is closed");
        if (wageShare is < 0 or > 100) throw new ArgumentException("the share of his wages must be between 0 and 100");
        var p = Player(playerId);
        if (p.Yours) throw new InvalidOperationException($"{p.Name} is already your player");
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
        if (money.WageBill + share > money.WageBudget)
            throw new InvalidOperationException($"paying €{Money(share)} a week of his wages would take you over your wage budget");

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
        var talk = BeginTalk(TalkKinds.Loan, playerId, owner, null, WageShareWanted(p.Age, p.Level), keen,
            LoanGiveaway, playerId * 3 + 2, why, c.Date);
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

        CloseTalk(TalkKinds.Loan, playerId);
        Lend(playerId, owner, at, wage, wageShare, optionFee, obligation: false, c.Date);
        var text = $"{p.Name} has joined on loan from {p.Club} until {Iso(LoanEnd(c.Date))}, with you paying {wageShare}% of his wages.";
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
        if (SeasonCalendar.Window(c.Date) == null) throw new InvalidOperationException("the transfer window is closed");
        if (wageShare is < 0 or > 100) throw new ArgumentException("the share of his wages must be between 0 and 100");
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        if (LoanOf(playerId) != null) throw new InvalidOperationException($"{p.Name} is already out on loan");
        var mine = Squad(at, c.Date);
        if (mine.Count <= LendFloor)
            return new LoanResult(false, $"Your squad is down to {mine.Count}; you cannot lend anyone out and still field a side.");

        var wage = ContractOf(playerId)?.Wage ?? Economy.Wage(p.Value);
        var takers = WhoWouldTake(p.Id, p.Level, p.Age, PositionOf(playerId), wage, wageShare, c.Date);
        if (takers.Count == 0)
            return new LoanResult(false, $"No club will take {p.Name} on loan with you keeping {100 - wageShare}% of his wages.");
        var club = takers[Seeded.Rng(c.Seed, 24, playerId * 1000 + c.Date.DayNumber).Next(takers.Count)];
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
        End(loan, c.Date, bought: false);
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
                               long Club, string ClubName, string Until, long Share, long? Option)>($"""
            SELECT l.player_id, p.name, p.level, p.birth_date, p.registered_position, l.owner_club_id, o.name,
                   l.club_id, t.name, l.until, l.wage_share, l.option_fee
            FROM loan l JOIN player p ON p.id = l.player_id JOIN club o ON o.id = l.owner_club_id JOIN club t ON t.id = l.club_id
            WHERE l.owner_club_id = @club OR l.club_id = @club
            ORDER BY p.name
            """, new { club = MyClub(c) });
        List<LoanView> Of(bool out_) => rows
            .Where(r => out_ ? r.Owner == MyClub(c) : r.Club == MyClub(c))
            .Select(r => new LoanView(r.Player, r.Name, Positions.Names[(int)r.Position], (int)r.Level,
                PlayerItem.AgeAt(r.BirthDate, c.Date), out_ ? r.ClubName : r.OwnerName, r.Until, (int)r.Share, r.Option))
            .ToList();
        return new LoansView(Of(true), Of(false));
    }

    // ---- the deal itself ----

    /// <summary>Why a club will not lend a player out, or null when it will.</summary>
    string? Lends(long owner, long playerId, int level, int age, DateOnly d)
    {
        var squad = Squad(owner, d);
        if (squad.Count <= LendFloor) return $"{ClubName(owner)} are too short of players to let anyone go.";
        if (age > LoanAge) return $"{ClubName(owner)} will only let their younger players go out on loan.";
        var xi = squad.OrderByDescending(p => p.Level).Take(11).ToList();
        if (xi.Any(p => p.Id == playerId)) return $"{PlayerName(playerId)} is in {ClubName(owner)}'s side; they will not lend him out.";
        if (level > xi.Min(p => p.Level) - SurplusBelow / 2) return $"{ClubName(owner)} count on {PlayerName(playerId)} and want him with them.";
        return null;
    }

    /// <summary>The least a club will let a player's wages be covered for: the better he is, the more it wants paid.</summary>
    static int WageShareWanted(int age, int level) => Math.Clamp(30 + (level - 55) * 2 + (23 - age) * -2, 20, 90);

    /// <summary>The clubs that would take this player on loan and give him a game.</summary>
    List<long> WhoWouldTake(long playerId, int level, int age, int position, long wage, int wageShare, DateOnly d)
    {
        var share = Economy.Round(wage * wageShare / 100.0);
        // a club that would play him: short of players, with nobody better in his position, and
        // able to pay its share of his wages. Its academy boys are not its squad. Clubs of the world, in his own country first.
        return _conn.Rows<long>("""
            SELECT k.club_id FROM career_club k
            JOIN club c ON c.id = k.club_id
            JOIN (SELECT club_id, count(*) AS held,
                         sum(CASE WHEN registered_position = @position AND level >= @level THEN 1 ELSE 0 END) AS better
                  FROM player WHERE club_id IS NOT NULL AND coalesce(youth, 0) = 0 GROUP BY club_id) s ON s.club_id = c.id
            WHERE c.competition_id IS NOT NULL AND c.id <> @mine AND c.kind = 0
              AND s.held < @full AND s.better = 0
              AND k.wage_budget - k.wage_bill >= @share
              AND c.id NOT IN (SELECT club_id FROM loan)
            LIMIT 40
            """, new { position, level, mine = MyClub(Require()) ?? 0, full = BorrowFull, share }).ToList();
    }

    /// <summary>Puts a loan in place: he moves, the row is written, and both clubs' wage bills change.</summary>
    void Lend(long playerId, long owner, long to, long wage, int wageShare, long? optionFee, bool obligation, DateOnly d,
              SqliteTransaction? outer = null)
    {
        using var own = outer == null ? _conn.BeginTransaction() : null;
        var tx = outer ?? own!;
        var share = Economy.Round(wage * wageShare / 100.0);
        db.Update(Schemas.Player, playerId, new Dictionary<string, object?> { ["club_id"] = to }, "career", tx);
        _conn.Execute("""
            INSERT INTO loan (player_id, owner_club_id, club_id, started, until, wage_share, option_fee, obligation)
            VALUES (@playerId, @owner, @to, @started, @until, @wageShare, @optionFee, @obligation)
            ON CONFLICT(player_id) DO UPDATE SET owner_club_id = excluded.owner_club_id, club_id = excluded.club_id,
                started = excluded.started, until = excluded.until, wage_share = excluded.wage_share,
                option_fee = excluded.option_fee, obligation = excluded.obligation
            """, new
            {
                playerId, owner, to, started = Iso(d), until = Iso(LoanEnd(d, to)), wageShare, optionFee,
                obligation = obligation ? 1 : 0,
            }, tx);
        _conn.Execute("DELETE FROM career_lineup WHERE player_id = @playerId", new { playerId }, tx);
        AddToWageBill(to, share, tx);
        AddToWageBill(owner, -share, tx);
        own?.Commit();
    }

    /// <summary>A loan is over: he goes back, or the club he was at buys him.</summary>
    void End(LoanRow loan, DateOnly d, bool bought, SqliteTransaction? outer = null)
    {
        var wage = ContractOf(loan.PlayerId)?.Wage
                   ?? Economy.Wage(Economy.Value(LevelOf(loan.PlayerId), AgeOf(loan.PlayerId, d)));
        var share = Economy.Round(wage * loan.WageShare / 100.0);
        if (bought && loan.OptionFee is { } fee)
        {
            // he is bought by the club he spent the season at: the loan ends and a transfer is made
            _conn.Execute("DELETE FROM loan WHERE player_id = @player", new { player = loan.PlayerId });
            AddToWageBill(loan.ClubId, -share);
            AddToWageBill(loan.OwnerClubId, share);
            var squad = Squad(loan.ClubId, d);
            var level = LevelOf(loan.PlayerId);
            var age = AgeOf(loan.PlayerId, d);
            var rng = Seeded.Rng(Require().Seed, 25, loan.PlayerId);
            var status = StatusIn(squad, loan.PlayerId, level, age);
            Move(loan.PlayerId, loan.OwnerClubId, loan.ClubId, fee,
                Contracts.Demand(Economy.Value(level, age), status, wage, staying: false, age, scale: PayScale(loan.ClubId)), Contracts.Years(age, rng), status,
                Contracts.ReleaseClause(Economy.Value(level, age), rng), d);
            return;
        }
        using var own = outer == null ? _conn.BeginTransaction() : null;
        var tx = outer ?? own!;
        db.Update(Schemas.Player, loan.PlayerId, new Dictionary<string, object?> { ["club_id"] = loan.OwnerClubId }, "career", tx);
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
        foreach (var loan in over) End(loan, d, bought: loan.Obligation != 0 && loan.OptionFee != null);
        if (Current is { } c && MyClub(c) is { } at && over.FirstOrDefault(l => l.OwnerClubId == at) != null)
            Send(d, "transfer", "Loans end",
                $"{over.Count(l => l.OwnerClubId == at)} of your players are back from their loans: " +
                string.Join(", ", over.Where(l => l.OwnerClubId == at).Select(l => PlayerName(l.PlayerId))) + ".", importance: Importance.Stop,
                data: PeopleCard("neutral", over.Where(l => l.OwnerClubId == at)
                    .Select(l => (l.PlayerId, (long?)l.ClubId, (string?)$"back from {ClubName(l.ClubId)}", (int?)null)), d));
        return over.Count;
    }

    // ---- the rest of the world ----

    /// <summary>
    /// A country's clubs lend their surplus youngsters out, to clubs of the same country that are
    /// short of players and would play them. Run from <see cref="TradeIn"/>, off the squads it has
    /// already read, so a country's loans cost no queries of their own beyond the deals made.
    /// </summary>
    void LoansIn(List<Trader> traders, Dictionary<long, long> at, Dictionary<long, int> held, HashSet<long> sold, DateOnly d, long seed)
    {
        var onLoan = _conn.Rows<long>("SELECT player_id FROM loan").ToHashSet();
        var borrowed = _conn.Rows<long>("SELECT club_id FROM loan").ToHashSet();
        foreach (var club in traders)
        {
            var rng = Seeded.Rng(seed, 23, club.Club * 100_000 + d.DayNumber);
            if (rng.NextDouble() >= LendChance) continue;
            if (held.GetValueOrDefault(club.Club) <= LendFloor) continue;
            var xi = club.Squad.OrderByDescending(p => p.Level).Take(11).ToList();
            if (xi.Count < 11) continue;
            var cut = xi.Min(p => p.Level) - SurplusBelow;
            var surplus = club.Squad
                .Where(p => p.Age <= LoanAge && p.Level <= cut && !sold.Contains(p.Id) && !onLoan.Contains(p.Id))
                .OrderBy(p => p.Level).FirstOrDefault();
            if (surplus == null) continue;

            var taker = traders.FirstOrDefault(t =>
                t.Club != club.Club && !borrowed.Contains(t.Club)
                && held.GetValueOrDefault(t.Club) < BorrowFull
                && t.Squad.All(q => q.Position != surplus.Position || q.Level < surplus.Level)
                && t.Squad.Count >= 11);
            if (taker == null) continue;

            var wage = Economy.Wage(Economy.Value(surplus.Level, surplus.Age));
            var share = WageShareWanted(surplus.Age, surplus.Level);
            if (taker.Squad.Sum(p => Economy.Wage(Economy.Value(p.Level, p.Age))) + Economy.Round(wage * share / 100.0) > taker.Wage) continue;

            Lend(surplus.Id, club.Club, taker.Club, wage, share, null, obligation: false, d);
            onLoan.Add(surplus.Id);
            borrowed.Add(taker.Club);
            sold.Add(surplus.Id);
            held[club.Club] = held.GetValueOrDefault(club.Club) - 1;
            held[taker.Club] = held.GetValueOrDefault(taker.Club) + 1;
            at[surplus.Id] = taker.Club;
            club.Squad.Remove(surplus);
            taker.Squad.Add(surplus);
            // a loan moves a man between two squads exactly as a transfer does, so what is
            // remembered about both of them is wrong from here on. It used to be left standing,
            // and a club that lent or borrowed today kept the line cover it had this morning for
            // every country that traded after it — it could refuse to sell a man it could spare,
            // or sell one it could not (CareerGame.WorldMarket, Forget).
            Forget(club);
            Forget(taker);
        }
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
