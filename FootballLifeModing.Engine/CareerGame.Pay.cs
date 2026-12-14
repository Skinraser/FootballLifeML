using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// What a league can afford to pay its players (docs/economy.md, the pay scale). A player's going
// wage comes from what he is worth (Contracts.Wage), and what he is worth comes from his ability
// alone — so a 70 cost the same in Romania's second division as in Germany's, while what the two
// earn is ten times apart, and the poorer leagues spent more on wages than they took in. Each
// league now pays at a scale of what the world's going rate is: the whole of it where the league
// earns enough to pay it, less where it does not, so its clubs pay about the share of their
// income that real clubs do. Worked out with the season's money and kept by league.
public sealed partial class CareerGame
{
    /// <summary>
    /// What a league's clubs spend on wages, as a share of what they earn, when they pay the going
    /// rate in full. Above it the league pays less than the going rate. It sits under the share a
    /// wage budget allows (ClubFinance.WageShare, 62%), so a club paying its league's rate has room
    /// to sign somebody; when the two were 60% and 55% the typical club started the season over its
    /// own budget. Real clubs spend 50 to 75% of their turnover on wages; with the costs a wage bill
    /// brings (35% of it) and the club's own (5 to 20% of income) 55% leaves a typical club 10 to
    /// 15% of what it earns for fees and savings. It was 50% until reserves were given a floor
    /// (Sim.Pay), which the league pays out of the same money.
    /// </summary>
    const double WageTarget = 0.55;

    Dictionary<long, Pay>? _payScales;

    /// <summary>
    /// What a club's league can afford of the going wage — 1 where money is no object, less in a
    /// poorer league — and the least the club pays a senior player (Sim.Pay). A club in no league,
    /// or one the season's money has not reached, pays in full and has no floor.
    /// </summary>
    internal Pay PayScale(long club)
    {
        if (_payScales == null)
        {
            var floors = _conn.Rows<(long Club, long Base, long Typical)>("SELECT club_id, base, typical FROM career_pay_floor")
                .ToDictionary(x => x.Club, x => (x.Base, x.Typical));
            var caps = LeagueWageCaps();
            var leasts = LeagueLeasts();
            _payScales = _conn.Rows<(long Club, long Competition, double Scale)>("""
                    SELECT c.id, c.competition_id, s.scale FROM club c JOIN career_pay_scale s ON s.competition_id = c.competition_id
                    """).ToDictionary(x => x.Club, x =>
                    {
                        var cap = caps.GetValueOrDefault(x.Competition);
                        // never under the least a professional is paid (Pay.AffordableLeast), whatever
                        // has brought the floor down since it was worked out: a country's money, an old save
                        var least = Economy.Round(leasts.GetValueOrDefault(x.Competition));
                        return floors.TryGetValue(x.Club, out var f)
                            ? new Pay(x.Scale, Math.Max(f.Base, least), f.Typical, cap)
                            : new Pay(x.Scale, least, 0, cap);
                    });
        }
        return _payScales.GetValueOrDefault(club, Pay.Full);
    }

    /// <summary>
    /// The least each league pays a senior man's base (Pay.AffordableLeast), from this season's
    /// books: the full amount where its clubs can afford it, less where they cannot.
    /// </summary>
    Dictionary<long, double> LeagueLeasts()
    {
        var tiers = LeagueTiers();
        var income = _conn.Rows<(long Competition, double Income)>("""
                SELECT c.competition_id, sum(k.gate_match * @home + k.tv_income + k.commercial_income)
                FROM career_club k JOIN club c ON c.id = k.club_id WHERE c.competition_id IS NOT NULL GROUP BY c.competition_id
                """, new { home = ClubFinance.HomeMatches })
            .ToDictionary(x => x.Competition, x => x.Income);
        var seniors = _conn.Rows<(long Competition, long Men)>("""
                SELECT c.competition_id, count(*) FROM player p JOIN club c ON c.id = p.club_id
                WHERE c.competition_id IS NOT NULL AND p.youth = 0 GROUP BY c.competition_id
                """)
            .ToDictionary(x => x.Competition, x => x.Men);
        return income.ToDictionary(x => x.Key, x => Pay.AffordableLeast(tiers.GetValueOrDefault(x.Key, 1),
            WageTarget * x.Value / 52, seniors.GetValueOrDefault(x.Key)));
    }

    /// <summary>
    /// The most each league pays one man a week (<see cref="Pay.CapShare"/>): a share of what its
    /// best-off quarter of clubs take in a season, from this season's books — the gate, the
    /// broadcasters and the sponsors.
    /// </summary>
    Dictionary<long, long> LeagueWageCaps()
    {
        var clubs = _conn.Rows<(long Competition, double Income)>("""
            SELECT c.competition_id, k.gate_match * @home + k.tv_income + k.commercial_income
            FROM career_club k JOIN club c ON c.id = k.club_id WHERE c.competition_id IS NOT NULL
            """, new { home = ClubFinance.HomeMatches });
        return clubs.GroupBy(x => x.Competition).ToDictionary(g => g.Key, g =>
        {
            var best = g.Select(x => x.Income).OrderByDescending(x => x).Take(Math.Max(1, g.Count() / 4)).Average();
            return best <= 0 ? 0L : Economy.Round(best * Pay.CapShare / 52);
        });
    }

    /// <summary>
    /// Contracts signed above their league's most before there was one are brought down to it,
    /// once a save. They were never what the league could pay: a league's scale handed its few
    /// far better men nearly the world's going rate. The clubs' wage bills come down with them.
    /// </summary>
    const string WageCapsKey = "wage_caps", WageCapsVersion = "1";

    internal void CapContracts()
    {
        const string key = WageCapsKey, version = WageCapsVersion;
        if (db.GetMeta(key) == version) return;
        _payScales = null; _marketScales = null;
        // a man of star level keeps what he has, at any age: an old star's value has fallen with
        // his years, but not what he was signed for (Pay.Capped)
        var over = _conn.Rows<(long Player, long Club, long Wage, long Level)>("""
                SELECT k.player_id, k.club_id, k.wage, p.level FROM contract k JOIN player p ON p.id = k.player_id
                """)
            .Where(k => k.Level < Contracts.StarStill)
            .Select(k => (k.Player, k.Club, k.Wage, Cap: PayScale(k.Club).Capped(k.Wage)))
            .Where(k => k.Cap < k.Wage).ToList();
        using var tx = _conn.BeginTransaction();
        foreach (var k in over)
        {
            _conn.Execute("UPDATE contract SET wage = @cap WHERE player_id = @player", new { cap = k.Cap, player = k.Player }, tx);
            AddToWageBill(k.Club, k.Cap - k.Wage, tx);
        }
        db.SetMeta(key, version, tx);
        tx.Commit();
        if (Require() is var c && MyClub(c) is { } mine && over.Where(k => k.Club == mine).ToList() is { Count: > 0 } yours)
        {
            var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM player WHERE id IN @ids",
                new { ids = yours.Select(k => k.Player).ToList() }).ToDictionary(x => x.Id, x => x.Name);
            Send(c.Date, "finance", "Wages brought into line with the league",
                $"Nobody in your league is paid more than €{Money(yours[0].Cap)} a week, and these contracts were above it: "
                + string.Join(", ", yours.OrderByDescending(k => k.Wage).Select(k => $"{names.GetValueOrDefault(k.Player, "?")} (€{Money(k.Wage)} → €{Money(k.Cap)})"))
                + $". Your wage bill is €{Money(yours.Sum(k => k.Wage - k.Cap))} a week lighter.");
        }
    }

    const string WageFloorsKey = "wage_floors", WageFloorsVersion = "1";

    /// <summary>
    /// A save from before the floor had its least (Pay.LeastBase) has its senior contracts under
    /// it raised, once, and the clubs' wage bills with them.
    /// </summary>
    internal void FloorContractsOnce()
    {
        if (db.GetMeta(WageFloorsKey) == WageFloorsVersion) return;
        var raised = BelowFloors(Require().Date);
        using var tx = _conn.BeginTransaction();
        RaiseToFloors(raised, tx);
        foreach (var k in raised) AddToWageBill(k.Club, k.Floor - k.Wage, tx);
        db.SetMeta(WageFloorsKey, WageFloorsVersion, tx);
        tx.Commit();
        TellAboutRaises(raised);
    }

    /// <summary>
    /// Every senior player paid under his club's floor is raised to it. A floor applies to what a
    /// club offers, but a contract signed before — a youth deal that runs on after a boy has come
    /// into the squad, a wage a country's money brought down — stayed where it was until it ran out:
    /// Dinamo Batumi's young men were on €3 to €18 a week until 2030. Run on 30 June, once the
    /// season's floors are set, and once on an old save. Not the academy's boys, who have no floor.
    /// </summary>
    /// <returns>Who is under, at what and with what floor.</returns>
    List<(long Player, long Club, long Wage, long Floor)> BelowFloors(DateOnly d)
    {
        _payScales = null;
        return _conn.Rows<(long Player, long Club, long Wage, long Level, string BirthDate)>("""
                SELECT k.player_id, k.club_id, k.wage, p.level, p.birth_date FROM contract k JOIN player p ON p.id = k.player_id
                WHERE p.youth = 0
                """)
            .Select(k => (k.Player, k.Club, k.Wage,
                Floor: PayScale(k.Club).Floor(Economy.Value((int)k.Level, PlayerItem.AgeAt(k.BirthDate, d)))))
            .Where(k => k.Floor > k.Wage).ToList();
    }

    void RaiseToFloors(List<(long Player, long Club, long Wage, long Floor)> raised, SqliteTransaction tx)
    {
        foreach (var k in raised)
            _conn.Execute("UPDATE contract SET wage = @floor WHERE player_id = @player", new { floor = k.Floor, player = k.Player }, tx);
    }

    /// <summary>Your own players among those raised to the floor, in the inbox.</summary>
    void TellAboutRaises(List<(long Player, long Club, long Wage, long Floor)> raised)
    {
        // nothing to tell while a career is still being set up: its contracts are written at the floor
        if (raised.Count == 0 || Current is not { } c || MyClub(c) is not { } mine
            || raised.Where(k => k.Club == mine).ToList() is not { Count: > 0 } yours) return;
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM player WHERE id IN @ids",
            new { ids = yours.Select(k => k.Player).ToList() }).ToDictionary(x => x.Id, x => x.Name);
        Send(c.Date, "finance", "Wages raised to the league's least",
            $"Nobody in your squad may be paid under the least your league pays a professional, and these contracts were below it: "
            + string.Join(", ", yours.OrderBy(k => k.Wage).Select(k => $"{names.GetValueOrDefault(k.Player, "?")} (€{Money(k.Wage)} → €{Money(k.Floor)})"))
            + $". Your wage bill is €{Money(yours.Sum(k => k.Floor - k.Wage))} a week heavier.");
    }

    /// <summary>
    /// Each league's pay scale for the season: what its clubs earned over the season just gone —
    /// or, as a career begins, what they are reckoned to earn: the gate, the broadcasting, the
    /// sponsors, the merit money and what the owners put in — against what their men would cost at
    /// the going rate, each on a contract for his place in the squad.
    /// </summary>
    void PlanPayScales(Dictionary<long, long> worth, Dictionary<long, List<(long Player, long Wage, long Value)>> natural,
                       Dictionary<long, long> league, Dictionary<long, int> tiers, Dictionary<long, long> pulls,
                       Dictionary<long, long?> nations, Dictionary<long, string?> codes, HashSet<long> topFlights,
                       Dictionary<long, long> earned)
    {
        var scales = new List<object>();
        var floors = new List<object>();
        var tvOfTop = LeagueTvOfTop();
        foreach (var clubs in worth.Keys.GroupBy(c => league[c]))
        {
            var competition = clubs.Key;
            var tier = tiers.GetValueOrDefault(competition, 1);
            var nation = nations.GetValueOrDefault(competition);
            var pull = nation is { } n ? pulls.GetValueOrDefault(n, 0) : 0;
            var backing = nation is { } owned ? ClubFinance.Backing(codes.GetValueOrDefault(owned), topFlights.Contains(competition)) : 0;
            double income = 0, bill = 0;
            foreach (var club in clubs)
            {
                // what it really took last season, once it has a season behind it: the reckoning
                // pays a gate for nineteen home matches, and a league of twelve plays eleven
                if (earned.GetValueOrDefault(club) is > 0 and var had) income += had;
                else
                {
                    var money = MoneyOf(club);
                    var football = ClubFinance.Of(worth[club], tier, pull > 0 ? pull : worth[club], tvOfTop.GetValueOrDefault(competition)).Scaled(money);
                    income += football.Total + football.Tv * ClubFinance.PrizeOfTv + backing * Math.Min(1, money);
                }
                bill += natural.TryGetValue(club, out var squad) ? squad.Sum(m => m.Wage) : 0;
            }
            // however little that is: a semi-professional league pays semi-professional wages
            var going = bill <= 0 || income <= 0 ? 1.0 : Math.Min(1.0, WageTarget * income / (bill * 52));

            // the least each club pays (Sim.Pay): from what the league's first elevens and the
            // club's own would be paid at the going rate the league can afford
            var men = clubs.Where(natural.ContainsKey).ToDictionary(c => c, c => natural[c]);
            var elevens = men.ToDictionary(c => c.Key, c => Median(c.Value.Take(11).Select(m => m.Wage * going)));
            var leagueEleven = Median(men.Values.SelectMany(m => m.Take(11)).Select(m => m.Wage * going));
            var typical = (long)Median(men.Values.SelectMany(m => m).Select(m => (double)m.Value));
            var leagueBase = Pay.LeagueBase(leagueEleven);
            var bases = men.ToDictionary(c => c.Key, c => Pay.ClubBase(leagueBase, elevens[c.Key], leagueEleven));

            // the floor is paid out of the same money as everything else, so the league's scale is
            // worked out with it: what lifts a reserve comes off the going rate above him rather
            // than out of the bank. And a league that could not pay even its floors from what it may
            // spend on wages has its floors cut to half of that, so the going rate keeps the rest.
            var afford = WageTarget * income / 52;
            // and never under the least a professional is paid (Pay.LeastBase), which the league
            // pays before anything above it — as far as it can (Pay.AffordableLeast)
            var least = Pay.AffordableLeast(tier, afford, men.Values.Sum(m => m.Count));
            double Bill(double s, double cut) => men.Sum(c => c.Value.Sum(m =>
                Math.Max(m.Wage * s, Math.Max(bases[c.Key] * cut, least) * Pay.Spread(m.Value, typical))));
            var floorBill = Bill(0, 1);
            var cut = income <= 0 || floorBill <= 0.5 * afford ? 1.0 : 0.5 * afford / floorBill;
            var scale = 1.0;
            if (income > 0 && Bill(1, cut) > afford)
            {
                double lo = 0, hi = 1;
                for (var i = 0; i < 30; i++)
                {
                    var mid = (lo + hi) / 2;
                    if (Bill(mid, cut) > afford) hi = mid; else lo = mid;
                }
                scale = lo;
            }
            scales.Add(new { competition, scale });
            foreach (var (club, b) in bases)
                floors.Add(new { club, @base = Economy.Round(Math.Max(b * cut, least)), typical });
        }
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("DELETE FROM career_pay_scale", transaction: tx);
            _conn.Execute("INSERT INTO career_pay_scale (competition_id, scale) VALUES (@competition, @scale)", scales, tx);
            _conn.Execute("DELETE FROM career_pay_floor", transaction: tx);
            _conn.Execute("INSERT INTO career_pay_floor (club_id, base, typical) VALUES (@club, @base, @typical)", floors, tx);
            tx.Commit();
        }
        _payScales = null; _marketScales = null;
    }

    /// <summary>
    /// What a man without a contract is paid, as his club's wage bill has him: a contract for his
    /// place in its squad, at its league's pay scale.
    /// </summary>
    long Uncontracted(long player, long club, DateOnly d, SqliteTransaction? tx = null)
    {
        var me = _conn.Rows<(long Level, string BirthDate)>("SELECT level, birth_date FROM player WHERE id = @player", new { player }, tx)
            .FirstOrDefault();
        if (me.BirthDate == null) return 0;
        var rank = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @club AND youth = 0 AND level > @level",
            new { club, level = me.Level }, tx);
        var age = PlayerItem.AgeAt(me.BirthDate, d);
        return Contracts.Wage(Economy.Value((int)me.Level, age), SquadStatus.Of(rank, age), PayScale(club));
    }

    static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }
}
