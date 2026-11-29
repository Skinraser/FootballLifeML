using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Every other club's transfer list (docs/contracts.md, parts 3 and 4). Yours is CareerGame.Selling;
// this is the rest of the world doing the same. A club lists the men its plan has no place for
// (Sim/SquadPlan.cs) and the men who will not sign a new deal (CareerGame.Renewals) — a boy of 21 or
// under is given a window to be loaned out first — and asks what each is worth; what it asks then
// moves with its situation (Sim/Listing.cs). A listed man draws clubs more often than one who is
// not, and a club buying him pays what is asked rather than haggling past a seller who would
// rather keep him. One nobody wants is kept on the list or let go, as the club's position decides.
public sealed partial class CareerGame
{
    /// <summary>Why a man is on another club's list.</summary>
    internal static class ListingReasons
    {
        public const string Surplus = "surplus", Refused = "refused", Asked = "asked";
    }

    /// <summary>How old a surplus man can be and still be loaned out before he is put up for sale.</summary>
    const int LoanFirstAge = 21;

    /// <summary>The meta key that remembers the window the clubs last reviewed their lists in.</summary>
    const string ListingReviewKey = "career_listing_review";

    /// <summary>
    /// A Monday of a window: the clubs review their lists if they have not this window, every listed
    /// man's price is set for the week, and the clubs that want one of his kind come in for him.
    /// On the last Monday of a window a club that cannot sell a man decides whether to keep him.
    /// </summary>
    internal void ListingWeek(DateOnly d)
    {
        if (SeasonCalendar.WindowOpened(d) is not { } opened) return;
        if (db.GetMeta(ListingReviewKey) != Iso(opened))
        {
            ReviewListings(d);
            db.SetMeta(ListingReviewKey, Iso(opened));
        }
        PriceListings(d);
        BidsForWorldListed(d);
        if (SeasonCalendar.WindowEnds(d) is { } ends && ends.DayNumber - d.DayNumber < 7) ReleaseUnsold(d);
    }

    // ---- who goes on the list ----

    /// <summary>
    /// Once a window every club but yours goes through its plan: a man it has no place for goes on
    /// the list — a boy after a window in which nobody took him on loan — and a man it needs again
    /// comes off. A man who will not sign stays on it until he is sold or his deal runs out.
    /// </summary>
    internal void ReviewListings(DateOnly d)
    {
        var c = Require();
        var yours = MyClub(c) ?? 0;
        var clubs = _conn.Rows<long>("""
            SELECT DISTINCT p.club_id FROM player p JOIN career_club k ON k.club_id = p.club_id
            WHERE p.youth = 0 AND p.club_id <> @yours
            """, new { yours });
        var listed = _conn.Rows<(long Player, string Reason, long Waiting)>("SELECT player_id, reason, waiting FROM career_world_listed")
            .ToDictionary(x => x.Player);
        var lent = _conn.Rows<long>("SELECT player_id FROM loan").ToHashSet();
        var add = new List<object>();
        var ready = new List<object>();
        var drop = new List<long>();
        var requests = new List<object>();
        foreach (var batch in clubs.Chunk(RenewalClubBatch))
        {
            var ids = batch.ToList();
            var squads = Players("p.club_id IN @ids", new { ids }, d).GroupBy(p => p.ClubId).ToDictionary(g => g.Key, g => g.ToList());
            var ceilings = _conn.Rows<(long Id, long Potential)>(
                    "SELECT g.player_id, g.potential FROM player_growth g JOIN player p ON p.id = g.player_id WHERE p.club_id IN @ids", new { ids })
                .ToDictionary(x => x.Id, x => (int)x.Potential);
            var ends = _conn.Rows<(long Player, string Ends)>("SELECT player_id, ends FROM contract WHERE club_id IN @ids", new { ids })
                .ToDictionary(x => x.Player, x => x.Ends);
            var money = _conn.Rows<(long Club, long Balance, long Budget, long Bill)>(
                    "SELECT club_id, balance, wage_budget, wage_bill FROM career_club WHERE club_id IN @ids", new { ids })
                .ToDictionary(x => x.Club);
            foreach (var club in ids)
            {
                if (!squads.TryGetValue(club, out var squad) || squad.Count < 11) continue;
                int Ceiling(SquadPlayer p) => ceilings.TryGetValue(p.Id, out var x) ? x : PotentialOf(p.Id, p.Level, p.Age, club);
                var shape = Formations.ByName(ShapeOf(club));
                var plan = SquadPlan.Of(shape, squad, Ceiling);
                var eleven = Selection.BestEleven(shape, squad.Select(x => x with { Available = true, Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList()).Strength;
                var best = squad.OrderByDescending(x => x.Level).Take(3).Select(x => x.Id).ToHashSet();
                var need = money.TryGetValue(club, out var m) ? Listing.Need(m.Balance, m.Budget, m.Bill) : 0;
                foreach (var p in squad)
                {
                    var on = listed.TryGetValue(p.Id, out var row);
                    if (SquadPlan.Needed(plan[p.Id]))
                    {
                        // needed again: a surplus man comes off; a man who will not sign stays on
                        if (on && row.Reason == ListingReasons.Surplus) drop.Add(p.Id);
                        if (on || lent.Contains(p.Id)) continue;
                        // a man the club needs may want out all the same (Sim/Wishes.cs): not playing
                        // what his level here expects, or better than the side and ambitious enough to mind
                        var (asks, why) = Wishes.AsksToLeave(Personality.Of(c.Seed, p.Id), Renewal.Plays(plan[p.Id]),
                            Renewal.Expects(p.Level, eleven, p.Age), p.Level - eleven, p.Level >= KnownAbroad || p.Level > eleven);
                        if (!asks) continue;
                        // and the club lets him go if it can do without him or needs the money
                        var replaced = squad.Any(x => x.Id != p.Id && LineCover.Of(x.Position) == LineCover.Of(p.Position)
                                                      && x.Level >= p.Level - 3 && plan[x.Id] != SquadRole.Starter);
                        var granted = Wishes.ClubLetsGo(plan[p.Id], replaced, need);
                        requests.Add(new { player = p.Id, club, on = Iso(d), reason = why, granted = granted ? 1 : 0 });
                        if (granted)
                        {
                            // one of its best costs what a club asks for one of its best (TransferRules)
                            var worth = Listing.Opening(Economy.Value(p.Level, p.Age, Ceiling(p)), MonthsLeft(ends.GetValueOrDefault(p.Id), d));
                            add.Add(new { player = p.Id, club, since = Iso(d), reason = ListingReasons.Asked, waiting = 0,
                                          opening = best.Contains(p.Id) ? Economy.Round(worth * 1.5) : worth });
                        }
                        continue;
                    }
                    if (lent.Contains(p.Id)) continue;
                    var opening = Listing.Opening(Economy.Value(p.Level, p.Age, Ceiling(p)), MonthsLeft(ends.GetValueOrDefault(p.Id), d));
                    if (!on)
                        // a boy is given this window to be loaned out (CareerGame.Loans) before he is for sale
                        add.Add(new { player = p.Id, club, since = Iso(d), reason = ListingReasons.Surplus,
                                      waiting = p.Age <= LoanFirstAge ? 1 : 0, opening });
                    else if (row.Waiting != 0)
                        // a window has gone by and nobody took him: he is for sale now
                        ready.Add(new { player = p.Id, since = Iso(d), opening });
                }
            }
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO career_world_request (player_id, club_id, asked_on, reason, granted) VALUES (@player, @club, @on, @reason, @granted)
            ON CONFLICT(player_id) DO UPDATE SET club_id = excluded.club_id, asked_on = excluded.asked_on,
                reason = excluded.reason, granted = excluded.granted
            """, requests, tx);
        _conn.Execute("DELETE FROM career_world_listed WHERE player_id IN @drop", new { drop }, tx);
        _conn.Execute("""
            INSERT INTO career_world_listed (player_id, club_id, since, reason, waiting, opening, asking, weeks)
            VALUES (@player, @club, @since, @reason, @waiting, @opening, @opening, 0)
            ON CONFLICT(player_id) DO NOTHING
            """, add, tx);
        _conn.Execute("""
            UPDATE career_world_listed SET waiting = 0, since = @since, opening = @opening, asking = @opening, weeks = 0
            WHERE player_id = @player
            """, ready, tx);
        // a man who went out on loan, or has moved on, is nobody's to list here any more
        _conn.Execute("""
            DELETE FROM career_world_listed WHERE player_id IN (SELECT player_id FROM loan)
               OR club_id <> coalesce((SELECT club_id FROM player WHERE id = career_world_listed.player_id), -1)
            """, transaction: tx);
        tx.Commit();
    }

    /// <summary>A man who will not sign a new deal goes on his club's list at once: it would rather have a fee than nothing.</summary>
    internal void ListRefusers(IEnumerable<(long Player, long Club, int Level, int Age, int Potential, string Ends)> refusers, DateOnly d)
    {
        var rows = refusers.Select(r => new
        {
            player = r.Player, club = r.Club, since = Iso(d), reason = ListingReasons.Refused,
            opening = Listing.Opening(Economy.Value(r.Level, r.Age, r.Potential), MonthsLeft(r.Ends, d)),
        }).ToList();
        if (rows.Count == 0) return;
        _conn.Execute("""
            INSERT INTO career_world_listed (player_id, club_id, since, reason, waiting, opening, asking, weeks)
            VALUES (@player, @club, @since, @reason, 0, @opening, @opening, 0)
            ON CONFLICT(player_id) DO UPDATE SET reason = excluded.reason, waiting = 0
            """, rows);
    }

    /// <summary>
    /// What a player is worth to a club buying him: what he is worth (Economy.Value), for the time
    /// left on his deal (Listing.ContractFactor) — all of it from eighteen months up, less over his
    /// last three windows, because his club is about to lose him for nothing. It sets every fee and
    /// every asking price in the game, yours included; his wages are set on what he is worth, which a
    /// contract running out does not change. A man with no contract costs no fee at all.
    /// </summary>
    internal static long FeeValue(long value, string? ends, DateOnly d) =>
        ends is { Length: > 0 } ? Economy.Round(value * Listing.ContractFactor(MonthsLeft(ends, d))) : value;

    /// <summary>Whole months from a day to the end of a contract, none when there is none.</summary>
    static int MonthsLeft(string? ends, DateOnly d) =>
        ends is { Length: > 0 } && DateOnly.TryParse(ends, out var e) ? Math.Max(0, (e.Year - d.Year) * 12 + e.Month - d.Month) : 0;

    // ---- what is asked ----

    /// <summary>
    /// Every listed man's price for the week (Sim/Listing.cs): what he opened at, brought down by the
    /// weeks he has gone unsold, as fast as his club's situation and his wages make it, and no further
    /// than the time left on his deal makes worth holding out for.
    /// </summary>
    void PriceListings(DateOnly d)
    {
        var rows = _conn.Rows<(long Player, long Club, long Opening, long Weeks, long Wage, string? Ends, long Balance, long Budget, long Bill)>("""
            SELECT l.player_id, l.club_id, l.opening, l.weeks, coalesce(k.wage, 0), k.ends,
                   coalesce(m.balance, 0), coalesce(m.wage_budget, 0), coalesce(m.wage_bill, 0)
            FROM career_world_listed l LEFT JOIN contract k ON k.player_id = l.player_id
            LEFT JOIN career_club m ON m.club_id = l.club_id
            WHERE l.waiting = 0
            """);
        if (rows.Count == 0) return;
        _conn.Execute("UPDATE career_world_listed SET weeks = weeks + 1, asking = @asking WHERE player_id = @player",
            rows.Select(r => new
            {
                player = r.Player,
                asking = Listing.Asking(r.Opening, (int)r.Weeks, Listing.Need(r.Balance, r.Budget, r.Bill),
                    r.Bill > 0 ? (double)r.Wage / r.Bill : 0, MonthsLeft(r.Ends, d)),
            }));
    }

    // ---- who comes for them ----

    /// <summary>How often, on a Monday of a window, a club comes in for a man on another club's list: as often as for yours.</summary>
    const double WorldListedBidChance = ListedBidChance;

    /// <summary>
    /// A Monday of a window: for each listed man there is a chance a club that wants a player of his
    /// kind comes in — one whose eleven puts him in its band (a younger man further below it), that
    /// has the fee and the wage room, and that did not sell him itself lately without a reason to want
    /// him back. It pays what is asked: the price is the club's answer already.
    /// </summary>
    void BidsForWorldListed(DateOnly d)
    {
        var c = Require();
        var yours = MyClub(c) ?? 0;
        var settling = _conn.Rows<long>("SELECT DISTINCT player_id FROM transfer WHERE date >= @since", new { since = SettlingSince(d) }).ToHashSet();
        var listed = _conn.Rows<(long Player, long Club, long Asking, long Level, string Birth, long Position, long Wage, string? Ends)>("""
            SELECT l.player_id, l.club_id, l.asking, p.level, p.birth_date, p.registered_position, coalesce(k.wage, 0), k.ends
            FROM career_world_listed l JOIN player p ON p.id = l.player_id LEFT JOIN contract k ON k.player_id = l.player_id
            WHERE l.waiting = 0 AND p.club_id = l.club_id AND l.player_id NOT IN (SELECT player_id FROM loan)
              AND l.player_id NOT IN (SELECT player_id FROM transfer_offer WHERE status = 'pending')
            """).Where(x => !settling.Contains(x.Player)).ToList();
        if (listed.Count == 0) return;
        // every club that could buy, read once for the week and kept strongest first, so each listed
        // man's suitors are a slice of it rather than a query of their own: eighteen thousand men are
        // on the world's lists in a season, and asking the database for each took longer than the
        // whole of the rest of a window
        var clubs = _conn.Rows<(long Club, double Strength, long Room, long Budget)>("""
                SELECT s.club_id, s.strength, k.wage_budget - k.wage_bill, k.transfer_budget FROM career_strength s
                JOIN career_club k ON k.club_id = s.club_id JOIN club c ON c.id = s.club_id
                WHERE c.kind = 0 AND c.parent_club_id IS NULL AND c.competition_id IS NOT NULL AND s.club_id <> @yours
                """, new { yours })
            // a club with no wage room can pay nobody, and is no suitor (ClubFinance.WageBudget)
            .Where(x => x.Room > 0)
            .Select(x => new Suitor(x.Club, x.Strength, x.Room, x.Budget)).OrderByDescending(x => x.Strength).ToList();
        if (clubs.Count == 0) return;
        foreach (var x in listed)
        {
            var rng = Seeded.Rng(c.Seed, 27, x.Player * 100_000 + d.DayNumber);
            if (rng.NextDouble() >= WorldListedBidChance) continue;
            var age = Domain.Model.PlayerItem.AgeAt(x.Birth, d);
            var below = 3 + SquadAges.Allowance(age);
            var value = Economy.Value((int)x.Level, age);
            string StatusAt(Suitor s) => x.Level >= s.Strength ? SquadStatus.Regular : age <= 20 ? SquadStatus.Youth : SquadStatus.Rotation;
            // the clubs whose eleven puts him in their band — a younger man further below it — with the
            // fee and the room for what he would be paid there. A man better than every side in the
            // world is in the band of the best of them: being better than all of them does not leave
            // him without a buyer
            var lowest = Math.Min(x.Level - 5, clubs[Math.Min(StarBuyers, clubs.Count) - 1].Strength);
            var suitors = new List<Suitor>();
            for (var i = FirstAtOrBelow(clubs, x.Level + below); i < clubs.Count && clubs[i].Strength >= lowest && suitors.Count < Suitors; i++)
                if (clubs[i].Club != x.Club && clubs[i].Budget >= x.Asking
                    && WageOffered(x.Player, (int)x.Level, value, StatusAt(clubs[i]), x.Wage, clubs[i].Room, age, 0, clubs[i].Club, d) <= clubs[i].Room)
                    suitors.Add(clubs[i]);
            if (suitors.Count == 0) continue;
            var buyer = suitors[rng.Next(suitors.Count)];
            var status = StatusAt(buyer);
            // what it offers him a week, and whether he will come for it at all (CareerGame.Wishes)
            var wage = WageOffered(x.Player, (int)x.Level, value, status, x.Wage, buyer.Room, age, 0, buyer.Club, d);
            if (!Goes(x.Player, (int)x.Level, age, buyer.Strength, wage, x.Club, buyer.Club).Goes) continue;
            // a club that sold him itself lately wants a reason to have him back (BuyBackReason)
            var sold = _conn.Rows<(long Id, long? Level)>("""
                SELECT id, level FROM transfer WHERE from_club_id = @buyer AND player_id = @player AND date >= @since
                ORDER BY date DESC LIMIT 1
                """, new { buyer = buyer.Club, player = x.Player, since = Iso(d.AddYears(-BuyBackYears)) }).FirstOrDefault();
            if (sold.Id > 0 && !BuyBackReason(sold.Level, (int)x.Level, free: false, wantedForLine: false)) continue;
            Move(x.Player, x.Club, buyer.Club, x.Asking, wage, Contracts.Years(age, rng), status, Contracts.ReleaseClause(value, rng), d);
            settling.Add(x.Player);
            // the money it has spent is not there for the next man it looks at this week
            buyer.Budget -= x.Asking;
            buyer.Room -= wage;
        }
    }

    /// <summary>How many of the world's strongest sides are always in the band of a man better than all of them.</summary>
    const int StarBuyers = 10;

    /// <summary>A club that could buy a listed man this week, with what it has left to spend.</summary>
    sealed class Suitor(long club, double strength, long room, long budget)
    {
        public long Club { get; } = club;
        public double Strength { get; } = strength;
        public long Room { get; set; } = room;
        public long Budget { get; set; } = budget;
    }

    /// <summary>The first of a list of clubs, strongest first, whose strength is at or below the bound.</summary>
    static int FirstAtOrBelow(List<Suitor> clubs, double bound)
    {
        int low = 0, high = clubs.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (clubs[mid].Strength > bound) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    // ---- nobody came ----

    /// <summary>
    /// The last Monday of a window: a club that has had a man on its list through it without selling
    /// him decides whether to keep paying him or to pay off half of what his contract still owes and
    /// let him go (Sim/Listing.cs) — which a club at ease never does, and one short of money or room
    /// does for a man whose wages count.
    /// </summary>
    void ReleaseUnsold(DateOnly d)
    {
        var rows = _conn.Rows<(long Player, long Club, long Weeks, long Wage, string? Ends, long Balance, long Budget, long Bill)>("""
            SELECT l.player_id, l.club_id, l.weeks, coalesce(k.wage, 0), k.ends,
                   coalesce(m.balance, 0), coalesce(m.wage_budget, 0), coalesce(m.wage_bill, 0)
            FROM career_world_listed l JOIN player p ON p.id = l.player_id AND p.club_id = l.club_id
            LEFT JOIN contract k ON k.player_id = l.player_id LEFT JOIN career_club m ON m.club_id = l.club_id
            WHERE l.waiting = 0 AND l.player_id NOT IN (SELECT player_id FROM loan)
            """);
        var going = rows.Where(r => Listing.Releases(Listing.Need(r.Balance, r.Budget, r.Bill), r.Bill > 0 ? (double)r.Wage / r.Bill : 0,
            MonthsLeft(r.Ends, d), (int)r.Weeks)).ToList();
        if (going.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        foreach (var r in going)
        {
            var weeksOwed = r.Ends is { } e && DateOnly.TryParse(e, out var end) ? Math.Max(0, (end.DayNumber - d.DayNumber) / 7) : 0;
            var cost = Economy.Round(weeksOwed * r.Wage * Contracts.PayOff);
            LeaveClub(r.Player, r.Club, d, tx);
            _conn.Execute("UPDATE career_club SET balance = balance - @cost WHERE club_id = @club", new { cost, club = r.Club }, tx);
            DropFromWageBill(r.Club, r.Wage, tx);
        }
        tx.Commit();
    }
}
