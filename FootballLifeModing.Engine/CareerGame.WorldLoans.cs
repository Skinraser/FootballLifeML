using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The world's loans (docs/world-market-plan.md, item 3; docs/loans.md, "The rest of the world").
//
// Loans used to be a country's afterthought: once its clubs had traded, each lent one surplus boy of
// 23 or under, at most, to the first club of the same country that was short and had nobody better
// in his position, and a club borrowed one man at a time. Now a day of a window ends with one pass
// for every country that traded: the men their clubs would lend, each with the reason why (a young
// man to play, an older one to be off the bill, a man to raise money on), and the clubs with a
// reason still on their window plan after the day's buying. A man goes to the club he fits best,
// where he would start or be first cover, at home or abroad as a signing would; the reason sets the
// share of his wages, the fee, and an option or obligation to buy him.
public sealed partial class CareerGame
{
    /// <summary>A country that traded today, kept for the loans at the end of the day.</summary>
    sealed record LoanCountry(long Nation, List<Trader> Clubs, Dictionary<long, int> Held);

    /// <summary>The countries that traded today, for <see cref="WorldLoans"/>.</summary>
    readonly List<LoanCountry> _loanDay = [];

    /// <summary>The men signed or agreed today, the agreed ones of earlier days too (WorldMarket's own list).</summary>
    HashSet<long> _movedToday = [];

    /// <summary>How far above a borrower's eleven a man on loan may be: he goes where he plays, within reason.</summary>
    const int LoanAbove = 6;

    /// <summary>What a club would borrow for: the lines it is short of, any man at all, and each line of its shape as it stands.</summary>
    sealed record Want(HashSet<int> Short, bool Any, Dictionary<int, (int Wanted, int Count, int Weakest)> Lines, double Eleven);

    /// <summary>How many men one query of their contracts names.</summary>
    const int LoanChunk = 5000;

    /// <summary>A man a club would lend, why, and on what.</summary>
    sealed record Lendable(SquadPlayer Man, Trader From, LendReason Why, long Wage, string? Ends);

    /// <summary>
    /// The day's loans: every club of the countries that traded today lends the men it would lend, to
    /// the clubs of those countries that still need a man, best fit first. Run once a day of a window,
    /// after the buying, off the squads the buying left in memory.
    /// </summary>
    void WorldLoans(DateOnly d)
    {
        if (_ways.Count == 0) ReadClubWays(d);
        if (_loanDay.Count == 0) return;
        var mine = Current is { } now ? MyClub(now) : null;
        var clubs = _loanDay.SelectMany(x => x.Clubs).Where(t => t.Club != mine).ToList();
        // each club's head count as its own country's day left it: a country's list also holds the
        // clubs abroad it could buy from, counted as they were that morning
        var held = _loanDay.SelectMany(x => x.Clubs.Select(t => (t.Club, Held: x.Held.GetValueOrDefault(t.Club))))
            .GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.First().Held);
        // a country that traded early in the day kept its squads as they were that morning: a man
        // another country bought from it later is still in them, and in his new club's as well. The
        // men who moved today are put where they are now
        var moved = _movedToday.ToList();
        var whereNow = moved.Chunk(LoanChunk)
            .SelectMany(chunk => _conn.Rows<(long Player, long? Club)>("SELECT id, club_id FROM player WHERE id IN @chunk", new { chunk }))
            .ToDictionary(x => x.Player, x => x.Club);
        if (whereNow.Count > 0)
            foreach (var club in clubs)
                if (club.Squad.RemoveAll(p => whereNow.TryGetValue(p.Id, out var where) && where != club.Club) > 0) Forget(club);
        var onLoan = _conn.Rows<long>("SELECT player_id FROM loan").ToHashSet();
        var agreed = _conn.Rows<long>("SELECT player_id FROM transfer_agreed").ToHashSet();
        var listed = _conn.Rows<(long Player, string Reason)>("SELECT player_id, reason FROM career_world_listed")
            .ToDictionary(x => x.Player, x => x.Reason);
        var starts = Starts(d);

        // the men the clubs would lend: not one of the men it starts, not one it cannot spare, and
        // not below its floor
        var lend = new List<(SquadPlayer Man, Trader From, LendReason Why)>();
        foreach (var club in clubs)
        {
            if (club.Squad.Count < 11) continue;
            var room = held.GetValueOrDefault(club.Club) - LendFloor;
            if (room <= 0) continue;
            var starting = Best(club).Men;
            var cut = club.Squad.OrderByDescending(p => p.Level).Take(11).Min(p => p.Level) - SurplusBelow;
            foreach (var p in club.Squad.OrderBy(p => p.Level))
            {
                if (room <= 0) break;
                if (starting.Contains(p.Id) || onLoan.Contains(p.Id) || agreed.Contains(p.Id) || _settling.Contains(p.Id)) continue;
                var reason = listed.GetValueOrDefault(p.Id);
                if (LoanTerms.Why(p.Age, starts.GetValueOrDefault(p.Id) < NotPlaying, p.Level <= cut,
                        reason == ListingReasons.Surplus, reason == ListingReasons.Money) is not { } why) continue;
                if (!Cover(club).CanSpare(p.Position, p.Level)) continue;
                lend.Add((p, club, why));
                room--;
            }
        }
        if (lend.Count == 0) return;
        // their contracts: the whole table read straight through is quicker than naming twenty
        // thousand men in a query, which is what a day of a window has to lend
        var ids = lend.Select(x => x.Man.Id).ToHashSet();
        var contracts = new Dictionary<long, (long Player, long Wage, string Ends)>(ids.Count);
        foreach (var x in _conn.Rows<(long Player, long Wage, string Ends)>("SELECT player_id, wage, ends FROM contract"))
            if (ids.Contains(x.Player)) contracts[x.Player] = x;

        // the clubs that would borrow, and what for: a line it is still short of after the day's
        // buying, too few keepers, a starter going or playing poorly, too few senior men — or, with
        // room in its wage budget, a man who walks into its side, as a signing would (CareerGame.WindowPlan).
        // A club whose first team is full borrows only that.
        var wants = new Dictionary<long, Want?>();
        Want? Wants(Trader club)
        {
            if (wants.TryGetValue(club.Club, out var known)) return known;
            // a reserve side borrows nobody: its first team does the business (CareerGame.Family)
            if (IsLowerSide(club.Club)) return wants[club.Club] = null;
            if (club.Squad.Count < 11 || club.Bill > 0 && club.Bill >= club.Wage) return wants[club.Club] = null;
            // what its window plan has on it that a loan can fill (CareerGame.WindowPlan): read off the
            // squad in hand. A starter going or one playing poorly is a man who walks into the side, and
            // that any club with the room takes (below)
            var lines = new HashSet<int>();
            var any = false;
            if (FirstTeam(club) < BorrowFull)
            {
                var cover = Cover(club);
                lines = cover.Short().ToHashSet();
                if (cover.Keepers < MinKeepers) lines.Add(LineCover.Keeper);
                any = held.GetValueOrDefault(club.Club) < WorldShortSquad;
            }
            var shape = Formations.ByName(ShapeOf(club.Club));
            var state = LineCover.Wanted(shape).ToDictionary(w => w.Key, w =>
            {
                var men = club.Squad.Where(x => LineCover.Of(x.Position) == w.Key).Select(x => x.Level).OrderDescending().Take(w.Value).ToList();
                return (Wanted: w.Value, Count: men.Count, Weakest: men.Count == 0 ? 0 : men[^1]);
            });
            return wants[club.Club] = new Want(lines, any, state, Eleven(club));
        }

        // the clubs by the level of their side, so a man is weighed only against those he could play for
        var byLevel = clubs.Select(t => (Club: t, Level: Eleven(t))).OrderBy(x => x.Level).ToList();
        var levels = byLevel.Select(x => x.Level).ToList();


        // the best men first, each to the club he fits best
        foreach (var (p, from, why) in lend.OrderByDescending(x => x.Man.Level))
        {
            if (held.GetValueOrDefault(from.Club) <= LendFloor || !from.Squad.Contains(p)) continue;
            var line = LineCover.Of(p.Position);
            var contract = contracts.TryGetValue(p.Id, out var k) ? k : default;
            var wage = contract.Wage > 0 ? contract.Wage : Economy.Wage(Economy.Value(p.Level, p.Age));
            var pct = LoanTerms.WageShare(why, p.Age, p.Level);
            var share = Economy.Round(wage * pct / 100.0);
            var worth = FeeValue(Economy.Value(p.Level, p.Age), contract.Ends, d);

            Trader? best = null;
            var bestFit = double.MinValue;
            var bestStarts = false;
            // he goes to play: good enough to start there or be first cover, and not so much better
            // than the side that he would not go
            var first = levels.BinarySearch(p.Level - LoanAbove - 0.5);
            for (var i = first < 0 ? ~first : first; i < byLevel.Count && byLevel[i].Level <= p.Level + LineCover.StarterBelow + 0.5; i++)
            {
                var club = byLevel[i].Club;
                if (club.Club == from.Club) continue;
                if (Wants(club) is not { } want) continue;
                if (p.Level < want.Eleven - LineCover.StarterBelow || p.Level > want.Eleven + LoanAbove) continue;
                if (!want.Lines.TryGetValue(line, out var at)) continue;
                var step = at.Count < at.Wanted ? p.Level : p.Level - at.Weakest;
                // a line it is short of takes a man who would start or be first cover; anything else
                // only a man who walks into its side
                var needed = want.Any || want.Short.Contains(line);
                if (needed ? step < 0 : step < UpgradeGain) continue;
                if (club.Bill + share > club.Wage) continue;
                var startsThere = step > 0;
                var fee = LoanTerms.Fee(why, worth, startsThere);
                if (fee > club.Transfer) continue;
                var abroad = club.Nation != from.Nation;
                // abroad, a club borrows only where its scouts work, or a man everybody knows
                if (abroad && p.Level < KnownAbroad && !Scouts(club.Club, from.Nation)) continue;
                // and a man from abroad has to clear its bar by what he costs it (CareerGame.ClubWays)
                var away = abroad ? AwayCostFor(club.Club, p.Age, from.Nation) : 0;
                if (abroad && p.Level - away * ClubWay.AtTheBar < want.Eleven - LineCover.StarterBelow) continue;
                // the line it is short of first, then the man nearest its side; at home before abroad
                // by what a man from abroad is worth to the club's way
                var fit = (needed ? 2 : 0) - Math.Abs(p.Level - want.Eleven) / 2.0 - away;
                if (fit <= bestFit) continue;
                (best, bestFit, bestStarts) = (club, fit, startsThere);
            }
            if (best == null) continue;

            var feeDue = LoanTerms.Fee(why, worth, bestStarts);
            var (option, obligation) = LoanTerms.After(why, bestStarts);
            long? optionFee = option ? OptionPrice(from.Club, p.Id, p.Level, p.Age, d) : null;
            Lend(p.Id, from.Club, best.Club, wage, pct, optionFee, obligation, d, fee: feeDue);
            onLoan.Add(p.Id);
            held[from.Club] = held.GetValueOrDefault(from.Club) - 1;
            held[best.Club] = held.GetValueOrDefault(best.Club) + 1;
            from.Squad.Remove(p);
            best.Squad.Add(p);
            best.Bill += share;
            best.Transfer -= feeDue;
            from.Bill = Math.Max(0, from.Bill - share);
            CountMove(p.Id, from.Club, best.Club);
            // both squads have changed: what was read off them is wrong from here on (Forget), and
            // the borrower has one reason fewer
            Forget(from);
            Forget(best);
            wants.Remove(best.Club);
            wants.Remove(from.Club);
        }
    }
}
