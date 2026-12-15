using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The managers of the world as people (docs/managers.md, "The men themselves"). Every club and
// country has one from the career's first day: a made-up man with a name from his country, an
// age, a reputation and a style. The style is his, not the club's: when he moves, the club he
// leaves gets whatever its next man plays, and the club he joins plays his way.
//
//   who takes a job   the man doing best a step below it (CareerGame.ManagerMoves); failing him
//                     the best of those out of work the job is within reach of, a notable former
//                     player among them; failing them, somebody new
//   out of work       a sacked man drops in standing and waits; one that nobody wants for long
//                     enough, or who is old enough, stops
//   ex-players        a notable player who retires and has the drive for it is out of work as a
//                     manager from the day he stops, and can be appointed that summer
//
// Nothing here is a roll on the day: who is picked, who stops and who comes back follow from the
// men's standing, age, record and personality.
public sealed partial class CareerGame
{
    /// <summary>A manager as the engine keeps him.</summary>
    internal sealed record WorldManager(long Id, string Name, long? NationId, long Born, string Style, long Reputation,
                                   long? ClubId, string Status, string? Since, long? PlayerId)
    {
        public int AgeIn(int year) => year - (int)Born;
    }

    /// <summary>The peak a retiring player needs to be one the game remembers as a manager.</summary>
    internal const int NotablePeak = 78;

    /// <summary>Of his drive (ambition, determination, professionalism), how much a notable player needs to want the job.</summary>
    internal const double ManagerDrive = 0.5;

    /// <summary>How far below a job a man out of work can stand and still be given it.</summary>
    internal const int HireReachBelow = 15;

    /// <summary>How far above a job a man stands before he will not take it, on his first day out of work; it falls with every month out.</summary>
    internal const int HirePride = 8;

    /// <summary>How much further below his name a former player takes his first job.</summary>
    internal const int FirstJobPride = 20;

    /// <summary>Standing a sacked manager loses.</summary>
    internal const int SackedCost = 6;

    /// <summary>The oldest a manager works.</summary>
    internal const int OldestManager = 75;

    // ---- the first day ----

    /// <summary>
    /// A manager for every club of the world's leagues and every country, made up, on the career's
    /// first day (or the first time an older save is opened). Your own club and country are yours.
    /// A club's man plays the style it was given (<see cref="AssignStyles"/>); his standing is the
    /// club's, and he has been there up to a few years.
    /// </summary>
    void CreateManagers(DateOnly day)
    {
        var c = Require();
        var standings = ClubStandings();
        var jobs = _conn.Rows<(long Club, long Nation, long Kind)>("""
            SELECT id, nation_id, kind FROM club WHERE (competition_id IS NOT NULL AND kind = 0) OR kind = @nation
            """, new { nation = Schemas.ClubKindNation });
        var nations = NationReputations();
        var changes = _conn.Rows<(long Club, string Date)>("SELECT club_id, date FROM career_manager_change")
            .ToDictionary(x => x.Club, x => x.Date);
        // a club between managers has nobody in the dugout: its job goes to somebody when its month is up
        var vacant = _conn.Rows<long>("SELECT club_id FROM career_vacancy").ToHashSet();
        var calendarClubs = CalendarYearClubs();
        using var tx = _conn.BeginTransaction();
        var names = new NamePool(_conn, tx);
        foreach (var (club, nation, kind) in jobs)
        {
            if (club == MyClub(c) || club == c.NationClubId || vacant.Contains(club)) continue;
            var national = kind == Schemas.ClubKindNation;
            var standing = national ? nations.GetValueOrDefault(club, 50) : standings.GetValueOrDefault(club, 40);
            var rng = Seeded.Rng(c.Seed, 101, club);
            // older at the bigger jobs and older still at a country's: 40s at a small club, 50s at
            // a big one, a few years either way
            var age = Math.Clamp(38 + standing / 6 + (national ? 6 : 0) + rng.Next(-8, 14), 33, 72);
            var since = changes.TryGetValue(club, out var d) ? d : Iso(OnDay(c.StartedAt).AddDays(-rng.Next(30, 4 * 365)));
            var style = StyleOf(club).Name;
            var id = AddManager(names.Next(nation, rng), nation, day.Year - age, style,
                Math.Clamp(standing + rng.Next(-4, 5), 0, 100), tx);
            BeginSpell(id, club, since, tx);
            if (!national)
                _conn.Execute("UPDATE career_manager SET contract_ends = @ends WHERE id = @id",
                    new { id, ends = Iso(RunningContractEnd(calendarClubs.Contains(club), OnDay(since), day, WorldContractSeasons(standing, standing, 0))) }, tx);
        }
        tx.Commit();
    }

    /// <summary>
    /// How long a world club gives its manager: two seasons, one more at a big club that plans
    /// ahead or for a man bigger than the job, one more again after a season well above where the
    /// squad should be and one fewer after one well below. One to four.
    /// </summary>
    static int WorldContractSeasons(int standing, int reputation, int ahead) =>
        Math.Clamp(2 + (standing >= 70 ? 1 : 0) + (reputation >= standing + 10 ? 1 : 0) + Math.Sign(ahead / 2), 1, 4);

    /// <summary>
    /// The last day of a world manager's contract of so many seasons from a day: the end of the
    /// season his club is playing — 31 December in a calendar-year country, 30 June elsewhere — or
    /// of the next one when the current one is all but over, and so many seasons on from there.
    /// </summary>
    internal static DateOnly WorldContractEnd(bool calendar, DateOnly day, int seasons)
    {
        var end = calendar ? new DateOnly(day.Year, 12, 31) : new DateOnly(day.Month >= 7 ? day.Year + 1 : day.Year, 6, 30);
        if (end.DayNumber - day.DayNumber < 90) end = end.AddYears(1);
        return end.AddYears(Math.Max(1, seasons) - 1);
    }

    /// <summary>A contract signed on a day in the past, renewed on the same terms until it runs past today.</summary>
    static DateOnly RunningContractEnd(bool calendar, DateOnly signed, DateOnly today, int seasons)
    {
        var end = WorldContractEnd(calendar, signed, seasons);
        while (end < today) end = end.AddYears(seasons);
        return end;
    }

    /// <summary>
    /// The world managers' contracts at their clubs' season end (<see cref="ClubsSeasonEnd"/>, which
    /// says whose season it is): a man whose contract runs out now is renewed if his side did what its
    /// squad should, and let go if it finished well below that. A contract from a save before world
    /// contracts is written, running from when he took over.
    /// </summary>
    internal void WorldContractsDue(DateOnly d, int season)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_manager") == 0) return;
        var runs = ClubRuns(season).GroupBy(r => r.Club).ToDictionary(g => g.Key, g => g.First().Behind);
        var standings = ClubStandings();
        var calendarClubs = CalendarYearClubs();
        var men = _conn.Rows<(long Id, long Club, string? Ends, long Reputation, string Name)>(
                "SELECT m.id, m.club_id, m.contract_ends, m.reputation, m.name FROM career_manager m JOIN club k ON k.id = m.club_id " +
                "WHERE m.status = 'work' AND k.kind <> @nation", new { nation = Schemas.ClubKindNation })
            .Where(x => Turning(x.Club)).ToList();
        var expiring = new List<(long Club, string Name)>();
        foreach (var m in men)
        {
            var standing = standings.GetValueOrDefault(m.Club, (int)m.Reputation);
            var calendar = calendarClubs.Contains(m.Club);
            if (m.Ends == null)
            {
                var since = _conn.ExecuteScalar<string?>("SELECT started FROM career_manager_spell WHERE manager_id = @id AND club_id = @club AND ended IS NULL",
                    new { id = m.Id, club = m.Club }) ?? Iso(d);
                _conn.Execute("UPDATE career_manager SET contract_ends = @ends WHERE id = @id",
                    new { id = m.Id, ends = Iso(RunningContractEnd(calendar, OnDay(since), d.AddDays(1), WorldContractSeasons(standing, (int)m.Reputation, 0))) });
                continue;
            }
            if (OnDay(m.Ends) > d.AddDays(31)) continue;
            var behind = runs.GetValueOrDefault(m.Club);
            if (behind >= WorldLetGoBehind) expiring.Add((m.Club, m.Name));
            else
                _conn.Execute("UPDATE career_manager SET contract_ends = @ends WHERE id = @id",
                    new { id = m.Id, ends = Iso(WorldContractEnd(calendar, d, WorldContractSeasons(standing, (int)m.Reputation, -behind))) });
        }
        var room = MostVacancies - (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy");
        foreach (var (club, name) in expiring)
        {
            ManagerLeaves(club, d, "not renewed", "His contract was not renewed");
            if (room > 0)
            {
                OpenVacancyAt(club, d, $"Their manager, {name}, has left at the end of his contract", "club");
                room--;
            }
            else Appoint(HireFor(club, "club", StandingOf(club, "club"), d), club, d);
        }
    }

    long AddManager(string name, long? nation, int born, string style, int reputation, SqliteTransaction tx, long? player = null) =>
        _conn.ExecuteScalar<long>("""
            INSERT INTO career_manager (name, nation_id, born, style, reputation, status, player_id)
            VALUES (@name, @nation, @born, @style, @reputation, 'free', @player) RETURNING id
            """, new { name, nation, born, style, reputation, player }, tx);

    void BeginSpell(long manager, long club, string started, SqliteTransaction tx)
    {
        _conn.Execute("UPDATE career_manager SET club_id = @club, status = 'work', since = @started WHERE id = @manager",
            new { manager, club, started }, tx);
        _conn.Execute("INSERT INTO career_manager_spell (manager_id, club_id, started) VALUES (@manager, @club, @started)",
            new { manager, club, started }, tx);
    }

    // ---- who is where ----

    const string ManagerColumns = "id AS Id, name AS Name, nation_id AS NationId, born AS Born, style AS Style, reputation AS Reputation, club_id AS ClubId, status AS Status, since AS Since, player_id AS PlayerId";

    /// <summary>The man in charge of a club or country now, if it has one.</summary>
    internal WorldManager? ManagerAt(long club) => _conn.Rows<WorldManager>(
        $"SELECT {ManagerColumns} FROM career_manager WHERE club_id = @club AND status = 'work' LIMIT 1", new { club }).FirstOrDefault();

    internal WorldManager? ManagerById(long id) => _conn.Rows<WorldManager>(
        $"SELECT {ManagerColumns} FROM career_manager WHERE id = @id", new { id }).FirstOrDefault();

    // ---- leaving ----

    /// <summary>
    /// The man at a club leaves it: sacked, not renewed, gone for a bigger job or retired. His spell
    /// is closed with how and why; out of work he waits for another, retired he is kept for his record.
    /// </summary>
    internal void ManagerLeaves(long club, DateOnly day, string how, string? why = null)
    {
        if (ManagerAt(club) is not { } m) return;
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            UPDATE career_manager_spell SET ended = @day, how = @how, why = @why
            WHERE manager_id = @id AND club_id = @club AND ended IS NULL
            """, new { id = m.Id, club, day = Iso(day), how, why }, tx);
        var reputation = how == "sacked" ? Math.Max(0, m.Reputation - SackedCost) : m.Reputation;
        _conn.Execute("""
            UPDATE career_manager SET club_id = NULL, status = @status, since = @day, reputation = @reputation WHERE id = @id
            """, new { id = m.Id, status = how == "retired" ? "retired" : "free", day = Iso(day), reputation }, tx);
        tx.Commit();
        if (how is "sacked" or "retired") ManagerNews(m, club, day, how, why);
    }

    // ---- taking a job ----

    /// <summary>
    /// A man takes over a club or country. He brings his style: the club plays his shape from his
    /// first match and shops for what it needs (<see cref="StyleOf"/>, <see cref="Needs"/>).
    /// </summary>
    internal void Appoint(long manager, long club, DateOnly day)
    {
        var m = ManagerById(manager) ?? throw new InvalidOperationException($"no manager {manager}");
        var national = ClubKindOf(club) == "nation";
        var calendar = !national && OnCalendarYear(club);
        using var tx = _conn.BeginTransaction();
        if (m.ClubId is { } old && m.Status == "work")
            _conn.Execute("""
                UPDATE career_manager_spell SET ended = @day, how = 'left', why = @why
                WHERE manager_id = @manager AND club_id = @old AND ended IS NULL
                """, new { manager, old, day = Iso(day), why = $"Left to take over {ClubName(club)}" }, tx);
        // whoever was in the dugout is not any more
        _conn.Execute("""
            UPDATE career_manager_spell SET ended = @day, how = 'left', why = 'Replaced'
            WHERE club_id = @club AND ended IS NULL AND manager_id <> @manager
            """, new { manager, club, day = Iso(day) }, tx);
        _conn.Execute("""
            UPDATE career_manager SET club_id = NULL, status = 'free', since = @day
            WHERE club_id = @club AND status = 'work' AND id <> @manager
            """, new { manager, club, day = Iso(day) }, tx);
        BeginSpell(manager, club, Iso(day), tx);
        // a man who has done well at a bigger job is a bigger name for it
        var standing = StandingOf(club, ClubKindOf(club));
        if (standing > m.Reputation)
            _conn.Execute("UPDATE career_manager SET reputation = @r WHERE id = @manager",
                new { manager, r = (int)Math.Round((m.Reputation + standing) / 2.0) }, tx);
        // his contract: looked at in the summer it runs to (CareerGame.Contract, world managers)
        _conn.Execute("UPDATE career_manager SET contract_ends = @ends WHERE id = @manager",
            new { manager, ends = national ? null : Iso(WorldContractEnd(calendar, day, WorldContractSeasons(standing, (int)m.Reputation, 0))) }, tx);
        _conn.Execute("INSERT OR REPLACE INTO career_style (club_id, style) VALUES (@club, @style)", new { club, style = m.Style }, tx);
        // he starts in his own shape; the last man's changes went with him
        _conn.Execute("DELETE FROM career_shape WHERE club_id = @club", new { club }, tx);
        _conn.Execute("""
            INSERT INTO career_manager_change (club_id, date) VALUES (@club, @day)
            ON CONFLICT(club_id) DO UPDATE SET date = excluded.date
            """, new { club, day = Iso(day) }, tx);
        tx.Commit();
        _styles.Remove(club);
        _assigned = null;
        _shapes = null;
        ManagerNews(m, club, day, "appointed", null);
    }

    string ClubKindOf(long club) =>
        _conn.ExecuteScalar<long>("SELECT kind FROM club WHERE id = @club", new { club }) == Schemas.ClubKindNation ? "nation" : "club";

    /// <summary>
    /// Who a job goes to when nobody is moving up to it: of the men out of work, the biggest name
    /// it is within reach of — not one so far below it the board would be laughed at, and not one
    /// so far above it he would rather wait, though the longer he waits the less proud he is. A
    /// country leans to its own. Failing anybody, a man new to the game: the club's squad decides
    /// what he plays, as it did on the first day.
    /// </summary>
    internal long HireFor(long club, string kind, int standing, DateOnly day)
    {
        var c = Require();
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @club", new { club });
        var free = _conn.Rows<WorldManager>($"SELECT {ManagerColumns} FROM career_manager WHERE status = 'free'");
        var managed = _conn.Rows<long>("SELECT DISTINCT manager_id FROM career_manager_spell").ToHashSet();
        var pick = free
            .Select(m => (m, months: m.Since is { } s ? Math.Max(0, (day.DayNumber - OnDay(s).DayNumber) / 30.4) : 0,
                          // a former player who has never managed starts lower down than his name: a
                          // first job is one he will take a long way beneath what he was as a player
                          pride: HirePride + (m.PlayerId != null && !managed.Contains(m.Id) ? FirstJobPride : 0)))
            .Where(x => x.m.Reputation >= standing - HireReachBelow && x.m.Reputation <= standing + x.pride + x.months)
            .Where(x => x.m.AgeIn(day.Year) < OldestManager)
            .OrderByDescending(x => Math.Min(x.m.Reputation, standing) + (kind == "nation" && x.m.NationId == nation ? 10 : 0)
                                    - Math.Max(0, x.m.Reputation - standing) * 0.25)
            .ThenBy(x => x.m.Id)
            .Select(x => (long?)x.m.Id).FirstOrDefault();
        if (pick is { } found) return found;
        var rng = Seeded.Rng(c.Seed, 102, club * 131 + day.DayNumber);
        var style = kind == "nation" ? ManagerStyles.Of((int)c.Seed, club * 7 + day.DayNumber).Name : StyleForSquad(club, day, rng);
        using var tx = _conn.BeginTransaction();
        var age = Math.Clamp(36 + standing / 8 + (kind == "nation" ? 6 : 0) + rng.Next(-5, 7), 33, 66);
        var id = AddManager(new NamePool(_conn, tx).Next(nation, rng), nation, day.Year - age, style,
            Math.Clamp(standing - 4 + rng.Next(0, 5), 0, 100), tx);
        tx.Commit();
        return id;
    }

    /// <summary>The style a squad suits best, with a little chance between two close ones: what a man new to the game is given.</summary>
    string StyleForSquad(long club, DateOnly day, Random rng)
    {
        var squad = Players("p.club_id = @club", new { club }, day).Select(p => p with { Fitness = 100, Form = 6.5, Morale = Morale.Settled }).ToList();
        if (squad.Count < 11) return ManagerStyles.All[rng.Next(ManagerStyles.All.Count)].Name;
        var fits = StyleFits(squad);
        return ManagerStyles.All[Enumerable.Range(0, fits.Length).MaxBy(i => fits[i] + StyleChance * rng.NextDouble())].Name;
    }

    // ---- former players ----

    /// <summary>
    /// Of the players retiring today, the notable ones with the drive for it become managers out of
    /// work, ready to be appointed: a peak of <see cref="NotablePeak"/> or better, and ambition,
    /// determination and professionalism enough. His standing is what his name is worth; his style
    /// is the one that looks for what he was good at.
    /// </summary>
    internal void PlayersIntoManagement(IReadOnlyList<(SquadPlayer Man, int Peak)> retired, DateOnly d, SqliteTransaction tx)
    {
        var c = Require();
        foreach (var (p, peak) in retired)
        {
            if (peak < NotablePeak) continue;
            var who = Personality.Of(c.Seed, p.Id);
            var drive = (who.AmbitionShare + who.DeterminationShare + who.ProfessionalismShare) / 3;
            if (drive < ManagerDrive) continue;
            var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM player WHERE id = @id", new { id = p.Id }, tx);
            var id = AddManager(p.Name, nation, d.Year - p.Age, StyleOfPlayer(p).Name,
                Math.Clamp((int)Math.Round((peak - 62) * 2.2), 10, 70), tx, p.Id);
            _conn.Execute("UPDATE career_manager SET since = @d WHERE id = @id", new { id, d = Iso(d) }, tx);
        }
    }

    /// <summary>
    /// The style a former player manages in: the one whose eye is for what he was good at, with
    /// the pragmatist for a man who was good at nothing in particular. A defender's caution and a
    /// keeper's leaning to a back five come through his abilities, not his position.
    /// </summary>
    internal static ManagerStyle StyleOfPlayer(SquadPlayer p)
    {
        if (p.Abilities is not { } a) return ManagerStyles.All.First(s => s.Name == "Pragmatist");
        return ManagerStyles.All
            .Select(s => (s, score: s.Looks.Count == 0 ? 0.25 : s.Looks.Sum(l => (l.Of(a) - 60) / 39.0 * l.Weight) / s.Looks.Sum(l => l.Weight)))
            .MaxBy(x => x.score).s;
    }

    // ---- the summer ----

    /// <summary>
    /// The managers' summer: each man in work is held up against how his side did and moves towards
    /// the standing of the job he has, and the old and the long out of work stop. A man in work
    /// who stops leaves a job open — in the news while there is room for it, otherwise filled the
    /// same day.
    /// </summary>
    internal void ManagersSummer(DateOnly d, int season)
    {
        var c = Require();
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_manager") == 0) return;
        var runs = ClubRuns(season).GroupBy(r => r.Club).ToDictionary(g => g.Key, g => g.First().Behind);
        var standings = ClubStandings();
        var nations = NationReputations();
        var men = _conn.Rows<WorldManager>($"SELECT {ManagerColumns} FROM career_manager WHERE status <> 'retired'");
        var stopping = new List<(WorldManager Man, string Why)>();
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var m in men)
            {
                if (m.Status == "work" && m.ClubId is { } club)
                {
                    var job = nations.TryGetValue(club, out var n) ? n : standings.GetValueOrDefault(club, (int)m.Reputation);
                    var ahead = runs.TryGetValue(club, out var behind) ? Math.Clamp(-behind, -4, 4) : 0;
                    var r = (int)Math.Clamp(Math.Round(0.8 * m.Reputation + 0.2 * job + ahead), 0, 100);
                    if (r != m.Reputation)
                        _conn.Execute("UPDATE career_manager SET reputation = @r WHERE id = @id", new { r, id = m.Id }, tx);
                }
                if (Stops(c, m, d) is { } why) stopping.Add((m, why));
            }
            tx.Commit();
        }
        var room = MostVacancies - (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy");
        foreach (var (m, why) in stopping)
        {
            if (m.Status != "work" || m.ClubId is not { } club)
            {
                _conn.Execute("UPDATE career_manager SET status = 'retired', since = @d WHERE id = @id", new { id = m.Id, d = Iso(d) });
                continue;
            }
            ManagerLeaves(club, d, "retired", why);
            var kind = ClubKindOf(club);
            if (room > 0)
            {
                OpenVacancyAt(club, d, $"Their manager, {m.Name}, has retired", kind);
                room--;
            }
            else Appoint(HireFor(club, kind, StandingOf(club, kind), d), club, d);
        }
    }

    /// <summary>Places below where its squad should have finished that a club lets its manager's contract run out at.</summary>
    const int WorldLetGoBehind = 3;

    /// <summary>
    /// Whether a man stops this summer, and why: his age, pulled earlier by a lack of drive, and a
    /// long time out of work on top. Fixed per man, so each in effect has an age he stops at.
    /// </summary>
    static string? Stops(Row c, WorldManager m, DateOnly d)
    {
        var age = m.AgeIn(d.Year);
        if (age >= OldestManager) return "his age";
        var who = Personality.Of(c.Seed, -m.Id);
        var drive = (who.DeterminationShare + who.AmbitionShare) / 2;
        var years = m.Status == "free" && m.Since is { } s ? (d.DayNumber - OnDay(s).DayNumber) / 365.25 : 0;
        var pull = Math.Max(0, age - 58) * 0.08 + (0.5 - drive) * 0.5 + Math.Max(0, years - 1) * 0.3;
        if (pull < 0.5) return null;
        return years > 1.5 && age < 62 ? "nobody has wanted him" : "his age";
    }
}
