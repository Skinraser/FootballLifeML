using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The people who coach the players (docs/training-and-staff.md).
//
// The world has no managers of its own, and it has no coaches either: a club's coaching is read
// off its standing, the 0–100 the job market already ranks every club on. Staff become real
// people only where somebody will look at them — at your club, and in the market you hire from —
// and they are made at the quality that club's standing says it has had all along, so a club
// coaches exactly as well the day before you join it as the day after.
public sealed partial class CareerGame
{
    /// <summary>How many men are waiting to be hired at any time.</summary>
    const int MarketSize = 90;

    internal sealed record StaffRow(long Id, string Name, string Role, long Quality, long Wage, long Born, long? ClubId, string? ContractEnds);

    const string StaffColumns = "id AS Id, name AS Name, role AS Role, quality AS Quality, wage AS Wage, born AS Born, club_id AS ClubId, contract_ends AS ContractEnds";

    Dictionary<long, Coaching>? _employed;

    /// <summary>
    /// Every club that actually employs anybody, and what its people are worth at each job. One
    /// query for the whole database, because only a handful of clubs ever have staff rows — the
    /// rest of the world is a number. Read once: the match engine asks what a club's physio is
    /// worth for every match of every day, and a query per club would be a query per club.
    /// </summary>
    Dictionary<long, Coaching> Employed()
    {
        if (_employed != null) return _employed;
        return _employed = _conn.Rows<(long Club, string Role, long Quality)>(
                "SELECT club_id, role, quality FROM staff WHERE club_id IS NOT NULL")
            .GroupBy(s => s.Club)
            .ToDictionary(g => g.Key, g =>
            {
                int At(string role)
                {
                    var of = g.Where(s => s.Role == role).ToList();
                    return of.Count == 0 ? 0 : (int)Math.Round(of.Average(s => (double)s.Quality));
                }
                // every role, and when a new one is added it has to be added HERE too: Scout was
                // left off and defaulted to 0, so a club that employed scouts was rated as having
                // none while a club with no staff at all got the rating its standing derives
                return new Coaching(At(StaffRole.Assistant), At(StaffRole.Coach), At(StaffRole.Goalkeeping),
                    At(StaffRole.Fitness), At(StaffRole.Physio), At(StaffRole.Youth), At(StaffRole.Scout));
            });
    }

    /// <summary>
    /// What a club's staff are worth at each job: the people it employs where it has any, and
    /// what its standing says otherwise — so a club coaches exactly as well the day before you
    /// join it as the day after.
    /// </summary>
    internal Coaching StaffAt(long club) =>
        Employed().TryGetValue(club, out var had) ? had : TrainingRules.Derived(PyramidPlaceOf(club));

    /// <summary>
    /// Reads what the career needs to know about every club's coaching before a transaction opens.
    /// A connection with a transaction open gives a command without it nothing, so anything asked
    /// for inside one has to have been asked for outside it first.
    /// </summary>
    internal void WarmStaff()
    {
        Employed();
        PyramidPlaces();
    }

    /// <summary>The staff a club has are no longer what they were: the next read works them out again.</summary>
    internal void ForgetStaff() => _employed = null;

    // ---- making them real ----

    /// <summary>
    /// Gives a club the staff its standing says it has, if it has none yet. Run when you take a
    /// job, so you walk into the coaching team the club has always had.
    /// </summary>
    internal void EnsureStaffAt(long club, DateOnly day)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM staff WHERE club_id = @club", new { club }) > 0) return;
        // how far up the pyramid the club is, not how big a job it is: a coaching team follows
        // the money of the division, and that is what a percentile of the world's clubs reads
        var standing = PyramidPlaceOf(club);
        var derived = TrainingRules.Derived(standing);
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @club", new { club });
        var pay = FirstTeamWage(club);
        using var tx = _conn.BeginTransaction();
        var names = new NamePool(_conn, tx);
        var rng = Seeded.Rng(Require().Seed, 30, club);
        var people = new List<object>();
        foreach (var role in StaffRole.All)
        {
            if (!TrainingRules.Keeps(role, standing)) continue;
            var many = role == StaffRole.Coach ? TrainingRules.CoachCount(standing) : 1;
            for (var i = 0; i < many; i++)
            {
                var quality = Math.Clamp(derived.Of(role) + rng.Next(-6, 7), 5, 95);
                people.Add(Person(names.Next(nation, rng), nation, role, quality, day, rng, club, pay));
            }
        }
        Insert(people, tx);
        tx.Commit();
        ForgetStaff();
        // their wages are the club's to pay from now on. The budget goes up with the bill, because
        // a club that has always had these people has always paid them: finding them on the books
        // should not be what stops you signing a player.
        var wages = StaffWages(club);
        if (wages > 0)
        {
            AddToWageBill(club, wages);
            _conn.Execute("""
                UPDATE career_club SET wage_budget = max(wage_budget, cast(wage_bill * @floor AS INTEGER)) WHERE club_id = @club
                """, new { club, floor = ClubFinance.WageFloor });
        }
    }

    /// <summary>The fewest of any one job the market will ever be down to.</summary>
    const int FewestOfARole = 5;

    /// <summary>
    /// Fills the staff market up to <see cref="MarketSize"/> men out of work — and makes sure
    /// every job has somebody going.
    /// <para>
    /// A total on its own is not enough. When a new job is added to the game the market is
    /// already full of the old ones, so it tops up nothing and the new job can never be hired by
    /// a career that already exists: scouting shipped invisible to every save in the world until
    /// this counted per role (docs/scouting.md).
    /// </para>
    /// </summary>
    internal void FillStaffMarket(DateOnly day)
    {
        var have = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM staff WHERE club_id IS NULL");
        var byRole = _conn.Rows<(string Role, long Count)>(
                "SELECT role, count(*) FROM staff WHERE club_id IS NULL GROUP BY role")
            .ToDictionary(r => r.Role, r => (int)r.Count);
        var short_ = StaffRole.All.Sum(r => Math.Max(0, FewestOfARole - byRole.GetValueOrDefault(r)));
        if (have >= MarketSize && short_ == 0) return;
        var pay = MyClub(Require()) is { } yours ? FirstTeamWage(yours) : Economy.WageFloor;
        using var tx = _conn.BeginTransaction();
        var names = new NamePool(_conn, tx);
        var rng = Seeded.Rng(Require().Seed, 31, day.DayNumber);
        // whoever the world has to offer, across every job and the whole range of ability: a
        // career spent in the lower leagues is mostly picking the best of a poor lot
        // a scout is from somewhere, and where he is from is the country he knows: hiring one is
        // a decision about WHERE you want to look as much as how good he is (docs/scouting.md)
        var countries = _conn.Rows<long>(
            "SELECT DISTINCT nation_id FROM competition WHERE nation_id IS NOT NULL ORDER BY nation_id");
        // whatever a job is short of comes first, then the rest of the room is filled at random
        var wanted = StaffRole.All
            .SelectMany(r => Enumerable.Repeat(r, Math.Max(0, FewestOfARole - byRole.GetValueOrDefault(r))))
            .ToList();
        var people = Enumerable.Range(0, Math.Max(wanted.Count, MarketSize - have)).Select(i =>
        {
            var role = i < wanted.Count ? wanted[i] : StaffRole.All[rng.Next(StaffRole.All.Length)];
            // weighted low: good coaches are rare, and the ones out of work rarer
            var quality = Math.Clamp((int)Math.Round(20 + Math.Pow(rng.NextDouble(), 1.8) * 70), 5, 92);
            long? from = role == StaffRole.Scout && countries.Count > 0 ? countries[rng.Next(countries.Count)] : null;
            return Person(names.Next(from, rng), from, role, quality, day, rng, null, pay);
        }).ToList();
        Insert(people, tx);
        tx.Commit();
    }

    /// <param name="pay">What the first team he is priced against earns a week (FirstTeamWage):
    /// his own club's, or for a man out of work the club you manage, which is who will ask him —
    /// what he is shown asking is worked out again for whoever looks (Staff). Read before any
    /// transaction is opened, as every read must be.</param>
    object Person(string name, long? nation, string role, int quality, DateOnly day, Random rng, long? club, long pay) => new
    {
        name, nation, role, quality, wage = TrainingRules.Wage(role, quality, pay), born = day.Year - rng.Next(34, 64), club,
        ends = club == null ? null : Iso(SeasonCalendar.End(day.Month >= 7 ? day.Year + rng.Next(0, 3) : day.Year - 1 + rng.Next(0, 3))),
    };

    void Insert(IReadOnlyList<object> people, SqliteTransaction tx)
    {
        if (people.Count == 0) return;
        _conn.Execute("""
            INSERT INTO staff (name, nation_id, role, quality, wage, born, club_id, contract_ends)
            VALUES (@name, @nation, @role, @quality, @wage, @born, @club, @ends)
            """, people, tx);
    }

    // ---- hiring and sacking ----

    /// <summary>Your staff, and the men to be had, with what each of them changes.</summary>
    public StaffScreen? Staff()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var mine = _conn.Rows<StaffRow>($"SELECT {StaffColumns} FROM staff WHERE club_id = @club", new { club });
        var free = _conn.Rows<StaffRow>($"SELECT {StaffColumns} FROM staff WHERE club_id IS NULL ORDER BY quality DESC", new { });
        var coaching = StaffAt(club);
        var year = c.Date.Year;
        var pay = FirstTeamWage(club);
        StaffMember Of(StaffRow s, bool yours) =>
            new(s.Id, s.Role, s.Name, StaffRole.Title(s.Role), (int)s.Quality,
                yours ? s.Wage : StaffWage(s.Role, (int)s.Quality, club), (int)(year - s.Born), s.ContractEnds, yours);
        // what a club of this standing would normally have at each job: the number the rest of the
        // world is given, and the one that says whether your backroom is better than your league
        // position deserves or the thing holding your youngsters back
        var standard = TrainingRules.Derived(PyramidPlaceOf(club));
        var roles = StaffRole.All.Select(r => new StaffRoleView(r, StaffRole.Title(r), StaffRole.What(r),
            coaching.Of(r), coaching.With(r), mine.Count(s => s.Role == r), StaffRole.Room(r),
            mine.Where(s => s.Role == r).Sum(s => s.Wage), standard.Of(r),
            free.Where(s => s.Role == r).Select(s => (int)s.Quality).DefaultIfEmpty(0).Max())).ToList();
        var money = Finance(club);
        return new StaffScreen(roles,
            mine.OrderBy(s => Array.IndexOf(StaffRole.All, s.Role)).ThenByDescending(s => s.Quality)
                .Select(s => Of(s, true)).ToList(),
            free.Select(s => Of(s, false)).ToList(),
            mine.Sum(s => s.Wage), money.WageBill, money.WageBudget, Effect(coaching));
    }

    /// <summary>
    /// What this staff do to the squad, measured against a club that employs nobody at all. A
    /// manager can read a coach's 78 and still not know what it buys him; what he wants to know
    /// is that his players are coming on half again as fast as they would with nobody, that his
    /// keepers are not, and that the men he is paying are the reason nobody is in the treatment
    /// room. Measured at the work the squad is actually doing this week, so the screen answers
    /// for the club as it is rather than for a club training in the abstract.
    /// </summary>
    StaffEffectView Effect(Coaching staff)
    {
        var (emphasis, intensity) = Plan();
        // the same week's work with nobody coaching it: the difference is the staff, and nothing else
        int Growth(bool keeper, int age) =>
            (int)Math.Round(TrainingRules.GrowthFactor(staff, keeper, emphasis, intensity, Positions.CMF, age)
                            / TrainingRules.GrowthFactor(Coaching.None, keeper, emphasis, intensity, Positions.CMF, age) * 100);
        return new StaffEffectView(Growth(false, 24), Growth(true, 24), Growth(false, 19),
            Math.Round(TrainingRules.RecoveryPercent(staff, intensity)),
            Math.Round(TrainingRules.InjuryChance(staff, intensity) * 1000, 2),
            TrainingRules.Treated(100, staff), TrainingRules.PotentialSpread(staff));
    }

    /// <summary>Takes a man on. He must be out of work, and the club must have room for his job.</summary>
    public StaffScreen Hire(long staffId)
    {
        var c = Require();
        var club = AtWork(c);
        var s = _conn.Rows<StaffRow>($"SELECT {StaffColumns} FROM staff WHERE id = @staffId", new { staffId }).FirstOrDefault()
                ?? throw new InvalidOperationException("no such member of staff");
        if (s.ClubId != null) throw new InvalidOperationException($"{s.Name} is already at a club");
        var have = _conn.ExecuteScalar<long>("SELECT count(*) FROM staff WHERE club_id = @club AND role = @role",
            new { club, role = s.Role });
        if (have >= StaffRole.Room(s.Role))
            throw new InvalidOperationException(StaffRole.Room(s.Role) == 1
                ? $"you already have {(StaffRole.Title(s.Role).StartsWith('A') ? "an" : "a")} {StaffRole.Title(s.Role).ToLowerInvariant()}; let him go first"
                : $"you already have {StaffRole.Room(s.Role)} coaches; let one go first");
        // a good man will not come down to a facility far below what he is used to
        if (FacilityShort(s.Role, (int)s.Quality, club) > TooFarBelow)
            throw new InvalidOperationException(
                $"{s.Name} will not work at a {Sim.Facilities.Name(Sim.Facilities.Of(s.Role)!).ToLowerInvariant()} of level {LevelOf(club, Sim.Facilities.Of(s.Role)!)}");
        // what he asks here, at this club, not what he asked of whoever last looked
        s = s with { Wage = StaffWage(s.Role, (int)s.Quality, club) };
        var money = Finance(club);
        if (money.WageBill + s.Wage > money.WageBudget)
            throw new InvalidOperationException($"€{Money(s.Wage)} a week for {s.Name} would take you over your wage budget");
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE staff SET club_id = @club, contract_ends = @ends, wage = @wage WHERE id = @staffId",
                new { club, ends = Iso(SeasonCalendar.End(c.SeasonYear + 1)), wage = s.Wage, staffId }, tx);
            AddToWageBill(club, s.Wage, tx);
            tx.Commit();
        }
        ForgetStaff();
        Send(c.Date, "staff", $"{s.Name} joins the staff",
            $"{s.Name} is your new {StaffRole.Title(s.Role).ToLowerInvariant()} ({s.Quality}), on €{Money(s.Wage)} a week.",
            data: new { card = "staff", stage = "joined", name = s.Name, role = StaffRole.Title(s.Role), quality = s.Quality, wage = s.Wage, cost = 0L });
        return Staff()!;
    }

    /// <summary>Lets a man go. It costs half of what is left of his contract, as releasing a player does.</summary>
    public StaffScreen Sack(long staffId)
    {
        var c = Require();
        var club = AtWork(c);
        var s = _conn.Rows<StaffRow>($"SELECT {StaffColumns} FROM staff WHERE id = @staffId", new { staffId }).FirstOrDefault()
                ?? throw new InvalidOperationException("no such member of staff");
        if (s.ClubId != club) throw new InvalidOperationException($"{s.Name} does not work for you");
        var weeks = s.ContractEnds == null ? 0 : Math.Max(0, (ParseDate(s.ContractEnds)!.Value.DayNumber - c.Date.DayNumber) / 7);
        var cost = Economy.Round(weeks * s.Wage * Contracts.PayOff);
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE staff SET club_id = NULL, contract_ends = NULL WHERE id = @staffId", new { staffId }, tx);
            _conn.Execute("UPDATE career_club SET balance = balance - @cost WHERE club_id = @club", new { cost, club }, tx);
            AddToWageBill(club, -s.Wage, tx);
            tx.Commit();
        }
        ForgetStaff();
        Send(c.Date, "staff", $"{s.Name} leaves",
            $"{s.Name} is no longer your {StaffRole.Title(s.Role).ToLowerInvariant()}." +
            (cost > 0 ? $" Paying off his contract cost €{Money(cost)}." : ""),
            data: new { card = "staff", stage = "left", name = s.Name, role = StaffRole.Title(s.Role), quality = s.Quality, wage = s.Wage, cost });
        return Staff()!;
    }

    /// <summary>What a man is paid for a job at a club: by its first team's pay, not a world scale.</summary>
    long StaffWage(string role, int quality, long? club)
    {
        var wage = TrainingRules.Wage(role, quality, club is { } at ? FirstTeamWage(at) : Economy.WageFloor);
        // a good man asks more to work in a facility below what he is used to (CareerGame.Facilities)
        var short_ = club is { } here ? FacilityShort(role, quality, here) : 0;
        return short_ > 0 ? Economy.Round(wage * (1 + 0.08 * short_)) : wage;
    }

    /// <summary>How many levels the facility of his trade at a club falls short of what a man of his quality looks for.</summary>
    int FacilityShort(string role, int quality, long club) =>
        Sim.Facilities.Of(role) is { } kind ? Math.Max(0, Sim.Facilities.Wanted(quality) - LevelOf(club, kind)) : 0;

    /// <summary>A man will not come to a facility more than three levels below what he is used to.</summary>
    const int TooFarBelow = 3;

    /// <summary>
    /// What a club's first team earns a week on average: its best-paid eighteen. The whole squad
    /// would do no better: a big club's forty youngsters on the floor wage would drag it down to
    /// what a village side pays. A player with no contract is counted at what he is worth.
    /// </summary>
    internal long FirstTeamWage(long club)
    {
        var paid = _conn.Rows<(long Level, string? BirthDate, long? Wage)>("""
            SELECT p.level, p.birth_date, k.wage FROM player p LEFT JOIN contract k ON k.player_id = p.id
            WHERE p.club_id = @club
            """, new { club });
        if (paid.Count == 0) return Economy.WageFloor;
        var day = Current?.Date ?? DateOnly.FromDateTime(DateTime.Today);
        var wages = paid.Select(p => p.Wage ?? (p.BirthDate == null ? Economy.WageFloor
                                     : Economy.Wage(Economy.Value((int)p.Level, PlayerItem.AgeAt(p.BirthDate, day)))))
            .OrderByDescending(w => w).Take(18).ToList();
        return (long)wages.Average();
    }

    /// <summary>
    /// Staff hired at the old world-wide rates are paid what their club would pay them now. Their
    /// clubs' wage bills move with them. Run once a save, the first time it is opened.
    /// </summary>
    internal void RepriceStaff()
    {
        const string key = "staff_wages", version = "2";
        if (db.GetMeta(key) == version) return;
        var hired = _conn.Rows<StaffRow>($"SELECT {StaffColumns} FROM staff WHERE club_id IS NOT NULL");
        var pay = hired.Select(s => s.ClubId!.Value).Distinct().ToDictionary(club => club, FirstTeamWage);
        using var tx = _conn.BeginTransaction();
        foreach (var s in hired)
        {
            var wage = TrainingRules.Wage(s.Role, (int)s.Quality, pay[s.ClubId!.Value]);
            if (wage == s.Wage) continue;
            _conn.Execute("UPDATE staff SET wage = @wage WHERE id = @id", new { wage, id = s.Id }, tx);
            AddToWageBill(s.ClubId!.Value, wage - s.Wage, tx);
        }
        db.SetMeta(key, version, tx);
        tx.Commit();
    }

    /// <summary>What a club pays its staff a week. Nothing when it has none: its coaching is a number, not a payroll.</summary>
    internal long StaffWages(long club) =>
        _conn.ExecuteScalar<long?>("SELECT sum(wage) FROM staff WHERE club_id = @club", new { club }) ?? 0;
}
