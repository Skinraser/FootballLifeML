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
        var rows = _conn.Rows<(long Club, long Competition, long Player, long Level, string BirthDate)>("""
            SELECT p.club_id, c.competition_id, p.id, p.level, p.birth_date FROM player p JOIN club c ON c.id = p.club_id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE c.competition_id IS NOT NULL AND coalesce(g.retired, 0) = 0 AND p.youth = 0
            """);
        if (rows.Count == 0) return;
        // a contract is what a player is really paid; a club of the wider world mostly has none,
        // and what he is worth stands in. Worked out in C# rather than SQL on purpose: an
        // estimate in SQL comes out under the real bill, and the club then signs nobody, ever.
        var contracts = _conn.Rows<(long Player, long Wage)>("SELECT player_id, wage FROM contract")
            .ToDictionary(k => k.Player, k => k.Wage);
        var worth = new Dictionary<long, long>();
        var wages = new Dictionary<long, long>();
        var league = new Dictionary<long, long>();
        var levels = new Dictionary<long, List<int>>();
        // and what each man would be paid on a contract for his place in the squad, at any club in
        // the world: a reserve on a reserve's wage. It used to be his whole going rate, reserves and
        // all, which put the wage bill of every club the career had not given contracts — most of the
        // world — at half as much again as its contracts would have been, and sank its lower divisions
        var natural = new Dictionary<long, List<(long Player, long Wage, long Value)>>();
        foreach (var club in rows.GroupBy(r => r.Club))
        {
            var rank = 0;
            foreach (var r in club.OrderByDescending(r => r.Level))
            {
                var age = PlayerItem.AgeAt(r.BirthDate, at);
                var value = Economy.Value((int)r.Level, age);
                worth[r.Club] = worth.GetValueOrDefault(r.Club) + value;
                (natural.TryGetValue(r.Club, out var list) ? list : natural[r.Club] = []).Add((r.Player, Contracts.Wage(value, SquadStatus.Of(rank++, age)), value));
                league[r.Club] = r.Competition;
                (levels.TryGetValue(r.Club, out var had) ? had : levels[r.Club] = []).Add((int)r.Level);
            }
        }
        var tiers = LeagueTiers();
        var pulls = CountryPulls(worth, league, tiers);
        var nations = _conn.Rows<(long Competition, long? Nation)>("SELECT id, nation_id FROM competition")
            .ToDictionary(x => x.Competition, x => x.Nation);
        var codes = NationCodes();
        var topFlights = TopFlights(tiers);
        // what each league can afford to pay, from what it earns against what its men would cost
        // (PlanPayScales); a man without a contract is paid at that
        PlanPayScales(worth, natural, league, tiers, pulls, nations, codes, topFlights, Earned());
        foreach (var (club, men) in natural)
        {
            var pay = PayScale(club);
            wages[club] = men.Sum(m => contracts.TryGetValue(m.Player, out var w) ? w
                : Math.Max(Economy.Round(m.Wage * pay.Scale), pay.Floor(m.Value)));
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
        var balances = _conn.Rows<(long Club, long Balance)>("SELECT club_id, balance FROM career_club")
            .ToDictionary(b => b.Club, b => b.Balance);
        // what each club ACTUALLY took from football last season — its gate, its broadcasters,
        // its sponsors, its prize money and its European nights — read before the counters are
        // cleared. Next season's budgets come from that rather than from a reckoning that never
        // knew about the prize money or the European run, which is how a club could earn half as
        // much again as its budgets assumed and simply bank the difference (docs/economy.md).
        // Transfer fees are left out on purpose: selling a player is not turnover.
        var earned = Earned();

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
            var football = ClubFinance.Of(w.Value, tier, pull);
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
                ? had
                : income.Total + Economy.Round(income.Tv * ClubFinance.PrizeOfTv);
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
                tv = income.Tv, commercial = commercial.GetValueOrDefault(club, income.Commercial),
                bill, running = ClubFinance.Running(bill),
                operating = ClubFinance.Operating(turnover) / 52,
            };
        }).ToList();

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
        tx.Commit();
        // what a European night pays is read from these books, which have just been rewritten
        ForgetContinentalFees();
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
        var nights = _conn.Rows<(string Competition, long Home, long Away)>("""
            SELECT m.competition, f.home_club_id, f.away_club_id FROM fixture f
            JOIN career_cont_match m ON m.id = f.cont_match_id
            WHERE f.id IN @ids AND f.cont_match_id IS NOT NULL
            """, new { ids }, tx);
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
    internal void PayContinentalNights(IReadOnlyList<(string Competition, long Home, long Away)> nights,
                                       SqliteTransaction? tx = null)
    {
        if (nights.Count == 0) return;
        var fees = ContinentalFees(tx);
        foreach (var group in nights.GroupBy(n => n.Competition))
        {
            var fee = fees.GetValueOrDefault(group.Key);
            if (fee <= 0) continue;
            _conn.Execute("""
                UPDATE career_club SET balance = balance + @fee, in_tv = in_tv + @fee WHERE club_id IN @clubs
                """, new { fee, clubs = group.SelectMany(n => new[] { n.Home, n.Away }).Distinct().ToList() }, tx);
        }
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
        // the merit money is for
        var tv = (long)_conn.Rows<long>("SELECT tv_income FROM career_club WHERE club_id IN @clubs",
            new { clubs = table.Select(t => t.Club).ToList() }).DefaultIfEmpty(0).Average();
        var prizes = table
            .Select(t => new { club = t.Club, prize = ClubFinance.LeaguePrize(tv, t.Position, table.Count) })
            .Where(p => p.prize > 0).ToList();
        if (prizes.Count == 0) return;
        _conn.Execute("UPDATE career_club SET balance = balance + @prize, in_prize = in_prize + @prize WHERE club_id = @club", prizes);
        if (Current is { } c && MyClub(c) is { } at && prizes.FirstOrDefault(p => p.club == at) is { } mine && competition == c.CompetitionId)
            Send(c.Date, "finance", "Prize money",
                $"{ClubName(at)} earned €{Money(mine.prize)} in prize money for the {SeasonCalendar.Label(season)} season.");
    }

    /// <summary>A fee changing hands: the money, the budgets, and both clubs' wage bills.</summary>
    void MoveMoney(long? from, long to, long fee, long wage, long oldWage, SqliteTransaction tx)
    {
        _conn.Execute("""
            UPDATE career_club SET balance = balance - @fee, transfer_budget = transfer_budget - @fee,
                                   out_transfers = out_transfers + @fee,
                                   wage_bill = wage_bill + @wage, running_cost = (wage_bill + @wage) * @running / 100
            WHERE club_id = @to
            """, new { fee, to, wage, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);
        if (from is { } seller)
            _conn.Execute("""
                UPDATE career_club SET balance = balance + @fee, transfer_budget = transfer_budget + @half,
                                       in_transfers = in_transfers + @fee,
                                       wage_bill = max(0, wage_bill - @oldWage),
                                       running_cost = max(0, wage_bill - @oldWage) * @running / 100
                WHERE club_id = @seller
                """, new { fee, half = fee / 2, seller, oldWage, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);
    }

    /// <summary>A player leaving a club for nobody: his wages come off its bill.</summary>
    void DropFromWageBill(long club, long wage, SqliteTransaction? tx = null) =>
        _conn.Execute("""
            UPDATE career_club SET wage_bill = max(0, wage_bill - @wage),
                                   running_cost = max(0, wage_bill - @wage) * @running / 100
            WHERE club_id = @club
            """, new { club, wage, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);

    // ---- what is shown ----

    public FinanceView Finance(long clubId)
    {
        var c = Require();
        var squad = Squad(clubId, c.Date);
        var m = _conn.Rows<MoneyRow>($"SELECT {MoneyColumns} FROM career_club WHERE club_id = @clubId", new { clubId }).FirstOrDefault()
                ?? new MoneyRow();
        var gate = m.GateMatch * ClubFinance.HomeMatches;
        return new FinanceView(m.Balance, m.TransferBudget, m.WageBudget, WageBill(clubId, squad),
            squad.Sum(p => Economy.Value(p.Level, p.Age)),
            (int)m.Stadium, m.GateMatch, ClubFinance.Ticket(gate, (int)Math.Max(1, m.Stadium)),
            new IncomeView(gate, m.TvIncome, m.CommercialIncome, gate + m.TvIncome + m.CommercialIncome),
            new LedgerView(m.InGate, m.InTv, m.InCommercial, m.InPrize, m.InTransfers,
                m.OutWages, m.OutRunning, m.OutTransfers,
                m.InGate + m.InTv + m.InCommercial + m.InPrize + m.InTransfers
                - m.OutWages - m.OutRunning - m.OutTransfers));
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
        return _conn.Rows<(long Season, long Gate, long Tv, long Commercial, long Prize, long In, long Wages, long Running, long Out, long Balance)>("""
            SELECT season, gate, tv, commercial, prize, transfers_in, wages, running, transfers_out, balance
            FROM career_club_finance WHERE club_id = @club ORDER BY season DESC
            """, new { club })
            .Select(f => new SeasonFinanceView(SeasonCalendar.Label((int)f.Season),
                f.Gate + f.Tv + f.Commercial + f.Prize + f.In, f.Gate, f.Tv, f.Commercial, f.Prize, f.In,
                f.Wages + f.Running + f.Out, f.Wages, f.Running, f.Out,
                f.Gate + f.Tv + f.Commercial + f.Prize + f.In - f.Wages - f.Running - f.Out, f.Balance))
            .ToList();
    }
}
