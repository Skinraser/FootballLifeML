using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Match day (docs/match-engine.md, "Captain, set pieces and a shape the side knows"): the captain
// and the set-piece takers you name, and how well a side knows the shape it plays.
//
// A man you name takes his job while he is on the pitch; off it, or when you named nobody, the
// best on the pitch for the job does — the same rule for every club of the world, so naming is
// only ever a choice of yours against the obvious one. A captain with the game's Captaincy skill
// steadies his side a little (MatchEngine.SteadyTiring, SteadyTemper); a shape the side has not
// learned costs its defenders and midfielders (MatchEngine.Unlearned).
public sealed partial class CareerGame
{
    /// <summary>The jobs, in the order the Tactics screen lists them.</summary>
    internal static readonly string[] TakerJobs = ["captain", "penalties", "free_kicks", "corners"];

    static string JobTitle(string job) => job switch
    {
        "captain" => "Captain", "penalties" => "Penalties", "free_kicks" => "Free kicks", "corners" => "Corners",
        _ => throw new ArgumentException($"no job called {job}"),
    };

    // ---- who you named ----

    sealed record NamedRow(long? Captain, long? Penalties, long? FreeKicks, long? Corners);

    /// <summary>What you named for your club (false) or for the country you manage (true).</summary>
    internal SetPieces NamedFor(bool nation)
    {
        var r = _conn.Rows<NamedRow>("""
            SELECT captain AS Captain, penalties AS Penalties, free_kicks AS FreeKicks, corners AS Corners
            FROM career_set_pieces WHERE nation = @n
            """, new { n = nation ? 1 : 0 }).FirstOrDefault();
        return r == null ? SetPieces.Auto : new SetPieces(r.Captain, r.Penalties, r.FreeKicks, r.Corners);
    }

    static long? JobOf(SetPieces n, string job) => job switch
    {
        "captain" => n.Captain, "penalties" => n.Penalties, "free_kicks" => n.FreeKicks, "corners" => n.Corners, _ => null,
    };

    /// <summary>
    /// How good a man is at a job, on the scale the match uses: his kicking for the set pieces,
    /// kicking and finishing and the Penalty Specialist skill for a penalty, and for the armband the
    /// Captaincy skill first and then the standing of the man.
    /// </summary>
    static double Worth(SquadPlayer p, string job)
    {
        var a = new Playing(p.Abilities ?? PlayerAbilities.Typical(p.Position, p.Level), 0);
        return job switch
        {
            "captain" => (p.Captaincy ? 100 : 0) + p.Level + p.Age * 0.3,
            "penalties" => a.SetPiece * 0.5 + a.Shooting * 0.5 + (p.PenaltySpecialist ? MatchEngine.SpecialistBonus : 0),
            _ => a.SetPiece,
        };
    }

    /// <summary>The man on the pitch the job falls to when nobody is named: as MatchEngine picks him.</summary>
    static SquadPlayer? AutoFor(Lineup xi, string job) =>
        xi.Filled.Where(x => job == "captain" || x.Slot.Position != Positions.GK)
            .Select(x => x.Player).OrderByDescending(p => Worth(p, job)).FirstOrDefault();

    /// <summary>Who has each job in the XI as it stands: the man named if he plays, else the best for it.</summary>
    SetPiecesView SetPiecesOf(Lineup xi, SetPieces named)
    {
        var inXi = xi.Filled.Select(x => x.Player).ToDictionary(p => p.Id);
        var lines = TakerJobs.Select(job =>
        {
            var id = JobOf(named, job);
            var chosen = id is { } n && inXi.ContainsKey(n) && (job == "captain" || xi.Filled.First(x => x.Player.Id == n).Slot.Position != Positions.GK);
            var who = chosen ? inXi[id!.Value] : AutoFor(xi, job);
            var note = id != null && !chosen ? "the man you named is not in the eleven" : null;
            return new SetPieceLine(job, JobTitle(job), who?.Id, who?.Name, chosen, Why(who, job), note);
        }).ToList();
        return new SetPiecesView(lines);
    }

    static string Why(SquadPlayer? p, string job)
    {
        if (p == null) return "";
        var a = new Playing(p.Abilities ?? PlayerAbilities.Typical(p.Position, p.Level), 0);
        return job switch
        {
            "captain" => p.Captaincy ? "Captaincy" : "no Captaincy skill",
            "penalties" => p.PenaltySpecialist ? "Penalty specialist" : $"Finishing {(int)Math.Round(a.Shooting)}",
            _ => $"Place kicking {(p.Abilities?.PlaceKicking ?? p.Level)}",
        };
    }

    /// <summary>
    /// The popup for one job: the eleven, best for it first, with the numbers it is judged by.
    /// </summary>
    public TakerChoiceView TakerChoice(string job, bool nation = false)
    {
        JobTitle(job);
        var (xi, squad, club) = XiFor(nation);
        var named = JobOf(NamedFor(nation), job);
        var auto = AutoFor(xi, job);
        var morale = club is { } k ? MoraleAt(k) : [];
        var seasons = club is { } cl ? SeasonsAt(cl) : [];
        var columns = job switch
        {
            "captain" => new[] { "Captaincy", "Seasons", "Age", "Morale" },
            "penalties" => ["Finishing", "Place kicking", "Composure", "Penalty"],
            "corners" => ["Place kicking", "Curl", "Lofted pass", "Corner"],
            _ => ["Place kicking", "Curl", "Power", "Free kick"],
        };
        var eleven = xi.Filled.Where(x => job == "captain" || x.Slot.Position != Positions.GK)
            .Select(x => x.Player).OrderByDescending(p => Worth(p, job))
            .Select(p =>
            {
                var a = p.Abilities ?? PlayerAbilities.Typical(p.Position, p.Level);
                var worth = (int)Math.Round(job == "captain" ? Worth(p, job) : Worth(p, job));
                int[] values = job switch
                {
                    "captain" => [p.Captaincy ? 1 : 0, seasons.GetValueOrDefault(p.Id), p.Age, (int)Math.Round(morale.GetValueOrDefault(p.Id, Morale.Settled))],
                    "penalties" => [a.Finishing, a.PlaceKicking, a.BallControl, worth],
                    "corners" => [a.PlaceKicking, a.Curl, a.LoftedPass, worth],
                    _ => [a.PlaceKicking, a.Curl, a.KickingPower, worth],
                };
                var skill = job switch { "captain" => p.Captaincy, "penalties" => p.PenaltySpecialist, _ => false };
                return new TakerCandidate(p.Id, p.Name, Positions.Names[p.Position], values, skill, p.Id == named, p.Id == auto?.Id);
            }).ToList();
        // the armband goes to the next of these when the captain comes off
        var next = job == "captain" ? eleven.FirstOrDefault(e => e.Id != (named ?? auto?.Id))?.Name : null;
        return new TakerChoiceView(job, JobTitle(job), columns, eleven, named, auto?.Id, next);
    }

    /// <summary>
    /// Names a man for a job, or nobody (null) to leave it to the best on the pitch. Taking the
    /// armband from a man costs him morale, more the longer he has been at the club; the man who
    /// is given it is glad of it.
    /// </summary>
    public TacticsView SetTaker(string job, long? playerId, bool nation = false)
    {
        JobTitle(job);
        var (xi, squad, club) = XiFor(nation);
        if (playerId is { } id && squad.All(p => p.Id != id)) throw new ArgumentException("only your own players can be named");
        var before = NamedFor(nation);
        if (job == "captain" && club is { } k && !nation)
        {
            var wore = (before.Captain is { } c && squad.Any(p => p.Id == c) ? c : AutoFor(xi, "captain")?.Id);
            var now = playerId ?? AutoFor(xi, "captain")?.Id;
            if (wore != null && now != null && wore != now)
            {
                var moods = MoraleAt(k);
                var years = SeasonsAt(k).GetValueOrDefault(wore.Value);
                var hit = ArmbandLost + ArmbandPerSeason * Math.Min(6, years);
                WriteMorale(new Dictionary<long, double>
                {
                    [wore.Value] = moods.GetValueOrDefault(wore.Value, Morale.Settled) - hit,
                    [now.Value] = moods.GetValueOrDefault(now.Value, Morale.Settled) + ArmbandGiven,
                });
            }
        }
        var after = job switch
        {
            "captain" => before with { Captain = playerId },
            "penalties" => before with { Penalties = playerId },
            "free_kicks" => before with { FreeKicks = playerId },
            _ => before with { Corners = playerId },
        };
        _conn.Execute("""
            INSERT INTO career_set_pieces (nation, captain, penalties, free_kicks, corners) VALUES (@n, @c, @p, @f, @k)
            ON CONFLICT(nation) DO UPDATE SET captain = excluded.captain, penalties = excluded.penalties,
                free_kicks = excluded.free_kicks, corners = excluded.corners
            """, new { n = nation ? 1 : 0, c = after.Captain, p = after.Penalties, f = after.FreeKicks, k = after.Corners });
        return nation ? NationTactics()! : Tactics()!;
    }

    /// <summary>Morale a man loses with the armband, and per season he has been at the club (up to six); what the new man gains.</summary>
    internal const double ArmbandLost = 3, ArmbandPerSeason = 1.5, ArmbandGiven = 3;

    (Lineup Xi, IReadOnlyList<SquadPlayer> Squad, long? Club) XiFor(bool nation)
    {
        var c = Require();
        if (nation)
        {
            var team = YourCountry();
            var squad = NationalSquadOn(team, c.Date);
            return (NationLineup(squad), squad, null);
        }
        var club = AtWork(c);
        var mine = Squad(club, c.Date);
        return (LineupOf(club, mine), mine, club);
    }

    /// <summary>Seasons each of a club's players has played for it.</summary>
    Dictionary<long, int> SeasonsAt(long club) =>
        _conn.Rows<(long Player, long Seasons)>("""
            SELECT player_id, count(DISTINCT season) FROM player_season WHERE club_id = @club AND apps > 0 GROUP BY player_id
            """, new { club }).ToDictionary(x => x.Player, x => (int)x.Seasons);

    // ---- a shape the side knows ----

    /// <summary>
    /// How much of a new shape a side already knows: the share of its places it has in common with
    /// the one it knows (a 4-2-3-1 and a 4-3-3 share the keeper, the back four and a holding man).
    /// </summary>
    internal static double Similarity(string a, string b)
    {
        if (a == b) return 1;
        var left = Formations.ByName(a).Slots.Select(s => s.Position).GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
        var right = Formations.ByName(b).Slots.Select(s => s.Position).GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
        var shared = left.Sum(l => Math.Min(l.Value, right.GetValueOrDefault(l.Key)));
        return shared / 11.0;
    }

    /// <summary>Where a club whose manager or shape is new starts, and the days it takes to learn the shape in full.</summary>
    internal const double FreshShape = 0.6;
    internal const int DaysToLearn = 56;
    /// <summary>A match played in a shape closes this share of what is left to learn; a week's training this share.</summary>
    internal const double MatchDrill = 0.15, WeekDrill = 0.06;
    /// <summary>What a shape not played in a match loses, and where it stops.</summary>
    internal const double DrillFade = 0.01, DrillFloor = 0.3;

    (string Day, Dictionary<long, DateOnly> Since)? _drillSince;

    /// <summary>
    /// How well a club run by the computer knows its shape: fully, unless its manager or its shape
    /// is newer than the career, when it starts at <see cref="FreshShape"/> and learns it over
    /// <see cref="DaysToLearn"/> days.
    /// </summary>
    internal double AiDrill(long club, DateOnly day)
    {
        var key = Iso(day);
        if (_drillSince?.Day != key)
        {
            var began = DateOnly.Parse(_conn.ExecuteScalar<string?>("SELECT started_at FROM career WHERE id = 1") ?? key);
            var since = new Dictionary<long, DateOnly>();
            foreach (var (c, s) in _conn.Rows<(long Club, string Since)>("""
                         SELECT club_id, since FROM career_shape WHERE since IS NOT NULL
                         UNION ALL SELECT club_id, since FROM career_manager WHERE club_id IS NOT NULL AND since IS NOT NULL
                         """))
                if (DateOnly.TryParse(s, out var d) && d > began && (!since.TryGetValue(c, out var had) || d > had)) since[c] = d;
            _drillSince = (key, since);
        }
        if (!_drillSince.Value.Since.TryGetValue(club, out var from)) return 1;
        // the club's training ground makes a shape learned sooner or later (CareerGame.Facilities)
        var days = Math.Max(0, day.DayNumber - from.DayNumber) * LearningPace(club);
        return Math.Min(1, FreshShape + (1 - FreshShape) * days / DaysToLearn);
    }

    Dictionary<string, double> DrillRows(long club) =>
        _conn.Rows<(string Formation, double Value)>("SELECT formation, value FROM career_drill WHERE club_id = @club", new { club })
            .ToDictionary(r => r.Formation, r => r.Value);

    /// <summary>
    /// How well your club knows a shape. One it has worked on is as it was left; any other starts
    /// from what it shares with the best the side knows — the day you arrive, the shape the club
    /// played before you.
    /// </summary>
    internal double DrillOf(long club, string formation, DateOnly day)
    {
        var rows = DrillRows(club);
        if (rows.TryGetValue(formation, out var v)) return v;
        // a club you have just taken over knows the shape it played before you came
        if (rows.Count == 0) rows[ShapeOf(club)] = 1;
        return rows.Max(r => r.Value * Similarity(r.Key, formation));
    }

    /// <summary>Every shape, and how well your club knows it, in percent: for the plan popup.</summary>
    internal IReadOnlyDictionary<string, int> Drills(long club, DateOnly day) =>
        Formations.All.ToDictionary(f => f.Name, f => (int)Math.Round(DrillOf(club, f.Name, day) * 100));

    /// <summary>After a match of your club's: the shape it played is learned a little more, the others fade a little.</summary>
    void DrilledInMatch(long club, string formation, DateOnly day)
    {
        var rows = DrillRows(club);
        var played = DrillOf(club, formation, day);
        var next = rows.Where(r => r.Key != formation).ToDictionary(r => r.Key, r => Math.Max(DrillFloor, r.Value - DrillFade));
        next[formation] = played + (1 - played) * Math.Min(1, MatchDrill * LearningPace(club));
        SaveDrills(club, next);
    }

    /// <summary>A week on the training ground: the shape your club plays is learned a little more.</summary>
    void DrilledInTraining(long club, string formation, DateOnly day)
    {
        var now = DrillOf(club, formation, day);
        SaveDrills(club, new Dictionary<string, double> { [formation] = now + (1 - now) * Math.Min(1, WeekDrill * LearningPace(club)) });
    }

    void SaveDrills(long club, IReadOnlyDictionary<string, double> values)
    {
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO career_drill (club_id, formation, value) VALUES (@club, @formation, @value)
            ON CONFLICT(club_id, formation) DO UPDATE SET value = excluded.value
            """, values.Select(v => new { club, formation = v.Key, value = Math.Clamp(v.Value, 0, 1) }), tx);
        tx.Commit();
    }

    /// <summary>A side with what its manager named and how well it knows its shape.</summary>
    internal Side Prepared(Side side, long clubId)
    {
        var c = Require();
        if (clubId == c.NationClubId) return side with { Named = NamedFor(true) };
        if (clubId == MyClub(c)) return side with { Named = NamedFor(false), Drill = DrillOf(clubId, side.Lineup.Formation.Name, c.Date) };
        return side with { Drill = AiDrill(clubId, c.Date) };
    }
}
