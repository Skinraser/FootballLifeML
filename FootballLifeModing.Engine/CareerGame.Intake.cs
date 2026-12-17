using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The academy every club in the world keeps (docs/youth.md, parts 1, 2 and 4). Each summer the
// boys of seventeen and over are decided on — a first contract, another year, or let go — and a new
// year of fifteen- and sixteen-year-olds comes in behind them.
//
// Only boys made here are ever academy boys. The world file's own young players stay in their
// clubs' one squad as the source lists them: which of them were academy boys cannot be read off it,
// and the time that was guessed is written up in docs/youth-and-potential.md.
public sealed partial class CareerGame
{
    /// <summary>The summer's academy business: the decisions first, so the new boys come into the places they leave.</summary>
    internal void AcademySummer(DateOnly d)
    {
        AcademyDecisions(d);
        MoveAcademies(d);
        // and the facilities beside it: wear, and what the world's clubs build (CareerGame.Facilities)
        FacilitiesSummer(d);
        YearlyIntake(d);
    }

    /// <summary>The focuses your head of youth can be given (docs/youth.md, part 7).</summary>
    public static readonly string[] AcademyFocuses = ["Goalkeepers", "Defenders", "Midfielders", "Forwards", "Abroad"];

    /// <summary>
    /// How good each club's academy is, 0-100: the career's own figure where it keeps one, and its
    /// standing where it does not yet (the first summer, or a club it has not looked at).
    /// </summary>
    Dictionary<long, double> AcademyRatings() =>
        _conn.Rows<(long Club, double Rating)>("SELECT club_id, rating FROM career_academy").ToDictionary(x => x.Club, x => x.Rating);

    internal int AcademyRatingOf(long club) =>
        (int)Math.Round(_conn.ExecuteScalar<double?>("SELECT rating FROM career_academy WHERE club_id = @club", new { club })
                        ?? AcademyOf(club));

    /// <summary>
    /// Every academy a season on (Intake.Move): towards the club's standing, plus what money and,
    /// at your club, a head of youth better than its standing brings, a few points a season at
    /// most. An AI club with money in the bank puts in an ordinary year's spending and stays where it
    /// is; one in debt lets it slide. Your club puts in what you set, and pays it now.
    /// </summary>
    internal void MoveAcademies(DateOnly d)
    {
        var c = Require();
        var mine = MyClub(c);
        var clubs = _conn.Rows<long>("""
            SELECT id FROM club WHERE competition_id IS NOT NULL AND kind = 0 AND coalesce(parent_club_id, 0) = 0
            """);
        var ratings = AcademyRatings();
        var money = _conn.Rows<(long Club, long Balance, long Running)>(
                "SELECT club_id, balance, (running_cost + operating_cost) * 52 FROM career_club")
            .ToDictionary(x => x.Club, x => (x.Balance, x.Running));
        var yours = mine is { } me
            ? _conn.QueryFirstOrDefault<(long Spend, string? Focus)>("SELECT spend, focus FROM career_academy WHERE club_id = @me", new { me })
            : default;
        var headLift = 0.0;
        if (mine is { } m)
        {
            WarmStaff();
            headLift = (StaffAt(m).With(StaffRole.Youth) - TrainingRules.Derived(PyramidPlaceOf(m)).With(StaffRole.Youth)) / 10.0;
        }
        var rows = new List<object>();
        foreach (var club in clubs.Where(Turning))
        {
            var standing = AcademyOf(club);
            var rating = ratings.TryGetValue(club, out var r) ? r : standing;
            double lift = 0;
            if (money.TryGetValue(club, out var f))
            {
                var spend = club == mine ? yours.Spend : Intake.AiSpend(f.Running, f.Balance);
                lift = Intake.MoneyLift(spend, f.Running, f.Balance < 0);
            }
            // and no higher than the youth facilities let it (CareerGame.Facilities)
            var room = AcademyRoom(LevelOf(club, Sim.Facilities.Youth), LevelAverage(Sim.Facilities.Youth));
            rows.Add(new { club, rating = Intake.Move(rating, standing, lift, club == mine ? headLift : 0, room) });
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO career_academy (club_id, rating) VALUES (@club, @rating)
            ON CONFLICT(club_id) DO UPDATE SET rating = excluded.rating
            """, rows, tx);
        // what you put into the academy is paid now, for the season ahead
        if (mine is { } paying && yours.Spend > 0 && Turning(paying))
            _conn.Execute("""
                UPDATE career_club SET balance = balance - @spend, out_running = out_running + @spend WHERE club_id = @paying
                """, new { spend = yours.Spend, paying }, tx);
        tx.Commit();
    }

    /// <summary>
    /// Every club but yours decides on its academy boys of seventeen and over (Intake.Decide): a boy
    /// its squad plan would keep — a starter, cover or prospect if he were a senior — gets his first
    /// professional contract; the rest stay another year, or go at nineteen. Your own boys are yours
    /// to decide on, from the academy screen.
    /// </summary>
    /// <returns>How many were brought through and how many let go.</returns>
    internal (int Promoted, int Released) AcademyDecisions(DateOnly d)
    {
        var c = Require();
        var mine = MyClub(c);
        var boys = Players("p.club_id IS NOT NULL", new { }, d, youth: true)
            .Where(p => p.Age >= Intake.YoungestDecided && p.ClubId != mine && p.ClubId is { } at && Turning(at))
            .GroupBy(p => p.ClubId).ToList();
        if (boys.Count == 0) return (0, 0);
        var kept = _conn.Rows<(long Id, long Potential)>("SELECT player_id, potential FROM player_growth")
            .ToDictionary(x => x.Id, x => (int)x.Potential);
        // every deciding club's senior squad in one read, not a read a club: there are thousands of them
        var seniors = Players("p.club_id IN (SELECT value FROM json_each(@ids))", new { ids = SqlExtensions.IdList(boys.Select(b => b.Key)) }, d)
            .ToLookup(p => p.ClubId);
        var promote = new List<(long Id, long Club, long Wage)>();
        var release = new List<(long Id, long Club)>();
        foreach (var academy in boys)
        {
            var club = academy.Key;
            var squad = seniors[club].ToList();
            // each boy weighed as though he were already in the senior squad, beside the men who are
            var plan = SquadPlan.Of(Formations.ByName(ShapeOf(club)), squad.Concat(academy).ToList(),
                p => kept.TryGetValue(p.Id, out var potential) ? potential : PotentialOf(p.Id, p.Level, p.Age, club));
            foreach (var boy in academy)
                switch (Intake.Decide(boy.Age, plan.GetValueOrDefault(boy.Id, SquadRole.Surplus)))
                {
                    case AcademyDecision.Promote: promote.Add((boy.Id, club, FirstWage(boy.Level, boy.Age, club))); break;
                    case AcademyDecision.Release: release.Add((boy.Id, club)); break;
                }
        }
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var (id, club, wage) in promote)
            {
                _conn.Execute("UPDATE player SET youth = 0 WHERE id = @id", new { id }, tx);
                SignContract(id, club, wage, FirstContractYears, SquadStatus.Youth, ContractSeason(d), d, null, tx);
                AddToWageBill(club, wage, tx);
            }
            foreach (var (id, club) in release)
            {
                // a free agent, no longer anybody's academy boy: whoever signs him signs a footballer
                _conn.Execute("UPDATE player SET youth = 0 WHERE id = @id", new { id }, tx);
                LeaveClub(id, club, d, tx);
            }
            tx.Commit();
        }
        return (promote.Count, release.Count);
    }

    /// <summary>
    /// A new year of boys at every club with a league place (Intake): how many by the club's
    /// academy, how good by the world's boys of their age, what they could become by their country's
    /// talent and the academy, and where they play by what the club will be short of in a few years.
    /// A reserve side takes none: its parent's academy feeds it.
    /// </summary>
    /// <returns>How many boys came in.</returns>
    internal int YearlyIntake(DateOnly d) => TakeIn(d, first: false);

    /// <summary>
    /// The academies the world file does not list, on a career's first day. The file holds whole
    /// first-team squads but hardly any boys: 63 of 15 and 1,731 of 16 at clubs, against 7,516 of 17.
    /// Without them the youngest years of the world were a hole that took a decade to grow out of,
    /// and the world grew older every season (docs/youth.md). So the years of 15 and 16 are made up
    /// to the size of the file's own year of 17, shared out by academy rating, the boys made exactly
    /// as an intake makes them.
    /// </summary>
    /// <returns>How many boys came in.</returns>
    internal int StartingAcademies(DateOnly d) => TakeIn(d, first: true);

    /// <summary>How many boys of each age the world is short of on a career's first day (<see cref="StartingAcademies"/>).</summary>
    Dictionary<int, int> MissingYearGroups(DateOnly d)
    {
        int Count(int age) => (int)_conn.ExecuteScalar<long>(
            "SELECT count(*) FROM player WHERE club_id IS NOT NULL AND birth_date > @from AND birth_date <= @to",
            new { from = Iso(d.AddYears(-age - 1)), to = Iso(d.AddYears(-age)) });
        var year = Count(Intake.YoungestDecided);
        return new[] { 15, 16 }.ToDictionary(age => age, age => Math.Max(0, year - Count(age)));
    }

    static IEnumerable<int> YearsBoys(double share, Random rng)
    {
        for (var i = Intake.Count(share, rng.NextDouble()); i > 0; i--)
            yield return Intake.Age(rng.NextDouble());
    }

    static IEnumerable<int> StartingBoys(Dictionary<int, int> missing, int academy, double academySum, Random rng)
    {
        foreach (var (age, short_) in missing.OrderBy(x => x.Key))
            for (var i = Intake.Count(academySum <= 0 ? 0 : short_ * Math.Clamp(academy, 0, 100) / academySum, rng.NextDouble()); i > 0; i--)
                yield return age;
    }

    int TakeIn(DateOnly d, bool first)
    {
        var c = Require();
        var seed = c.Seed;
        var mine = MyClub(c);
        var clubs = _conn.Rows<(long Club, long? Nation)>("""
            SELECT id, nation_id FROM club
            WHERE competition_id IS NOT NULL AND kind = 0 AND coalesce(parent_club_id, 0) = 0
            """);
        if (clubs.Count == 0) return 0;
        var talent = NationTalents(d);
        // the young men and boys each club already has, by position: the intake fills the places it
        // will be short of in a few years' time, not the ones it is short of today
        var young = _conn.Rows<(long Club, long Position, long Count)>("""
                SELECT club_id, registered_position, count(*) FROM player
                WHERE club_id IS NOT NULL AND birth_date > @born GROUP BY club_id, registered_position
                """, new { born = Iso(d.AddYears(-22)) })
            .GroupBy(x => x.Club)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => (int)x.Position, x => (int)x.Count));
        // worked out before the transaction opens: a connection with one gives a command without it nothing
        WarmStaff();
        var rated = AcademyRatings();
        var academies = clubs.ToDictionary(x => x.Club, x => (int)Math.Round(rated.TryGetValue(x.Club, out var r) ? r : AcademyOf(x.Club)));
        // your head of youth's focus: a line of the pitch, or boys from abroad
        var focus = mine is { } focusing ? _conn.ExecuteScalar<string?>("SELECT focus FROM career_academy WHERE club_id = @focusing", new { focusing }) : null;
        var abroad = focus == "Abroad"
            ? talent.Where(t => t.Value >= 60).OrderByDescending(t => t.Value).Select(t => t.Key).Take(20).ToList()
            : [];
        var heads = clubs.ToDictionary(x => x.Club, x => StaffAt(x.Club).With(StaffRole.Youth));
        // and the youth facilities: more boys come up where there is room for them (CareerGame.Facilities)
        WarmFacilities();
        var youthAverage = LevelAverage(Sim.Facilities.Youth);
        // as many boys as a world of this size loses in an ordinary year (Intake.WorldIntake),
        // shared out half where men stopped this year and half by academy (Intake.Share)
        var intake = Intake.WorldIntake((int)_conn.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id IS NOT NULL"));
        var retired = _conn.Rows<(long? Club, long Count)>(
                "SELECT club_id, count(*) FROM player_retired WHERE on_date > @from AND on_date <= @to GROUP BY club_id",
                new { from = Iso(d.AddYears(-1)), to = Iso(d) })
            .ToList();
        var worldRetired = (int)retired.Sum(r => r.Count);
        var ownRetired = retired.Where(r => r.Club != null).ToDictionary(r => r.Club!.Value, r => (int)r.Count);
        double academySum = academies.Values.Sum();
        var missing = first ? MissingYearGroups(d) : [];

        var made = 0;
        var yours = new List<(long Id, string Name, int Position, int Age, int Level, int Potential)>();
        using (var tx = _conn.BeginTransaction())
        {
            var names = new NamePool(_conn, tx);
            using var templates = new TemplatePool(db, tx);
            foreach (var (club, nation) in clubs)
            {
                // each club takes its year in on its own season's last day, its share of the
                // world's intake worked out the same either way
                if (!Turning(club)) continue;
                var rng = Seeded.Rng(seed, first ? 32 : 31, club * 10_000 + d.Year);
                var academy = academies[club];
                var held = young.GetValueOrDefault(club) ?? [];
                var odds = Intake.Odds(nation is { } n ? talent.GetValueOrDefault(n, 50) : 50, academy);
                var boys = first ? StartingBoys(missing, academy, academySum, rng)
                    : YearsBoys(Intake.Share(ownRetired.GetValueOrDefault(club), academy, worldRetired, academySum, intake)
                                + Sim.Facilities.IntakeMore(LevelOf(club, Sim.Facilities.Youth), youthAverage), rng);
                foreach (var age in boys)
                {
                    var position = Shortest(held, club == mine ? focus : null);
                    // boys from abroad, when that is what your head of youth looks for: half of
                    // them, from the countries with the most talent
                    var from = club == mine && abroad.Count > 0 && rng.NextDouble() < 0.5 ? abroad[rng.Next(abroad.Count)] : nation;
                    var boyOdds = from == nation ? odds : Intake.Odds(talent.GetValueOrDefault(from!.Value, 50), academy);
                    var target = Intake.StartLevel(age, academy, heads[club], rng);
                    if (MakeBoy(club, from, position, age, target, d, names, templates, rng, tx, academy: true) is not { } id) continue;
                    held[position] = held.GetValueOrDefault(position) + 1;
                    var level = (int)_conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id }, tx);
                    // his ceiling is decided the day he arrives, from his country and his academy, and
                    // kept: it is not worked out again later from the club he happens to be at
                    var potential = Math.Max(level, Growth.Potential(level, age, boyOdds, Seeded.Rng(seed, 5, id)));
                    _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)",
                        new { id, potential, level }, tx);
                    made++;
                    if (club == mine)
                        yours.Add((id, _conn.ExecuteScalar<string>("SELECT name FROM player WHERE id = @id", new { id }, tx)!, position, age, level, potential));
                }
            }
            tx.Commit();
        }
        if (yours.Count > 0 && mine is { } me)
        {
            var spread = TrainingRules.PotentialSpread(StaffAt(me));
            Send(d, "squad", $"{yours.Count} boys join the academy",
                "This year's intake: " + string.Join(", ", yours.OrderByDescending(b => b.Potential).Select(b =>
                    $"{b.Name} ({Positions.Names[b.Position]}, {b.Age}, {b.Level}, could become {Growth.Range(b.Potential, b.Level, spread)})")) + ".",
                data: new { card = "intake", boys = yours.OrderByDescending(b => b.Potential).Select(b => new
                {
                    id = b.Id, name = b.Name, pos = Positions.Names[b.Position], age = b.Age, level = b.Level,
                    low = b.Potential <= b.Level + 1 ? b.Level : Math.Max(b.Level, b.Potential - spread),
                    high = b.Potential <= b.Level + 1 ? b.Level : Math.Min(99, b.Potential + spread),
                }).ToList() });
        }
        return made;
    }

    /// <summary>
    /// The position a club is shortest of among its young: the squad's shape (<see cref="YouthShape"/>)
    /// against the men of 21 or under and the boys it already has there.
    /// </summary>
    /// <param name="focus">A line of the pitch your head of youth looks for first (<see cref="AcademyFocuses"/>), which counts twice.</param>
    static int Shortest(IReadOnlyDictionary<int, int> held, string? focus = null) =>
        YouthShape.OrderByDescending(s => s.Wanted * (Positions.Line(s.Position) == focus ? 2.0 : 1.0) / (held.GetValueOrDefault(s.Position) + 1.0))
            .ThenBy(s => s.Position).First().Position;

    /// <summary>
    /// Each country's football talent (Intake.NationTalent), from its men of 24 to 30 at clubs on the
    /// day: how many of them are 75 or better against the world's share.
    /// </summary>
    Dictionary<long, int> NationTalents(DateOnly d)
    {
        var rows = _conn.Rows<(long Nation, long Players, long Good)>("""
            SELECT nation_id, count(*), sum(level >= 75) FROM player
            WHERE club_id IS NOT NULL AND nation_id IS NOT NULL AND birth_date > @oldest AND birth_date <= @youngest
            GROUP BY nation_id
            """, new { oldest = Iso(d.AddYears(-31)), youngest = Iso(d.AddYears(-24)) });
        var all = rows.Sum(r => r.Players);
        var world = all == 0 ? 0 : (double)rows.Sum(r => r.Good) / all;
        return rows.ToDictionary(r => r.Nation, r => Intake.NationTalent((int)r.Players, (int)r.Good, world));
    }
}
