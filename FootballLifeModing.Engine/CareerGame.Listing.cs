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
        public const string Surplus = "surplus", Refused = "refused", Asked = "asked", Money = "money";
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
        // the bids for listed men come on each country's own trading days (WorldMarket), not all on a Monday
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
                // a club in money trouble sells to cover its hole; once it is out, the men it listed
                // for the money come off again (docs/world-market-plan.md, item 5)
                var shortfall = m.Budget > 0 ? Listing.Shortfall(m.Balance, m.Budget, m.Bill) : 0;
                if (shortfall <= 0)
                    drop.AddRange(squad.Where(p => listed.TryGetValue(p.Id, out var r) && r.Reason == ListingReasons.Money).Select(p => p.Id));
                else
                    add.AddRange(ToCover(club, squad, shape, plan, best, need, shortfall, listed, lent, ends, Ceiling, d));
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

    /// <summary>
    /// The men a club in money trouble puts up for sale to cover what it is short: the most money for
    /// the least its side loses first (Listing.SellFirst) — a man outside its eleven before a starter,
    /// a starter with cover before one without — until what they would fetch covers the hole. One of
    /// its three best goes only when the hole is deep, and nobody is sold below the squad's floor.
    /// What is already on its list counts towards the sum.
    /// </summary>
    List<object> ToCover(long club, List<SquadPlayer> squad, Formation shape, Dictionary<long, SquadRole> plan, HashSet<long> best,
                         double need, long shortfall, Dictionary<long, (long Player, string Reason, long Waiting)> listed,
                         HashSet<long> lent, Dictionary<long, string> ends, Func<SquadPlayer, int> ceiling, DateOnly d)
    {
        long Fee(SquadPlayer p) => Listing.Opening(Economy.Value(p.Level, p.Age, ceiling(p)), MonthsLeft(ends.GetValueOrDefault(p.Id), d));
        var covered = squad.Where(p => listed.ContainsKey(p.Id)).Sum(Fee);
        var room = squad.Count(p => !listed.ContainsKey(p.Id) && !lent.Contains(p.Id)) - WorldSellFloor;
        var lines = squad.Select(p => (p.Position, p.Level)).ToList();
        // what the side loses without him: the gap to the next man of his line, if he starts
        double Loss(SquadPlayer p)
        {
            if (!SquadPlan.Needed(plan[p.Id]) || plan[p.Id] != SquadRole.Starter) return 0;
            var next = squad.Where(x => x.Id != p.Id && LineCover.Of(x.Position) == LineCover.Of(p.Position) && plan[x.Id] != SquadRole.Starter)
                .Select(x => x.Level).DefaultIfEmpty(0).Max();
            return Math.Max(0, p.Level - next);
        }
        var add = new List<object>();
        foreach (var p in squad.Where(p => !listed.ContainsKey(p.Id) && !lent.Contains(p.Id) && (need >= 1 || !best.Contains(p.Id)))
                     .OrderByDescending(p => Listing.SellFirst(Fee(p), Loss(p))))
        {
            if (covered >= shortfall || room <= 0) break;
            // a keeper it cannot spare is not for sale, however short it is
            if (p.Position == Positions.GK && squad.Count(x => x.Position == Positions.GK) <= MinKeepers) continue;
            var fee = Fee(p);
            if (fee <= 0) continue;
            add.Add(new { player = p.Id, club, since = Iso(d), reason = ListingReasons.Money, waiting = 0, opening = fee });
            covered += fee;
            room--;
        }
        return add;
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

    /// <summary>
    /// A Monday of a window: for each listed man a club that wants him comes in, if there is one —
    /// one whose eleven puts him in its band (a younger man further below it), that has a place for
    /// him (<see cref="Bidder.Wants"/>), the fee and the wage room, and that did not sell him itself
    /// lately without a reason to want him back. It used to be a roll, under one Monday in two, and a
    /// club could sign only one man off the world's lists a week; its place for him is the limit now. Most such clubs are found in his own country, and abroad only the clubs whose scouts work
    /// in his country, as far as each club's way takes in a man from abroad (CareerGame.ClubWays). It pays what is asked: the price is the club's answer already.
    ///
    /// It used to take the first twelve clubs below his level that had the money, strongest first,
    /// anywhere in the world, and ask nothing of their squads. Strengths run in fractions and levels
    /// in whole numbers, so a club whose eleven stood just under a level and three was the first
    /// suitor of every man of that level on every list in the world: in one January SC Poltava, at
    /// 71.9, signed forty-seven men of 69 from four continents until their budget ran out, Carpi a
    /// hundred and forty-five, and the next window each listed most of them again.
    /// </summary>
    internal void BidsForWorldListed(DateOnly d)
    {
        var c = Require();
        var yours = MyClub(c) ?? 0;
        var settling = _conn.Rows<long>("SELECT DISTINCT player_id FROM transfer WHERE date >= @since", new { since = SettlingSince(d) }).ToHashSet();
        var listed = _conn.Rows<(long Player, long Club, long Asking, long Level, string Birth, long Position, long Wage, string? Ends)>("""
            SELECT l.player_id, l.club_id, l.asking, p.level, p.birth_date, p.registered_position, coalesce(k.wage, 0), k.ends
            FROM career_world_listed l JOIN player p ON p.id = l.player_id LEFT JOIN contract k ON k.player_id = l.player_id
            WHERE l.waiting = 0 AND p.club_id = l.club_id AND l.player_id NOT IN (SELECT player_id FROM loan)
              AND l.player_id NOT IN (SELECT player_id FROM transfer_offer WHERE status = 'pending')
              -- nor a man who has agreed where he goes next (CareerGame.Agreed, CareerGame.PreContracts)
              AND l.player_id NOT IN (SELECT player_id FROM transfer_agreed)
            """).Where(x => !settling.Contains(x.Player)).ToList();
        if (listed.Count == 0) return;
        // a listed man is bought on a day his own country trades (CareerGame.WindowPlan)
        var countryOf = _conn.Rows<(long Club, long? Nation)>("""
            SELECT c.id, co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id
            WHERE c.id IN (SELECT club_id FROM career_world_listed)
            """).ToDictionary(x => x.Club, x => x.Nation);
        listed = listed.Where(x => countryOf.GetValueOrDefault(x.Club) is { } n && Trades(n, d)).ToList();
        if (listed.Count == 0) return;
        var bidders = Bidders(yours);
        if (bidders.Count == 0) return;
        // every club that could buy, strongest first, and the same split by country, so each listed
        // man's suitors are a slice of a list rather than a query of their own: eighteen thousand
        // men are on the world's lists in a season
        var world = bidders.Values.OrderByDescending(b => b.Strength).ToList();
        var strengths = world.Select(b => b.Strength).ToArray();
        ReadConfederations();
        ReadForeigners();
        ReadStature();
        ReadClubWays(d);
        var nationOf = _conn.Rows<(long Club, long? Nation)>("""
            SELECT c.id, co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id
            WHERE c.id IN (SELECT club_id FROM career_world_listed)
            """).ToDictionary(x => x.Club, x => x.Nation);
        // the strength from which a club is one of the world's best, always in the band of a man
        // better than every side there is
        var stars = world[Math.Min(StarBuyers, world.Count) - 1].Strength;
        foreach (var x in listed)
        {
            // every listed man a club has a place for is bought: there is no roll (CareerGame.WindowPlan)
            var rng = Seeded.Rng(c.Seed, 27, x.Player * 100_000 + d.DayNumber);
            var age = Domain.Model.PlayerItem.AgeAt(x.Birth, d);
            var level = (int)x.Level;
            var position = (int)x.Position;
            var below = 3 + SquadAges.Allowance(age);
            var lowest = Math.Min(level - 5, stars);
            var value = Economy.Value(level, age);
            var homeNation = nationOf.GetValueOrDefault(x.Club);
            string StatusAt(Bidder s) => level >= s.Strength ? SquadStatus.Regular : age <= 20 ? SquadStatus.Youth : SquadStatus.Rotation;
            // a club comes for him if his level is in its band, it has the fee, a place for him and
            // the wage he would earn there, and has not signed off a list yet this week. The squads
            // and strengths move as clubs sign, so each is read off the club as it is now
            long wage = 0;
            bool Takes(Bidder b)
            {
                if (b.Club == x.Club || b.Budget < x.Asking || b.Room <= 0
                    || b.Strength > level + below || b.Strength < lowest || !b.Wants(position, level)) return false;
                wage = WageOffered(x.Player, level, value, StatusAt(b), x.Wage, b.Room, age, 0, b.Club, d);
                return wage <= b.Room;
            }
            // the club he fits best: the one whose side is nearest his level, at home before abroad
            // by what a man from abroad is worth to each club's way (CareerGame.ClubWays). A club
            // abroad comes only if its scouts work in his country, or he is famous. There is no roll
            // for home or abroad (docs/home-and-abroad-plan.md)
            int from = FirstAtOrBelow(strengths, level + below + StrengthDrift), to = FirstAtOrBelow(strengths, lowest - StrengthDrift - 0.001);
            double? Fit(Bidder b)
            {
                if (b.Nation == homeNation) return -Math.Abs(b.Strength - level) / 2.0;
                if (level < KnownAbroad && !Scouts(b.Club, homeNation)) return null;
                // and he has to clear its bar by what he costs it, not only be in its band
                var cost = AwayCostFor(b.Club, age, homeNation);
                if (level - cost * ClubWay.AtTheBar < b.Strength - below) return null;
                return -Math.Abs(b.Strength - level) / 2.0 - cost;
            }
            var buyer = to <= from ? null : world.Skip(from).Take(to - from)
                .Select(b => (Bidder: b, Fit: Fit(b))).Where(x => x.Fit != null)
                .OrderByDescending(x => x.Fit).ThenBy(x => x.Bidder.Club)
                .Select(x => x.Bidder).FirstOrDefault(Takes);
            if (buyer == null) continue;
            var status = StatusAt(buyer);
            // whether he will come for it at all (CareerGame.Wishes)
            if (Goes(x.Player, level, age, buyer.Strength, wage, x.Club, buyer.Club) is { Goes: false } no)
            {
                Collapsed(d, x.Player, x.Club, buyer.Club, x.Asking, wage, CollapseStages.Player, no.Why);
                continue;
            }
            // a club that sold him itself lately wants a reason to have him back (BuyBackReason)
            var sold = _conn.Rows<(long Id, long? Level)>("""
                SELECT id, level FROM transfer WHERE from_club_id = @buyer AND player_id = @player AND date >= @since
                ORDER BY date DESC LIMIT 1
                """, new { buyer = buyer.Club, player = x.Player, since = Iso(d.AddYears(-BuyBackYears)) }).FirstOrDefault();
            if (sold.Id > 0 && !BuyBackReason(sold.Level, level, free: false, wantedForLine: false))
            {
                Collapsed(d, x.Player, x.Club, buyer.Club, x.Asking, wage, CollapseStages.Seller, "sold him lately");
                continue;
            }
            Move(x.Player, x.Club, buyer.Club, x.Asking, wage, Contracts.Years(age, status), status, Contracts.ReleaseClause(value, status), d);
            settling.Add(x.Player);
            CountMove(x.Player, x.Club, buyer.Club);
            // the money it has spent is not there for the next man, and he is in its squad now
            buyer.Budget -= x.Asking;
            buyer.Room -= wage;
            buyer.Add(position, level);
            if (bidders.TryGetValue(x.Club, out var seller)) seller.Remove(position, level);
        }
    }

    /// <summary>How many of the world's strongest sides are always in the band of a man better than all of them.</summary>
    const int StarBuyers = 10;

    /// <summary>How far a club's strength may have moved since the morning's list was sorted: its band is tested again on the club itself.</summary>
    const double StrengthDrift = 1.0;

    /// <summary>The first of a list of strengths, strongest first, at or below the bound.</summary>
    static int FirstAtOrBelow(double[] strengths, double bound)
    {
        int low = 0, high = strengths.Length;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (strengths[mid] > bound) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    /// <summary>
    /// Every club but yours that could come in for a listed man this week: its senior squad as the
    /// market reads it (position and level), the shape it plays, and what it has to spend. A club
    /// with no wage room can pay nobody, and is no suitor (ClubFinance.WageBudget).
    /// </summary>
    Dictionary<long, Bidder> Bidders(long yours)
    {
        var money = _conn.Rows<(long Club, long? Nation, long Room, long Budget)>("""
            SELECT k.club_id, co.nation_id, k.wage_budget - k.wage_bill, k.transfer_budget FROM career_club k
            JOIN club c ON c.id = k.club_id JOIN competition co ON co.id = c.competition_id
            WHERE c.kind = 0 AND c.parent_club_id IS NULL AND k.club_id <> @yours
            """, new { yours }).ToDictionary(x => x.Club);
        var squads = _conn.Rows<(long Club, long Position, long Level)>("""
            SELECT p.club_id, p.registered_position, p.level FROM player p
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE p.club_id IS NOT NULL AND p.youth = 0 AND coalesce(g.retired, 0) = 0
              AND p.id NOT IN (SELECT player_id FROM loan)
            """).GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.Select(x => ((int)x.Position, (int)x.Level)).ToList());
        return money.Values
            .Where(m => squads.ContainsKey(m.Club))
            .ToDictionary(m => m.Club, m => new Bidder(m.Club, m.Nation, m.Room, m.Budget, squads[m.Club],
                Formations.ByName(ShapeOf(m.Club))));
    }

    /// <summary>A club that could buy a listed man this week, with its squad and what it has left to spend.</summary>
    internal sealed class Bidder(long club, long? nation, long room, long budget, List<(int Position, int Level)> squad, Formation shape)
    {
        public long Club { get; } = club;
        public long? Nation { get; } = nation;
        public long Room { get; set; } = room;
        public long Budget { get; set; } = budget;
        readonly List<(int Position, int Level)> _squad = squad;
        double? _strength;

        /// <summary>The level of its best eleven, which is what the market weighs clubs by.</summary>
        public double Strength => _strength ??= LineCover.Eleven(_squad.Select(p => p.Level));

        public void Add(int position, int level)
        {
            _squad.Add((position, level));
            _strength = null;
        }

        public void Remove(int position, int level)
        {
            var i = _squad.FindIndex(p => p.Position == position && p.Level == level);
            if (i < 0) return;
            _squad.RemoveAt(i);
            _strength = null;
        }

        /// <summary>
        /// Whether it has a place for him (<see cref="ListedPlace"/>): what its own squad plan would
        /// make of him once he came, so that a man bought off one list is not on its own at the next.
        /// </summary>
        public bool Wants(int position, int level) => ListedPlace(_squad, shape, position, level);
    }

    /// <summary>
    /// Whether a club has a place for a man it could buy off another club's list. A first team as big
    /// as a squad needs (<see cref="WorldFullSquad"/> within <see cref="FirstTeamBelow"/> of its
    /// eleven) takes only a man who would start (<see cref="LineCover.WouldStart"/>); any other takes
    /// one who would start or be the cover behind a starter — among the best two of his line for
    /// every place the shape puts there, the best three of its keepers — which is how its own squad
    /// plan reads a squad (Sim/SquadPlan.cs). A line the shape does not play has no place for anyone.
    /// </summary>
    internal static bool ListedPlace(IReadOnlyCollection<(int Position, int Level)> squad, Formation shape, int position, int level)
    {
        var line = LineCover.Of(position);
        if (!LineCover.Wanted(shape).TryGetValue(line, out var wanted)) return false;
        var eleven = LineCover.Eleven(squad.Select(p => p.Level));
        if (squad.Count(p => p.Level >= eleven - FirstTeamBelow) >= WorldFullSquad)
            return LineCover.WouldStart(squad, shape, position, level);
        var deep = line == LineCover.Keeper ? 3 : 2 * wanted;
        var behind = squad.Where(p => LineCover.Of(p.Position) == line).Select(p => p.Level).OrderDescending().Take(deep).ToList();
        return behind.Count < deep || level > behind[^1];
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
