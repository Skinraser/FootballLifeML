using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Not knowing everything (docs/scouting.md).
//
// The transfer search used to return every player in the world with his true level on it. There
// was nothing to find out, so there was nothing to decide: the right signing was whoever had the
// biggest number you could afford, and a scout would have had nothing to do.
//
// Now what you are shown is read through how well you know him. You know your own players; you
// know the league you play in; you half know the country and you have heard of the continent.
// Above that floor, scouts go and watch — one player, or a whole competition — and come back with
// a narrower and less wrong picture than you had.
//
// Nothing in the simulation reads any of this. The world buys, sells and picks its sides on true
// levels exactly as before; only your view of it is uncertain. A wrong guess costs you a signing,
// it cannot corrupt a season.
public sealed partial class CareerGame
{
    /// <summary>How many players a sweep of a competition will bring back word on.</summary>
    const int SweepLimit = 600;

    /// <summary>
    /// How far under a level filter the search still has to fetch. You cannot filter on the truth,
    /// because the truth is the one thing you do not have: a man you reckon at 72 may really be
    /// 65, and asking for "72 and up" has to be able to find him.
    /// </summary>
    internal const int LevelGuesswork = 12;

    public sealed record ScoutView(long Id, string Name, int Quality, int Age, long Wage, string? Region,
                                   string? Doing, string? Until, int DaysLeft);

    /// <param name="Known">0–100, how well you know him.</param>
    /// <param name="Word">What the staff would say about how well you know him.</param>
    /// <param name="Potential">What your staff think he could become, read through how well you know him.</param>
    /// <param name="Value">What a club of his level and age is worth, as the market reckons it.</param>
    /// <param name="ContractEnds">When his contract runs out (ISO date); null for a free agent or a man without one written down.</param>
    /// <param name="TripDays">How long your first free scout would be away watching him; 0 when none is free.</param>
    public sealed record ReportView(long PlayerId, string Player, string Position, int Age, string? Club,
                                    string Level, int Known, string Word, string Seen,
                                    string Potential = "", long Value = 0, string? ContractEnds = null, int TripDays = 0);

    public sealed record ScoutingView(IReadOnlyList<ScoutView> Scouts, IReadOnlyList<ReportView> Reports,
                                      int Watching, int Known);

    // ---- what you know ----

    Dictionary<long, int>? _knowledge;
    (long? League, long? Nation, long? Continent)? _home;

    /// <summary>What has actually been watched, which is the only part of knowledge written down.</summary>
    Dictionary<long, int> Watched() =>
        _knowledge ??= _conn.Rows<(long Player, long Known)>("SELECT player_id, known FROM career_knowledge")
            .ToDictionary(r => r.Player, r => (int)r.Known);

    internal void ForgetKnowledge() => _knowledge = null;

    /// <summary>Where you work, which is what decides who you have seen without trying.</summary>
    (long? League, long? Nation, long? Continent) WhereYouWork()
    {
        if (_home is { } had) return had;
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return (_home = (null, null, null)).Value;
        var row = _conn.Rows<(long? Competition, long? Nation, long? Continent)>("""
            SELECT cl.competition_id, cl.nation_id, n.confederation FROM club cl
            LEFT JOIN nation n ON n.id = cl.nation_id WHERE cl.id = @club
            """, new { club }).FirstOrDefault();
        return (_home = (row.Competition, row.Nation, row.Continent)).Value;
    }

    /// <summary>
    /// How well you know one player: the floor his whereabouts give you for nothing, and whatever
    /// a scout has added on top. Your own men are not a question.
    /// </summary>
    /// <param name="level">
    /// His level, for the part of knowing him that is simply fame. Left out, nobody is famous —
    /// which is right for a caller that has not got his level to hand and would only be using it
    /// to work out the floor it is already being given.
    /// </param>
    internal int KnowledgeOf(long playerId, long? clubId, long? competitionId, long? nationId, long? continentId,
                             int level = 0)
    {
        var c = Current;
        // your club's men, and your reserve sides' (CareerGame.Family)
        if (c != null && MyClub(c) is { } mine && clubId is { } at && FamilyRoot(at) == mine) return Scouting.Yours;
        var (league, nation, continent) = WhereYouWork();
        var near =
            competitionId != null && competitionId == league ? Scouting.OwnLeague
            : nationId != null && nationId == nation ? Scouting.OwnCountry
            : continentId != null && continentId == continent ? Scouting.OwnContinent
            : Scouting.Abroad;
        // how near he plays, how good he is, and whoever has actually been to watch him
        return Math.Max(Math.Max(near, Scouting.Fame(level)), Watched().GetValueOrDefault(playerId));
    }

    /// <summary>The same, for a player whose whereabouts have to be looked up.</summary>
    internal int KnowledgeOf(long playerId)
    {
        var w = _conn.Rows<(long? Club, long? Competition, long? Nation, long? Continent, long Level)>("""
            SELECT p.club_id, cl.competition_id, p.nation_id, n.confederation, p.level FROM player p
            LEFT JOIN club cl ON cl.id = p.club_id LEFT JOIN nation n ON n.id = p.nation_id
            WHERE p.id = @playerId
            """, new { playerId }).FirstOrDefault();
        return KnowledgeOf(playerId, w.Club, w.Competition, w.Nation, w.Continent, (int)w.Level);
    }

    /// <summary>What you think his level is, which is not his level until somebody has watched him.</summary>
    internal int Reckon(int level, long playerId, int known) =>
        Scouting.Reckon(level, Require().Seed, playerId, known);

    /// <summary>
    /// Whether you have any reading of him at all: he is yours, or a scout of yours has watched
    /// him, on his own or in a sweep of his competition. Knowing the league he plays in, or his
    /// name, makes your guess less wrong once you look, but it is not a look: a man nobody has
    /// watched has no level on your screens, only a value.
    /// </summary>
    internal bool Seen(long playerId, int known) => known >= Scouting.Yours || Watched().ContainsKey(playerId);

    /// <summary>What the staff would say about how well they know him: nothing, until somebody has been.</summary>
    internal string WordOf(long playerId, int known) => Seen(playerId, known) ? Scouting.Word(known) : "not scouted";

    /// <summary>How his level reads: a number for a man you know, a range for one you do not, nothing for one nobody has watched.</summary>
    internal string ReadLevel(int level, long playerId, int known, int of = 0) =>
        Seen(playerId, known) ? Scouting.Read(level, Require().Seed, playerId, known, of) : Scouting.Unseen;

    // ---- the scouts ----

    /// <summary>
    /// The country a scout knows. It is simply where he is from — which is why the men in the
    /// market are drawn from all over the world rather than from your own country, and why
    /// hiring one is a decision about <em>where</em> you want to look as much as how well.
    /// </summary>
    string? RegionOf(long? nationId) => nationId is { } n ? db.NameOf("nation", n) : null;

    /// <summary>
    /// Gives a club the scouts its standing says it has always had, if it has staff but no
    /// scouts. A career begun before scouting existed has a full coaching team and nobody out
    /// looking, which is not a club that has been getting by — it is a club with a hole in it
    /// where this feature was added. The same reasoning as <see cref="EnsureStaffAt"/>, applied
    /// to the one job that came later.
    /// </summary>
    void EnsureScouts(long club, DateOnly day)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM staff WHERE club_id = @club", new { club }) == 0) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM staff WHERE club_id = @club AND role = @role",
                new { club, role = StaffRole.Scout }) > 0) return;
        var standing = PyramidPlaceOf(club);
        if (!TrainingRules.Keeps(StaffRole.Scout, standing)) return;

        var derived = TrainingRules.Derived(standing);
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @club", new { club });
        var pay = FirstTeamWage(club);
        using var tx = _conn.BeginTransaction();
        var names = new NamePool(_conn, tx);
        var rng = Seeded.Rng(Require().Seed, 48, club);
        var people = Enumerable.Range(0, StaffRole.Room(StaffRole.Scout)).Select(_ =>
        {
            var quality = Math.Clamp(derived.Of(StaffRole.Scout) + rng.Next(-6, 7), 5, 95);
            return Person(names.Next(nation, rng), nation, StaffRole.Scout, quality, day, rng, club, pay);
        }).ToList();
        Insert(people, tx);
        tx.Commit();
        ForgetStaff();
        // they are paid, like everybody else on the staff, and the budget goes up with the bill:
        // a club that has always had these men has always paid them, and finding them on the
        // books should not be what stops you signing a player (as EnsureStaffAt)
        var wages = _conn.ExecuteScalar<long>(
            "SELECT coalesce(sum(wage), 0) FROM staff WHERE club_id = @club AND role = @role",
            new { club, role = StaffRole.Scout });
        if (wages <= 0) return;
        AddToWageBill(club, wages);
        _conn.Execute("""
            UPDATE career_club SET wage_budget = max(wage_budget, cast(wage_bill * @floor AS INTEGER)) WHERE club_id = @club
            """, new { club, floor = ClubFinance.WageFloor });
    }

    /// <summary>Your scouts, what each is doing, and the word they have sent back.</summary>
    public ScoutingView Scouts()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return new ScoutingView([], [], 0, 0);
        EnsureScouts(club, c.Date);
        var out_ = _conn.Rows<(long Id, long Staff, string Kind, long? Player, long? Competition, string Until)>(
                "SELECT id, staff_id, kind, player_id, competition_id, until FROM career_scouting WHERE status = 'out'")
            .ToDictionary(r => r.Staff);
        var staff = _conn.Rows<(long Id, string Name, long Quality, long Wage, long Born, long? Nation)>("""
                SELECT id, name, quality, wage, born, nation_id FROM staff
                WHERE club_id = @club AND role = @role ORDER BY quality DESC
                """, new { club, role = StaffRole.Scout }).ToList();
        // the man "watch him again" sends: the first at home, in the order the screen lists them
        var firstFree = staff.Where(s => !out_.ContainsKey(s.Id)).Select(s => (long?)s.Id).FirstOrDefault();
        var freeNation = staff.FirstOrDefault(s => s.Id == firstFree).Nation;
        var scouts = staff
            .Select(s =>
            {
                out_.TryGetValue(s.Id, out var job);
                var doing = job.Kind == null ? null
                    : job.Kind == "player" ? $"Watching {PlayerName(job.Player!.Value)}"
                    : $"At the {db.NameOf("competition", job.Competition!.Value)}";
                var left = job.Until == null ? 0 : Math.Max(0, DateOnly.Parse(job.Until).DayNumber - c.Date.DayNumber);
                return new ScoutView(s.Id, s.Name, (int)s.Quality, (int)(c.Date.Year - s.Born), s.Wage,
                    RegionOf(s.Nation), doing, job.Until, left);
            })
            .ToList();

        var reports = _conn.Rows<(long Player, string Name, long Position, string BirthDate, long Level, string? Club,
                                  long? ClubId, long Known, string Seen, long? Nation, string? Ends)>("""
                SELECT k.player_id, p.name, p.registered_position, p.birth_date, p.level, cl.name, cl.id, k.known, k.seen,
                       p.nation_id, (SELECT max(ct.ends) FROM contract ct WHERE ct.player_id = p.id)
                FROM career_knowledge k JOIN player p ON p.id = k.player_id
                LEFT JOIN club cl ON cl.id = p.club_id
                ORDER BY k.seen DESC, p.level DESC LIMIT 120
                """)
            .Select(r =>
            {
                var known = KnowledgeOf(r.Player);
                var age = PlayerItem.AgeAt(r.BirthDate, c.Date);
                // his ceiling is read the same way his level is: a number once you know him, a
                // range until then, so a report never says more than your scouts have earned
                var potential = PotentialOf(r.Player, (int)r.Level, age, r.ClubId);
                return new ReportView(r.Player, r.Name, Positions.Names[(int)r.Position],
                    age, r.Club,
                    ReadLevel((int)r.Level, r.Player, known), known, Scouting.Word(known), r.Seen,
                    ReadLevel(potential, r.Player, known), Economy.Value((int)r.Level, age, potential),
                    r.ClubId == null ? null : r.Ends,
                    firstFree == null ? 0 : Scouting.Days(onePlayer: true, HomeFor(freeNation, r.Nation)));
            })
            .ToList();
        return new ScoutingView(scouts, reports, out_.Count, Watched().Count);
    }

    // ---- sending one out ----

    /// <summary>Sends a scout to watch one player. He is away for days, and comes back with a better picture.</summary>
    public string ScoutPlayer(long staffId, long playerId)
    {
        var c = Require();
        var scout = Free(staffId, c);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM player WHERE id = @playerId", new { playerId }) == 0)
            throw new InvalidOperationException("no such player");
        if (MyClub(c) is { } mine
            && _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId }) == mine)
            throw new InvalidOperationException($"{PlayerName(playerId)} is your own player; you do not need telling about him");
        var home = HomeFor(scout.Nation, _conn.ExecuteScalar<long?>(
            "SELECT nation_id FROM player WHERE id = @playerId", new { playerId }));
        var days = Scouting.Days(onePlayer: true, home);
        SendOut(staffId, "player", playerId, null, days, c.Date);
        return $"{scout.Name} has gone to watch {PlayerName(playerId)}. He is back in {days} days.";
    }

    /// <summary>
    /// Sends a scout to a whole competition. It takes him far longer and tells you less about any
    /// one man, but it is how you find the players you did not know to look for.
    /// </summary>
    public string ScoutCompetition(long staffId, long competitionId)
    {
        var c = Require();
        var scout = Free(staffId, c);
        var where = _conn.Rows<(string Name, long? Nation)>(
            "SELECT name, nation_id FROM competition WHERE id = @competitionId", new { competitionId }).FirstOrDefault();
        if (where.Name == null) throw new InvalidOperationException("no such competition");
        var days = Scouting.Days(onePlayer: false, HomeFor(scout.Nation, where.Nation));
        SendOut(staffId, "competition", null, competitionId, days, c.Date);
        return $"{scout.Name} has gone to watch the {where.Name}. He is back in {days} days.";
    }

    /// <summary>Calls a scout back early. Nothing he has half-seen counts.</summary>
    public string RecallScout(long staffId)
    {
        var c = Require();
        var scout = Scout(staffId, c);
        if (_conn.Execute("UPDATE career_scouting SET status = 'recalled' WHERE staff_id = @staffId AND status = 'out'",
                new { staffId }) == 0)
            throw new InvalidOperationException($"{scout.Name} is not out anywhere");
        return $"{scout.Name} is on his way back. Whatever he had half seen is of no use to anybody.";
    }

    (long Id, string Name, long Quality, long? Nation) Scout(long staffId, Row c)
    {
        var club = AtWork(c);
        var s = _conn.Rows<(long Id, string Name, long Quality, long? Nation)>("""
            SELECT id, name, quality, nation_id FROM staff WHERE id = @staffId AND club_id = @club AND role = @role
            """, new { staffId, club, role = StaffRole.Scout }).FirstOrDefault();
        if (s.Name == null) throw new InvalidOperationException("he is not one of your scouts");
        return s;
    }

    /// <summary>
    /// A scout about to be sent somewhere. Being free is a condition of GOING, not of being one
    /// of your scouts — which is why calling one back has to ask the first question and not this
    /// one: a man who is not out cannot be recalled, and a man who is out could never be.
    /// </summary>
    (long Id, string Name, long Quality, long? Nation) Free(long staffId, Row c)
    {
        var s = Scout(staffId, c);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_scouting WHERE staff_id = @staffId AND status = 'out'",
                new { staffId }) > 0)
            throw new InvalidOperationException($"{s.Name} is already out watching somebody");
        return s;
    }

    /// <summary>A scout in his own country knows the grounds, the agents and the way there.</summary>
    static bool HomeFor(long? scoutNation, long? theirNation) =>
        scoutNation != null && scoutNation == theirNation;

    void SendOut(long staffId, string kind, long? playerId, long? competitionId, int days, DateOnly d) =>
        _conn.Execute("""
            INSERT INTO career_scouting (staff_id, kind, player_id, competition_id, started, until, status)
            VALUES (@staffId, @kind, @playerId, @competitionId, @started, @until, 'out')
            """, new { staffId, kind, playerId, competitionId, started = Iso(d), until = Iso(d.AddDays(days)) });

    // ---- coming back ----

    /// <summary>
    /// Every scout whose trip is up reports, and what you know goes up. Run once a day from the
    /// career's own loop, so a scouting trip is days of the calendar rather than a button.
    /// </summary>
    internal void ScoutsReport(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var back = _conn.Rows<(long Id, long Staff, string Kind, long? Player, long? Competition)>(
            "SELECT id, staff_id, kind, player_id, competition_id FROM career_scouting WHERE status = 'out' AND until <= @day",
            new { day = Iso(d) });
        if (back.Count == 0) return;

        foreach (var job in back)
        {
            var scout = _conn.Rows<(string Name, long Quality, long? Nation)>(
                "SELECT name, quality, nation_id FROM staff WHERE id = @staff", new { staff = job.Staff }).FirstOrDefault();
            if (scout.Name == null) { Close(job.Id, 0); continue; }

            var found = job.Kind == "player"
                ? OnePlayer(job.Player!.Value, (int)scout.Quality, scout.Nation, d)
                : OneCompetition(job.Competition!.Value, (int)scout.Quality, scout.Nation, d);
            Close(job.Id, found.Count);
            Tell(scout.Name, job, found, d);
        }
        ForgetKnowledge();
    }

    void Close(long id, int found) =>
        _conn.Execute("UPDATE career_scouting SET status = 'done', found = @found WHERE id = @id", new { id, found });

    /// <summary>One man, watched properly.</summary>
    List<(long Player, int Was, int Now)> OnePlayer(long playerId, int quality, long? scoutNation, DateOnly d)
    {
        var their = _conn.ExecuteScalar<long?>("SELECT nation_id FROM player WHERE id = @playerId", new { playerId });
        var was = KnowledgeOf(playerId);
        var now = Scouting.Learned(was, quality, HomeFor(scoutNation, their), onePlayer: true);
        Write(playerId, now, d);
        return now > was ? [(playerId, was, now)] : [];
    }

    /// <summary>A whole competition, which is how you find the men you did not know to ask about.</summary>
    List<(long Player, int Was, int Now)> OneCompetition(long competitionId, int quality, long? scoutNation, DateOnly d)
    {
        var where = _conn.ExecuteScalar<long?>("SELECT nation_id FROM competition WHERE id = @competitionId",
            new { competitionId });
        var home = HomeFor(scoutNation, where);
        var players = _conn.Rows<(long Id, long? Nation)>("""
            SELECT p.id, p.nation_id FROM player p JOIN club c ON c.id = p.club_id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE c.competition_id = @competitionId AND coalesce(g.retired, 0) = 0 AND p.youth = 0
            ORDER BY p.level DESC LIMIT @limit
            """, new { competitionId, limit = SweepLimit });
        var moved = new List<(long, int, int)>();
        var rows = new List<object>();
        foreach (var p in players)
        {
            var was = KnowledgeOf(p.Id);
            var now = Scouting.Learned(was, quality, home, onePlayer: false);
            if (now <= was) continue;
            rows.Add(new { playerId = p.Id, known = now, seen = Iso(d) });
            moved.Add((p.Id, was, now));
        }
        if (rows.Count > 0)
            _conn.Execute("""
                INSERT INTO career_knowledge (player_id, known, seen) VALUES (@playerId, @known, @seen)
                ON CONFLICT(player_id) DO UPDATE SET known = max(known, excluded.known), seen = excluded.seen
                """, rows);
        return moved;
    }

    void Write(long playerId, int known, DateOnly d) =>
        _conn.Execute("""
            INSERT INTO career_knowledge (player_id, known, seen) VALUES (@playerId, @known, @seen)
            ON CONFLICT(player_id) DO UPDATE SET known = max(known, excluded.known), seen = excluded.seen
            """, new { playerId, known, seen = Iso(d) });

    /// <summary>What the scout says when he gets back, which is the only thing you ever see of his trip.</summary>
    void Tell(string scout, (long Id, long Staff, string Kind, long? Player, long? Competition) job,
              List<(long Player, int Was, int Now)> found, DateOnly d)
    {
        if (job.Kind == "player")
        {
            var name = PlayerName(job.Player!.Value);
            var known = KnowledgeOf(job.Player.Value);
            var level = _conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id = job.Player });
            Send(d, "scouting", $"{scout} reports on {name}",
                $"{scout} has watched {name}. He puts him at {ReadLevel((int)level, job.Player.Value, known)}, "
                + $"and would now call him {Scouting.Word(known)}.", "player", job.Player.Value,
                data: new { card = "scout", scout, competition = (string?)null, found = 0,
                            players = new[] { new { player = CardPlayerOf(job.Player.Value, d) is { } sp ? sp with { Level = 0 } : null,
                                                    reads = ReadLevel((int)level, job.Player.Value, known), known = Scouting.Word(known) } } });
            return;
        }
        var competition = db.NameOf("competition", job.Competition!.Value);
        // the ones worth your time are the ones he rates highest, not the ones he learned most about
        var picks = found
            .Select(f => (f.Player, Level: _conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id = f.Player })))
            .OrderByDescending(x => Reckon((int)x.Level, x.Player, KnowledgeOf(x.Player)))
            .Take(5)
            .ToList();
        var best = picks.Select(x => $"{PlayerName(x.Player)} ({ReadLevel((int)x.Level, x.Player, KnowledgeOf(x.Player))})").ToList();
        Send(d, "scouting", $"{scout} reports on the {competition}",
            found.Count == 0
                ? $"{scout} has been round the {competition} and found nobody you did not already know about."
                : $"{scout} has been round the {competition} and sent word on {found.Count} players. "
                  + $"The ones he liked: {string.Join(", ", best)}.",
            data: new
            {
                card = "scout", scout, competition, found = found.Count,
                players = picks.Select(x => new
                {
                    player = CardPlayerOf(x.Player, d) is { } sp ? sp with { Level = 0 } : null,
                    reads = ReadLevel((int)x.Level, x.Player, KnowledgeOf(x.Player)), known = Scouting.Word(KnowledgeOf(x.Player)),
                }).ToList(),
            });
    }
}
