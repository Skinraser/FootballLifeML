using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The transfer market: moving a player, the other clubs' signings, and their bids for your players.
public sealed partial class CareerGame
{
    /// <summary>A club with this many first-team players buys nobody.</summary>
    const int FullSquad = 30;
    /// <summary>
    /// How far under a club's XI a player can be and still count as first team. Sources list
    /// whole clubs (NewLife: youth and reserves too), so a plain head count says every squad is full.
    /// </summary>
    const int FirstTeamBelow = 12;
    /// <summary>How long a bid for one of your players waits for an answer.</summary>
    const int OfferDays = 7;

    /// <summary>The season a contract signed on this day counts from: June is already the summer of the next one.</summary>
    static int ContractSeason(DateOnly d) => d.Month >= 6 ? d.Year : d.Year - 1;

    /// <summary>
    /// A player joins <paramref name="to"/>: his club, a new contract, the fee paid (half of it
    /// added to the seller's transfer budget), and every list he was on brought up to date.
    /// </summary>
    void Move(long playerId, long? from, long to, long fee, long wage, int years, string status, long? releaseClause, DateOnly d,
              DealTerms? terms = null)
    {
        var c = Require();
        // a favourite of your supporters, read while he is still in the squad to be weighed (docs/fans.md)
        var favourite = from is { } seller && seller != to ? FavouriteLeaving(playerId, seller, d) : null;
        // and a man coming in, as they see him before he is part of the squad he joins
        var arriving = SigningSeen(playerId, from, to, fee, wage, d);
        Moved(playerId, from, to, fee, wage, years, status, releaseClause, d, c, terms);
        if (favourite != null) FansAfterDeparture(favourite, fee, free: false, d, to);
        if (arriving != null) FansOnSigning(arriving, d);
        // and what the paper makes of it: a record fee, one of yours sold, a homecoming (CareerGame.Paper)
        TransferNews(playerId, from, to, fee, d);
        // and a saga of yours that this ends (CareerGame.Rumours)
        SagaMoved(playerId, from, to, d);
    }

    void Moved(long playerId, long? from, long to, long fee, long wage, int years, string status, long? releaseClause, DateOnly d, Row c,
               DealTerms? terms = null)
    {
        // what the selling club owes the one it had him from, out of what it made on him (CareerGame.DealClauses)
        var shares = from is { } sold ? SharesDue(playerId, sold, fee) : [];
        // what changes hands today; the rest of a fee paid over seasons is written down below
        var today = terms?.Now(fee) ?? fee;
        var kept = Math.Max(0, today - shares.Sum(s => s.Money));
        // what of the fee reaches the seller's budgets: half, to transfers, unless it is your club
        // and you have said otherwise (CareerGame.MoneyRule). Read before the move's transaction opens.
        var toBudgets = from is { } selling && selling == MyClub(c) && kept > 0 ? SaleToBudgets(selling, kept) : (kept / 2, 0L);
        using var tx = _conn.BeginTransaction();
        // what he was on before he moved, which is what comes off his old club's wage bill
        // (a man with no contract is on what his place in his squad would pay, as his club's bill has him: Uncontracted)
        var oldWage = _conn.ExecuteScalar<long?>("SELECT wage FROM contract WHERE player_id = @playerId", new { playerId }, tx)
                      ?? (from is { } was ? Uncontracted(playerId, was, d, tx) : 0);
        db.Update(Schemas.Player, playerId, new Dictionary<string, object?> { ["club_id"] = to }, "career", tx);
        // sold is sold: he comes off the transfer list with the move (docs/selling.md), and
        // everything anybody was still arguing about him is over (docs/negotiation.md)
        Unlisted(playerId, tx);
        CloseTalks(playerId, tx);
        SignContract(playerId, to, wage, years, status, ContractSeason(d), d, releaseClause, tx);
        // a player from a league the career does not keep the books of has no potential yet: he
        // gets the one he would have been given there (EnsurePeople), so his card shows a range
        if (to == c.ClubId
            && _conn.ExecuteScalar<long>("SELECT count(*) FROM player_growth WHERE player_id = @playerId", new { playerId }, tx) == 0
            && _conn.Rows<(long Level, string BirthDate)>("SELECT level, birth_date FROM player WHERE id = @playerId", new { playerId }, tx)
                   .FirstOrDefault() is { BirthDate: not null } me)
            _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@playerId, @potential, @level)",
                new { playerId, potential = PotentialOf(playerId, (int)me.Level, PlayerItem.AgeAt(me.BirthDate, d), from), level = me.Level }, tx);
        _conn.Execute("""
            INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee, level)
            VALUES (@date, @playerId, @from, @to, @fee, (SELECT level FROM player WHERE id = @playerId))
            """,
            new { date = Iso(d), playerId, from, to, fee }, tx);
        MoveMoney(from, to, today, wage, oldWage, toBudgets, tx);
        if (from is { } seller && terms is { Plain: false }) WriteClauses(playerId, seller, to, fee, years, terms, d, tx);
        if (to == c.ClubId) _conn.Execute("DELETE FROM shortlist WHERE player_id = @playerId", new { playerId }, tx);
        if (from == c.ClubId) _conn.Execute("DELETE FROM career_lineup WHERE player_id = @playerId", new { playerId }, tx);
        _conn.Execute("UPDATE transfer_offer SET status = 'gone' WHERE player_id = @playerId AND status = 'pending'", new { playerId }, tx);
        // he had agreed to go somewhere when his contract ended, and has gone now instead (CareerGame.PreContracts)
        _conn.Execute("DELETE FROM transfer_agreed WHERE player_id = @playerId AND kind = @free", new { playerId, free = AgreedKinds.Free }, tx);
        tx.Commit();
        if (shares.Count > 0) PayShares(shares, fee, d);
    }

    (long Balance, long Transfer, long Wage) Budgets(long clubId) => _conn.Rows<(long, long, long)>(
        "SELECT balance, transfer_budget, wage_budget FROM career_club WHERE club_id = @clubId", new { clubId }).FirstOrDefault();

    // ---- the other clubs ----

    /// <summary>
    /// A Monday in a window: some of the league's other clubs try to sign a player, where their
    /// squad is thin or else anywhere. A deal they want with you becomes a bid in your inbox.
    /// </summary>
    void Market(DateOnly d)
    {
        var c = Require();
        var squads = Squads(c.CompetitionId, d);
        var deals = new List<BoughtDeal>();
        ReadPoorForm(d);
        foreach (var (club, squad) in squads)
        {
            if (club == MyClub(c) || IsLowerSide(club)) continue;
            var rng = Seeded.Rng(c.Seed, 8, club * 100_000 + d.DayNumber);
            // a line of his shape without the starters it needs puts him in the market whatever the
            // day, and it is that line he goes for (Sim/LineCover.cs)
            var lines = LineCover.Short(squad.Select(p => (p.Position, p.Level)).ToList(),
                Formations.ByName(ShapeOf(club)));
            if (squad.Count(p => p.Position == Positions.GK) < MinKeepers) lines.Insert(0, LineCover.Keeper);
            var strength = BestXi(club, squad).Strength;
            var firstTeam = squad.Where(p => p.Level >= strength - FirstTeamBelow).ToList();
            // no line short: it goes in only with a reason of its own, as the world's clubs do — too
            // few senior men, a starter playing poorly, or a hole in its eleven (CareerGame.WindowPlan).
            // It used to go one Monday in five whatever its squad looked like
            if (lines.Count == 0 && firstTeam.Count < FullSquad && !LeagueReason(club, squad, strength)) continue;
            // a full squad still plans ahead: for a man of its side who is going with nobody to take
            // his place, and, now and then, for a boy who will one day start (as out in the world:
            // CareerGame.WorldMarket, Successor and the young the market buys for what they will be)
            if (lines.Count == 0 && firstTeam.Count >= FullSquad)
            {
                if (LeagueSuccessor(club, squad, d) is { } going)
                {
                    var replacing = TryBuy(club, squad, LineCover.PositionsOf(going.Line, Formations.ByName(ShapeOf(club))), d, rng, going.Level - SuccessorBelow);
                    if (replacing != null) deals.Add(replacing);
                }
                else if (squad.Count(p => p.Age <= TalentAge && PotentialOf(p.Id, p.Level, p.Age, club) >= strength - TalentShort) < TalentsHeld
                         && TryBuy(club, squad, StyleOf(club).Wants.Keys.ToArray(), d, rng, talent: true) is { } boy)
                    deals.Add(boy);
                continue;
            }
            // what his shape is short of, worst first: a manager who plays five at the back is in
            // the market for defenders, one who plays wingers is in the market for wingers
            var needs = Needs(club, firstTeam).OrderByDescending(n => n.Value).Select(n => n.Key).ToArray();
            var usual = needs.Length > 0
                ? needs.Take(2).ToArray()
                : [MostWanted(StyleOf(club))];
            // the line it is short of first; nobody to be had there, and it shops as it otherwise would
            var deal = lines.Count > 0 ? TryBuy(club, squad, LineCover.PositionsOf(lines[0], Formations.ByName(ShapeOf(club))), d, rng) : null;
            if (deal == null && (lines.Count == 0 || firstTeam.Count < FullSquad)) deal = TryBuy(club, squad, usual, d, rng);
            if (deal != null) deals.Add(deal);
        }
        if (deals.Count > 0)
            Send(d, "news", "Transfer news", string.Join(" ", deals.Select(x => x.Text)),
                data: new { card = "deals", deals = deals.Select(x => new
                {
                    player = CardPlayerOf(x.Player, d), from = x.From is { } f ? CardClubOf(f) : null, to = CardClubOf(x.To), fee = x.Fee,
                    yourLeague = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @id", new { id = x.To }) == c.CompetitionId,
                }).ToList() });
        // a club that wants one of yours and can pay his release clause does, and need not ask you
        PayClauses(d);
        BidForYours(d, squads);
        // and somebody comes in for one of the players you have put up for sale, which happens
        // a good deal more often than a bid out of the blue (docs/selling.md)
        BidsForListed(d);
        // and somebody asks for one of your young players on loan, which until now nobody ever
        // did: every loan began with you (docs/loans.md)
        LoanRequests(d);
    }

    /// <summary>
    /// Whether a club of your league with every line covered has something on its list for the
    /// window: too few senior men, a starter playing poorly, a place in its eleven far below the
    /// rest, or an old side (CareerGame.WindowPlan).
    /// </summary>
    bool LeagueReason(long club, List<SquadPlayer> squad, double strength)
    {
        if (squad.Count < WorldShortSquad) return true;
        var shape = Formations.ByName(ShapeOf(club));
        var lines = squad.Select(p => (p.Position, p.Level)).ToList();
        var starting = LineCover.StartingMen(squad.Select(p => (p.Id, p.Position, p.Level)), shape);
        if (starting.Any(_poorForm.ContainsKey)) return true;
        if (WeakestGap(lines, shape, strength) >= WeakSpotGap) return true;
        var eleven = squad.Where(p => starting.Contains(p.Id)).ToList();
        return eleven.Count >= 11 && eleven.Average(p => p.Age) >= OldSide;
    }

    /// <summary>How many of the interested clubs are in the hat; the best of them, by the size of club.</summary>
    const int Suitors = 12;

    /// <summary>
    /// Now and then a club bids for one of your players. It is drawn from the WHOLE WORLD, not
    /// only your own league: a good player at a club in a small country was previously invisible
    /// to everybody outside it, and the one thing every career of that kind ends in — somebody
    /// bigger coming for your best player — could not happen at all.
    ///
    /// The world is read through the two things it already keeps a row a club for: how strong
    /// its side is (career_strength) and what it has to spend (career_club). No squad is loaded,
    /// so looking at twelve thousand clubs costs one indexed query rather than twelve thousand.
    /// </summary>
    void BidForYours(DateOnly d, Dictionary<long, List<SquadPlayer>> squads)
    {
        var c = Require();
        var rng = Seeded.Rng(c.Seed, 10, d.DayNumber);
        if (MyClub(c) is not { } mine || !squads.TryGetValue(mine, out var yours)) return;
        var pending = _conn.Rows<long>("SELECT player_id FROM transfer_offer WHERE status = 'pending'").ToHashSet();
        var lent = _conn.Rows<long>("SELECT player_id FROM loan UNION SELECT player_id FROM career_clause_paid WHERE status = 'open' UNION SELECT player_id FROM transfer_agreed WHERE kind <> 'free'").ToHashSet();
        var wanted = yours.Where(p => !pending.Contains(p.Id) && !lent.Contains(p.Id)).ToList();
        if (wanted.Count == 0) return;

        // a club will look at a player from three levels below its own eleven to five above it,
        // so the clubs that could want ANY of yours sit in one band of strength
        var lo = wanted.Min(p => p.Level) - 5;
        var hi = wanted.Max(p => p.Level) + 3;
        var able = _conn.Rows<(long Club, double Strength, long Budget)>("""
            SELECT s.club_id, s.strength, k.transfer_budget
            FROM career_strength s JOIN career_club k ON k.club_id = s.club_id
            JOIN club c ON c.id = s.club_id
            WHERE s.strength BETWEEN @lo AND @hi AND s.club_id <> @mine
              AND c.kind = 0 AND c.parent_club_id IS NULL AND c.competition_id IS NOT NULL
            """, new { lo, hi, mine });
        if (able.Count == 0) return;

        var bids = able
            .SelectMany(b => wanted
                .Where(p => p.Level >= b.Strength - 3 && p.Level <= b.Strength + 5)
                .Where(p => b.Budget >= Economy.Value(p.Level, p.Age) * 0.9)
                .Select(p => (b.Club, b.Strength, Player: p)))
            .ToList();
        if (bids.Count == 0) return;
        // the biggest clubs that want somebody are the ones that come, which is why a player
        // worth the Premier League's attention does not get a bid from a village side instead
        // — and, between them, a younger man before an older one (AgeWeight). Then a club bids only
        // with a reason: he would start for it, in a line it is short of or as a clear step up on
        // the man he would replace (UpgradeGain) — and not for a man it was turned down for
        // already this window. It used to be a roll, one Monday in seven, whoever he was
        var since = SettlingSince(d);
        var turned = _conn.Rows<(long Player, long Buyer)>(
            "SELECT player_id, buyer_club_id FROM transfer_offer WHERE date >= @since AND status IN ('rejected', 'expired', 'withdrawn')",
            new { since }).ToHashSet();
        (long Club, double Strength, SquadPlayer Player)? pick = null;
        foreach (var x in bids.OrderByDescending(x => x.Strength - AgeWeight(x.Player.Age, x.Player.Position)).Take(Suitors * 3))
        {
            if (turned.Contains((x.Player.Id, x.Club))) continue;
            if (!HasReason(x.Club, x.Player.Position, x.Player.Level, d)) continue;
            if (!WouldRather(x.Player.Id, x.Player.Level, x.Player.Age, x.Club, d)) continue;
            pick = x;
            break;
        }
        if (pick is not { } chosen) return;
        var (buyer, _, player) = chosen;
        // what he is worth to them, for the time left on his deal (FeeValue)
        var value = FeeValue(Economy.Value(player.Level, player.Age), ContractOf(player.Id)?.Ends, d);
        // what it bids: what he is worth to it, by how much it wants him (TransferRules.Opening), a
        // little under it as an opening bid. It used to be a random nine tenths to a quarter over
        var days = SeasonCalendar.ShutsNext(d).DayNumber - d.DayNumber;
        var bid = Economy.Round(TransferRules.Opening(value, needed: true, days, Budgets(buyer).Transfer) * 0.95);
        if (bid > Budgets(buyer).Transfer) return;
        _conn.Execute("""
            INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires) VALUES (@date, @player, @buyer, @bid, 'pending', @expires)
            """, new { date = Iso(d), player = player.Id, buyer, bid, expires = Iso(OfferExpires(d)) });
        var offerId = _conn.ExecuteScalar<long>("SELECT last_insert_rowid()");
        var parts = BidInParts(offerId, buyer, bid);
        Send(d, "offer", $"{ClubName(buyer)} bid for {player.Name}",
            $"{ClubName(buyer)}{Whereabouts(buyer)} offer €{Money(bid)}{InParts(bid, parts, d)} for {player.Name} (valued at €{Money(value)}). "
            + AnswerBy(d),
            "player", player.Id, Importance.Alert,
            data: new { card = "bid", offerId, buyer = CardClubOf(buyer), player = CardPlayerOf(player.Id, d), fee = bid, value,
                        asking = (long?)null, by = Iso(OfferExpires(d)) });
    }

    /// <summary>
    /// Where a club plays, for a bid that may have come from anywhere: its league, and its
    /// country too when that is not your own. Empty for a club of your own division, which needs
    /// no introduction.
    /// </summary>
    string Whereabouts(long club)
    {
        var c = Current;
        var row = _conn.Rows<(long? Competition, string? League, string? Nation)>("""
            SELECT cl.competition_id, co.name, n.name FROM club cl
            LEFT JOIN competition co ON co.id = cl.competition_id
            LEFT JOIN nation n ON n.id = cl.nation_id
            WHERE cl.id = @club
            """, new { club }).FirstOrDefault();
        if (row.League == null) return "";
        if (c != null && row.Competition == c.CompetitionId) return "";
        var mine = c == null ? null : _conn.ExecuteScalar<string?>(
            "SELECT n.name FROM club cl JOIN nation n ON n.id = cl.nation_id WHERE cl.id = @club", new { club = c.ClubId });
        return row.Nation != null && row.Nation != mine
            ? $" of the {row.League} in {row.Nation}"
            : $" of the {row.League}";
    }

    /// <summary>Whether a club can let this man go and keep every line of its shape covered.</summary>
    bool Spare(long player, long club)
    {
        var squad = _conn.Rows<(long Id, long Position, long Level)>(
            "SELECT id, registered_position, level FROM player WHERE club_id = @club AND youth = 0", new { club });
        var me = squad.FirstOrDefault(x => x.Id == player);
        if (me.Id == 0) return true;
        if (me.Position == Positions.GK && squad.Count(x => x.Position == Positions.GK) <= MinKeepers) return false;
        return LineCover.CanSpare(squad.Select(x => ((int)x.Position, (int)x.Level)).ToList(), Formations.ByName(ShapeOf(club)),
            (int)me.Position, (int)me.Level);
    }

    /// <summary>One club's go at a player of a line, around its own level and within its budget. Returns the news, if it signed one.</summary>
    /// <param name="least">The least a man will do: a departing starter's level, less a little (League successor).</param>
    /// <param name="talent">Buying for what he will be: a boy of 21 or under whose ceiling is the club's eleven.</param>
    BoughtDeal? TryBuy(long buyer, List<SquadPlayer> squad, int[] positions, DateOnly d, Random rng, int? least = null, bool talent = false)
    {
        var c = Require();
        var strength = BestXi(buyer, squad).Strength;
        var money = Budgets(buyer);
        var bill = WageBill(buyer, squad);
        var style = StyleOf(buyer);
        // the lines it is short of starters in, which is a reason to have back a man it sold
        var short_ = LineCover.Short(squad.Select(x => (x.Position, x.Level)).ToList(), Formations.ByName(ShapeOf(buyer))).ToHashSet();
        var forShortLine = positions.Any(x => short_.Contains(LineCover.Of(x)));
        // home and abroad are one market, as for the world's clubs: abroad it knows the men in the
        // countries its scouts work in and the famous, and a man from abroad is worth what its way
        // makes of him (CareerGame.ClubWays, docs/home-and-abroad-plan.md)
        if (_ways.Count == 0) ReadClubWays(d);
        if (_foreigners.Count == 0) ReadForeigners();
        var homeNation = c.CompetitionId is var comp ? _conn.ExecuteScalar<long?>("SELECT nation_id FROM competition WHERE id = @comp", new { comp }) : null;
        double AwayOf(Candidate p) => p.Club == null || p.Nation == homeNation ? 0 : AwayCostFor(buyer, p.Age, p.Nation);
        var lowest = talent ? (int)strength - 12 : least ?? (int)strength - 3;
        var candidates = OnTheMarket(positions, lowest, (int)strength + 5, buyer, d, homeNation)
            // a man from abroad has to clear its bar by what he costs it, not only be in its band
            .Where(p => talent || p.Level - AwayOf(p) * ClubWay.AtTheBar >= lowest)
            .Where(p => !talent || p.Age <= TalentAge && PotentialOf(p.Id, p.Level, p.Age, p.Club) >= strength - TalentShort)
            // and a keeper only from a club that can spare him (CareerGame.Youth, MinKeepers)
            // and only a man his club can spare: not one whose line it would leave short of starters,
            // nor a keeper it has only two of (Sim/LineCover.cs)
            .Where(p => p.Club is not { } from || Spare(p.Id, from))
            // nor a man who has moved in this window: he is left to settle, as out in the world (SettlingSince)
            .Where(p => p.Club == null || _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM transfer WHERE player_id = @id AND date >= @since", new { id = p.Id, since = SettlingSince(d) }) == 0)
            // nor a man it sold lately, unless there is a reason to have him back (BuyBackReason)
            .Where(p => _conn.Rows<(long Id, long? Level)>("""
                    SELECT id, level FROM transfer WHERE from_club_id = @buyer AND player_id = @id AND date >= @since
                    ORDER BY date DESC LIMIT 1
                    """, new { buyer, id = p.Id, since = Iso(d.AddYears(-BuyBackYears)) }).FirstOrDefault() is not { Id: > 0 } sold
                        || BuyBackReason(sold.Level, p.Level, free: p.Club == null,
                                         wantedForLine: forShortLine && p.Level >= strength - LineCover.StarterBelow))
            // his level is most of it, but what the manager makes of him decides between players
            // of a level: pace for the counter-attacker, a head for the man who plays it long
            // and his age: an older man is less likely to be the one, never ruled out (AgeWeight)
            .OrderByDescending(p => p.Level + style.Fit(p.Level, p.Age, p.Abilities) - AgeWeight(p.Age, p.Position) - AwayOf(p)).Take(6).ToList();
        if (candidates.Count == 0) return null;

        // the best fit: it used to be two of this manager's draws, the earlier taken
        var p = candidates[0];
        var value = Economy.Value(p.Level, p.Age);
        var status = StatusIn(squad, p.Id, p.Level, p.Age);
        // what it offers him a week, and whether he will come for it at all (CareerGame.Wishes)
        var wage = WageOffered(p.Id, p.Level, value, status, p.Club == null ? 0 : ContractOf(p.Id)?.Wage ?? 0, money.Wage - bill, p.Age,
            p.Club == null ? MonthsFree(p.Id, d) : 0, buyer, d);
        if (bill + wage > money.Wage) return null;
        if (!Goes(p.Id, p.Level, p.Age, strength, wage, p.Club, buyer).Goes) return null;
        var years = Contracts.Years(p.Age, status);
        var clause = Contracts.ReleaseClause(value, status);

        if (p.Club == null)
        {
            Move(p.Id, null, buyer, 0, wage, years, status, clause, d);
            return new BoughtDeal($"{ClubName(buyer)} sign {p.Name} on a free.", p.Id, null, buyer, 0);
        }
        // your players come up in BidForYours, as bids for you to answer
        if (p.Club == c.ClubId) return null;

        // a club at the floor does not sell: it would be left unable to field a side
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @club", new { club = p.Club.Value }) <= MinSquad) return null;
        // the fee is on what he is worth for the time left on his deal (FeeValue); his wages above are not
        var worth = FeeValue(value, ContractOf(p.Id)?.Ends, d);
        var fee = TransferRules.Opening(worth, needed: forShortLine || least != null, SeasonCalendar.ShutsNext(d).DayNumber - d.DayNumber, money.Transfer);
        var (answer, asking) = TransferRules.Answer(fee, worth, KeyPlayer(p.Club.Value, p.Id, d));
        if (AtHisClause(p.Id, asking, money.Transfer) is { } inFull) fee = inFull;
        else if (answer == OfferAnswer.Countered && asking <= money.Transfer) fee = asking;
        else if (answer != OfferAnswer.Accepted)
        {
            // his club kept him from a move he may have wanted (CareerGame.Suitors)
            Turned(p.Id, p.Club.Value, buyer, wage, d);
            return null;
        }
        if (fee > money.Transfer) return null;
        var from = ClubName(p.Club.Value);
        Move(p.Id, p.Club, buyer, fee, wage, years, status, clause, d);
        return new BoughtDeal($"{ClubName(buyer)} sign {p.Name} from {from} for €{Money(fee)}.", p.Id, p.Club, buyer, fee);
    }

    /// <summary>A signing the world made, as the news tells it and as its card draws it.</summary>
    sealed record BoughtDeal(string Text, long Player, long? From, long To, long Fee);

    /// <summary>
    /// The man of a league club's side it is about to lose with nobody to replace him: going at the
    /// end of a deal he has not renewed, let go when he asked, held from a move he wanted, or old
    /// enough that he soon will be — as out in the world (Successor).
    /// </summary>
    Going? LeagueSuccessor(long club, List<SquadPlayer> squad, DateOnly d)
    {
        var shape = Formations.ByName(ShapeOf(club));
        var starting = LineCover.StartingMen(squad.Select(p => (p.Id, p.Position, p.Level)), shape);
        var going = _conn.Rows<long>("""
            SELECT k.player_id FROM contract k
            LEFT JOIN career_renewal r ON r.player_id = k.player_id AND r.club_id = k.club_id AND r.contract_ends = k.ends
            WHERE k.club_id = @club AND k.ends <= @year AND coalesce(r.answer, '') <> @signed
            UNION SELECT player_id FROM career_suitor WHERE club_id = @club
            UNION SELECT player_id FROM career_world_request WHERE club_id = @club AND granted = 1
            """, new { club, year = Iso(d.AddYears(1)), signed = RenewalAnswers.Signed }).ToHashSet();
        foreach (var p in squad.Where(p => starting.Contains(p.Id)).OrderByDescending(p => p.Level))
        {
            if (!going.Contains(p.Id) && p.Age < (p.Position == Positions.GK ? KeeperGoing : OutfieldGoing)) continue;
            var line = LineCover.Of(p.Position);
            var covered = squad.Any(q => q.Id != p.Id && !starting.Contains(q.Id) && LineCover.Of(q.Position) == line
                                         && (q.Level >= p.Level - SuccessorBelow
                                             || q.Age <= TalentAge + 2 && PotentialOf(q.Id, q.Level, q.Age, club) >= p.Level));
            if (!covered) return new Going(line, p.Level);
        }
        return null;
    }

    /// <summary>A player another club could sign, with what he is good at, so a manager can weigh him.</summary>
    readonly record struct Candidate(long Id, string Name, long? Club, int Level, int Age, PlayerAbilities? Abilities, int Position, long? Nation);

    /// <summary>
    /// Who is there to be had: of these positions, around this level, not already being bid for or
    /// out on loan. The abilities come with them because that is what tells two players of the same
    /// level apart, and which of them a manager wants depends on the manager (CareerGame.Managers).
    /// </summary>
    /// <param name="home">The buyer's country: abroad it is shown only the men where its scouts work, and the famous.</param>
    List<Candidate> OnTheMarket(int[] positions, int lo, int hi, long buyer, DateOnly d, long? home)
    {
        var countries = _network.TryGetValue(FamilyRoot(buyer), out var set) ? set.Keys.ToList() : [];
        using var r = _conn.ExecuteReader($"""
            SELECT p.id, p.name, p.club_id, p.level, p.birth_date, {AbilityColumns}, p.registered_position, co.nation_id
            FROM player p LEFT JOIN player_growth g ON g.player_id = p.id
            LEFT JOIN club cl ON cl.id = p.club_id LEFT JOIN competition co ON co.id = cl.competition_id
            WHERE p.registered_position IN @positions AND p.level BETWEEN @lo AND @hi AND coalesce(g.retired, 0) = 0
              AND p.youth = 0
              AND (p.club_id IS NULL OR p.club_id <> @buyer)
              AND p.id NOT IN (SELECT player_id FROM transfer_offer WHERE status = 'pending')
              AND p.id NOT IN (SELECT player_id FROM loan) AND p.id NOT IN (SELECT player_id FROM transfer_agreed)
              AND (p.club_id IS NULL OR co.nation_id IS @home OR p.level >= @famous OR co.nation_id IN @countries)
            ORDER BY p.level DESC, p.id LIMIT 200
            """, new { positions, lo, hi, buyer, home, famous = KnownAbroad, countries });
        var list = new List<Candidate>();
        var values = new int[Schemas.Abilities.Length];
        while (r.Read())
        {
            for (var i = 0; i < values.Length; i++) values[i] = r.IsDBNull(5 + i) ? 0 : r.GetInt32(5 + i);
            list.Add(new Candidate(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.GetInt32(3),
                PlayerItem.AgeAt(r.GetString(4), d),
                // a player with nothing recorded is judged on his level and his age (as in Players)
                values.All(a => a >= 40) ? PlayerAbilities.From(values) : null,
                r.GetInt32(5 + values.Length), r.IsDBNull(6 + values.Length) ? null : r.GetInt64(6 + values.Length)));
        }
        return list;
    }

    // ---- bids for your players ----

    public List<OfferView> Offers()
    {
        var c = Require();
        return _conn.Rows<(long Id, string Date, long Player, string Name, long Buyer, string BuyerName, long Fee, string Expires, long Level, string BirthDate)>("""
            SELECT o.id, o.date, o.player_id, p.name, o.buyer_club_id, b.name, o.fee, o.expires, p.level, p.birth_date
            FROM transfer_offer o JOIN player p ON p.id = o.player_id JOIN club b ON b.id = o.buyer_club_id
            WHERE o.status = 'pending' AND p.club_id = @club ORDER BY o.date DESC
            """, new { club = MyClub(c) })
            .Select(o => new OfferView(o.Id, o.Date, o.Player, o.Name, o.Buyer, o.BuyerName, o.Fee,
                FeeValue(Economy.Value((int)o.Level, PlayerItem.AgeAt(o.BirthDate, c.Date)), ContractOf(o.Player)?.Ends, c.Date), o.Expires,
                // what the crowd would make of it, when he is one of theirs (docs/fans.md)
                MyClub(c) is { } mine ? FansOnSelling(o.Player, mine, c.Date, o.Buyer) : null,
                TermsKept(TermsOf.Bid, o.Id)))
            .ToList();
    }

    /// <summary>Takes a bid: he joins the bidding club, and the fee is yours.</summary>
    public string AcceptOffer(long offerId)
    {
        var c = Require();
        var o = OpenOffer(offerId, c);
        return Sell(o, o.Fee, offerId, c, o.Terms);
    }

    /// <summary>
    /// Asks a bidding club for more than it offered, and gives you its answer: it pays, it puts
    /// something more on the table, or it walks away and the bid is gone (TransferRules.Counter).
    ///
    /// Before this there were two buttons, accept and reject, and a club's first bid was its last
    /// word: a side offering well under what he was worth could only be turned down, never asked
    /// to think again.
    /// </summary>
    /// <param name="fee">What you want for him, which has to be more than they have offered.</param>
    /// <param name="ask">
    /// The terms you want with it: the seasons they pay over and your share of the profit when they sell
    /// him on (CareerGame.DealClauses). Left out, the terms of their bid stand.
    /// </param>
    public CounterResult CounterOffer(long offerId, long fee, DealTerms? ask = null)
    {
        var c = Require();
        var o = OpenOffer(offerId, c);
        var bid = o.Terms ?? DealTerms.None;
        // what a buyer pays only if something happens is for you to offer when you buy, not to ask for here
        var terms = new DealTerms(ask?.Seasons ?? bid.Seasons, SellOn: ask?.SellOn ?? bid.SellOn);
        terms.Check();
        if (fee < o.Fee || (fee == o.Fee && terms == bid))
            throw new InvalidOperationException($"ask for more than the €{Money(o.Fee)} {o.Buyer} have already offered");

        // everything in what it costs them: a share of the next sale is money to them, and a year's
        // wait is money saved
        var outlook = OutlookFor(o.PlayerId, o.BuyerId, o.BuyerId, 4, c.Date);
        long Cost(long f, DealTerms t) => f - DealCounting.WaitLoss(f, t, outlook.Need) + DealCounting.SellOnWorth(t.SellOn, f, outlook);
        var (asked, offered) = (Cost(fee, terms), Cost(o.Fee, bid));
        if (asked <= offered)
            throw new InvalidOperationException($"that is no more than {o.Buyer} have already offered, for the longer they would have to pay it");
        // what they can lay out this season is a limit of its own
        var (answer, settled) = terms.Now(fee) > Budgets(o.BuyerId).Transfer ? (BidAnswer.WalkedAway, o.Fee)
            : TransferRules.Counter(asked, offered, CeilingFor(o, c));
        // back from what it costs them to the fee they would name with those terms
        if (answer == BidAnswer.Paid) settled = fee;
        else if (answer == BidAnswer.Improved)
        {
            settled = Economy.Round((long)(fee * (settled / (double)asked)));
            if (settled <= o.Fee && terms == bid) answer = BidAnswer.WalkedAway;
        }
        switch (answer)
        {
            case BidAnswer.Paid:
                return new CounterResult("paid", settled, Sell(o, settled, offerId, c, terms));
            case BidAnswer.Improved:
                _conn.Execute("UPDATE transfer_offer SET fee = @settled WHERE id = @offerId AND status = 'pending'",
                    new { settled, offerId });
                KeepTerms(TermsOf.Bid, offerId, terms);
                var gives = terms.SellOn > bid.SellOn ? $" They would give you {terms.SellOn}% of the profit when they sell him on." : "";
                var raised = settled > o.Fee
                    ? $"{o.Buyer} will not go to €{Money(fee)} for {o.Player}, but they raise their bid to €{Money(settled)}{InParts(settled, terms, c.Date)}.{gives}"
                    : $"{o.Buyer} will not go to €{Money(fee)} for {o.Player} on those terms: with them, they offer €{Money(settled)}{InParts(settled, terms, c.Date)}.{gives}";
                // an ordinary message, not an alert: you are in the room when they say it, and a
                // dialog telling you what you have just been told — after you have sold him — is noise
                Send(c.Date, "offer", $"{o.Buyer} raise their bid for {o.Player}", raised, "player", o.PlayerId,
                    data: BidCard(o, settled, fee, "raised", c.Date));
                return new CounterResult("improved", settled, raised);
            default:
                _conn.Execute("UPDATE transfer_offer SET status = 'withdrawn' WHERE id = @offerId AND status = 'pending'", new { offerId });
                var gone = $"{o.Buyer} will not pay €{Money(fee)} for {o.Player}{(terms == bid ? "" : " on those terms")}. They have withdrawn their bid.";
                Send(c.Date, "offer", $"{o.Buyer} withdraw their bid for {o.Player}", gone, "player", o.PlayerId,
                    data: BidCard(o, o.Fee, fee, "withdrawn", c.Date));
                return new CounterResult("withdrawn", o.Fee, gone);
        }
    }

    /// <summary>What a buyer counts a share of the next sale at, for the popup as you change it.</summary>
    public long CountBidShare(long offerId, long fee, int sellOn)
    {
        var c = Require();
        var o = OpenOffer(offerId, c);
        return DealCounting.SellOnWorth(sellOn, fee, OutlookFor(o.PlayerId, o.BuyerId, o.BuyerId, 4, c.Date));
    }

    /// <summary>
    /// A club for which the fee is more than half of what it has to spend asks to pay it over two
    /// seasons: it has the rest of its window still to do.
    /// </summary>
    DealTerms? BidInParts(long offerId, long buyer, long bid)
    {
        if (bid * 2 <= Budgets(buyer).Transfer) return null;
        var parts = new DealTerms(Seasons: 2);
        KeepTerms(TermsOf.Bid, offerId, parts);
        return parts;
    }

    /// <summary>", €7M now and €4M on 1 July": how a fee is paid, when it is not all at once.</summary>
    static string InParts(long fee, DealTerms? t, DateOnly d)
    {
        if (t is not { Seasons: > 1 }) return "";
        return $" (€{Money(t.Now(fee))} now, €{Money(t.Part(fee))} " + (t.Seasons == 2 ? $"on 1 July {ContractSeason(d) + 1})" : $"every 1 July after that, {(t.Seasons == 3 ? "twice" : "3 times")})");
    }

    /// <summary>
    /// The most this club would go to for this player: how much he would improve their side, his
    /// age, what they have to spend, how late in the window it is, and the club's own appetite,
    /// drawn once per bid so asking again does not reroll it (TransferRules.Ceiling).
    /// </summary>
    long CeilingFor(OfferView o, Row c)
    {
        var p = Player(o.PlayerId);
        var strength = BestXi(o.BuyerId, Squad(o.BuyerId, c.Date)).Strength;
        var daysLeft = SeasonCalendar.WindowEnds(c.Date) is { } ends ? Math.Max(0, ends.DayNumber - c.Date.DayNumber) : 0;
        return TransferRules.Ceiling(o.Value, Budgets(o.BuyerId).Transfer, p.Level, (int)Math.Round(strength), p.Age, daysLeft);
    }

    /// <summary>The bid as it stands, with the two things that stop any answer to it being possible.</summary>
    OfferView OpenOffer(long offerId, Row c)
    {
        // a bid can be answered any day: out of a window the sale is agreed and made when one opens
        return Offers().FirstOrDefault(x => x.Id == offerId) ?? throw new InvalidOperationException("that bid is no longer open");
    }

    /// <summary>He goes for this fee, which is what was bid or what they were talked up to.</summary>
    string Sell(OfferView o, long fee, long offerId, Row c, DealTerms? terms = null)
    {
        var club = AtWork(c);
        var buyerSquad = Squad(o.BuyerId, c.Date);
        var p = Player(o.PlayerId);
        var status = StatusIn(buyerSquad, p.Id, p.Level, p.Age);
        var rng = Seeded.Rng(c.Seed, 9, offerId);
        var wage = Asks(p.Id, p.Value, p.Level, p.Age, p.Contract?.Wage ?? 0, staying: false, 0, o.BuyerId, c.Date);
        if (WindowShut(c.Date))
        {
            _conn.Execute("UPDATE transfer_offer SET status = 'accepted' WHERE id = @offerId", new { offerId });
            var moves = Agree(p.Id, club, o.BuyerId, AgreedKinds.Transfer, fee, wage, Contracts.Years(p.Age, status), status,
                Contracts.ReleaseClause(p.Value, status), null, null, false, c.Date, terms);
            var agreed = $"{p.Name} will join {o.Buyer} for €{Money(fee)}{InParts(fee, terms, c.Date)} on {JoinsOn(moves)}, when the window opens.";
            Send(c.Date, "transfer", $"{p.Name}: sale agreed", agreed, "player", p.Id);
            return agreed;
        }
        Move(p.Id, club, o.BuyerId, fee, wage, Contracts.Years(p.Age, status), status, Contracts.ReleaseClause(p.Value, status), c.Date, terms);
        var text = $"{p.Name} has joined {o.Buyer} for €{Money(fee)}{InParts(fee, terms, c.Date)}.";
        Send(c.Date, "transfer", $"{p.Name} sold", text, "player", p.Id, data: MoveCard("sold", p.Id, club, o.BuyerId, c.Date, fee: fee));
        return text;
    }

    public void RejectOffer(long offerId)
    {
        var c = Require();
        var o = Offers().FirstOrDefault(x => x.Id == offerId);
        if (_conn.Execute("UPDATE transfer_offer SET status = 'rejected' WHERE id = @offerId AND status = 'pending'", new { offerId }) == 0)
            throw new InvalidOperationException("that bid is no longer open");
        if (o != null && MyClub(c) is { } mine) TurnedYours(o.PlayerId, mine, o.BuyerId, c.Date);
    }

    /// <summary>
    /// You said no to a bid for one of your players, or let it lapse: what the bidding club would
    /// have paid him is what he weighs the move by (CareerGame.Suitors).
    /// </summary>
    void TurnedYours(long playerId, long club, long buyer, DateOnly d)
    {
        var p = Player(playerId);
        var status = StatusIn(Squad(buyer, d), p.Id, p.Level, p.Age);
        Turned(playerId, club, buyer, Asks(p.Id, p.Value, p.Level, p.Age, p.Contract?.Wage ?? 0, staying: false, 0, buyer, d), d);
    }

    /// <summary>The last day a bid made on this date can be answered: a week, or the window's
    /// last day when it shuts sooner, since every bid lapses with the window.</summary>
    static DateOnly OfferExpires(DateOnly d) => d.AddDays(OfferDays);

    /// <summary>"by 1 Sep"-style wording for the message that brings a bid.</summary>
    static string AnswerBy(DateOnly d) =>
        $"Answer on Transfers → Offers by {OfferExpires(d).ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture)}.";

    /// <summary>Bids not answered in time, or still open when the window shuts, lapse.</summary>
    void ExpireOffers(DateOnly d)
    {
        var lapsing = _conn.Rows<(long Player, long Buyer)>(
            "SELECT player_id, buyer_club_id FROM transfer_offer WHERE status = 'pending' AND expires < @d",
            new { d = Iso(d) });
        // a bid lapses when its week is up, not when the window shuts: it can be answered out of one
        _conn.Execute("UPDATE transfer_offer SET status = 'expired' WHERE status = 'pending' AND expires < @d",
            new { d = Iso(d) });
        // a bid you never answered is a no, as far as the man it was for is concerned
        if (MyClub(Require()) is { } mine)
            foreach (var (player, buyer) in lapsing)
                if (_conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @player", new { player }) == mine)
                    TurnedYours(player, mine, buyer, d);
    }
}
