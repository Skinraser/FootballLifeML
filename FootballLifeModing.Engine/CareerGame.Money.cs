using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How much money each country's football has (docs/economy.md, a country's money).
//
// A club's income is reckoned from what its squad is worth and how big its country's football
// is, and its wages are a share of that. Across the big leagues that comes out within a quarter
// of what their players really earn; in the small ones it came out at several times as much —
// Georgian squads cost €900 a man a week where the real average is €258 — because a squad's
// worth is priced on the world's scale, and a Georgian 72 is worth what a 72 is anywhere. So each
// country's top division is measured against what its players really earn (its file's
// average_wage, or what a league of its strength pays), and where the reckoning comes out above
// that, everything its clubs take — the gate, the broadcasters, the sponsors, the owners — is
// brought down by the same factor. Wages follow, because a league pays what it can afford.
public sealed partial class CareerGame
{
    /// <summary>What every club's squad is worth and would cost, read once for the money's planning.</summary>
    internal sealed record SquadBooks(Dictionary<long, long> Worth,
                                      Dictionary<long, List<(long Player, long Wage, long Value)>> Natural,
                                      Dictionary<long, long> League, Dictionary<long, List<int>> Levels);

    /// <summary>Every club's squad: what it is worth, what each man would be paid at the world's going rate, its league, its levels.</summary>
    SquadBooks? ReadSquads(DateOnly at)
    {
        var rows = _conn.Rows<(long Club, long Competition, long Player, long Level, string BirthDate)>("""
            SELECT p.club_id, c.competition_id, p.id, p.level, p.birth_date FROM player p JOIN club c ON c.id = p.club_id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE c.competition_id IS NOT NULL AND coalesce(g.retired, 0) = 0 AND p.youth = 0
            """);
        if (rows.Count == 0) return null;
        var worth = new Dictionary<long, long>();
        var league = new Dictionary<long, long>();
        var levels = new Dictionary<long, List<int>>();
        // what each man would be paid on a contract for his place in the squad, at any club in the
        // world: a reserve on a reserve's wage. It used to be his whole going rate, reserves and all,
        // which put the wage bill of every club the career had not given contracts — most of the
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
        return new SquadBooks(worth, natural, league, levels);
    }

    const string MoneyKey = "country_money";
    const string MoneyAppliedKey = "country_money_applied", MoneyAppliedVersion = "2";


    Dictionary<long, double>? _money;
    Dictionary<long, long>? _moneyNations;

    /// <summary>A club's country's money: 1 where its football earns what its reckoning says, less where that came out too high.</summary>
    internal double MoneyOf(long club)
    {
        _money ??= db.GetMeta(MoneyKey) is { } json
            ? JsonSerializer.Deserialize<Dictionary<string, double>>(json)!
                .ToDictionary(x => long.Parse(x.Key, CultureInfo.InvariantCulture), x => x.Value)
            : [];
        if (_money.Count == 0) return 1;
        _moneyNations ??= _conn.Rows<(long Club, long Nation)>("""
            SELECT c.id, co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE co.nation_id IS NOT NULL
            """).ToDictionary(x => x.Club, x => x.Nation);
        return _moneyNations.TryGetValue(club, out var nation) ? _money.GetValueOrDefault(nation, 1) : 1;
    }

    /// <summary>
    /// Works out each country's money from its top division: the average wage the reckoning would
    /// pay its men — what its clubs could afford at the league's wage share, or what the men would
    /// cost at the world's going rate if that is less — against what they really earn. Within
    /// <see cref="ClubFinance.WageTolerance"/> of it, the country keeps its money; above, its income
    /// is brought down to what pays the real average. Worked out from the reckoning, never from what
    /// the clubs took, which has been brought down already: the factor is the same season to season.
    /// </summary>
    internal Dictionary<long, double> PlanCountryMoney(SquadBooks books, Dictionary<long, int> tiers, Dictionary<long, long> pulls,
                                                       Dictionary<long, long?> nations, Dictionary<long, string?> codes, HashSet<long> topFlights)
    {
        var money = new Dictionary<long, double>();
        // without the structure files the world is your league alone, and nothing measures it
        // against the real one: its money is the reckoning's
        if (WorldLeagues().Count == 0)
        {
            db.SetMeta(MoneyKey, "{}");
            _money = null;
            return money;
        }
        var real = WorldLeagues().GroupBy(l => l.NationId)
            .Where(g => g.First().Country.AverageWage is > 0)
            .ToDictionary(g => g.Key, g => (double)g.First().Country.AverageWage!.Value);
        foreach (var country in books.Worth.Keys.Where(c => nations.GetValueOrDefault(books.League[c]) != null)
                     .GroupBy(c => nations[books.League[c]]!.Value))
        {
            // the country's top division: its best tier in the data
            var best = country.Min(c => tiers.GetValueOrDefault(books.League[c], 1));
            var clubs = country.Where(c => tiers.GetValueOrDefault(books.League[c], 1) == best).ToList();
            var pull = pulls.GetValueOrDefault(country.Key, 0);
            double income = 0, bill = 0, men = 0;
            foreach (var club in clubs)
            {
                var competition = books.League[club];
                var football = ClubFinance.Of(books.Worth[club], best, pull > 0 ? pull : books.Worth[club]);
                var backing = ClubFinance.Backing(codes.GetValueOrDefault(country.Key), topFlights.Contains(competition));
                income += football.Total + football.Tv * ClubFinance.PrizeOfTv + backing;
                var squad = books.Natural.GetValueOrDefault(club) ?? [];
                bill += squad.Sum(m => m.Wage);
                men += squad.Count;
            }
            if (income <= 0 || men <= 0) continue;
            var strength = clubs.SelectMany(c => books.Levels[c]).OrderByDescending(l => l).Take(200).Average();
            // the strongest leagues' reckoning was fitted to what their clubs really turn over,
            // and it is left alone: the trouble is where a squad's worth on the world's scale
            // runs ahead of the money a small country's football has
            if (strength >= ClubFinance.CalibratedStrength) continue;
            var known = real.TryGetValue(country.Key, out var figure);
            // and where owners pay for the football, it pays far more than its strength: without a
            // real figure to go on, a bankrolled league keeps what it has
            if (!known && clubs.Any(c => ClubFinance.Backing(codes.GetValueOrDefault(country.Key), topFlights.Contains(books.League[c])) > 0))
                continue;
            var target = known ? figure : ClubFinance.TargetWage(strength);
            var paid = Math.Min(bill, WageTarget * income / 52) / men;
            if (paid <= target * ClubFinance.WageTolerance) continue;
            money[country.Key] = Math.Clamp(target * men * 52 / (WageTarget * income), 0.02, 1.0);
        }
        db.SetMeta(MoneyKey, JsonSerializer.Serialize(money.ToDictionary(x => x.Key.ToString(CultureInfo.InvariantCulture), x => Math.Round(x.Value, 4))));
        _money = null;
        _moneyNations = null;
        return money;
    }

    /// <summary>
    /// Brings every country's figures to the money it has now (<see cref="PlanCountryMoney"/>), once
    /// a save. A career begun before a country's money was measured has every figure of its clubs at
    /// the old reckoning, and one opened by an earlier version of this has them at that version's
    /// factors: each country is moved from the factor it has to the one it should, by their ratio.
    /// Its books, its contracts, its sponsors and its staff all move together, so a club keeps its
    /// place among its rivals and its balance keeps what it means — a debt of three months'
    /// takings is still three months'.
    /// </summary>
    internal void RescaleCountryMoney()
    {
        const string key = MoneyAppliedKey, version = MoneyAppliedVersion;
        if (db.GetMeta(key) == version) return;
        var c = Require();
        // what the figures are at now: nothing brought down, or what an earlier version left
        var had = _conn.ExecuteScalar<string?>("SELECT value FROM meta WHERE key = @MoneyKey", new { MoneyKey }) is { } json
            ? JsonSerializer.Deserialize<Dictionary<string, double>>(json)!
                .ToDictionary(x => long.Parse(x.Key, CultureInfo.InvariantCulture), x => x.Value)
            : new Dictionary<long, double>();
        if (ReadSquads(c.Date) is not { } books) { db.SetMeta(key, version); return; }
        var tiers = LeagueTiers();
        var pulls = CountryPulls(books.Worth, books.League, tiers);
        var nations = _conn.Rows<(long Competition, long? Nation)>("SELECT id, nation_id FROM competition")
            .ToDictionary(x => x.Competition, x => x.Nation);
        var now = PlanCountryMoney(books, tiers, pulls, nations, NationCodes(), TopFlights(tiers));
        var moves = books.League
            .Select(x => (Club: x.Key, Nation: nations.GetValueOrDefault(x.Value)))
            .Where(x => x.Nation != null)
            .Select(x => new { club = x.Club, f = now.GetValueOrDefault(x.Nation!.Value, 1) / had.GetValueOrDefault(x.Nation!.Value, 1) })
            .Where(x => Math.Abs(x.f - 1) > 1e-6).ToList();
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("""
                UPDATE career_club SET balance = round(balance * @f), transfer_budget = round(transfer_budget * @f),
                    wage_budget = round(wage_budget * @f), gate_match = round(gate_match * @f), tv_income = round(tv_income * @f),
                    commercial_income = round(commercial_income * @f), wage_bill = round(wage_bill * @f),
                    running_cost = round(running_cost * @f), operating_cost = round(operating_cost * @f),
                    in_gate = round(in_gate * @f), in_tv = round(in_tv * @f), in_commercial = round(in_commercial * @f),
                    in_prize = round(in_prize * @f), in_transfers = round(in_transfers * @f), out_wages = round(out_wages * @f),
                    out_running = round(out_running * @f), out_transfers = round(out_transfers * @f)
                WHERE club_id = @club
                """, moves, tx);
            _conn.Execute("""
                UPDATE career_club_finance SET gate = round(gate * @f), tv = round(tv * @f), commercial = round(commercial * @f),
                    prize = round(prize * @f), transfers_in = round(transfers_in * @f), wages = round(wages * @f),
                    running = round(running * @f), transfers_out = round(transfers_out * @f), balance = round(balance * @f)
                WHERE club_id = @club
                """, moves, tx);
            _conn.Execute("UPDATE contract SET wage = max(1, round(wage * @f)) WHERE club_id = @club", moves, tx);
            _conn.Execute("UPDATE career_sponsor SET annual = round(annual * @f) WHERE club_id = @club", moves, tx);
            _conn.Execute("UPDATE career_sponsor_offer SET annual = round(annual * @f) WHERE club_id = @club", moves, tx);
            _conn.Execute("UPDATE staff SET wage = max(1, round(wage * @f)) WHERE club_id = @club", moves, tx);
            _conn.Execute("UPDATE career_pay_floor SET base = round(base * @f) WHERE club_id = @club", moves, tx);
            // what a league could afford of the world's going rate moves with its money
            var scales = moves.Select(x => new { competition = books.League[x.club], x.f }).DistinctBy(x => x.competition);
            _conn.Execute("UPDATE career_pay_scale SET scale = min(1.0, scale * @f) WHERE competition_id = @competition", scales, tx);
            db.SetMeta(key, version, tx);
            tx.Commit();
        }
        _payScales = null; _marketScales = null;
        ForgetStaff();
        // said only the first time your country's money comes down
        if (MyClub(c) is { } mine && !had.ContainsKey(_moneyNationOf(mine)) && MoneyOf(mine) is var f && f < 1)
            Send(c.Date, "finance", "Your league's money, as it really is",
                $"Football in {_conn.ExecuteScalar<string>("SELECT n.name FROM club cl JOIN competition co ON co.id = cl.competition_id JOIN nation n ON n.id = co.nation_id WHERE cl.id = @mine", new { mine })} "
                + $"earns and pays about {f:P0} of what the books had it at, and every figure of its clubs — takings, balances, budgets, "
                + "contracts, sponsors and staff — has been brought down to that together. Your place among your rivals is just where it was.");
    }

    long _moneyNationOf(long club) =>
        _conn.ExecuteScalar<long?>("SELECT co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @club", new { club }) ?? 0;
}
