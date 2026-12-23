using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Several clubs after one of your players, and telling the papers about a bid
// (docs/transfer-deals-plan.md, 7). A second club comes when it knows he can be had: he is up for
// sale, he has been in the papers, or bigger clubs are watching him. You can tell the clubs about
// each other: each beats the best bid or stops, and that is one round. Every answer is read off what
// the club would go to for him (TransferRules.Ceiling): nothing here is rolled.
public sealed partial class CareerGame
{
    /// <summary>The most clubs with a bid in for one man at a time.</summary>
    const int MostBidders = 3;

    /// <summary>How many new clubs a leak can bring, and the days before what it did is known.</summary>
    const int LeakBrings = 2, LeakDays = 3;

    /// <summary>The days the clubs take to answer when you tell them about each other.</summary>
    const int RoundDays = 2;

    /// <summary>A club with less than this over its bid is at its limit: it walks away when the bid is in the papers.</summary>
    const double AtItsLimit = 1.05;

    /// <summary>What a favourite in the papers costs you with the supporters, against selling him.</summary>
    const double LeakShare = 0.2;

    /// <summary>Over this share of loyalty or ambition a man minds being offered around, or likes it.</summary>
    const double Minds = 0.6;

    // ---- who may bid ----

    /// <summary>
    /// The men nobody else bids for: with a bid in and no reason for another club to know he can be
    /// had, or with as many clubs after them as there is room for.
    /// </summary>
    HashSet<long> NoMoreBids(DateOnly d) => _conn.Rows<(long Player, long Bids, long Known)>("""
        SELECT o.player_id, count(*),
               EXISTS (SELECT 1 FROM career_listed l WHERE l.player_id = o.player_id)
               OR EXISTS (SELECT 1 FROM career_leak k WHERE k.player_id = o.player_id AND k.leaked >= @since)
               OR EXISTS (SELECT 1 FROM career_circled x JOIN contract t ON t.player_id = x.player_id AND t.ends = x.contract_ends WHERE x.player_id = o.player_id)
        FROM transfer_offer o WHERE o.status = 'pending' GROUP BY o.player_id
        """, new { since = LeakSince(d) }).Where(x => x.Known == 0 || x.Bids >= MostBidders).Select(x => x.Player).ToHashSet();

    /// <summary>The clubs that have bid for a man this window already, whatever came of it: one bid from each.</summary>
    HashSet<(long Player, long Buyer)> DoneBidding(string since) => _conn.Rows<(long Player, long Buyer)>("""
        SELECT player_id, buyer_club_id FROM transfer_offer
        WHERE status = 'pending' OR date >= @since AND status IN ('rejected', 'expired', 'withdrawn', 'stopped')
        """, new { since }).ToHashSet();

    /// <summary>
    /// Whether one of yours would join a club that has bid for him, now that you would let him go, and
    /// why not. You cannot sell a man to a club he will not join.
    /// </summary>
    internal (bool Goes, string Why) WouldJoin(long playerId, long buyer, DateOnly d)
    {
        var (level, age) = (LevelOf(playerId), AgeOf(playerId, d));
        if (!WouldRather(playerId, level, age, buyer, d)) return (false, "would rather go where he has agreed to");
        var from = ContractOf(playerId)?.ClubId;
        return Wishes.AcceptsMove(PersonOf(playerId), level, ClubStrength(buyer), age, WageAt(playerId, buyer, level, age, d),
            ContractOf(playerId)?.Wage ?? 0, wantedHome: false, age >= Wishes.VeteranAge ? Homecoming(playerId, buyer) : Wishes.Elsewhere,
            GroundGap(buyer, from), Away(playerId, from, buyer));
    }

    long WageAt(long playerId, long club, int level, int age, DateOnly d) =>
        Asks(playerId, Economy.Value(level, age), level, age, ContractOf(playerId)?.Wage ?? 0, staying: false, 0, club, d);

    void MustJoin(OfferView o, DateOnly d)
    {
        if (WouldJoin(o.PlayerId, o.BuyerId, d) is { Goes: false } no)
            throw new InvalidOperationException($"{o.Player} won't join {o.Buyer}" + (no.Why == "" ? "" : $": he {no.Why}"));
    }

    // ---- what a bid was ----

    long? WasBid(long offerId) => _conn.ExecuteScalar<long?>(
        "SELECT fee FROM career_bid_was WHERE offer_id = @offerId ORDER BY id DESC LIMIT 1", new { offerId });

    void WriteRaise(long offerId, long was, DateOnly d) => _conn.Execute(
        "INSERT INTO career_bid_was (offer_id, fee, raised) VALUES (@offerId, @was, @day)", new { offerId, was, day = Iso(d) });

    void RaiseBid(OfferView o, long fee, DateOnly d)
    {
        WriteRaise(o.Id, o.Fee, d);
        _conn.Execute("UPDATE transfer_offer SET fee = @fee WHERE id = @Id AND status = 'pending'", new { fee, o.Id });
    }

    /// <summary>A bid over another in round figures, or in finer ones when a round one would only repeat it; never past what the club has.</summary>
    internal static long Over(long fee, double aim, long room)
    {
        var round = Math.Min(room, Economy.Round(aim));
        if (round > fee) return round;
        var step = Math.Max(1, (long)Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1, aim))) - 2));
        return Math.Min(room, (long)(Math.Ceiling(aim / step) * step));
    }

    /// <summary>The bids for one of yours, the best first.</summary>
    List<OfferView> BidsFor(long playerId) => Offers().Where(o => o.PlayerId == playerId).OrderByDescending(o => o.Fee).ThenBy(o => o.Id).ToList();

    /// <summary>What a club would still go to for him with the terms of its bid: your share of the next sale is money to it.</summary>
    long RoomOf(OfferView o, DateOnly d)
    {
        var most = CeilingOf(o.BuyerId, o.PlayerId, o.Value, d);
        return o.Terms is { SellOn: > 0 } t ? most - DealCounting.SellOnWorth(t.SellOn, o.Fee, OutlookFor(o.PlayerId, o.BuyerId, o.BuyerId, 4, d)) : most;
    }

    static int DaysTo(int days, DateOnly d) => LastDayOf(d) ? 0
        : SeasonCalendar.WindowEnds(d) is { } ends ? ends.DayNumber - d.DayNumber <= HurriedDays ? 1 : Math.Min(days, ends.DayNumber - d.DayNumber) : days;

    // ---- telling them about each other ----

    DateOnly? RoundDue(long playerId) => _conn.ExecuteScalar<string?>(
        "SELECT due FROM career_bid_round WHERE player_id = @playerId AND status = 'open'", new { playerId }) is { } due ? OnDay(due) : null;

    /// <summary>Tells every club with a bid in for him what the best one is. They answer in a day or two.</summary>
    public string TellBidders(long playerId)
    {
        var c = Require();
        var bids = BidsFor(playerId);
        if (bids.Count < 2) throw new InvalidOperationException("there is no other bid to tell them about");
        if (RoundDue(playerId) is { } waiting) throw new InvalidOperationException($"they are thinking it over; they answer by {DayLong(Iso(waiting))}");
        var due = c.Date.AddDays(DaysTo(RoundDays, c.Date));
        _conn.Execute("INSERT OR REPLACE INTO career_bid_round (player_id, told, due, status) VALUES (@playerId, @told, @due, 'open')",
            new { playerId, told = Iso(c.Date), due = Iso(due) });
        // nobody's bid lapses while they are thinking about it
        HoldBids(playerId, due);
        if (due > c.Date) return $"You have told all {Number(bids.Count)} clubs that the best bid is €{Money(bids[0].Fee)}. They answer by {DayLong(Iso(due))}.";
        BidRounds(c.Date);
        return "The window shuts tonight, so they answered at once.";
    }

    void HoldBids(long playerId, DateOnly until) => _conn.Execute(
        "UPDATE transfer_offer SET expires = max(expires, @until) WHERE player_id = @playerId AND status = 'pending'", new { playerId, until = Iso(until) });

    /// <summary>
    /// The clubs you told answer: each in turn, the lowest bid first, goes over the best bid as it
    /// then stands or stops, and the club that had the best one answers last.
    /// </summary>
    internal void BidRounds(DateOnly d)
    {
        foreach (var playerId in _conn.Rows<long>("SELECT player_id FROM career_bid_round WHERE status = 'open' AND due <= @d", new { d = Iso(d) }))
        {
            _conn.Execute("UPDATE career_bid_round SET status = 'answered' WHERE player_id = @playerId", new { playerId });
            var bids = BidsFor(playerId);
            // you turned the others down, or he has gone
            if (bids.Count < 2) continue;
            var best = bids[0].Fee;
            var leader = bids[0].Id;
            var stopped = new List<OfferView>();
            foreach (var o in Enumerable.Reverse(bids))
            {
                if (o.Id == leader && best == o.Fee) continue;
                var room = RoomOf(o, d);
                var next = Over(best, Math.Max(best * 1.04, best + (room - best) * 0.25), room);
                if (next > best) { RaiseBid(o, next, d); best = next; }
                // beaten by the clubs before it and with nothing left to add: the one that led keeps its bid open
                else if (o.Id != leader)
                {
                    _conn.Execute("UPDATE transfer_offer SET status = 'stopped' WHERE id = @Id", new { o.Id });
                    stopped.Add(o);
                }
            }
            HoldBids(playerId, OfferExpires(d));
            var now = BidsFor(playerId);
            var name = now[0].Player;
            var says = string.Join(" ", now.Select(o => o.Was is { } was && bids.First(b => b.Id == o.Id).Fee < o.Fee
                    ? $"{o.Buyer} go to €{Money(o.Fee)}, from €{Money(was)}." : $"{o.Buyer} stay at €{Money(o.Fee)}."))
                + string.Concat(stopped.Select(o => $" {o.Buyer} stop at €{Money(o.Fee)}."));
            Send(d, "offer", $"The best bid for {name} is now €{Money(now[0].Fee)}", says, "player", playerId, Importance.Alert,
                data: BidsCard("round", playerId, now, bids, stopped, d, null, null, null));
        }
    }

    object BidsCard(string stage, long playerId, List<OfferView> now, List<OfferView> before, List<OfferView> gone, DateOnly d, string? leaked, object? player, object? fans) => new
    {
        card = "bids", stage, playerId, player = CardPlayerOf(playerId, d),
        clubs = now.Select(o => (o, Out: false)).Concat(gone.Select(o => (o, Out: true))).Select(x => new
        {
            club = CardClubOf(x.o.BuyerId), fee = x.o.Fee, league = LeagueOf(x.o.BuyerId),
            was = before.FirstOrDefault(b => b.Id == x.o.Id) is { } b && b.Fee < x.o.Fee ? b.Fee : (long?)null,
            fresh = before.All(b => b.Id != x.o.Id), gone = x.Out,
        }).ToList(),
        value = now.Concat(gone).FirstOrDefault()?.Value ?? 0, leaked, mind = player, fans,
    };

    string? LeagueOf(long club) => _conn.ExecuteScalar<string?>(
        "SELECT co.name FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @club", new { club });

    // ---- the papers ----

    /// <summary>One leak about a man in a window; out of one, not again for two months.</summary>
    static string LeakSince(DateOnly d) => Iso(SeasonCalendar.WindowOpened(d) ?? d.AddMonths(-2));

    (string Leaked, string Due, string Status)? LeakOf(long playerId, DateOnly d) => _conn.Rows<(string Leaked, string Due, string Status)>(
        "SELECT leaked, due, status FROM career_leak WHERE player_id = @playerId AND leaked >= @since ORDER BY id DESC LIMIT 1",
        new { playerId, since = LeakSince(d) }).Select(x => ((string, string, string)?)x).FirstOrDefault();

    /// <summary>
    /// The clubs that would come in for a man whose bid is in the papers: they need him, he would be a
    /// step up, and they would go to the price that is out. The biggest first.
    /// </summary>
    List<(long Club, long Ceiling)> WouldComeIn(OfferView o, DateOnly d, int most)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return [];
        var (level, position) = (LevelOf(o.PlayerId), PositionOf(o.PlayerId));
        var done = DoneBidding(SettlingSince(d));
        var able = _conn.Rows<long>("""
            SELECT s.club_id FROM career_strength s JOIN career_club k ON k.club_id = s.club_id JOIN club c ON c.id = s.club_id
            WHERE @level >= s.strength - 3 AND @level <= s.strength + 5 AND s.club_id <> @mine AND k.transfer_budget >= @fee
              AND c.kind = 0 AND c.parent_club_id IS NULL AND c.competition_id IS NOT NULL
            ORDER BY s.strength DESC, s.club_id LIMIT @look
            """, new { level, mine, fee = o.Fee, look = Suitors * 3 });
        var come = new List<(long, long)>();
        foreach (var club in able)
        {
            if (come.Count == most) break;
            if (done.Contains((o.PlayerId, club)) || !HasReason(club, position, level, d)) continue;
            var ceiling = CeilingOf(club, o.PlayerId, o.Value, d);
            if (ceiling >= o.Fee) come.Add((club, ceiling));
        }
        return come;
    }

    /// <summary>What a man makes of being offered around: a loyal one takes it badly, an ambitious one listens to a bigger club.</summary>
    string MindOf(long playerId, bool bigger)
    {
        var who = PersonOf(playerId);
        return who.LoyaltyShare >= Minds && who.LoyaltyShare >= who.AmbitionShare ? "hurt" : who.AmbitionShare >= Minds && bigger ? "tempted" : "calm";
    }

    bool Bigger(long club) => MyClub(Require()) is { } mine && ClubStrength(club) > ClubStrength(mine) + 1.5;

    void MustLeak(OfferView o, Row c)
    {
        if (LeakOf(o.PlayerId, c.Date) != null) throw new InvalidOperationException($"the papers have had {o.Player} from you once this window already");
        if (BidsFor(o.PlayerId).Count > 1) throw new InvalidOperationException($"more than one club is bidding for {o.Player} already; tell them about each other");
    }

    /// <summary>Tells the papers what has been bid for him. What comes of it is known in a few days (<see cref="LeaksHeard"/>).</summary>
    public string LeakOffer(long offerId)
    {
        var c = Require();
        var club = AtWork(c);
        var o = OpenOffer(offerId, c);
        MustLeak(o, c);
        var due = c.Date.AddDays(DaysTo(LeakDays, c.Date));
        _conn.Execute("""
            INSERT INTO career_leak (player_id, offer_id, buyer_club_id, fee, leaked, due, status)
            VALUES (@PlayerId, @Id, @BuyerId, @Fee, @day, @due, 'open')
            """, new { o.PlayerId, o.Id, o.BuyerId, o.Fee, day = Iso(c.Date), due = Iso(due) });
        HoldBids(o.PlayerId, due);
        // the man and the crowd read it today
        if (MindOf(o.PlayerId, Bigger(o.BuyerId)) == "hurt") MoraleWord(o.PlayerId, -5 * PersonOf(o.PlayerId).LoyaltyShare);
        if (FavouriteLeaving(o.PlayerId, club, c.Date) is { } loved)
        {
            var was = Confidence(club);
            var sold = Fans.AfterDeparture(was, loved.Love, loved.AskedToGo, loved.Age, o.Fee, loved.Value, free: false);
            SetConfidence(club, was - (was - sold) * LeakShare, c.Date, "leak", $"{o.Player} offered around in the papers");
        }
        if (due > c.Date) return $"It will be in tomorrow's papers. By {DayLong(Iso(due))} you will know who is interested.";
        LeaksHeard(c.Date);
        return "The window shuts tonight, so everybody has answered at once.";
    }

    /// <summary>What a leak did: the club that had bid raises or walks away, and the clubs that need him come in.</summary>
    internal void LeaksHeard(DateOnly d)
    {
        var mine = MyClub(Require());
        foreach (var k in _conn.Rows<(long Id, long Player, long Offer, string Leaked)>(
                     "SELECT id, player_id, offer_id, leaked FROM career_leak WHERE status = 'open' AND due <= @d", new { d = Iso(d) }))
        {
            _conn.Execute("UPDATE career_leak SET status = 'heard' WHERE id = @Id", new { k.Id });
            // sold, or you have moved on, before anybody had answered
            if (mine == null || _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @Player", new { k.Player }) != mine
                || AgreedOf(k.Player) is { Kind: AgreedKinds.Transfer }) continue;
            var before = BidsFor(k.Player);
            var gone = new List<OfferView>();
            var first = before.FirstOrDefault(o => o.Id == k.Offer);
            // you turned the bid down after leaking it: the price that was in the papers still stands
            var heard = first ?? LeakedBid(k.Id, d);
            var come = WouldComeIn(heard, d, Math.Min(LeakBrings, MostBidders - before.Count));
            if (first != null)
            {
                var room = RoomOf(first, d);
                if (room >= first.Fee * AtItsLimit) RaiseBid(first, Over(first.Fee, first.Fee + (room - first.Fee) * 0.35, room), d);
                else
                {
                    _conn.Execute("UPDATE transfer_offer SET status = 'withdrawn' WHERE id = @Id", new { first.Id });
                    gone.Add(first);
                }
            }
            var days = SeasonCalendar.ShutsNext(d).DayNumber - d.DayNumber;
            foreach (var (club, ceiling) in come)
            {
                // what it would open with, and no less than the price it has read
                var budget = Budgets(club).Transfer;
                var opens = Economy.Round(TransferRules.Opening(heard.Value, needed: true, days, budget) * 0.95);
                var bid = Math.Min(ceiling, Math.Max(opens, heard.Fee));
                _conn.Execute("""
                    INSERT INTO transfer_offer (date, player_id, buyer_club_id, fee, status, expires) VALUES (@date, @Player, @club, @bid, 'pending', @expires)
                    """, new { date = Iso(d), k.Player, club, bid, expires = Iso(OfferExpires(d)) });
                BidInParts(_conn.ExecuteScalar<long>("SELECT last_insert_rowid()"), club, bid);
            }
            HoldBids(k.Player, OfferExpires(d));
            var now = BidsFor(k.Player);
            var name = PlayerName(k.Player);
            var subject = come.Count switch
            {
                0 when now.Count == 0 => $"Nobody wants {name} at that price",
                0 => $"Nobody else has come in for {name}",
                1 => $"Another club bids for {name}",
                _ => $"{char.ToUpperInvariant(Number(come.Count)[0])}{Number(come.Count)[1..]} more clubs bid for {name}",
            };
            var says = string.Join(" ", now.Select(o => before.All(b => b.Id != o.Id) ? $"{o.Buyer} bid €{Money(o.Fee)}."
                    : o.Was is { } was && o.Id == first?.Id ? $"{o.Buyer} raise their bid from €{Money(was)} to €{Money(o.Fee)}." : $"{o.Buyer} stay at €{Money(o.Fee)}.")
                .Concat(gone.Select(o => $"{o.Buyer} have withdrawn: they do not negotiate in the papers.")));
            // with no bid left there is nothing to answer, only something to know
            Send(d, now.Count > 0 ? "offer" : "transfer", subject, says, "player", k.Player, Importance.Alert,
                data: BidsCard("leak", k.Player, now, before, gone, d, k.Leaked, MindOf(k.Player, now.Concat(gone).Any(o => Bigger(o.BuyerId))),
                    FavouriteLeaving(k.Player, mine.Value, d) == null ? "calm" : "angry"));
        }
    }

    OfferView LeakedBid(long leak, DateOnly d)
    {
        var k = _conn.Rows<(long Offer, long Player, long Buyer, long Fee, string Leaked, string Due)>(
            "SELECT offer_id, player_id, buyer_club_id, fee, leaked, due FROM career_leak WHERE id = @leak", new { leak }).First();
        return new OfferView(k.Offer, k.Leaked, k.Player, PlayerName(k.Player), k.Buyer, ClubName(k.Buyer), k.Fee,
            FeeValue(Economy.Value(LevelOf(k.Player), AgeOf(k.Player, d)), ContractOf(k.Player)?.Ends, d), k.Due);
    }

    // ---- the popup ----

    /// <param name="Was">What they had offered before the last raise, and <paramref name="First"/> what they came with.</param>
    /// <param name="Goes">Whether he would join them; you cannot sell him to a club he will not join.</param>
    /// <param name="Choice">The club he would pick, when more than one he would join has bid.</param>
    /// <param name="Out">Stopped when you told them about a better bid.</param>
    public sealed record BidClub(long OfferId, long ClubId, string Club, long Fee, long? Was, long First, string Date, string Expires, DealTerms? Terms,
                                 bool Goes, string Why, bool Choice, bool Out);

    /// <summary>A line of the assistant's read: who it is about, and what he expects of them.</summary>
    public sealed record BidRead(string Who, string Text);

    /// <param name="Due">The day the clubs you told answer, while they are thinking.</param>
    /// <param name="Tell">What telling them would do; empty with one club bidding.</param>
    /// <param name="Leak">What leaking the bid would do; empty when you cannot.</param>
    /// <param name="Leaked">The day you leaked it, this window, and <paramref name="LeakDue"/> when you hear, until you have.</param>
    public sealed record BidTalkView(long PlayerId, string Player, long Value, IReadOnlyList<BidClub> Clubs, string? Due,
                                     IReadOnlyList<BidRead> Tell, IReadOnlyList<BidRead> Leak, string? Leaked, string? LeakDue);

    /// <summary>Everything about the clubs after one of yours: their figures, where he would go, and the assistant's read.</summary>
    public BidTalkView BidTalk(long playerId)
    {
        var c = Require();
        var d = c.Date;
        var bids = BidsFor(playerId);
        if (bids.Count == 0) throw new InvalidOperationException("nobody has a bid in for him any more");
        var stopped = _conn.Rows<(long Id, long Buyer, long Fee, string Date, string Expires)>("""
            SELECT id, buyer_club_id, fee, date, expires FROM transfer_offer
            WHERE player_id = @playerId AND status = 'stopped' AND expires >= @today ORDER BY fee DESC
            """, new { playerId, today = Iso(d) });
        var (level, age) = (LevelOf(playerId), AgeOf(playerId, d));
        var goes = bids.ToDictionary(o => o.BuyerId, o => WouldJoin(playerId, o.BuyerId, d));
        var from = MyClub(c)!.Value;
        long? choice = null;
        foreach (var b in goes.Where(g => g.Value.Goes).Select(g => g.Key))
            if (choice is not { } best || Prefers(playerId, level, age, from, (b, ClubStrength(b), WageAt(playerId, b, level, age, d)),
                    (best, ClubStrength(best), WageAt(playerId, best, level, age, d)))) choice = b;
        long First(long id, long fee) => _conn.ExecuteScalar<long?>("SELECT fee FROM career_bid_was WHERE offer_id = @id ORDER BY id LIMIT 1", new { id }) ?? fee;
        var clubs = bids.Select(o => new BidClub(o.Id, o.BuyerId, o.Buyer, o.Fee, o.Was, First(o.Id, o.Fee), o.Date, o.Expires, o.Terms,
                goes[o.BuyerId].Goes, goes[o.BuyerId].Goes ? WhatTheyAre(playerId, o.BuyerId, level, d) : goes[o.BuyerId].Why,
                goes.Values.Count(g => g.Goes) > 1 && choice == o.BuyerId, false))
            .Concat(stopped.Select(s => new BidClub(s.Id, s.Buyer, ClubName(s.Buyer), s.Fee, WasBid(s.Id), First(s.Id, s.Fee), s.Date, s.Expires, null, false, "", false, true)))
            .ToList();
        var leak = LeakOf(playerId, d);
        var due = RoundDue(playerId);
        return new BidTalkView(playerId, bids[0].Player, bids[0].Value, clubs, due is { } on ? Iso(on) : null,
            bids.Count > 1 && due == null ? TellReads(bids, d) : [],
            bids.Count == 1 && leak == null ? LeakReads(bids[0], from, d) : [],
            leak?.Leaked, leak is { Status: "open" } open ? open.Due : null);
    }

    /// <summary>"a bigger club, and he would start".</summary>
    string WhatTheyAre(long playerId, long buyer, int level, DateOnly d)
    {
        var gap = ClubStrength(buyer) - ClubStrength(MyClub(Require())!.Value);
        var size = gap > 1.5 ? "a bigger club" : gap < -1.5 ? "a smaller club" : "a club of your size";
        var starts = LineCover.WouldStart(Squad(buyer, d).Select(p => (p.Position, p.Level)).ToList(), Formations.ByName(ShapeOf(buyer)), PositionOf(playerId), level);
        return size + (starts ? ", and he would start" : ", as one of the squad");
    }

    List<BidRead> TellReads(List<OfferView> bids, DateOnly d)
    {
        var best = bids[0].Fee;
        var days = DaysTo(RoundDays, d);
        var room = bids.Select(o => (o.Buyer, Over: RoomOf(o, d) / (double)best)).ToList();
        string Has(string club, double over) => over >= 1.15 ? $"{club} could go well over this." : over >= 1.04 ? $"{club} could go a little higher." : $"{club} are at their limit, I think.";
        var reads = new List<BidRead>
        {
            new("What happens", $"Each club goes over €{Money(best)} or stops. They answer {(days == 0 ? "at once" : $"by {DayLong(Iso(d.AddDays(days)))}")}."),
            new("Who has more", string.Join(" ", room.Select(r => Has(r.Buyer, r.Over)))),
        };
        if (room.Skip(1).All(r => r.Over < 1.04))
            reads.Add(new("My advice", $"Tell them and the others stop. {bids[0].Buyer} would have nobody left to beat, so their bid stays where it is."));
        return reads;
    }

    List<BidRead> LeakReads(OfferView o, long mine, DateOnly d)
    {
        var come = WouldComeIn(o, d, LeakBrings).Select(x => ClubName(x.Club)).ToList();
        var mind = MindOf(o.PlayerId, Bigger(o.BuyerId));
        return
        [
            new("Other clubs", come.Count == 0 ? "I can't see anybody else who needs him at that price. It would be a bluff."
                : come.Count == 1 ? $"{come[0]} need a player like him and can pay. I'd expect a bid."
                : $"{come[0]} and {come[1]} need a player like him and can pay. I'd expect bids."),
            new(o.Buyer, RoomOf(o, d) >= o.Fee * AtItsLimit ? "They would go higher than this. They would raise their bid, not walk away."
                : "This is about all they would pay. They would withdraw."),
            new(o.Player, mind switch
            {
                "hurt" => "He is loyal to the club. Being offered around would hurt him.",
                "tempted" => "He is ambitious. He would want to hear what a bigger club says.",
                _ => "It wouldn't trouble him much.",
            }),
            new("The supporters", FavouriteLeaving(o.PlayerId, mine, d) == null ? "They wouldn't mind much." : "He is one of their favourites. They won't like reading it."),
        ];
    }
}
