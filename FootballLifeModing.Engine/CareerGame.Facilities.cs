using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// What stands behind the team besides its staff (docs/facilities-plan.md): a training ground, a
// medical centre and youth facilities, a level from 1 to 10 each at every club of the world, and the
// ground itself.
//
// Each club starts where its place in the world puts it. Each summer a club short of money, or under
// an owner taking money out, wears; a world club with healthy books builds the facility furthest below
// what its size carries. Yours move only when you ask the board for a level and it agrees, and by wear.
// What a level does is measured against the world's average level (Sim.Facilities). The ground grows
// with the club as it always has; you can ask the board to build on it, and new seats are worth money
// only to a club that fills the ones it has.
public sealed partial class CareerGame
{
    // ---- the levels ----

    Dictionary<(long Club, string Kind), int>? _levels;
    Dictionary<string, double>? _levelAverages;

    /// <summary>A level has moved: the next read works them out again.</summary>
    internal void ForgetFacilities()
    {
        _levels = null;
        _levelAverages = null;
        _recoveryMonth = null;
        _prestige = null;
    }

    /// <summary>
    /// Reads every club's levels before a transaction opens: a connection with one gives a command
    /// without it nothing, so a level asked for inside one has to have been read outside it first.
    /// </summary>
    /// <param name="tx">The transaction already open, if one is: the levels are read in it, and none are filled.</param>
    internal void WarmFacilities(SqliteTransaction? tx = null)
    {
        if (tx == null) ClubStandings();
        Levels(tx);
    }

    Dictionary<(long Club, string Kind), int> Levels(SqliteTransaction? tx = null)
    {
        if (_levels != null) return _levels;
        if (tx == null && _conn.ExecuteScalar<long>("SELECT count(*) FROM club_facility") == 0) FillFacilities();
        var rows = _conn.Rows<(long Club, string Kind, long Level)>("SELECT club_id, kind, level FROM club_facility", transaction: tx);
        _levelAverages = Sim.Facilities.Kinds.ToDictionary(k => k,
            k => rows.Where(r => r.Kind == k).Select(r => (double)r.Level).DefaultIfEmpty(4).Average());
        return _levels = rows.ToDictionary(r => (r.Club, r.Kind), r => (int)r.Level);
    }

    /// <summary>A club's level of a facility; a club with none kept yet is where its place in the world puts it.</summary>
    internal int LevelOf(long club, string kind) =>
        Levels().TryGetValue((club, kind), out var level) ? level : StartOf(club, kind, false, 0);

    /// <summary>The world's average level of a facility, which is what every level is measured against.</summary>
    internal double LevelAverage(string kind)
    {
        Levels();
        return _levelAverages!.GetValueOrDefault(kind, 4);
    }

    /// <summary>The buying club's training ground less the one a man trains at now; nothing for a man with no club.</summary>
    internal int GroundGap(long buyer, long? from) =>
        from is { } f ? LevelOf(buyer, Sim.Facilities.Training) - LevelOf(f, Sim.Facilities.Training) : 0;

    /// <summary>Players improve faster: the training ground's factor on a growth step.</summary>
    internal double GroundGrowth(long club) =>
        Sim.Facilities.Growth(LevelOf(club, Sim.Facilities.Training), LevelAverage(Sim.Facilities.Training));

    /// <summary>
    /// How much of the staff's quality counts at a club's facility, against an average one: a coach
    /// at the training ground, a physio at the medical centre.
    /// </summary>
    internal double StaffShareAt(long club, string kind) =>
        Sim.Facilities.StaffShare(LevelOf(club, kind)) / Sim.Facilities.StaffShare((int)Math.Round(LevelAverage(kind)));

    /// <summary>What the training ground does to learning anything: a skill, a position, a formation.</summary>
    internal double LearningPace(long club) =>
        Sim.Facilities.Learning(LevelOf(club, Sim.Facilities.Training), LevelAverage(Sim.Facilities.Training));

    /// <summary>
    /// Every club's three levels on the career's first day, from its standing (the strength of its
    /// eleven), whether it is in debt and how far its academy stands above it. An old save's
    /// rating of your club's facilities becomes levels above that. A world whose strengths are not
    /// known yet puts every club in the middle; the career's first day fills them again once they are.
    /// </summary>
    void FillFacilities()
    {
        var clubs = _conn.Rows<(long Club, long Balance)>("""
            SELECT c.id, coalesce(cc.balance, 0) FROM club c LEFT JOIN career_club cc ON cc.club_id = c.id WHERE c.kind = 0
            """);
        var academies = AcademyRatings();
        var old = _conn.Rows<(long Club, string Kind, double Rating)>("SELECT club_id, kind, rating FROM career_facility")
            .ToDictionary(x => (x.Club, x.Kind), x => x.Rating);
        var rows = new List<object>();
        foreach (var (club, balance) in clubs)
        {
            var standing = AcademyOf(club);
            var above = academies.TryGetValue(club, out var a) ? (int)Math.Round(a - standing) : YouthAbove(club);
            foreach (var kind in Sim.Facilities.Kinds)
            {
                var level = StartOf(club, kind, balance < 0, above);
                // the rating a save kept before levels: five points above its standing a level
                if (old.TryGetValue((club, kind), out var rating))
                    level = Math.Clamp(level + (int)Math.Round((rating - standing) / 5), Sim.Facilities.Lowest, Sim.Facilities.Highest);
                rows.Add(new { club, kind, level });
            }
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("INSERT OR IGNORE INTO club_facility (club_id, kind, level, base) VALUES (@club, @kind, @level, @level)", rows, tx);
        tx.Commit();
    }

    /// <summary>A club's start level of one kind, from its prestige and money (Sim.Facilities.StartLevel).</summary>
    int StartOf(long club, string kind, bool inDebt, int academyAbove)
    {
        var (prestige, money, _) = ClubPrestige().GetValueOrDefault(club, (70.0, 0.0, 0.0));
        return Sim.Facilities.StartLevel(kind, prestige, inDebt, academyAbove, money);
    }

    /// <summary>A club's young men against its league's, in academy points, where its academy has no rating yet.</summary>
    int YouthAbove(long club) => (int)Math.Round(ClubPrestige().GetValueOrDefault(club).Youth);

    Dictionary<long, (double Prestige, double Money, double Youth)>? _prestige;

    /// <summary>
    /// Every club's prestige, for what it has been able to build, and its money against its league's
    /// typical club. Prestige is its country's top flight on Opta's world scale (Sim/LeaguePrestige.cs)
    /// plus how far the club's eleven stands above or below that top flight's average, on the same
    /// scale: so a country's divisions keep their gaps and a club keeps its place in its league, while
    /// the order between countries is the world's, not their squads'. A country Opta doesn't rate is
    /// placed by its top flight's strength on the line the rated ones draw. Money is the log of the
    /// club's income (television, sponsors, a season's gates) over its league's median. Youth is how far
    /// the club's under-21s stand above its league's, in academy points (two a level point), for the
    /// youth facilities of a club whose academy has no rating yet: a club whose young men are good has
    /// built for them.
    /// </summary>
    internal Dictionary<long, (double Prestige, double Money, double Youth)> ClubPrestige()
    {
        if (_prestige != null) return _prestige;
        var standings = ClubStandings();
        var top = TopFlights(LeagueTiers());
        var clubs = _conn.Rows<(long Club, long? Competition, long Nation, long Game, long Income)>("""
            SELECT c.id, c.competition_id, c.nation_id, n.game_id,
                   coalesce(cc.tv_income, 0) + coalesce(cc.commercial_income, 0) + coalesce(cc.gate_match, 0) * 19
            FROM club c JOIN nation n ON n.id = c.nation_id LEFT JOIN career_club cc ON cc.club_id = c.id WHERE c.kind = 0
            """).ToList();
        double Standing(long club) => standings.TryGetValue(club, out var s) ? s : OrdinaryAcademy;
        var topMean = clubs.Where(c => c.Competition is { } k && top.Contains(k)).GroupBy(c => c.Nation)
            .ToDictionary(g => g.Key, g => g.Average(c => Standing(c.Club)));
        // the line the rated countries draw: Opta's number against their top flight's average standing
        var points = clubs.Select(c => (c.Nation, c.Game)).Distinct()
            .Where(x => topMean.ContainsKey(x.Nation) && Sim.LeaguePrestige.TopFlight.ContainsKey(x.Game))
            .Select(x => (X: topMean[x.Nation], Y: Sim.LeaguePrestige.TopFlight[x.Game])).ToList();
        double slope = 0.55, intercept = 45;
        if (points.Count >= 5)
        {
            var mx = points.Average(p => p.X);
            var my = points.Average(p => p.Y);
            var sxx = points.Sum(p => (p.X - mx) * (p.X - mx));
            if (sxx > 0)
            {
                slope = points.Sum(p => (p.X - mx) * (p.Y - my)) / sxx;
                intercept = my - slope * mx;
            }
        }
        var leagueIncome = clubs.Where(c => c.Competition != null && c.Income > 0).GroupBy(c => c.Competition!.Value)
            .ToDictionary(g => g.Key, g => { var v = g.Select(c => (double)c.Income).OrderBy(x => x).ToList(); return v[v.Count / 2]; });
        var today = _conn.ExecuteScalar<string?>("SELECT game_date FROM career WHERE id = 1") ?? "2026-07-01";
        var young = _conn.Rows<(long Club, double Level)>("""
            SELECT club_id, avg(level) FROM player WHERE club_id IS NOT NULL AND birth_date > date(@today, '-21 years') GROUP BY club_id
            """, new { today }).ToDictionary(x => x.Club, x => x.Level);
        var leagueYoung = clubs.Where(c => c.Competition != null && young.ContainsKey(c.Club)).GroupBy(c => c.Competition!.Value)
            .ToDictionary(g => g.Key, g => g.Average(c => young[c.Club]));
        var result = new Dictionary<long, (double, double, double)>();
        foreach (var c in clubs)
        {
            var standing = Standing(c.Club);
            var mean = topMean.TryGetValue(c.Nation, out var m) ? m : standing;
            var rating = Sim.LeaguePrestige.TopFlight.TryGetValue(c.Game, out var r) ? r : intercept + slope * mean;
            var money = c.Competition is { } k && leagueIncome.TryGetValue(k, out var median) && c.Income > 0
                ? Math.Log(c.Income / median) : 0;
            var youth = c.Competition is { } y && leagueYoung.TryGetValue(y, out var typical) && young.TryGetValue(c.Club, out var own)
                ? 2 * (own - typical) : 0;
            // a country's divisions and a league's clubs at three quarters of the gap their elevens would say:
            // buildings outlast squads, so a pyramid's levels are flatter than its football
            result[c.Club] = (rating + Sim.Facilities.WithinCountry * slope * (standing - mean), money, youth);
        }
        return _prestige = result;
    }

    internal sealed record FacilityRow(long ClubId, string Kind, long Level, long Base, long Worn, long? BuildingTo, string? Starts,
                                       string? Opens, long Cost, long Paid, long Monthly, string? Refused);

    const string FacilityColumns = """
        SELECT club_id AS ClubId, kind AS Kind, level AS Level, base AS Base, worn AS Worn, building_to AS BuildingTo, starts AS Starts,
               opens AS Opens, cost AS Cost, paid AS Paid, monthly AS Monthly, refused AS Refused FROM club_facility
        """;

    List<FacilityRow> FacilityRows(long club)
    {
        Levels();
        return _conn.Rows<FacilityRow>($"{FacilityColumns} WHERE club_id = @club", new { club }).ToList();
    }

    // ---- the summer ----

    /// <summary>
    /// The summer, beside the academy, for every club whose season it is. A club in debt, or whose
    /// owner takes money out, goes short of its upkeep, and after two seasons of it a level wears away.
    /// A world club whose books are healthy — two seasons of profit and a season's wages in the bank —
    /// builds the facility furthest below what a club of its place keeps, a level, from the bank; one
    /// an investor has just bought builds one more. Yours move only by what you ask for, and by wear.
    /// </summary>
    internal void FacilitiesSummer(DateOnly d)
    {
        var c = Require();
        var mine = MyClub(c);
        WarmFacilities();
        var clubs = _conn.Rows<(long Club, long Balance, long Wages)>("""
            SELECT c.id, cc.balance, cc.wage_bill * 52 FROM club c JOIN career_club cc ON cc.club_id = c.id
            WHERE c.kind = 0 AND c.competition_id IS NOT NULL
            """).Where(x => Turning(x.Club)).ToList();
        if (clubs.Count == 0) return;
        var books = _conn.Rows<(long Club, long Season, long In, long Out)>("""
            SELECT club_id, season, gate + tv + commercial + prize + transfers_out, wages + running + transfers_in
            FROM career_club_finance ORDER BY season DESC
            """).ToLookup(x => x.Club);
        var owners = _conn.Rows<(long Club, string Kind, string Since)>("SELECT club_id, kind, since FROM career_owner")
            .ToDictionary(x => x.Club, x => (x.Kind, x.Since));
        var rows = _conn.Rows<FacilityRow>(FacilityColumns).ToLookup(r => r.ClubId);
        var academies = AcademyRatings();
        var yearAgo = Iso(d.AddYears(-1));
        var changes = new List<(long Club, string Kind, int Level, int Worn, long Paid)>();
        var worn = new List<(string Kind, int Level)>();
        foreach (var (club, balance, wages) in clubs)
        {
            var have = rows[club].ToList();
            if (have.Count == 0) continue;
            owners.TryGetValue(club, out var owner);
            var short_ = balance < 0 || owner.Kind == Takeover.Stripper;
            var wear = short_ ? (int)have.Max(r => r.Worn) + 1 : 0;
            var levels = have.ToDictionary(r => r.Kind, r => (int)r.Level);
            long paid = 0;
            if (wear >= Sim.Facilities.WearsAfter)
            {
                var top = levels.Where(l => l.Value > Sim.Facilities.Lowest).OrderByDescending(l => l.Value).Select(l => l.Key).FirstOrDefault();
                if (top != null)
                {
                    levels[top]--;
                    if (club == mine) worn.Add((top, levels[top]));
                }
                wear = 0;
            }
            if (club != mine && !short_)
            {
                var two = books[club].Take(2).ToList();
                var healthy = two.Count == 2 && two.All(b => b.In > b.Out) && balance > wages;
                var standing = AcademyOf(club);
                var above = academies.TryGetValue(club, out var a) ? (int)Math.Round(a - standing) : YouthAbove(club);
                int Carry(string kind) => StartOf(club, kind, false, above);
                var going = 0L;
                bool Build(string kind, int over)
                {
                    if (levels[kind] >= Math.Min(Sim.Facilities.HighestWorld, Carry(kind) + over)) return false;
                    if (going == 0) going = GoingRate(club);
                    paid += Sim.Facilities.Cost(levels[kind] + 1, going);
                    levels[kind]++;
                    return true;
                }
                if (healthy)
                {
                    var furthest = levels.Keys.OrderByDescending(k => Carry(k) - levels[k]).First();
                    if (Carry(furthest) > levels[furthest]) Build(furthest, 0);
                }
                // a new owner who came to spend builds as well, the summer after he came
                if (owner.Kind == Takeover.Investor && string.CompareOrdinal(owner.Since, yearAgo) > 0)
                    Build(levels.Keys.OrderBy(k => levels[k] - Carry(k)).First(), 1);
            }
            foreach (var r in have)
                changes.Add((club, r.Kind, levels[r.Kind], wear, 0));
            if (paid > 0) changes.Add((club, "", 0, 0, paid));
        }
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE club_facility SET level = @Level, worn = @Worn WHERE club_id = @Club AND kind = @Kind",
                changes.Where(x => x.Kind != "").Select(x => new { x.Club, x.Kind, x.Level, x.Worn }), tx);
            _conn.Execute("UPDATE career_club SET balance = balance - @Paid, out_running = out_running + @Paid WHERE club_id = @Club",
                changes.Where(x => x.Kind == "").Select(x => new { x.Club, x.Paid }), tx);
            tx.Commit();
        }
        ForgetFacilities();
        foreach (var (kind, level) in worn)
            Send(d, "board", $"The {Sim.Facilities.Name(kind).ToLowerInvariant()} wears down",
                $"Two seasons short of its upkeep have taken the {Sim.Facilities.Name(kind).ToLowerInvariant()} down to level {level}.",
                importance: Importance.Stop);
    }

    // ---- building a level ----

    /// <summary>The project under way at your club, a facility's level or the ground's stand: only one at a time.</summary>
    bool Building(long club) =>
        FacilityRows(club).Any(r => r.BuildingTo != null) || GroundOf(club) is { Building: > 0 };

    /// <summary>
    /// What the next level of a facility would be: its cost at your going rate, when it would start
    /// (the 1st of next month) and open, and what it adds to the upkeep each season.
    /// </summary>
    (int To, long Cost, int Months, DateOnly Starts, DateOnly Opens, long Upkeep) NextLevel(long club, string kind, DateOnly today)
    {
        var level = LevelOf(club, kind);
        var to = Math.Min(Sim.Facilities.Highest, level + 1);
        var months = Sim.Facilities.Months(to);
        var starts = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        var running = _conn.ExecuteScalar<long?>("SELECT (running_cost + operating_cost) * 52 FROM career_club WHERE club_id = @club", new { club }) ?? 0;
        return (to, Sim.Facilities.Cost(to, GoingRate(club)), months, starts, starts.AddMonths(months),
            Sim.Facilities.Upkeep(to, running) - Sim.Facilities.Upkeep(level, running));
    }

    /// <summary>The average level of a facility among the clubs of your league.</summary>
    double LeagueLevel(long club, string kind)
    {
        var clubs = _conn.Rows<long>("""
            SELECT id FROM club WHERE competition_id = (SELECT competition_id FROM club WHERE id = @club) AND kind = 0
            """, new { club });
        return clubs.Count == 0 ? LevelAverage(kind) : clubs.Average(x => LevelOf(x, kind));
    }

    /// <summary>
    /// Asks the board for the next level of a facility. It answers on the spot, from the same facts as
    /// for the ground: the bank after paying, what it thinks of you, what kind of board it is (told only
    /// in what it says), how far the level would put the club above its league, the owner — and your
    /// contract: facilities belong to the club, and a board does not start a project that opens after
    /// you have gone. A no is remembered for six weeks.
    /// </summary>
    public FacilityAnswer AskForLevel(string kind)
    {
        var c = Require();
        var club = AtWork(c);
        if (!Sim.Facilities.Kinds.Contains(kind)) throw new InvalidOperationException("no such facility");
        var name = Sim.Facilities.Name(kind).ToLowerInvariant();
        var row = FacilityRows(club).FirstOrDefault(r => r.Kind == kind);
        var level = LevelOf(club, kind);
        if (level >= Sim.Facilities.Highest)
            return new FacilityAnswer(false, $"The {name} is as good as a club's can be.", FacilitiesOf());
        if (Building(club))
            return new FacilityAnswer(false, "The works already agreed come first. Ask again once they are finished.", FacilitiesOf());
        if (row?.Refused is { } r && c.Date < DateOnly.ParseExact(r, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(42))
            return new FacilityAnswer(false, "The board gave you its answer on this not long ago. Leave it a few weeks.", FacilitiesOf());

        var next = NextLevel(club, kind, c.Date);
        var money = Finance(club);
        var cushion = money.WageBill * 52 / 6;
        var b = BoardCharacterOf(club, YourSeason(c)) ?? BoardCharacterToday(c, club, c.Date);
        var income = SeasonIncome(club, money);
        var owner = OwnerOf(club);
        var spends = owner?.Kind == Takeover.Investor;
        var league = LeagueLevel(club, kind);
        var contract = OpenContract();
        var leaves = contract == null ? (DateOnly?)null : DateOnly.ParseExact(contract.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var opensOn = next.Opens.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

        string? no = null;
        if (owner?.Kind == Takeover.Stripper) no = "The owners are taking money out of this club, not putting it into buildings.";
        else if (c.BoardConfidence < Board.WarningBelow) no = "This is not the time for you to be asking the board to build anything.";
        else if (leaves is { } ends && ends < next.Opens)
            no = $"Level {next.To} would open in {opensOn}, after your contract ends. The board will not start it while your future here is open. "
                 + "Sign on, and ask again.";
        else if (!spends && b.Careful >= 0.4 && next.To - league >= 3)
            no = $"That would put the club's {name} far above anyone's in the league. The board ask what it is for.";
        else if (!spends && b.Careful >= 0.6 && next.Months >= 12)
            no = "The board will not take on a project that size. A level that opens sooner, perhaps.";
        else if (money.Balance - next.Cost < cushion && !((b.Backed >= 0.5 || spends) && money.Balance + income - next.Cost >= cushion))
            no = $"€{Money(next.Cost)} would leave the club with less than two months of wages in the bank. Not now.";
        else if (!spends && b.Develops >= 0.5 && kind != Sim.Facilities.Youth
                 && LevelOf(club, Sim.Facilities.Youth) < LeagueLevel(club, Sim.Facilities.Youth))
            no = "The board want the youth facilities seen to first. That is where this club's future comes from.";

        if (no != null)
        {
            _conn.Execute("UPDATE club_facility SET refused = @day WHERE club_id = @club AND kind = @kind", new { club, kind, day = Iso(c.Date) });
            return new FacilityAnswer(false, no, FacilitiesOf());
        }
        _conn.Execute("""
            UPDATE club_facility SET building_to = @to, starts = @starts, opens = @opens, cost = @cost, paid = 0, monthly = @monthly, refused = NULL
            WHERE club_id = @club AND kind = @kind
            """, new { club, kind, to = next.To, starts = Iso(next.Starts), opens = Iso(next.Opens), cost = next.Cost,
                       monthly = Economy.Round(next.Cost / (double)next.Months) });
        var said = spends || b.Backed >= 0.5 ? $"The board have found the money. Level {next.To} opens in {opensOn}."
            : $"The board agree. Work starts on {next.Starts.ToString("d MMMM", CultureInfo.InvariantCulture)} and is paid month by month; level {next.To} opens in {opensOn}.";
        Send(c.Date, "board", $"The board agree: the {name}, level {next.To}",
            $"€{Money(next.Cost)}, paid month by month from {next.Starts.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}. "
            + $"Level {next.To} opens on {next.Opens.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}, and costs €{Money(next.Upkeep)} a season more to keep.");
        return new FacilityAnswer(true, said, FacilitiesOf());
    }

    /// <summary>
    /// The 1st of the month at your club: the works on a level paid for, the level opened on its day,
    /// and the upkeep of the levels the club has built above the ones it started with.
    /// </summary>
    internal void FacilityMonth(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var today = Iso(d);
        var running = _conn.ExecuteScalar<long?>("SELECT (running_cost + operating_cost) * 52 FROM career_club WHERE club_id = @club", new { club }) ?? 0;
        var opened = new List<(string Kind, int Level)>();
        long upkeep = 0;
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var f in _conn.Rows<FacilityRow>($"{FacilityColumns} WHERE club_id = @club", new { club }, tx))
            {
                upkeep += Math.Max(0, Sim.Facilities.Upkeep((int)f.Level, running) - Sim.Facilities.Upkeep((int)f.Base, running)) / 12;
                if (f.BuildingTo is not { } to) continue;
                var pay = f.Starts != null && string.CompareOrdinal(today, f.Starts) >= 0 ? Math.Min(f.Monthly, f.Cost - f.Paid) : 0;
                var opens = f.Opens != null && string.CompareOrdinal(today, f.Opens) >= 0;
                // what is left of the bill is settled with the keys
                if (opens) pay = f.Cost - f.Paid;
                if (pay > 0)
                {
                    _conn.Execute("UPDATE career_club SET balance = balance - @pay, out_running = out_running + @pay WHERE club_id = @club", new { club, pay }, tx);
                    _conn.Execute("UPDATE club_facility SET paid = paid + @pay WHERE club_id = @club AND kind = @kind", new { club, pay, kind = f.Kind }, tx);
                }
                if (!opens) continue;
                _conn.Execute("""
                    UPDATE club_facility SET level = building_to, building_to = NULL, starts = NULL, opens = NULL, cost = 0, paid = 0, monthly = 0
                    WHERE club_id = @club AND kind = @kind
                    """, new { club, kind = f.Kind }, tx);
                opened.Add((f.Kind, (int)to));
            }
            if (upkeep > 0)
                _conn.Execute("UPDATE career_club SET balance = balance - @upkeep, out_running = out_running + @upkeep WHERE club_id = @club",
                    new { club, upkeep }, tx);
            tx.Commit();
        }
        if (opened.Count == 0) return;
        ForgetFacilities();
        foreach (var (kind, level) in opened)
            Send(d, "news", $"The {Sim.Facilities.Name(kind).ToLowerInvariant()} reaches level {level}",
                $"The new {Sim.Facilities.Name(kind).ToLowerInvariant()} is open from today: level {level}.", importance: Importance.Stop);
    }

    // ---- the ground ----

    internal sealed record GroundRow(long Built, long Building, string? Starts, string? Opens, long Cost, long Paid, long Monthly,
                                     string? Refused, string? Size);

    GroundRow? GroundOf(long club, SqliteTransaction? tx = null) => _conn.Rows<GroundRow>("""
        SELECT built AS Built, building AS Building, starts AS Starts, opens AS Opens, cost AS Cost, paid AS Paid, monthly AS Monthly,
               refused AS Refused, size AS Size FROM career_ground WHERE club_id = @club
        """, new { club }, tx).FirstOrDefault();

    /// <summary>
    /// What building has done to the seats today: the stands put up, less the tenth of the ground
    /// that is shut while works are on. Nothing at a club that never built.
    /// </summary>
    internal int ExtraSeats(long club, int demand, DateOnly today, SqliteTransaction? tx = null)
    {
        if (GroundOf(club, tx) is not { } g) return 0;
        var closed = g.Building > 0 && g.Starts != null && string.CompareOrdinal(Iso(today), g.Starts) >= 0 ? demand / 10 : 0;
        return (int)g.Built - closed;
    }

    /// <summary>The crowd and the share of the old ground it comes to, where the ground has been built on.</summary>
    internal (int Crowd, double Fill) CrowdAtBuiltGround(long club, int demand, int extra, double confidence, int yours, int visitors,
                                                         long ticket, long going, bool derby)
    {
        // the same four things as Fans.Fill, without the cap at a full ground: the cap is the seats
        var moodFill = Fans.Ordinary * Fans.Mood(confidence) * (1 + Math.Clamp((visitors - yours) / 120.0, -0.06, 0.22)) * (derby ? 1.25 : 1);
        var crowd = Sim.Facilities.CrowdWithStands(demand, demand + extra, moodFill, Fans.Price(ticket, going));
        return (crowd, demand <= 0 ? 0 : crowd / (double)demand);
    }

    /// <summary>How many of last season's home league matches were sold out, of how many — or this season's, before there are any.</summary>
    (int SoldOut, int Of) SellOuts(long club)
    {
        var rows = _conn.Rows<(long Crowd, long Capacity)>($"""
            SELECT a.crowd, a.capacity FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
            WHERE f.home_club_id = @club AND f.cup IS NULL AND f.cont_match_id IS NULL AND f.international_id IS NULL
            ORDER BY f.date DESC LIMIT {ClubFinance.HomeMatches}
            """, new { club }).ToList();
        return (rows.Count(r => r.Capacity > 0 && r.Crowd >= r.Capacity * 0.98), rows.Count);
    }

    /// <summary>The stands the board can be asked for, with their cost, how long they take and what they should bring.</summary>
    List<StandView> Stands(long club, DateOnly today)
    {
        var demand = (int)(_conn.ExecuteScalar<long?>("SELECT stadium FROM career_club WHERE club_id = @club", new { club }) ?? 0);
        var built = (int)(GroundOf(club)?.Built ?? 0);
        var going = GoingRate(club);
        var (soldOut, of) = SellOuts(club);
        var starts = NextJune(today);
        var list = new List<StandView>();
        foreach (var (size, share, name) in Sim.Facilities.Stands)
        {
            var seats = Math.Min((int)Math.Round((demand + built) * share / 100.0) * 100, Sim.Facilities.MostSeats - demand - built);
            if (seats <= 0) continue;
            var opens = new DateOnly(starts.Year + (size == "small" ? 0 : 1), 7, 1);
            // what the seats would take in a season: only the matches that sold out would have filled any of them
            var season = of == 0 ? 0 : Economy.Round(seats * (double)going * ClubFinance.HomeMatches * soldOut / of * 0.6);
            list.Add(new StandView(size, name, seats, Sim.Facilities.StandCost(seats, going), Iso(starts), Iso(opens), season));
        }
        return list;
    }

    static DateOnly NextJune(DateOnly today) => today < new DateOnly(today.Year, 6, 1) ? new DateOnly(today.Year, 6, 1) : new DateOnly(today.Year + 1, 6, 1);

    /// <summary>
    /// Asks the board to build. It answers from the facts: whether the ground is ever full, whether
    /// the bank can bear it, what it thinks of you, and what kind of board it is — told only in what
    /// it says. A no is remembered for six weeks.
    /// </summary>
    public GroundAnswer AskToExpand(string size)
    {
        var c = Require();
        var club = AtWork(c);
        var g = GroundOf(club);
        if (Building(club)) return new GroundAnswer(false, "The works already agreed come first. Ask again once they are finished.", FacilitiesOf());
        if (g?.Refused is { } r && c.Date < DateOnly.ParseExact(r, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(42))
            return new GroundAnswer(false, "The board gave you its answer on this not long ago. Leave it a few weeks.", FacilitiesOf());
        var stand = Stands(club, c.Date).FirstOrDefault(s => s.Size == size) ?? throw new InvalidOperationException("no such stand");
        var (soldOut, of) = SellOuts(club);
        var case_ = of == 0 ? 0 : soldOut / (double)of;
        var money = Finance(club);
        var cushion = money.WageBill * 52 / 6;
        var b = BoardCharacterOf(club, YourSeason(c)) ?? BoardCharacterToday(c, club, c.Date);
        var income = SeasonIncome(club, money);

        string? no = null;
        if (of < 5) no = "There is not a season of crowds to go on yet. Come back when the ground has been tested.";
        else if (case_ < 1.0 / 3) no = $"The ground was full {soldOut} times in {of}. Nobody builds seats for people who are not coming.";
        else if (c.BoardConfidence < Board.WarningBelow) no = "This is not the time for you to be asking the board to build anything.";
        else if (b.Careful >= 0.6 && (size != "small" || case_ < 0.6))
            no = size == "small" ? "The board want the ground full far more often before they put money into it."
                : "The board will not take on anything that size. A corner, perhaps, if the ground keeps filling.";
        else if (money.Balance - stand.Cost < cushion && !(b.Backed >= 0.5 && money.Balance + income - stand.Cost >= cushion))
            no = $"€{Money(stand.Cost)} would leave the club with less than two months of wages in the bank. Not now.";
        else if (b.Develops >= 0.5 && b.Careful >= 0.4 && size == "large")
            no = "The board ask which matters more to this club, a new ground or the academy. They will not do both, and they lean to the boys.";

        if (no != null)
        {
            _conn.Execute("""
                INSERT INTO career_ground (club_id, refused) VALUES (@club, @day) ON CONFLICT(club_id) DO UPDATE SET refused = excluded.refused
                """, new { club, day = Iso(c.Date) });
            return new GroundAnswer(false, no, FacilitiesOf());
        }
        var starts = DateOnly.ParseExact(stand.Starts, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var opens = DateOnly.ParseExact(stand.Opens, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var months = Math.Max(1, (opens.Year - starts.Year) * 12 + opens.Month - starts.Month);
        _conn.Execute("""
            INSERT INTO career_ground (club_id, building, starts, opens, cost, paid, monthly, size)
            VALUES (@club, @seats, @starts, @opens, @cost, 0, @monthly, @size)
            ON CONFLICT(club_id) DO UPDATE SET building = excluded.building, starts = excluded.starts, opens = excluded.opens,
                cost = excluded.cost, paid = 0, monthly = excluded.monthly, size = excluded.size, refused = NULL
            """, new { club, seats = stand.Seats, starts = stand.Starts, opens = stand.Opens, cost = stand.Cost,
                       monthly = Economy.Round(stand.Cost / (double)months), size });
        var said = b.Backed >= 0.5 ? "The board have found the money. They want it full."
            : $"The board agree. Works start on {starts.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} and are paid month by month.";
        Send(c.Date, "board", $"The board agree to build: {stand.Name.ToLowerInvariant()}",
            $"{stand.Seats:N0} new seats for €{Money(stand.Cost)}, paid monthly while the works are on. "
            + $"Works start on {starts.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}, and a tenth of the ground is shut while they are; "
            + $"the new seats open on {opens.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}.");
        return new GroundAnswer(true, said, FacilitiesOf());
    }

    /// <summary>The 1st of the month: the works paid for, and a stand opened on its day.</summary>
    internal void GroundMonth(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club || GroundOf(club) is not { Building: > 0 } g) return;
        var today = Iso(d);
        if (g.Starts != null && string.CompareOrdinal(today, g.Starts) >= 0 && g.Paid < g.Cost)
        {
            var pay = Math.Min(g.Monthly, g.Cost - g.Paid);
            _conn.Execute("UPDATE career_club SET balance = balance - @pay, out_running = out_running + @pay WHERE club_id = @club", new { club, pay });
            _conn.Execute("UPDATE career_ground SET paid = paid + @pay WHERE club_id = @club", new { club, pay });
        }
        g = GroundOf(club)!;
        if (g.Opens != null && string.CompareOrdinal(today, g.Opens) >= 0)
        {
            // what is left of the bill is settled with the keys
            var rest = g.Cost - g.Paid;
            if (rest > 0)
                _conn.Execute("UPDATE career_club SET balance = balance - @rest, out_running = out_running + @rest WHERE club_id = @club", new { club, rest });
            _conn.Execute("UPDATE career_ground SET built = built + building, building = 0, starts = NULL, opens = NULL, paid = cost WHERE club_id = @club",
                new { club });
            Send(d, "news", "The new seats are open", $"{g.Building:N0} more seats from today. They are worth something only when the ground fills.",
                importance: Importance.Stop);
        }
    }

    // ---- the screen ----

    /// <summary>The three facilities and the ground, for Club → Facilities.</summary>
    public FacilitiesView FacilitiesOf()
    {
        var c = Require();
        var club = AtWork(c);
        WarmFacilities();
        var rows = FacilityRows(club);
        var leagueClubs = _conn.Rows<(long Id, string Name)>("""
            SELECT id, name FROM club WHERE competition_id = (SELECT competition_id FROM club WHERE id = @club) AND kind = 0
            """, new { club });
        var contract = OpenContract();
        var leaves = contract == null ? (DateOnly?)null : DateOnly.ParseExact(contract.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var busy = Building(club);
        var facilities = Sim.Facilities.Kinds.Select(kind =>
        {
            var level = LevelOf(club, kind);
            var avg = LevelAverage(kind);
            var league = leagueClubs.Count == 0 ? avg : leagueClubs.Average(x => LevelOf(x.Id, kind));
            var ranked = leagueClubs.Select(x => (x.Id, x.Name, Level: LevelOf(x.Id, kind)))
                .OrderByDescending(x => x.Level).ThenBy(x => x.Name).Select((x, i) => new FacilityRankView(i + 1, x.Id, x.Name, x.Level, x.Id == club)).ToList();
            var row = rows.FirstOrDefault(r => r.Kind == kind);
            var works = row is { BuildingTo: { } to } ? new FacilityWorksView((int)to, row.Starts!, row.Opens!, row.Cost, row.Paid) : null;
            FacilityNextView? next = null;
            if (level < Sim.Facilities.Highest && works == null)
            {
                var n = NextLevel(club, kind, c.Date);
                var rank = ranked.Count(x => x.Level > n.To) + 1;
                var read = (leaves is { } ends && ends < n.Opens
                        ? $"It would open after your contract ends; the board will want you to sign on first. "
                        : "")
                    + (n.To - league >= 3 ? "It would put you far above the rest of the league, which a careful board questions."
                        : $"Level {n.To} would make yours the {Ordinal(rank)} best in the league.");
                next = new FacilityNextView(n.To, n.Cost, n.Months, n.Upkeep, Iso(n.Starts), Iso(n.Opens), read.Trim());
            }
            var where = level - league >= 1 ? "above the league" : league - level >= 1 ? (kind == Sim.Facilities.Youth ? "holding the academy back" : "below the league") : "level with the league";
            return new FacilityLevelView(kind, Sim.Facilities.Name(kind), level, Math.Round(league, 1), Math.Round(avg, 1), where,
                Benefits(club, kind, level, Math.Min(Sim.Facilities.Highest, (works?.To ?? level + 1))), next, works, ranked,
                row?.Refused is { } refused && c.Date < DateOnly.ParseExact(refused, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(42) ? refused : null);
        }).ToList();
        var demand = (int)(_conn.ExecuteScalar<long?>("SELECT stadium FROM career_club WHERE club_id = @club", new { club }) ?? 0);
        var g = GroundOf(club);
        var (soldOut, of) = SellOuts(club);
        var leagueSeats = _conn.Rows<(long Id, string Name, long Seats)>("""
            SELECT c.id, c.name, cc.stadium FROM club c JOIN career_club cc ON cc.club_id = c.id
            WHERE c.competition_id = (SELECT competition_id FROM club WHERE id = @club) AND c.kind = 0
            """, new { club })
            .Select(x => (x.Id, x.Name, Seats: x.Id == club ? demand + ExtraSeats(club, demand, c.Date) : (int)x.Seats + (int)(GroundOf(x.Id)?.Built ?? 0)))
            .OrderByDescending(x => x.Seats).Select((x, i) => new FacilityRankView(i + 1, x.Id, x.Name, x.Seats, x.Id == club)).ToList();
        var crowds = HomeCrowds(club);
        var running = _conn.ExecuteScalar<long?>("SELECT (running_cost + operating_cost) * 52 FROM career_club WHERE club_id = @club", new { club }) ?? 0;
        var upkeep = rows.Sum(r => Math.Max(0, Sim.Facilities.Upkeep((int)r.Level, running) - Sim.Facilities.Upkeep((int)r.Base, running)));
        return new FacilitiesView(facilities, demand + ExtraSeats(club, demand, c.Date), (int)(g?.Built ?? 0), soldOut, of,
            g is { Building: > 0 } ? new WorksView(g.Size ?? "", (int)g.Building, g.Starts!, g.Opens!, g.Cost, g.Paid) : null,
            busy ? [] : Stands(club, c.Date), crowds, leagueSeats, upkeep, busy);
    }

    /// <summary>"5% faster", "3% slower", or "as at an average ground".</summary>
    static string Pc(double factor, string better, string worse)
    {
        var pc = Math.Round((factor - 1) * 100);
        return pc == 0 ? "as at an average one" : $"{Math.Abs(pc):0}% {(pc > 0 ? better : worse)}";
    }

    /// <summary>What a facility does at its level and at the next, one row a benefit, by the names the game uses.</summary>
    List<BenefitView> Benefits(long club, string kind, int level, int next)
    {
        var avg = LevelAverage(kind);
        var list = new List<BenefitView>();
        void Add(string name, Func<int, string> at) => list.Add(new BenefitView(name, at(level), next == level ? "" : at(next)));
        switch (kind)
        {
            case Sim.Facilities.Training:
                Add("Players improve faster", l => Pc(Sim.Facilities.Growth(l, avg), "faster", "slower"));
                Add("Coaches get more out of players", l => $"{Sim.Facilities.StaffShare(l) * 100:0}% of their quality");
                Add("Players learn new skills", l => Pc(Sim.Facilities.Learning(l, avg), "faster", "slower"));
                Add("Players learn a new position faster", l => Pc(Sim.Facilities.Learning(l, avg), "faster", "slower"));
                Add("The team learns a new formation faster", l => Pc(Sim.Facilities.Learning(l, avg), "faster", "slower"));
                break;
            case Sim.Facilities.Medical:
                Add("Injured players return sooner", l => Pc(2 - Sim.Facilities.Treated(1000, l, avg) / 1000.0, "sooner", "later"));
                Add("More players treated at once", l => $"{Sim.Facilities.TreatedAtOnce(l)} at once");
                Add("Physios get more out of players", l => $"{Sim.Facilities.StaffShare(l) * 100:0}% of their quality");
                Add("Players recover faster between matches", l => Pc(Sim.Facilities.Recovery(l, avg), "faster", "slower"));
                Add("Fewer injuries in hard training weeks", l => Pc(2 - Sim.Facilities.HardWeekInjuries(l, avg), "fewer", "more"));
                break;
            default:
                var standing = AcademyOf(club);
                Add("The academy can get better", l => $"up to {Math.Min(100, Math.Round(standing + AcademyRoom(l, avg)))}");
                Add("More youngsters come up each year", l =>
                {
                    var more = Sim.Facilities.IntakeMore(l, avg);
                    return Math.Abs(more) < 0.05 ? "as many as an average one" : $"{Math.Abs(more):0.#} {(more > 0 ? "more" : "fewer")} a year";
                });
                break;
        }
        return list;
    }

    /// <summary>How far above its club an academy can be held at a level of youth facilities: fifteen points at an average one, none at worst, thirty at best.</summary>
    internal static double AcademyRoom(int level, double avg) =>
        Math.Clamp(Intake.AboveStanding + Sim.Facilities.AcademyRoom(level, avg), 0, 2 * Intake.AboveStanding);

    /// <summary>The last home league crowds, newest first.</summary>
    List<HomeCrowdView> HomeCrowds(long club) => _conn.Rows<HomeCrowdView>("""
        SELECT f.date AS Date, o.name AS Visitors, a.crowd AS Crowd, a.capacity AS Capacity
        FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id JOIN club o ON o.id = f.away_club_id
        WHERE f.home_club_id = @club AND f.cup IS NULL AND f.cont_match_id IS NULL AND f.international_id IS NULL
        ORDER BY f.date DESC LIMIT 19
        """, new { club }).ToList();

    /// <summary>A club's three levels, for its records in the club-past popup.</summary>
    internal List<ClubFacilityView> ClubFacilities(long club)
    {
        WarmFacilities();
        return Sim.Facilities.Kinds.Select(k => new ClubFacilityView(k, Sim.Facilities.Name(k), LevelOf(club, k), Math.Round(LevelAverage(k), 1))).ToList();
    }
}

/// <param name="Now">What it does at its level, in words ("5% faster").</param>
/// <param name="Next">What it would do at the next level, or empty at the top.</param>
public sealed record BenefitView(string Name, string Now, string Next);

/// <param name="Upkeep">What the level adds to the upkeep each season.</param>
/// <param name="Read">Your assistant's read of it.</param>
public sealed record FacilityNextView(int Level, long Cost, int Months, long Upkeep, string Starts, string Opens, string Read);

/// <param name="Level">A facility's level, or the seats of a ground.</param>
public sealed record FacilityRankView(int Rank, long ClubId, string Club, int Level, bool Yours);

public sealed record FacilityWorksView(int To, string Starts, string Opens, long Cost, long Paid);

/// <param name="Where">Above the league, level with it, below it.</param>
/// <param name="Refused">The day the board last said no, while it still holds.</param>
public sealed record FacilityLevelView(string Kind, string Name, int Level, double League, double World, string Where,
                                       IReadOnlyList<BenefitView> Benefits, FacilityNextView? Next, FacilityWorksView? Works,
                                       IReadOnlyList<FacilityRankView> Ranking, string? Refused);

public sealed record ClubFacilityView(string Kind, string Name, int Level, double World);

public sealed record HomeCrowdView(string Date, string Visitors, long Crowd, long Capacity);

public sealed record StandView(string Size, string Name, int Seats, long Cost, string Starts, string Opens, long Season);

public sealed record WorksView(string Size, int Seats, string Starts, string Opens, long Cost, long Paid);

/// <param name="Seats">The seats today, with what has been built and less what the works have shut.</param>
/// <param name="Built">Seats the club has added itself.</param>
/// <param name="LeagueSeats">The league's clubs by the seats of their grounds.</param>
/// <param name="Upkeep">What the levels built above the ones the club started with cost a season.</param>
/// <param name="Busy">A project is under way: nothing else is asked for until it opens.</param>
public sealed record FacilitiesView(IReadOnlyList<FacilityLevelView> Facilities, int Seats, int Built, int SoldOut, int Of,
                                    WorksView? Works, IReadOnlyList<StandView> Stands, IReadOnlyList<HomeCrowdView> Crowds,
                                    IReadOnlyList<FacilityRankView> LeagueSeats, long Upkeep, bool Busy);

public sealed record GroundAnswer(bool Yes, string Said, FacilitiesView Facilities);

public sealed record FacilityAnswer(bool Yes, string Said, FacilitiesView Facilities);
