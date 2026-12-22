using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// Every club's money (docs/economy.md). A club earns from its gate, its broadcasters, its
// sponsors and the owner, from prize money and from European nights; it pays its wages and what
// it costs to keep the place running, every Monday; and next season's budgets come from what it
// earned this one.
//
// There are twelve thousand clubs, so nothing here may cost anything per club per day. What a
// club earns and what it costs are worked out once a season and kept on its row, and a week's
// wages or a month's television money is then one statement over the whole world.
public sealed partial class CareerGame
{
    /// <summary>
    /// What a club starts with in the bank: about half a season's wages. It used to be a share of
    /// what the squad was worth, which stopped meaning anything once squad values down the pyramid
    /// became realistic — a club's reserve is measured against what it has to pay out every week,
    /// not against what its players would fetch, and on the old rule every club in the world began
    /// unable to cover three months of its own wages (docs/economy.md).
    /// </summary>
    const int OpeningWeeksOfWages = 26;

    /// <summary>
    /// Works out every club's money for the season beginning: what it is reckoned to earn, what
    /// its wages cost, what it may spend. Run as a career begins and again each 30 June.
    /// </summary>
    /// <param name="at">The day the figures are worked out on (ages are counted from it).</param>
    /// <param name="season">The season just gone, whose takings are kept; null as a career begins.</param>
    internal void PlanFinances(DateOnly at, int? season = null)
    {
        var books = ReadSquads(at);
        if (books == null) return;
        var (worth, natural, league, levels) = books;
        var contracts = _conn.Rows<(long Player, long Wage)>("SELECT player_id, wage FROM contract")
            .ToDictionary(k => k.Player, k => k.Wage);
        var wages = new Dictionary<long, long>();
        var tiers = LeagueTiers();
        var pulls = CountryPulls(worth, league, tiers);
        var nations = _conn.Rows<(long Competition, long? Nation)>("SELECT id, nation_id FROM competition")
            .ToDictionary(x => x.Competition, x => x.Nation);
        var codes = NationCodes();
        var topFlights = TopFlights(tiers);
        // what each league can afford to pay, from what it earns against what its men would cost
        // (PlanPayScales); a man without a contract is paid at that
        // and how much money each country's football has: where the reckoning would pay its men far
        // more than they really earn, everything its clubs take is brought down together (PlanCountryMoney)
        PlanCountryMoney(books, tiers, pulls, nations, codes, topFlights);
        // what each club ACTUALLY took from football last season — its gate, its broadcasters,
        // its sponsors, its prize money and its European nights — read before the counters are
        // cleared. Next season's budgets come from that rather than from a reckoning that never
        // knew about the prize money or the European run, which is how a club could earn half as
        // much again as its budgets assumed and simply bank the difference (docs/economy.md).
        // Transfer fees are left out on purpose: selling a player is not turnover.
        // Except a club that has just gone up or down: last season's money was another league's,
        // and budgeting a relegated club on its top-flight takings handed it a top-flight
        // operating cost and wage budget for a season on second-division income. It is reckoned
        // on its new league instead, as a club with no season behind it is.
        var earned = Earned();
        foreach (var moved in ChangedDivision(season)) earned.Remove(moved);
        PlanPayScales(worth, natural, league, tiers, pulls, nations, codes, topFlights, earned);
        // and anybody under this season's floor is raised to it before the bills are added up
        var raised = BelowFloors(at);
        using (var raising = _conn.BeginTransaction())
        {
            RaiseToFloors(raised, raising);
            raising.Commit();
        }
        foreach (var k in raised) contracts[k.Player] = k.Floor;
        TellAboutRaises(raised);
        foreach (var (club, men) in natural)
        {
            var pay = PayScale(club);
            wages[club] = men.Sum(m => contracts.TryGetValue(m.Player, out var w) ? w
                : pay.Capped(Math.Max(Economy.Round(m.Wage * pay.Scale), pay.Floor(m.Value)), m.Value));
        }

        // a player on loan is in his borrowing club's squad above, so his whole wage has landed
        // on that club's bill: the owner's share of it is moved back to the owner
        foreach (var loan in LoanShares())
        {
            var wage = _conn.ExecuteScalar<long?>("SELECT wage FROM contract WHERE player_id = @player", new { player = loan.PlayerId });
            if (wage is not { } w) continue;
            var owners = Economy.Round(w * (1 - loan.Share));
            if (wages.ContainsKey(loan.Club)) wages[loan.Club] = Math.Max(0, wages[loan.Club] - owners);
            if (wages.ContainsKey(loan.Owner)) wages[loan.Owner] += owners;
        }

        // the clubs that employ staff pay them as well as the players
        foreach (var (club, staff) in _conn.Rows<(long Club, long Wages)>(
                     "SELECT club_id, sum(wage) FROM staff WHERE club_id IS NOT NULL GROUP BY club_id"))
            if (wages.ContainsKey(club)) wages[club] += staff;

        // how big a name each club is, on the one 0-100 scale the whole career reads: worked out
        // here from the levels already in hand rather than from career_strength, which a career
        // being started has not written yet (CareerGame.Jobs)
        var standings = levels.ToDictionary(x => x.Key,
            x => Standing(x.Value.OrderByDescending(l => l).Take(11).Average()));
        // who pays to have their name on each club, and what that is worth it a season. A club's
        // commercial income is the sum of its deals now (docs/sponsorship.md).
        // the season about to START. The summer's plan is run on 30 June and is given the season
        // just gone, which is the one before it — reading the year off the date alone would have
        // rolled the deals for the season that has just finished, so none of them ever expired.
        var beginning = season is { } gone ? gone + 1 : at.Month >= 7 ? at.Year : at.Year - 1;
        var clubTiers = league.ToDictionary(x => x.Key, x => tiers.GetValueOrDefault(x.Value, 1));
        var commercial = SignSponsorships(beginning, at, worth, standings, clubTiers);

        // how big each league's clubs are, for their share of its broadcasting money (ClubFinance.TvShare)
        var meanRoot = worth.GroupBy(w => league[w.Key]).ToDictionary(g => g.Key, g => g.Average(w => Math.Sqrt(w.Value)));
        // what each league's broadcasting is against its top division's, where its file says (LeagueStructure.TvOfTop)
        var tvOfTop = LeagueTvOfTop();
        // and what the clubs relegated from a top division are still paid, this season and the one gone
        var parachutes = Parachutes(beginning, topFlights);
        var balances = _conn.Rows<(long Club, long Balance)>("SELECT club_id, balance FROM career_club")
            .ToDictionary(b => b.Club, b => b.Balance);
        // last season's takings stand for next season's (above),
        // except for its sponsors: what they will pay next season is already signed, so that is
        // what counts rather than what they paid in the last one. A club that went a season with
        // its shirt empty and has just signed a deal is not budgeted as if it never would.
        var sponsorsPaid = _conn.Rows<(long Club, long Commercial)>("SELECT club_id, in_commercial FROM career_club")
            .ToDictionary(e => e.Club, e => e.Commercial);

        var plans = worth.Select(w =>
        {
            var club = w.Key;
            var competition = league[club];
            var tier = tiers.GetValueOrDefault(competition, 1);
            var pull = nations.GetValueOrDefault(competition) is { } nation ? pulls.GetValueOrDefault(nation, w.Value) : w.Value;
            // and in the countries whose clubs are bankrolled, what the owners put in: paid with
            // the league's money, so it is income like any other (ClubFinance.OwnerMoney)
            var backing = nations.GetValueOrDefault(competition) is { } owned
                ? ClubFinance.Backing(codes.GetValueOrDefault(owned), topFlights.Contains(competition)) : 0;
            var countryMoney = MoneyOf(club);
            var football = ClubFinance.Of(w.Value, tier, pull, tvOfTop.GetValueOrDefault(competition)).Scaled(countryMoney);
            backing = Economy.Round(backing * Math.Min(1, countryMoney));
            // a parachute is a share of what a top-division club takes from broadcasting, at the
            // country's money like the rest. Last season's is taken back out of what the club
            // earned, so a club in its second season down is not budgeted on its first's.
            var topTv = ClubFinance.TopTv(pull) * Math.Min(1, countryMoney);
            var (chuteNow, chuteGone) = parachutes.GetValueOrDefault(club);
            var chute = Economy.Round(topTv * chuteNow);
            var chuteBefore = Economy.Round(topTv * chuteGone);
            var income = football with
            {
                Tv = Economy.Round(football.Tv * ClubFinance.TvShare(w.Value, meanRoot.GetValueOrDefault(competition))) + backing,
            };
            // what it will earn next season as the reckoning has it, unless it has a season
            // behind it, in which case what it really earned is the better guide
            // a club with no season behind it still knows roughly what its league will pay it:
            // the reckoning covers the gate, the broadcasters and the sponsors, and the merit
            // money is the one other stream that arrives whatever else happens
            var turnover = earned.GetValueOrDefault(club) is > 0 and var had
                // what the sponsors paid includes the bonuses the season actually won; what is
                // signed for the next is only what the deals guarantee. Whichever is more counts,
                // so neither a bonus earned nor a deal just signed is thrown away.
                ? had - sponsorsPaid.GetValueOrDefault(club)
                      + Math.Max(sponsorsPaid.GetValueOrDefault(club), commercial.GetValueOrDefault(club))
                      - Math.Min(chuteBefore, had) + chute
                // and its sponsors pay what they have signed for, where they have signed
                : income.Total - income.Commercial + commercial.GetValueOrDefault(club, income.Commercial)
                  + Economy.Round(income.Tv * ClubFinance.PrizeOfTv) + chute;
            var bill = wages[club];
            var balance = balances.TryGetValue(club, out var money) ? money : Economy.Round(bill * (double)OpeningWeeksOfWages);
            return new
            {
                club, balance,
                transfer = ClubFinance.TransferBudget(w.Value, turnover, balance),
                // as a career begins, a club can at least pay the contracts it starts with: nobody
                // is handed a squad it cannot afford on day one. From then on, what it earns decides
                wage = season == null ? Math.Max(ClubFinance.WageBudget(turnover, balance), bill)
                                      : ClubFinance.WageBudget(turnover, balance),
                stadium = (long)ClubFinance.Capacity(w.Value),
                gate = ClubFinance.GatePerMatch(income.Gate),
                tv = income.Tv + chute, commercial = commercial.GetValueOrDefault(club, income.Commercial),
                bill, running = ClubFinance.Running(bill),
                operating = ClubFinance.Operating(turnover) / 52,
            };
        }).ToList();

        // a club and its reserve sides are one club (docs/b-team-plan.md): the B team's wages, its
        // running costs and what it takes are its first team's, and its own row keeps nothing but
        // the name the table needs. The first team's wage budget grows by what the B team costs,
        // so paying it is planned for rather than found missing every Monday.
        if (Parents().Count > 0)
        {
            var byClub = plans.ToDictionary(p => p.club);
            foreach (var side in Parents().Keys.OrderByDescending(k => ReserveTeams.Depth(k, ParentOf())))
            {
                if (!byClub.TryGetValue(side, out var l) || !byClub.TryGetValue(FamilyRoot(side), out var r)) continue;
                var familyBill = r.bill + l.bill;
                byClub[r.club] = r with
                {
                    bill = familyBill, running = ClubFinance.Running(familyBill), operating = r.operating + l.operating,
                    tv = r.tv + l.tv, commercial = r.commercial + l.commercial, gate = r.gate + l.gate, wage = r.wage + l.bill,
                };
                byClub[side] = l with
                {
                    bill = 0, running = 0, operating = 0, tv = 0, commercial = 0, gate = 0, wage = 0, transfer = 0,
                    balance = balances.ContainsKey(side) ? l.balance : 0,
                };
            }
            plans = plans.Select(p => byClub[p.club]).ToList();
        }

        // only the clubs whose season ends today are given the next one's money (CareerGame.SeasonTurn)
        plans = plans.Where(p => Turning(p.club)).ToList();
        using var tx = _conn.BeginTransaction();
        if (season is { } over) KeepSeasonFinances(over, tx);
        _conn.Execute("""
            INSERT INTO career_club (club_id, balance, transfer_budget, wage_budget, stadium, gate_match, tv_income,
                                     commercial_income, wage_bill, running_cost, operating_cost)
            VALUES (@club, @balance, @transfer, @wage, @stadium, @gate, @tv, @commercial, @bill, @running, @operating)
            ON CONFLICT(club_id) DO UPDATE SET
                transfer_budget = excluded.transfer_budget, wage_budget = excluded.wage_budget, stadium = excluded.stadium,
                gate_match = excluded.gate_match, tv_income = excluded.tv_income, commercial_income = excluded.commercial_income,
                wage_bill = excluded.wage_bill, running_cost = excluded.running_cost, operating_cost = excluded.operating_cost
            """, plans, tx);
        // a fee agreed for a deal that has not moved yet is still held out of the new budget (CareerGame.Agreed)
        _conn.Execute("""
            UPDATE career_club SET transfer_budget = transfer_budget
                - (SELECT coalesce(sum(fee - coalesce((SELECT later FROM career_deal_terms WHERE of = 'agreed' AND ref_id = player_id), 0)), 0)
                   FROM transfer_agreed WHERE to_club_id = career_club.club_id)
            WHERE club_id IN (SELECT to_club_id FROM transfer_agreed) AND club_id IN @turning
            """, new { turning = plans.Select(p => p.club).ToList() }, tx);
        tx.Commit();
        // what a European night pays is read from these books, which have just been rewritten,
        // and so is the most a league pays one man (LeagueWageCaps)
        ForgetContinentalFees();
        _payScales = null; _marketScales = null;
    }

    /// <summary>
    /// Each country's top division: the highest level its structure gives, and among leagues the
    /// structures say nothing about — all of which come out at level 1 — the strongest, by the
    /// average level of its players. Without that, a country with no structure file had every one
    /// of its leagues counted as its top flight, and the American second tier was bankrolled like MLS.
    /// </summary>
    HashSet<long> TopFlights(Dictionary<long, int> tiers)
    {
        var leagues = _conn.Rows<(long Competition, long Nation, double Level)>("""
            SELECT co.id, co.nation_id, avg(p.level) FROM competition co JOIN club c ON c.competition_id = co.id
            JOIN player p ON p.club_id = c.id WHERE co.nation_id IS NOT NULL AND p.youth = 0 GROUP BY co.id
            """);
        return leagues.GroupBy(l => l.Nation)
            .Select(g => g.OrderBy(l => tiers.GetValueOrDefault(l.Competition, 1)).ThenByDescending(l => l.Level).First().Competition)
            .ToHashSet();
    }

    /// <summary>
    /// The clubs promoted or relegated at the end of the season just gone, now in their new league;
    /// none as a career begins.
    /// </summary>
    HashSet<long> ChangedDivision(int? season) => season is { } gone
        ? _conn.Rows<long>("SELECT club_id FROM career_division_move WHERE season = @gone AND applied_on IS NOT NULL",
            new { gone }).ToHashSet()
        : [];

    /// <summary>
    /// Each league's broadcasting as a share of its country's top division's, for the leagues whose
    /// structure file names it (LeagueStructure.TvOfTop). The rest are left to ClubFinance.TvOfTop.
    /// </summary>
    Dictionary<long, double?> LeagueTvOfTop() =>
        WorldLeagues().Where(l => l.League.TvOfTop is > 0).ToDictionary(l => l.CompetitionId, l => l.League.TvOfTop);

    /// <summary>
    /// The parachute shares (ClubFinance.ParachuteShare) of every club below a top division that
    /// has been in one paying parachutes: for the season <paramref name="beginning"/> and for the
    /// one before it, by how many seasons the club has been down. A club relegated at the end of
    /// 2027/28 is in its first season down in 2028/29.
    /// </summary>
    Dictionary<long, (double Now, double Gone)> Parachutes(int beginning, HashSet<long> topFlights)
    {
        var rules = WorldLeagues().Where(l => l.League.Parachute is { Count: > 0 })
            .ToDictionary(l => l.CompetitionId, l => (IReadOnlyList<double>)l.League.Parachute!);
        var shares = new Dictionary<long, (double, double)>();
        if (rules.Count == 0) return shares;
        var now = _conn.Rows<(long Club, long Competition)>("SELECT id, competition_id FROM club WHERE competition_id IS NOT NULL")
            .ToDictionary(x => x.Club, x => x.Competition);
        // the last season each club finished in a top division that pays parachutes
        foreach (var (club, competition, season) in _conn.Rows<(long Club, long Competition, long Season)>("""
                     SELECT f.club_id, f.competition_id, f.season FROM career_league_final f
                     WHERE f.competition_id IN @tops
                       AND f.season = (SELECT max(g.season) FROM career_league_final g
                                       WHERE g.club_id = f.club_id AND g.competition_id IN @tops)
                     """, new { tops = rules.Keys.ToList() }))
        {
            // still up, or not in a league at all
            if (!now.TryGetValue(club, out var here) || topFlights.Contains(here) || rules.ContainsKey(here)) continue;
            var down = beginning - (int)season;
            var share = (ClubFinance.ParachuteShare(rules[competition], down), ClubFinance.ParachuteShare(rules[competition], down - 1));
            if (share.Item1 > 0 || share.Item2 > 0) shares[club] = share;
        }
        return shares;
    }

    /// <summary>What each club took from football over the season so far: gate, broadcasting, sponsors, prize money.</summary>
    Dictionary<long, long> Earned() =>
        _conn.Rows<(long Club, long Income)>("SELECT club_id, in_gate + in_tv + in_commercial + in_prize FROM career_club")
            .ToDictionary(e => e.Club, e => e.Income);

    /// <summary>Each league's level in its country's pyramid; 1 for a league no structure file describes.</summary>
    Dictionary<long, int> LeagueTiers() =>
        WorldLeagues().ToDictionary(l => l.CompetitionId, l => Math.Max(1, l.League.Level));

    /// <summary>
    /// How strong each country is, as the average squad value of its top division. It is the one
    /// number that separates a television deal worth a hundred million from one worth a hundred
    /// thousand, and it comes out of the database rather than a table anyone has to keep.
    /// </summary>
    Dictionary<long, long> CountryPulls(Dictionary<long, long> worth, Dictionary<long, long> league, Dictionary<long, int> tiers)
    {
        var nations = _conn.Rows<(long Competition, long? Nation)>("SELECT id, nation_id FROM competition WHERE nation_id IS NOT NULL")
            .ToDictionary(x => x.Competition, x => x.Nation!.Value);
        // the top division a country actually has in the database: usually level 1, but a country
        // the data only has a second division of is judged on that
        var best = new Dictionary<long, int>();
        foreach (var (competition, nation) in nations)
            if (league.ContainsValue(competition) || worth.Count == 0)
            {
                var tier = tiers.GetValueOrDefault(competition, 1);
                if (!best.TryGetValue(nation, out var had) || tier < had) best[nation] = tier;
            }
        var totals = new Dictionary<long, (long Sum, int Clubs)>();
        foreach (var (club, value) in worth)
        {
            var competition = league[club];
            if (!nations.TryGetValue(competition, out var nation)) continue;
            if (tiers.GetValueOrDefault(competition, 1) != best.GetValueOrDefault(nation, 1)) continue;
            var had = totals.GetValueOrDefault(nation);
            totals[nation] = (had.Sum + value, had.Clubs + 1);
        }
        return totals.ToDictionary(t => t.Key, t => t.Value.Clubs == 0 ? 0 : t.Value.Sum / t.Value.Clubs);
    }

    /// <summary>Keeps what every club took and spent over the season just gone, and clears the counters.</summary>
    void KeepSeasonFinances(int season, SqliteTransaction tx)
    {
        _conn.Execute($"""
            INSERT OR REPLACE INTO career_club_finance (club_id, season, gate, tv, commercial, prize, transfers_in,
                                                        wages, running, transfers_out, balance)
            SELECT club_id, @season, in_gate, in_tv, in_commercial, in_prize, in_transfers,
                   out_wages, out_running, out_transfers, balance
            FROM career_club WHERE {TurningSql("club_id")}
            """, new { season }, tx);
        _conn.Execute($"""
            UPDATE career_club SET in_gate = 0, in_tv = 0, in_commercial = 0, in_prize = 0, in_transfers = 0,
                                   out_wages = 0, out_running = 0, out_transfers = 0
            WHERE {TurningSql("club_id")}
            """, transaction: tx);
    }

    // ---- what is paid, and when ----

    /// <summary>Every Monday: the world's wages, and what it costs to keep every club running.</summary>
    void PayWeekly() => _conn.Execute("""
        UPDATE career_club SET balance = balance - wage_bill - running_cost - operating_cost,
                               out_wages = out_wages + wage_bill,
                               out_running = out_running + running_cost + operating_cost
        """);

    /// <summary>The first of the month: a twelfth of every club's television and commercial money.</summary>
    void PayMonthly() => _conn.Execute("""
        UPDATE career_club SET balance = balance + tv_income / 12 + commercial_income / 12,
                               in_tv = in_tv + tv_income / 12, in_commercial = in_commercial + commercial_income / 12
        """);

    /// <summary>The gate at the home clubs of a day's matches, and what a continental night pays.</summary>
    void PayMatchday(IReadOnlyList<Played> matches, SqliteTransaction tx)
    {
        // Your own ground has people in it (docs/fans.md): who comes depends on how it is going,
        // who is visiting and what you are charging, so the gate is counted rather than paid as a
        // flat nineteenth of a season. Every other club in the world is paid exactly as before —
        // there is nobody to model a crowd for.
        var mine = Current is { } c ? MyClub(c) : null;
        foreach (var m in matches.Where(m => m.Home == mine))
        {
            var gate = GateFor(m.FixtureId, m.Home, m.Away, Require().Date, tx);
            _conn.Execute("UPDATE career_club SET balance = balance + @gate, in_gate = in_gate + @gate WHERE club_id = @home",
                new { gate, home = m.Home }, tx);
        }
        _conn.Execute("UPDATE career_club SET balance = balance + gate_match, in_gate = in_gate + gate_match WHERE club_id = @home",
            matches.Where(m => m.Home != mine).Select(m => new { home = m.Home }), tx);
        // your own European nights are mirrored into the fixture list, so they are paid here;
        // the world's are played out of career_cont_match and paid there (PlayContinentalMatches)
        var ids = matches.Select(m => m.FixtureId).ToList();
        var scores = matches.ToDictionary(m => m.FixtureId, m => (m.Result.HomeGoals, m.Result.AwayGoals));
        var nights = _conn.Rows<(long Fixture, long Match, string Competition, long Home, long Away)>("""
            SELECT f.id, m.id, m.competition, f.home_club_id, f.away_club_id FROM fixture f
            JOIN career_cont_match m ON m.id = f.cont_match_id
            WHERE f.id IN @ids AND f.cont_match_id IS NOT NULL
            """, new { ids }, tx)
            .Select(n => (n.Match, n.Competition, n.Home, n.Away, scores[n.Fixture].HomeGoals, scores[n.Fixture].AwayGoals)).ToList();
        PayContinentalNights(nights, tx);
    }

    /// <summary>
    /// What a European night pays the two clubs in it. The money comes from the COMPETITION —
    /// a share of what the clubs entered in it earn between them — rather than from a share of
    /// what each club earns itself, which is what it used to be. That one change is most of why
    /// the continental money was wrong: it paid a club in proportion to how rich it already was,
    /// so a Champions League night was worth twenty times more to Madrid than to the champions of
    /// Moldova playing them, when in life it is the same cheque (docs/economy.md).
    /// </summary>
    internal void PayContinentalNights(IReadOnlyList<(long Match, string Competition, long Home, long Away, int HomeGoals, int AwayGoals)> nights,
                                       SqliteTransaction? tx = null)
    {
        if (nights.Count == 0) return;
        // a competition that publishes its prize money pays by results and rounds instead
        // (CareerGame.ContinentalPrizes); the rest pay the flat fee
        var prized = PayMatchPrizes(nights, tx);
        var fees = ContinentalFees(tx);
        foreach (var group in nights.Where(n => !prized.Contains(n.Match)).GroupBy(n => n.Competition))
        {
            var fee = fees.GetValueOrDefault(group.Key);
            if (fee <= 0) continue;
            // paid as a prize is, and kept the same way, so the books can say which competition
            // the money came from as soon as it is paid (FinanceSeasons)
            foreach (var n in group)
            {
                var edition = _conn.ExecuteScalar<int>("SELECT edition FROM career_cont_match WHERE id = @id", new { id = n.Match }, tx);
                PayPrize(edition, group.Key, "night:" + n.Match, n.Home, fee, tx);
                PayPrize(edition, group.Key, "night:" + n.Match, n.Away, fee, tx);
            }
        }
    }

    /// <summary>
    /// Before a European night's flat fee was kept by competition, it went into the club's
    /// broadcasting money with nothing to say where from. Once a save, your club's past nights are
    /// written down — the money itself was paid at the time and is not paid again — so its books
    /// can show what each competition brought in. What they paid is read off the closed books: a
    /// season's broadcasting money less the club's yearly deal is what its European nights earned,
    /// shared over them. The fee worked out today would not do: it follows the clubs' books as they
    /// are now, and said six Georgian nights of 2027 paid more than the club's whole broadcasting
    /// income that year.
    /// </summary>
    const string NightsRecordedKey = "cont_nights_recorded", NightsRecordedVersion = "1";

    internal void RecordPastNightsOnce()
    {
        if (db.GetMeta(NightsRecordedKey) == NightsRecordedVersion) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'career_cont_prize'") == 0) return;
        if (Current is { } c && MyClub(c) is { } club)
        {
            var deal = _conn.ExecuteScalar<long?>("SELECT tv_income FROM career_club WHERE club_id = @club", new { club }) ?? 0;
            var books = _conn.Rows<(long Season, long Tv)>("SELECT season, tv FROM career_club_finance WHERE club_id = @club", new { club })
                .ToDictionary(x => (int)x.Season, x => x.Tv);
            // your played nights in editions that kept no prize for you: they were paid flat
            var nights = _conn.Rows<(long Match, int Edition, string Competition)>("""
                SELECT m.id, m.edition, m.competition FROM career_cont_match m
                WHERE m.home_goals IS NOT NULL AND (m.home_club_id = @club OR m.away_club_id = @club)
                  AND NOT EXISTS (SELECT 1 FROM career_cont_prize p
                                  WHERE p.edition = m.edition AND p.competition = m.competition AND p.club_id = @club)
                """, new { club });
            using var tx = _conn.BeginTransaction();
            // an edition is booked to the season it starts in, as the books show it (FinanceSeasons)
            foreach (var season in nights.GroupBy(n => n.Edition))
            {
                if (!books.TryGetValue(season.Key, out var tv) || tv - deal <= 0) continue;
                var fee = (tv - deal) / season.Count();
                foreach (var n in season)
                    _conn.Execute("""
                        INSERT OR IGNORE INTO career_cont_prize (edition, competition, what, club_id, amount)
                        VALUES (@edition, @competition, @what, @club, @fee)
                        """, new { edition = n.Edition, competition = n.Competition, what = "night:" + n.Match, club, fee }, tx);
            }
            tx.Commit();
        }
        db.SetMeta(NightsRecordedKey, NightsRecordedVersion);
    }

    Dictionary<string, long>? _continentalFees;

    /// <summary>
    /// What one night of each European competition pays, worked out once a season from what the
    /// clubs that entered it earn. A competition the career has nobody's books for pays nothing.
    /// </summary>
    Dictionary<string, long> ContinentalFees(SqliteTransaction? tx = null)
    {
        if (_continentalFees != null) return _continentalFees;
        var season = Current?.SeasonYear ?? 0;
        return _continentalFees = _conn.Rows<(string Competition, double Field)>("""
            SELECT e.competition, avg(cc.tv_income + cc.commercial_income + cc.gate_match * @matches)
            FROM career_cont_entry e JOIN career_club cc ON cc.club_id = e.club_id
            WHERE e.edition IN @years
            GROUP BY e.competition
            """, new { matches = ClubFinance.HomeMatches, years = new[] { season, season + 1 } }, tx)
            .ToDictionary(r => r.Competition, r => ClubFinance.ContinentalFee((long)r.Field), StringComparer.Ordinal);
    }

    /// <summary>The fees are read from the books, and the books are rewritten every 30 June.</summary>
    void ForgetContinentalFees() => _continentalFees = null;

    /// <summary>A league has settled: its clubs are paid for where they finished.</summary>
    void PayLeaguePrize(long competition, int season, IReadOnlyList<(long Club, int Position)> table)
    {
        if (table.Count == 0) return;
        // merit money comes out of the league's pool, so it is paid on the league's average deal: a
        // club's own share of the pool already carries how big it is, and where it finished is all
        // the merit money is for. The middle club's deal rather than the average: a handful of clubs
        // on parachutes from the division above would otherwise double a second division's pool.
        var deals = _conn.Rows<long>("SELECT tv_income FROM career_club WHERE club_id IN @clubs ORDER BY tv_income",
            new { clubs = table.Select(t => t.Club).ToList() }).ToList();
        var tv = deals.Count == 0 ? 0 : deals[deals.Count / 2];
        var prizes = table
            .Select(t => new { club = t.Club, prize = ClubFinance.LeaguePrize(tv, t.Position, table.Count) })
            .Where(p => p.prize > 0).ToList();
        if (prizes.Count == 0) return;
        _conn.Execute("UPDATE career_club SET balance = balance + @prize, in_prize = in_prize + @prize WHERE club_id = @club", prizes);
        if (Current is { } c && MyClub(c) is { } at && prizes.FirstOrDefault(p => p.club == at) is { } mine && competition == c.CompetitionId)
            Send(c.Date, "finance", "Prize money",
                $"{ClubName(at)} earned €{Money(mine.prize)} in prize money for the {SeasonCalendar.Label(season)} season.",
                data: new { card = "prize", competition = db.NameOf("competition", competition), season = SeasonCalendar.Label(season),
                            amount = mine.prize, place = table.First(t => t.Club == at).Position, of = table.Count });
    }

    /// <summary>
    /// A fee changing hands: the money, the budgets, and both clubs' wage bills. What of the fee
    /// reaches the seller's budgets is <paramref name="toBudgets"/>: half, to transfers, unless the
    /// seller is your club and your rule says otherwise (CareerGame.MoneyRule).
    /// </summary>
    void MoveMoney(long? from, long to, long fee, long wage, long oldWage, (long Transfers, long WagesWeekly) toBudgets,
                   SqliteTransaction tx)
    {
        // a reserve side has no money of its own: a man bought into it, or sold out of it, is its first team's business
        to = FamilyRoot(to);
        if (from is { } f) from = FamilyRoot(f);
        _conn.Execute("""
            UPDATE career_club SET balance = balance - @fee, transfer_budget = transfer_budget - @fee,
                                   out_transfers = out_transfers + @fee,
                                   wage_bill = wage_bill + @wage, running_cost = (wage_bill + @wage) * @running / 100
            WHERE club_id = @to
            """, new { fee, to, wage, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);
        if (from is { } seller)
            _conn.Execute("""
                UPDATE career_club SET balance = balance + @fee, transfer_budget = transfer_budget + @transfers,
                                       wage_budget = wage_budget + @weekly,
                                       in_transfers = in_transfers + @fee,
                                       wage_bill = max(0, wage_bill - @oldWage),
                                       running_cost = max(0, wage_bill - @oldWage) * @running / 100
                WHERE club_id = @seller
                """, new { fee, transfers = toBudgets.Transfers, weekly = toBudgets.WagesWeekly, seller, oldWage, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);
    }

    /// <summary>A player leaving a club for nobody: his wages come off its bill.</summary>
    void DropFromWageBill(long club, long wage, SqliteTransaction? tx = null) =>
        _conn.Execute("""
            UPDATE career_club SET wage_bill = max(0, wage_bill - @wage),
                                   running_cost = max(0, wage_bill - @wage) * @running / 100
            WHERE club_id = @club
            """, new { club = FamilyRoot(club), wage, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);

    // ---- what is shown ----

    public FinanceView Finance(long clubId)
    {
        var c = Require();
        var squad = Squad(clubId, c.Date);
        var m = _conn.Rows<MoneyRow>($"SELECT {MoneyColumns} FROM career_club WHERE club_id = @clubId", new { clubId }).FirstOrDefault()
                ?? new MoneyRow();
        var gate = m.GateMatch * ClubFinance.HomeMatches;
        // a club's reserve sides are paid out of its wage bill and budget (CareerGame.Family)
        var reserves = LowerSides(clubId).Count > 0 ? LowerSidesWages(clubId, c.Date) : 0;
        return new FinanceView(m.Balance, m.TransferBudget, m.WageBudget, WageBill(clubId, squad) + reserves,
            squad.Sum(p => Economy.Value(p.Level, p.Age)),
            (int)m.Stadium, m.GateMatch, ClubFinance.Ticket(gate, (int)Math.Max(1, m.Stadium)),
            new IncomeView(gate, m.TvIncome, m.CommercialIncome, gate + m.TvIncome + m.CommercialIncome),
            new LedgerView(m.InGate, m.InTv, m.InCommercial, m.InPrize, m.InTransfers,
                m.OutWages, m.OutRunning, m.OutTransfers,
                m.InGate + m.InTv + m.InCommercial + m.InPrize + m.InTransfers
                - m.OutWages - m.OutRunning - m.OutTransfers), reserves);
    }

    const string MoneyColumns = """
        balance AS Balance, transfer_budget AS TransferBudget, wage_budget AS WageBudget, stadium AS Stadium,
        gate_match AS GateMatch, tv_income AS TvIncome, commercial_income AS CommercialIncome, wage_bill AS WageBillOf,
        running_cost AS RunningCost, in_gate AS InGate, in_tv AS InTv, in_commercial AS InCommercial, in_prize AS InPrize,
        in_transfers AS InTransfers, out_wages AS OutWages, out_running AS OutRunning, out_transfers AS OutTransfers
        """;

    sealed class MoneyRow
    {
        public long Balance { get; init; }
        public long TransferBudget { get; init; }
        public long WageBudget { get; init; }
        public long Stadium { get; init; }
        public long GateMatch { get; init; }
        public long TvIncome { get; init; }
        public long CommercialIncome { get; init; }
        public long WageBillOf { get; init; }
        public long RunningCost { get; init; }
        public long InGate { get; init; }
        public long InTv { get; init; }
        public long InCommercial { get; init; }
        public long InPrize { get; init; }
        public long InTransfers { get; init; }
        public long OutWages { get; init; }
        public long OutRunning { get; init; }
        public long OutTransfers { get; init; }
    }

    /// <summary>What the club took and spent in each season it has played, newest first.</summary>
    public List<SeasonFinanceView> FinanceHistory(long? clubId = null)
    {
        var c = Require();
        // a club's books are kept by the club, and between jobs you keep none
        if ((clubId ?? MyClub(c)) is not { } club) return [];
        var label = SeasonLabelOf(club);
        return _conn.Rows<(long Season, long Gate, long Tv, long Commercial, long Prize, long In, long Wages, long Running, long Out, long Balance)>("""
            SELECT season, gate, tv, commercial, prize, transfers_in, wages, running, transfers_out, balance
            FROM career_club_finance WHERE club_id = @club ORDER BY season DESC
            """, new { club })
            .Select(f => new SeasonFinanceView(label((int)f.Season),
                f.Gate + f.Tv + f.Commercial + f.Prize + f.In, f.Gate, f.Tv, f.Commercial, f.Prize, f.In,
                f.Wages + f.Running + f.Out, f.Wages, f.Running, f.Out,
                f.Gate + f.Tv + f.Commercial + f.Prize + f.In - f.Wages - f.Running - f.Out, f.Balance))
            .ToList();
    }

    /// <summary>
    /// What a club calls its seasons: "2027" in a calendar-year league, "2026/27" elsewhere. The
    /// books used to say "2026/27" for a Georgian club's 2026, which is the season it played.
    /// </summary>
    Func<int, string> SeasonLabelOf(long club) =>
        _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is { } league
            ? s => LeagueSeasonLabel(league, s)
            : SeasonCalendar.Label;

    /// <summary>
    /// A club's books season by season, the one under way first, each with where its prize money
    /// came from: the league's merit money for where it finished, each cup's rounds, and each
    /// continental competition. The books keep only the season's total of prize money, so the
    /// league's share is what is left of it once the cups' are taken off — every round of a cup is
    /// recorded as it is paid (career_cup_paid), and the league pays once, when it is settled.
    /// </summary>
    public List<SeasonBooksView> FinanceSeasons(long? clubId = null)
    {
        var c = Require();
        if ((clubId ?? MyClub(c)) is not { } club) return [];
        var label = SeasonLabelOf(club);
        var current = club == MyClub(c) ? YourSeason(c) : c.SeasonYear;
        var closed = FinanceHistory(club);
        var years = _conn.Rows<long>("SELECT season FROM career_club_finance WHERE club_id = @club ORDER BY season DESC", new { club })
            .Select(y => (int)y).ToList();
        var books = new List<SeasonBooksView>();

        // the season under way: what the ledger has taken so far
        var now = Finance(club).Season;
        if (!years.Contains(current))
            books.Add(Books(club, current, true, new SeasonFinanceView(label(current),
                now.Gate + now.Tv + now.Commercial + now.Prize + now.TransfersIn, now.Gate, now.Tv, now.Commercial, now.Prize, now.TransfersIn,
                now.Wages + now.Running + now.TransfersOut, now.Wages, now.Running, now.TransfersOut, now.Profit, Finance(club).Balance)));
        for (var i = 0; i < years.Count; i++) books.Add(Books(club, years[i], false, closed[i]));
        return books;
    }

    SeasonBooksView Books(long club, int season, bool current, SeasonFinanceView figures)
    {
        // each cup: the rounds it won, and so how far it went
        var cupNames = WorldCups().GroupBy(w => w.Cup.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Cup, StringComparer.Ordinal);
        var cups = _conn.Rows<(string Cup, long Won, long Prize)>("""
                SELECT t.cup, max(t.round_no), sum(p.prize) FROM career_cup_paid p JOIN career_cup_tie t ON t.id = p.tie_id
                WHERE p.club_id = @club AND t.season = @season AND t.away_club_id IS NOT NULL
                GROUP BY t.cup
                """, new { club, season })
            .Where(x => cupNames.ContainsKey(x.Cup) && cupNames[x.Cup].Kind == Domain.Structures.CupKinds.Knockout)
            .Select(x =>
            {
                var cup = cupNames[x.Cup];
                // the round after the last one it won is where it went out, or still is
                var won = (int)x.Won;
                var reached = won >= cup.Rounds.Count - 1 ? "Winners"
                    : cup.Rounds[won + 1].Name is { Length: > 0 } next ? next : $"Round {won + 2}";
                return new PrizeLineView(cup.Name, reached, x.Prize);
            })
            .Where(x => x.Amount > 0)
            .OrderByDescending(x => x.Amount).ToList();

        // each continental competition, by the edition that starts in this season
        var continental = new List<PrizeLineView>();
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'career_cont_prize'") > 0)
        {
            var names = ContinentalCompetitions().GroupBy(x => x.Competition.Id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().Competition.Name, StringComparer.Ordinal);
            var stages = ContinentalCompetitions().SelectMany(x => x.Competition.Stages.Select(st => (x.Competition.Id, st.Id, st.Name)))
                .GroupBy(x => (x.Item1, x.Item2)).ToDictionary(g => g.Key, g => g.First().Name);
            continental = _conn.Rows<(string Competition, long Amount, long Won)>("""
                    SELECT competition, sum(amount), max(what = 'winner') FROM career_cont_prize
                    WHERE club_id = @club AND edition = @season GROUP BY competition
                    """, new { club, season })
                .Select(x =>
                {
                    // how far it went: the last stage it played in
                    var last = _conn.ExecuteScalar<string?>("""
                        SELECT stage FROM career_cont_match WHERE edition = @season AND competition = @competition
                          AND (home_club_id = @club OR away_club_id = @club) ORDER BY date DESC, id DESC LIMIT 1
                        """, new { season, competition = x.Competition, club });
                    var reached = x.Won == 1 ? "Winners"
                        : last != null && stages.TryGetValue((x.Competition, last), out var name) ? name : "";
                    return new PrizeLineView(names.GetValueOrDefault(x.Competition, x.Competition), reached, x.Amount);
                })
                .OrderByDescending(x => x.Amount).ToList();
        }

        // the league: where it finished, and the merit money that left in the season's prize total
        LeaguePrizeView? league = null;
        if (!current && _conn.Rows<(long Competition, long Position, long Points)>("""
                SELECT competition_id, position, points FROM career_season WHERE season = @season AND club_id = @club AND left_on IS NULL
                """, new { season, club }).FirstOrDefault() is { Competition: > 0 } row)
        {
            var of = _conn.ExecuteScalar<long>("""
                SELECT count(*) FROM (SELECT home_club_id FROM fixture WHERE competition_id = @competition AND season = @season
                                      UNION SELECT away_club_id FROM fixture WHERE competition_id = @competition AND season = @season)
                """, new { competition = row.Competition, season });
            // what the league paid, as its own message says, for your seasons since the message
            // carried the amount; before that, what the season's prize total leaves once the cups'
            // rounds are taken off (a book rescaled since, CareerGame.Money, leaves that a little out)
            var paid = Current is { } c && club == MyClub(c)
                ? _conn.ExecuteScalar<long?>("""
                    SELECT json_extract(data, '$.amount') FROM message
                    WHERE json_extract(data, '$.card') = 'prize' AND date >= @from AND date < @to
                    ORDER BY date DESC LIMIT 1
                    """, new { from = Iso(YourSeasonOpens(c, season)), to = Iso(YourSeasonOpens(c, season + 1)) })
                : null;
            league = new LeaguePrizeView(db.NameOf("competition", row.Competition) ?? "", (int)row.Position, (int)of, (int)row.Points,
                paid ?? Math.Max(0, figures.Prize - cups.Sum(x => x.Amount)));
        }
        return new SeasonBooksView(season, current, figures, league, cups, continental,
            EarnedIn(club, season, figures.Gate, league, cups, continental));
    }
}
