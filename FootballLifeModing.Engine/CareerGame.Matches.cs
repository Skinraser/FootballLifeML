using System.Globalization;
using FootballLifeModing.Domain.Structures;
using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// Squads as the engine sees them, matches with every player's part in them, the table and the stats.
public sealed partial class CareerGame
{
    static readonly string PositionColumns = string.Join(", ", Schemas.Positions.Select(p => "p." + Schemas.PositionColumn(p)));
    static readonly string AbilityColumns = string.Join(", ", Schemas.Abilities.Select(a => "p." + Schemas.ColumnOf(a)));
    /// <summary>The substitutes named for a match: twelve, as FL26 expects.</summary>
    internal const int BenchSize = 12;

    static readonly string[][] InjuryNames =
    [
        ["Bruised thigh", "Ankle knock", "Back spasm", "Calf tightness"],
        ["Hamstring strain", "Groin strain", "Ankle sprain", "Calf strain"],
        ["Knee ligament damage", "Broken foot", "Torn hamstring", "Ankle ligament tear"],
    ];

    /// <summary>Every club of a league with its players, ages counted at <paramref name="at"/>.</summary>
    internal Dictionary<long, List<SquadPlayer>> Squads(long competitionId, DateOnly at)
    {
        var squads = _conn.Rows<long>("SELECT id FROM club WHERE competition_id = @competitionId", new { competitionId })
            .ToDictionary(id => id, _ => new List<SquadPlayer>());
        foreach (var p in Players("c.competition_id = @competitionId", new { competitionId }, at))
            squads[p.ClubId].Add(p);
        return squads.Where(s => s.Value.Count > 0).ToDictionary();
    }

    /// <summary>
    /// A club's senior squad: the men who play for it. Its academy is a squad of its own and is
    /// asked for by name (<see cref="Academy"/>), because almost nothing in the career wants the
    /// two together — a boy in the youth team is not picked, not sold, not paid a first-team wage
    /// and not counted when the club asks itself whether it is short of players.
    /// </summary>
    internal List<SquadPlayer> Squad(long clubId, DateOnly at) => Players("p.club_id = @clubId", new { clubId }, at);

    /// <summary>Every club of a league with its academy, for the things that happen to boys too.</summary>
    internal Dictionary<long, List<SquadPlayer>> Academies(long competitionId, DateOnly at)
    {
        var squads = new Dictionary<long, List<SquadPlayer>>();
        foreach (var p in Players("c.competition_id = @competitionId", new { competitionId }, at, youth: true))
            (squads.TryGetValue(p.ClubId, out var list) ? list : squads[p.ClubId] = []).Add(p);
        return squads;
    }

    /// <summary>The boys at a club who have not been brought through yet (docs/youth-and-potential.md).</summary>
    internal List<SquadPlayer> Academy(long clubId, DateOnly at) =>
        Players("p.club_id = @clubId", new { clubId }, at, youth: true);

    /// <param name="youth">
    /// Which of the club's two squads to read. Every caller but the academy wants the senior one,
    /// so that is the default: the academy has to be asked for, and a query that forgets it reads
    /// the first team rather than quietly reading both.
    /// </param>
    /// <param name="free">
    /// Free agents too, at club 0. Only a country's pool asks for them: a nation whose players
    /// play local football the database lacks (Bonaire, Martinique…) has most of them without a
    /// club. Club squads, the market and wages never read them this way.
    /// </param>
    List<SquadPlayer> Players(string where, object args, DateOnly at, bool youth = false, bool free = false)
    {
        var today = Iso(at);
        using var r = _conn.ExecuteReader($"""
            SELECT p.id, p.name, coalesce(p.club_id, 0), p.registered_position, p.level, p.birth_date, p.finishing,
                   p.injury_resistance, p.aggression, p.stamina, coalesce(s.fitness, 100), coalesce(s.form, 6.5),
                   s.injured_until, coalesce(s.banned, 0), coalesce(s.morale, {Sim.Morale.Settled}), {PositionColumns}, {AbilityColumns},
                   s.injury, p.skill_captaincy, p.skill_penalty_specialist
            FROM player p {(free ? "LEFT " : "")}JOIN club c ON c.id = p.club_id LEFT JOIN player_state s ON s.player_id = p.id
            WHERE p.youth = {(youth ? 1 : 0)} AND ({where})
            """, args);
        var list = new List<SquadPlayer>();
        while (r.Read())
        {
            var ratings = new int[Schemas.Positions.Length];
            for (var i = 0; i < ratings.Length; i++) ratings[i] = r.GetInt32(15 + i);
            var injured = !r.IsDBNull(12) && string.CompareOrdinal(r.GetString(12), today) > 0;
            var banned = r.GetInt64(13);
            var abilities = new int[Schemas.Abilities.Length];
            var first = 15 + ratings.Length;
            for (var i = 0; i < abilities.Length; i++) abilities[i] = r.IsDBNull(first + i) ? 0 : r.GetInt32(first + i);
            list.Add(new SquadPlayer(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt32(3), r.GetInt32(4),
                PlayerItem.AgeAt(r.GetString(5), at), r.GetInt32(6), ratings, r.GetInt32(7), r.GetInt32(8), r.GetInt32(9),
                r.GetDouble(10), r.GetDouble(11), !injured && banned == 0,
                // a player with no abilities recorded plays as a typical one of his position and level
                abilities.All(a => a >= 40) ? PlayerAbilities.From(abilities) : null, r.GetDouble(14),
                // and why he cannot play, when he cannot, in the same words the squad screen uses
                injured ? $"{(r.IsDBNull(first + abilities.Length) ? "Injured" : r.GetString(first + abilities.Length))}, out until {r.GetString(12)}"
                : banned > 0 ? $"Banned for {(banned == 1 ? "1 match" : $"{banned} matches")}"
                : null,
                Captaincy: !r.IsDBNull(first + abilities.Length + 1) && r.GetInt64(first + abilities.Length + 1) != 0,
                PenaltySpecialist: !r.IsDBNull(first + abilities.Length + 2) && r.GetInt64(first + abilities.Length + 2) != 0));
        }
        return list;
    }

    /// <summary>
    /// An AI club's XI: its best fit players in the shape its manager plays (CareerGame.Managers).
    /// It used to be the club's id modulo three, which gave every league the same three formations
    /// in the same order and no reason behind any of them.
    /// </summary>
    Lineup BestXi(long clubId, IReadOnlyList<SquadPlayer> squad) =>
        Selection.BestEleven(Formations.ByName(ShapeOf(clubId)), squad.Where(p => p.Available).ToList());

    /// <summary>
    /// The club's XI for a match: yours as you picked it (with anybody injured or banned replaced
    /// by the best player left), any other club's best fit XI, which rotates as players tire.
    /// </summary>
    Lineup LineupOf(long clubId, IReadOnlyList<SquadPlayer> squad)
    {
        var c = Require();
        // the country you manage plays the side you picked for it, as your club does
        if (clubId == c.NationClubId) return NationLineup(squad);
        if (clubId != MyClub(c)) return BestXi(clubId, squad);
        var available = squad.Where(p => p.Available).ToList();
        var saved = SavedLineup();
        return saved.Count == 0 ? Selection.BestEleven(Formations.ByName(c.Formation), available) : Selection.Restore(Formations.ByName(c.Formation), saved, available);
    }

    /// <summary>
    /// The XI and the bench: yours as you named it (CareerGame.Bench), anybody else's the best of
    /// the rest, a keeper first.
    /// </summary>
    Side SideOf(long clubId, IReadOnlyList<SquadPlayer> squad)
    {
        var c = Require();
        var xi = LineupOf(clubId, squad);
        var named = clubId == MyClub(c) ? SavedBench(false) : clubId == c.NationClubId ? SavedBench(true) : [];
        var bench = FillBench(xi, squad, named);
        return Prepared(new Side(xi, bench, clubId == MyClub(c) ? MyPlan() : clubId == c.NationClubId ? NationPlan() : StyleOf(clubId).Plan), clubId);
    }

    List<long?> SavedLineup()
    {
        if (TodaysPick(false) is { } pick) return pick.Xi;
        var rows = _conn.Rows<(long Slot, long Player)>($"SELECT slot, player_id FROM career_lineup WHERE slot < {BenchFrom} ORDER BY slot");
        var list = new List<long?>(new long?[11]);
        foreach (var (slot, player) in rows) if (slot is >= 0 and < 11) list[(int)slot] = player;
        return rows.Count == 0 ? [] : list;
    }

    /// <summary>
    /// What a squad is worth as a side, whoever manages it: its best XI in whichever shape suits
    /// it best. The board judges the squad rather than the man in the other dugout, and the men
    /// in the other dugouts are only decided once a career has its seed, so ranking on their
    /// shapes made the club chooser promise one target and the board set another.
    /// </summary>
    static double SquadStrength(IReadOnlyList<SquadPlayer> squad)
    {
        var available = squad.Where(p => p.Available).ToList();
        return Formations.All.Max(f => Selection.BestEleven(f, available).Strength);
    }

    /// <summary>1 = the strongest squad in the league (<see cref="SquadStrength"/>).</summary>
    Dictionary<long, int> StrengthRanks(Dictionary<long, List<SquadPlayer>> squads) =>
        squads.Select(s => (Club: s.Key, Strength: SquadStrength(s.Value)))
            .OrderByDescending(x => x.Strength).Select((x, i) => (x.Club, Rank: i + 1)).ToDictionary(x => x.Club, x => x.Rank);

    Random RngFor(long fixtureId) => Seeded.Rng(Require().Seed, 1, fixtureId);

    /// <summary>Plays every unplayed match of a day, but yours.</summary>
    int PlayDay(DateOnly day, long yourClub)
    {
        var c = Require();
        var fixtures = _conn.Rows<(long Id, long Home, long Away)>("""
            SELECT id, home_club_id, away_club_id FROM fixture
            WHERE date = @day AND competition_id = @competition AND home_goals IS NULL
              AND home_club_id <> @yourClub AND away_club_id <> @yourClub
            """, new { day = Iso(day), yourClub, competition = c.CompetitionId });
        if (fixtures.Count == 0) return 0;
        var squads = Squads(c.CompetitionId, day);
        // a stage can be played with clubs borrowed from another league — Moldova's Liga 1 holds
        // the Super Liga's bottom two in its promotion group — and those belong to a competition
        // of their own, so your league's squads don't hold them. Without this they take the field
        // with nobody and lose by twenty.
        foreach (var club in fixtures.SelectMany(f => new[] { f.Home, f.Away }).Distinct().Where(club => !squads.ContainsKey(club)))
            squads[club] = Squad(club, day);
        // the clubs that play today, with their reserve sides' rule applied (CareerGame.Family)
        WithFamilies(squads, day, fixtures.SelectMany(f => new[] { f.Home, f.Away }));
        // every match is played first, then the whole matchday is written in one transaction
        var results = fixtures.Select(f => (f.Id, f.Home, f.Away, Result: MatchSim.Play(
            SideOf(f.Home, squads.GetValueOrDefault(f.Home) ?? []), SideOf(f.Away, squads.GetValueOrDefault(f.Away) ?? []), RngFor(f.Id)))).ToList();
        Save(results.Select(r => new Played(r.Id, r.Home, r.Away, r.Result, "sim")).ToList(), squads, day, c.Seed);
        return fixtures.Count;
    }

    /// <summary>A played match on its way into the career: which fixture, its two clubs, what happened, and who played it.</summary>
    internal sealed record Played(long FixtureId, long Home, long Away, SimResult Result, string PlayedBy);

    /// <summary>
    /// A played match: the score, every player's line, the events, and what it does to the
    /// players: fitness, form, cards and bans, injuries; and the gate money.
    /// </summary>
    /// <param name="outer">The caller's transaction (a whole matchday); the match commits on its own when null.</param>
    void Save(long fixtureId, long home, long away, SimResult result, string playedBy, Dictionary<long, List<SquadPlayer>> squads, DateOnly day,
              long seed, SqliteTransaction? outer = null) =>
        Save([new Played(fixtureId, home, away, result, playedBy)], squads, day, seed, outer);

    /// <summary>
    /// A day's matches kept at once. Each statement runs once over the rows of every match (Dapper
    /// runs it on one prepared command), so a world matchday of a thousand matches is a dozen
    /// statements, not a dozen per match. A club plays once a day, so its bans are served before
    /// any of the day's new ones start, as they would be match by match.
    /// </summary>
    void Save(IReadOnlyList<Played> matches, Dictionary<long, List<SquadPlayer>> squads, DateOnly day, long seed, SqliteTransaction? outer = null)
    {
        if (matches.Count == 0) return;
        // what every club's physio is worth, read before the transaction opens (CareerGame.Staff)
        WarmStaff();
        // and every club's medical centre, read the same way, with who is already on its treatment
        // table: a man past the ones it can treat at once waits, and heals with no physio's help
        // (CareerGame.Facilities)
        ClubStandings();
        WarmFacilities(outer);
        var medicalAverage = LevelAverage(Sim.Facilities.Medical);
        var onTable = _conn.Rows<(long Club, long Count)>("""
            SELECT p.club_id, count(*) FROM player_state s JOIN player p ON p.id = s.player_id
            WHERE s.injured_until IS NOT NULL AND s.injured_until > @day AND p.club_id IS NOT NULL GROUP BY p.club_id
            """, new { day = Iso(day) }, outer).ToDictionary(x => x.Club, x => (int)x.Count);
        using var own = outer == null ? _conn.BeginTransaction() : null;
        var tx = outer ?? own!;
        static int? Pens(SimResult r, bool home) => r.HomePens == 0 && r.AwayPens == 0 ? null : home ? r.HomePens : r.AwayPens;
        // the matches played for the first time, and their seasons: a result kept again (an FL26
        // result over a simulated one) is already in the players' seasons and is not added twice
        var fresh = _conn.Rows<(long Id, long Season)>("SELECT id, season FROM fixture WHERE id IN @ids AND home_goals IS NULL",
            new { ids = matches.Select(m => m.FixtureId).ToList() }, tx).ToDictionary(f => f.Id, f => f.Season);
        // a club friendly of yours is kept as a match, and counts for no season, card or ban (CareerGame.Friendlies)
        var friendlies = _conn.Rows<long>("SELECT id FROM fixture WHERE id IN @ids AND cup = @friendly AND international_id IS NULL",
            new { ids = matches.Select(m => m.FixtureId).ToList(), friendly = Friendly }, tx).ToHashSet();
        foreach (var id in friendlies) fresh.Remove(id);
        _conn.Execute("""
            UPDATE fixture SET home_goals = @h, away_goals = @a, played_by = @playedBy,
                               pens_home = @ph, pens_away = @pa
            WHERE id = @fixtureId
            """, matches.Select(m => new { h = m.Result.HomeGoals, a = m.Result.AwayGoals, playedBy = m.PlayedBy, fixtureId = m.FixtureId,
                                            ph = Pens(m.Result, true), pa = Pens(m.Result, false) }), tx);
        var ids = matches.Select(m => m.FixtureId).ToList();
        var yours = Current is { } career ? MySides(career).ToHashSet() : [];
        foreach (var table in new[] { "fixture_goal", "player_match", "match_event" })
            _conn.Execute($"DELETE FROM {table} WHERE fixture_id IN @ids", new { ids }, tx);
        _conn.Execute("INSERT INTO fixture_goal (fixture_id, minute, club_id, player_id, assist_id) VALUES (@fixtureId, @Minute, @club, @Scorer, @Assist)",
            matches.SelectMany(m => m.Result.Goals.Select(g => new { fixtureId = m.FixtureId, g.Minute, club = g.Home ? m.Home : m.Away, g.Scorer, g.Assist })), tx);
        _conn.Execute("""
            INSERT INTO player_match (fixture_id, player_id, club_id, position, started, minute_on, minute_off, goals, assists, yellow, red, injured, rating)
            VALUES (@fixtureId, @PlayerId, @club, @Position, @Started, @MinuteOn, @MinuteOff, @Goals, @Assists, @Yellow, @Red, @injured, @Rating)
            """, matches.SelectMany(m => m.Result.Players
                // a match of yours is kept whole, both sides, whatever league it belongs to: it has
                // a report, and your country's opponents are in no league of yours (CareerGame.MatchDetail)
                .Where(p => yours.Contains(m.Home) || yours.Contains(m.Away) || Worth((p.Home ? m.Home : m.Away), p))
                .Select(p => new { fixtureId = m.FixtureId, p.PlayerId, club = p.Home ? m.Home : m.Away, p.Position,
                    p.Started, p.MinuteOn, p.MinuteOff, p.Goals, p.Assists, p.Yellow, p.Red, injured = p.InjuryDays > 0, p.Rating })), tx);
        // every player's season, everyone who played, wherever in the world (player_season)
        _conn.Execute("""
            INSERT INTO player_season (player_id, season, club_id, apps, starts, minutes, goals, assists, yellow, red, rating_sum, rated)
            VALUES (@PlayerId, @season, @club, 1, @starts, @minutes, @Goals, @Assists, @Yellow, @Red, @ratingSum, @rated)
            ON CONFLICT (player_id, season, club_id) DO UPDATE SET
                apps = apps + 1, starts = starts + excluded.starts, minutes = minutes + excluded.minutes,
                goals = goals + excluded.goals, assists = assists + excluded.assists, yellow = yellow + excluded.yellow,
                red = red + excluded.red, rating_sum = rating_sum + excluded.rating_sum, rated = rated + excluded.rated
            """, matches.Where(m => fresh.ContainsKey(m.FixtureId)).SelectMany(m => m.Result.Players
                .Where(p => p.PlayerId > 0)
                .Select(p => new { p.PlayerId, season = fresh[m.FixtureId], club = p.Home ? m.Home : m.Away, starts = p.Started ? 1 : 0,
                    minutes = p.MinuteOff - p.MinuteOn, p.Goals, p.Assists, p.Yellow, p.Red,
                    ratingSum = p.Rating, rated = 1 })), tx);
        _conn.Execute("INSERT INTO match_event (fixture_id, minute, kind, club_id, player_id, other_id) VALUES (@fixtureId, @Minute, @Kind, @club, @PlayerId, @OtherId)",
            matches.SelectMany(m => m.Result.Events.Select(e => new { fixtureId = m.FixtureId, e.Minute, e.Kind, club = e.Home ? m.Home : m.Away, e.PlayerId, e.OtherId })), tx);
        // who a fully kept club went without, hurt or banned, so that missing it is not counted as
        // being left out (PlayedShare); a friendly counts for nothing, so its absences are not kept
        _conn.Execute("DELETE FROM career_absence WHERE fixture_id IN @ids", new { ids }, tx);
        _conn.Execute("INSERT OR IGNORE INTO career_absence (fixture_id, player_id) VALUES (@fixtureId, @id)",
            matches.Where(m => !friendlies.Contains(m.FixtureId)).SelectMany(m =>
            {
                var on = m.Result.Players.Select(p => p.PlayerId).ToHashSet();
                return new[] { m.Home, m.Away }.Where(FullyRecorded)
                    .SelectMany(club => (squads.GetValueOrDefault(club) ?? []).Where(p => !p.Available && !on.Contains(p.Id)))
                    .Select(p => new { fixtureId = m.FixtureId, id = p.Id });
            }), tx);
        // and the B team's men who played for the first team, for the same-round rule (CareerGame.Family)
        KeepFamilyLines(matches.Where(m => !friendlies.Contains(m.FixtureId)).ToList(), squads, day, tx);

        // a ban is served by missing a match of the club's; the new ones start after this one
        // (the few banned players are looked up and matched here: a statement over thousands of ids is slow)
        var played = matches.SelectMany(m => m.Result.Players.Select(p => p.PlayerId)).ToHashSet();
        var clubs = matches.SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
        var competitive = matches.Where(m => !friendlies.Contains(m.FixtureId)).SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
        var served = _conn.Rows<(long Id, long Club)>("""
                SELECT s.player_id, p.club_id FROM player_state s JOIN player p ON p.id = s.player_id WHERE s.banned > 0 AND p.club_id IS NOT NULL
                """, transaction: tx)
            .Where(b => competitive.Contains(b.Club) && !played.Contains(b.Id)).Select(b => new { id = b.Id }).ToList();
        _conn.Execute("UPDATE player_state SET banned = banned - 1 WHERE player_id = @id AND banned > 0", served, tx);
        // every player's state in three batched statements
        var stamina = new Dictionary<long, (int Stamina, int Position)>();
        foreach (var club in clubs)
            foreach (var p in squads.GetValueOrDefault(club) ?? []) stamina[p.Id] = (p.Stamina, p.Position);
        var changes = matches.SelectMany(m =>
        {
            var injuryRng = Seeded.Rng(seed, 11, m.FixtureId);
            var counts = !friendlies.Contains(m.FixtureId);
            return m.Result.Players.Select(p =>
            {
                var injury = p.InjuryDays > 0 ? InjuryNames[p.InjuryDays <= 10 ? 0 : p.InjuryDays <= 30 ? 1 : 2][injuryRng.Next(4)] : null;
                // a club's physio is what decides how long he is out (docs/training-and-staff.md), as
                // much of him as its medical centre lets count, and nothing of him for a man who has
                // to wait his turn; then the medical centre itself (CareerGame.Facilities)
                var hurtAt = p.Home ? m.Home : m.Away;
                var days = 0;
                if (p.InjuryDays > 0)
                {
                    var medical = LevelOf(hurtAt, Sim.Facilities.Medical);
                    var waiting = onTable.GetValueOrDefault(hurtAt);
                    onTable[hurtAt] = waiting + 1;
                    var share = waiting >= Sim.Facilities.TreatedAtOnce(medical) ? 0 : StaffShareAt(hurtAt, Sim.Facilities.Medical);
                    days = Sim.Facilities.Treated(TrainingRules.Treated(p.InjuryDays, StaffAt(hurtAt), share), medical, medicalAverage);
                }
                return new
                {
                    id = p.PlayerId, drain = MatchSim.Drain(p.Minutes, stamina.GetValueOrDefault(p.PlayerId, (Stamina: 70, Position: -1)).Stamina, stamina.GetValueOrDefault(p.PlayerId, (Stamina: 70, Position: -1)).Position), rating = p.Rating,
                    yellow = !counts || p.Red > 0 ? 0 : p.Yellow, red = counts ? p.Red : 0, injury, until = injury == null ? null : Iso(day.AddDays(days)),
                    limit = MatchSim.YellowsForBan,
                };
            }).ToList();
        }).ToList();
        _conn.Execute("INSERT INTO player_state (player_id) VALUES (@id) ON CONFLICT(player_id) DO NOTHING", changes, tx);
        _conn.Execute("""
            UPDATE player_state SET
                fitness = max(20, fitness - @drain),
                form = round(0.75 * form + 0.25 * @rating, 2),
                yellows = yellows + @yellow,
                banned = banned + @red,
                injury = coalesce(@injury, injury),
                injured_until = coalesce(@until, injured_until)
            WHERE player_id = @id
            """, changes, tx);
        _conn.Execute("UPDATE player_state SET banned = banned + 1, yellows = yellows - @limit WHERE player_id = @id AND yellows >= @limit",
            changes.Where(x => x.yellow > 0), tx);
        PayMatchday(matches.Where(m => !friendlies.Contains(m.FixtureId)).ToList(), tx);
        // and the rest of what the engine counted, for your own club alone (docs/match-detail.md)
        KeepMatchDetail(matches.Select(m => (m.FixtureId, m.Home, m.Away, m.Result)), tx);
        _conn.Execute("""
            INSERT INTO match_stats (fixture_id, home_possession, home_shots, away_shots, home_on_target, away_on_target,
                                     home_corners, away_corners, home_fouls, away_fouls, home_xg, away_xg)
            VALUES (@fixtureId, @HomePossession, @HomeShots, @AwayShots, @HomeOnTarget, @AwayOnTarget, @HomeCorners, @AwayCorners,
                    @HomeFouls, @AwayFouls, @HomeXg, @AwayXg)
            ON CONFLICT(fixture_id) DO UPDATE SET home_possession = excluded.home_possession, home_shots = excluded.home_shots,
                away_shots = excluded.away_shots, home_on_target = excluded.home_on_target, away_on_target = excluded.away_on_target,
                home_corners = excluded.home_corners, away_corners = excluded.away_corners, home_fouls = excluded.home_fouls,
                away_fouls = excluded.away_fouls, home_xg = excluded.home_xg, away_xg = excluded.away_xg
            """, matches.Where(m => m.Result.Stats != null).Select(m => new { fixtureId = m.FixtureId, m.Result.Stats!.HomePossession,
                m.Result.Stats.HomeShots, m.Result.Stats.AwayShots, m.Result.Stats.HomeOnTarget, m.Result.Stats.AwayOnTarget, m.Result.Stats.HomeCorners,
                m.Result.Stats.AwayCorners, m.Result.Stats.HomeFouls, m.Result.Stats.AwayFouls, m.Result.Stats.HomeXg, m.Result.Stats.AwayXg }), tx);
        own?.Commit();
    }

    /// <summary>Your match today, simulated.</summary>
    public MatchView Simulate(long fixtureId)
    {
        var (c, f, squads) = YourMatch(fixtureId);
        var result = MatchSim.Play(SideOf(f.Home, squads.GetValueOrDefault(f.Home) ?? []), SideOf(f.Away, squads.GetValueOrDefault(f.Away) ?? []),
            RngFor(fixtureId), rules: RulesFor(fixtureId), neutral: NeutralGround(fixtureId), crowd: HomeCrowdFor(fixtureId));
        return Finish(c, fixtureId, f, result, "sim", squads);
    }

    /// <summary>The score of your match as played in FL26, with no detail: the sim fills in who played and scored, to fit it.</summary>
    public MatchView EnterResult(long fixtureId, int homeGoals, int awayGoals) =>
        ApplyResult(fixtureId, new GameResult(homeGoals, awayGoals));

    /// <summary>
    /// Your match as FL26 reports it (the game link's result file, in our ids). Whatever detail
    /// it has is kept; whatever it lacks comes from the sim, fitted to the score.
    /// </summary>
    public MatchView ApplyResult(long fixtureId, GameResult game)
    {
        if (game.HomeGoals is < 0 or > 30 || game.AwayGoals is < 0 or > 30) throw new ArgumentException("a score is between 0 and 30");
        var (c, f, squads) = YourMatch(fixtureId);
        var rng = RngFor(fixtureId);
        var rules = RulesFor(fixtureId);
        var fitted = MatchSim.Play(SideOf(f.Home, squads.GetValueOrDefault(f.Home) ?? []), SideOf(f.Away, squads.GetValueOrDefault(f.Away) ?? []),
            rng, (game.HomeGoals, game.AwayGoals), rules, NeutralGround(fixtureId), HomeCrowdFor(fixtureId));
        var result = game.Players is { Count: > 0 } ? FromGame(game, f, squads, rng, fitted) : fitted;
        // the game's own shoot-out, if it took one, stands over the one the sim took
        if (game.PkHome is { } pkHome && game.PkAway is { } pkAway && pkHome != pkAway)
            result = result with { HomePens = pkHome, AwayPens = pkAway };
        if (game.Stats != null && result.Stats == null) result = result with { Stats = StatsOf(game, fitted) };
        return Finish(c, fixtureId, f, result, game.Players is { Count: > 0 } ? "fl26-detail" : "fl26", squads);
    }

    /// <summary>
    /// Whether FL26's lines can still be added to a match of yours: it was kept with the score alone ("fl26": the sim made up
    /// who played and scored) and the game's score is the same one.
    /// </summary>
    public bool CanAddGameDetail(long fixtureId, int homeGoals, int awayGoals) =>
        _conn.Rows<(long? H, long? A, string? By)>("SELECT home_goals, away_goals, played_by FROM fixture WHERE id = @fixtureId", new { fixtureId })
            .FirstOrDefault() is { H: not null } m && m.By == "fl26" && m.H == homeGoals && m.A == awayGoals;

    /// <summary>
    /// The game's own lines for a match already kept as a score: they take the place of the sim's lines (goals, minutes, events and
    /// every player's season), and nothing else is done again — the board, the fans and the players' fitness were settled when the
    /// score came in, and the injuries and bans the sim gave stay.
    /// </summary>
    public MatchView AddGameDetail(long fixtureId, GameResult game)
    {
        if (game.Players is not { Count: > 0 }) throw new ArgumentException("the game's result has no player lines");
        if (!CanAddGameDetail(fixtureId, game.HomeGoals, game.AwayGoals)) throw new InvalidOperationException("that match has been played");
        var (c, f, squads) = YourMatch(fixtureId, allowPlayed: true);
        var rng = RngFor(fixtureId);
        var fitted = MatchSim.Play(SideOf(f.Home, squads.GetValueOrDefault(f.Home) ?? []), SideOf(f.Away, squads.GetValueOrDefault(f.Away) ?? []),
            rng, (game.HomeGoals, game.AwayGoals), RulesFor(fixtureId), NeutralGround(fixtureId), HomeCrowdFor(fixtureId));
        var result = FromGame(game, f, squads, rng, fitted);
        var season = _conn.ExecuteScalar<long>("SELECT season FROM fixture WHERE id = @fixtureId", new { fixtureId });
        using var tx = _conn.BeginTransaction();
        // what the sim's lines added to the seasons comes out first, then the game's go in
        _conn.Execute("""
            UPDATE player_season SET
                apps = apps - 1, starts = starts - @starts, minutes = minutes - @minutes, goals = goals - @goals, assists = assists - @assists,
                yellow = yellow - @yellow, red = red - @red, rating_sum = rating_sum - @rating, rated = rated - 1
            WHERE player_id = @player AND season = @season AND club_id = @club
            """, _conn.Rows<(long Player, long Club, long Started, long On, long Off, long Goals, long Assists, long Yellow, long Red, double Rating)>(
                "SELECT player_id, club_id, started, minute_on, minute_off, goals, assists, yellow, red, coalesce(rating, 0) FROM player_match WHERE fixture_id = @fixtureId",
                new { fixtureId }, tx).Select(r => new { player = r.Player, club = r.Club, season, starts = r.Started, minutes = r.Off - r.On, goals = r.Goals,
                assists = r.Assists, yellow = r.Yellow, red = r.Red, rating = r.Rating }), tx);
        foreach (var table in new[] { "fixture_goal", "player_match", "match_event" })
            _conn.Execute($"DELETE FROM {table} WHERE fixture_id = @fixtureId", new { fixtureId }, tx);
        _conn.Execute("INSERT INTO fixture_goal (fixture_id, minute, club_id, player_id, assist_id) VALUES (@fixtureId, @Minute, @club, @Scorer, @Assist)",
            result.Goals.Select(g => new { fixtureId, g.Minute, club = g.Home ? f.Home : f.Away, g.Scorer, g.Assist }), tx);
        _conn.Execute("""
            INSERT INTO player_match (fixture_id, player_id, club_id, position, started, minute_on, minute_off, goals, assists, yellow, red, injured, rating)
            VALUES (@fixtureId, @PlayerId, @club, @Position, @Started, @MinuteOn, @MinuteOff, @Goals, @Assists, @Yellow, @Red, @injured, @Rating)
            """, result.Players.Select(p => new { fixtureId, p.PlayerId, club = p.Home ? f.Home : f.Away, p.Position, p.Started, p.MinuteOn, p.MinuteOff,
                p.Goals, p.Assists, p.Yellow, p.Red, injured = p.InjuryDays > 0, p.Rating }), tx);
        _conn.Execute("""
            INSERT INTO player_season (player_id, season, club_id, apps, starts, minutes, goals, assists, yellow, red, rating_sum, rated)
            VALUES (@PlayerId, @season, @club, 1, @starts, @minutes, @Goals, @Assists, @Yellow, @Red, @ratingSum, 1)
            ON CONFLICT (player_id, season, club_id) DO UPDATE SET
                apps = apps + 1, starts = starts + excluded.starts, minutes = minutes + excluded.minutes,
                goals = goals + excluded.goals, assists = assists + excluded.assists, yellow = yellow + excluded.yellow,
                red = red + excluded.red, rating_sum = rating_sum + excluded.rating_sum, rated = rated + 1
            """, result.Players.Where(p => p.PlayerId > 0).Select(p => new { p.PlayerId, season, club = p.Home ? f.Home : f.Away, starts = p.Started ? 1 : 0,
                minutes = p.MinuteOff - p.MinuteOn, p.Goals, p.Assists, p.Yellow, p.Red, ratingSum = p.Rating }), tx);
        _conn.Execute("INSERT INTO match_event (fixture_id, minute, kind, club_id, player_id, other_id) VALUES (@fixtureId, @Minute, @Kind, @club, @PlayerId, @OtherId)",
            result.Events.Select(e => new { fixtureId, e.Minute, e.Kind, club = e.Home ? f.Home : f.Away, e.PlayerId, e.OtherId }), tx);
        if (result.Stats is { } gs)
            _conn.Execute("""
                INSERT INTO match_stats (fixture_id, home_possession, home_shots, away_shots, home_on_target, away_on_target,
                                         home_corners, away_corners, home_fouls, away_fouls, home_xg, away_xg)
                VALUES (@fixtureId, @HomePossession, @HomeShots, @AwayShots, @HomeOnTarget, @AwayOnTarget, @HomeCorners, @AwayCorners,
                        @HomeFouls, @AwayFouls, @HomeXg, @AwayXg)
                ON CONFLICT(fixture_id) DO UPDATE SET home_possession = excluded.home_possession, home_shots = excluded.home_shots,
                    away_shots = excluded.away_shots, home_on_target = excluded.home_on_target, away_on_target = excluded.away_on_target,
                    home_corners = excluded.home_corners, away_corners = excluded.away_corners, home_fouls = excluded.home_fouls,
                    away_fouls = excluded.away_fouls, home_xg = excluded.home_xg, away_xg = excluded.away_xg
                """, new { fixtureId, gs.HomePossession, gs.HomeShots, gs.AwayShots, gs.HomeOnTarget, gs.AwayOnTarget, gs.HomeCorners, gs.AwayCorners,
                    gs.HomeFouls, gs.AwayFouls, gs.HomeXg, gs.AwayXg }, tx);
        _conn.Execute("UPDATE fixture SET played_by = 'fl26-detail' WHERE id = @fixtureId", new { fixtureId }, tx);
        tx.Commit();
        // the game's lines are the match now, and what it meant follows them (docs/history.md)
        if (Current is { } kept && (f.Home == kept.ClubId || f.Away == kept.ClubId) && !IsClubFriendly(fixtureId))
            KeepMatchNotes(fixtureId, kept.ClubId);
        return Match(fixtureId);
    }
    MatchView Finish(Row c, long fixtureId, (long Home, long Away) f, SimResult result, string playedBy, Dictionary<long, List<SquadPlayer>> squads)
    {
        Save(fixtureId, f.Home, f.Away, result, playedBy, squads, c.Date, c.Seed);
        SettleCupTie(fixtureId);
        SettleContinentalMatch(fixtureId);
        SettleFriendly(fixtureId);
        // a country's match is kept against its players too: a cap each, and what it took out of
        // them, exactly as the world does for every other country's (CareerGame.Caps)
        if (c.NationClubId is { } team && (f.Home == team || f.Away == team))
            SaveInternationals([new PlayedInternational(f.Home, f.Away, result, IsFriendly(fixtureId) ? Friendly : "international", null)],
                squads, c.Date, c.Seed);
        AfterYourMatch(c, fixtureId, f.Home, f.Away, result, squads);
        // your own last match of the season is the one that finishes your league, and it is
        // played here rather than on a day of the world's: its season ends now
        if (_conn.ExecuteScalar<string?>("SELECT date FROM fixture WHERE id = @fixtureId", new { fixtureId }) is { } played)
            RecordLeaguesFinishedOn(DateOnly.Parse(played), c.SeasonYear);
        return Match(fixtureId);
    }

    /// <summary>FL26's player lines and events as the career stores them; a missing rating is the fitted sim's, or 6.5.</summary>
    static SimResult FromGame(GameResult game, (long Home, long Away) f, Dictionary<long, List<SquadPlayer>> squads, Random rng, SimResult fitted)
    {
        var known = squads.Values.SelectMany(s => s).ToDictionary(p => p.Id);
        var simRating = fitted.Players.ToDictionary(p => p.PlayerId, p => p.Rating);
        var players = game.Players!.Select(p => new SimPlayer(p.PlayerId, p.ClubId == f.Home,
            known.TryGetValue(p.PlayerId, out var k) ? k.Position : Positions.CMF, p.Started, p.MinuteOn, p.MinuteOff, p.Goals, p.Assists,
            p.Yellow, p.Red, p.Injured ? rng.Next(5, 30) : 0, p.Rating ?? simRating.GetValueOrDefault(p.PlayerId, 6.5))).ToList();
        var events = (game.Events ?? []).ToList();
        var goals = events.Where(e => e.Type is "goal" or "penalty" or "own_goal")
            .Select(e => new SimGoal(e.Minute, e.ClubId == f.Home, e.Type == "own_goal" ? null : e.PlayerId, e.AssistId)).ToList();
        // no goal events: the players' goal counts, at the fitted sim's minutes
        if (goals.Count == 0)
            goals = players.SelectMany(p => Enumerable.Repeat(p, p.Goals))
                .Select((p, i) => new SimGoal(fitted.Goals.ElementAtOrDefault(i)?.Minute ?? rng.Next(1, 91), p.Home, p.PlayerId, null)).OrderBy(g => g.Minute).ToList();
        var simEvents = events.Where(e => e.Type is "yellow" or "red" or "injury" or "sub")
            .Select(e => new SimEvent(e.Minute, e.Type, e.ClubId == f.Home, e.Type == "sub" ? e.PlayerOn ?? 0 : e.PlayerId ?? 0, e.Type == "sub" ? e.PlayerOff : null))
            .Where(e => e.PlayerId != 0).ToList();
        // the shoot-out the fitted sim took (or the game's own, put in by the caller) isn't in the game's lines
        return new SimResult(game.HomeGoals, game.AwayGoals, goals, players, simEvents,
                             Stats: StatsOf(game, fitted), HomePens: fitted.HomePens, AwayPens: fitted.AwayPens);
    }

    /// <summary>The game's own team statistics (its xG is the sim's, which the game doesn't report), or null when the game gave none.</summary>
    static MatchStats? StatsOf(GameResult game, SimResult fitted) => game.Stats is { } s
        ? new MatchStats(s.HomePossession, s.HomeShots, s.AwayShots, s.HomeOnTarget, s.AwayOnTarget, s.HomeCorners, s.AwayCorners, s.HomeFouls, s.AwayFouls,
                         fitted.Stats?.HomeXg ?? 0, fitted.Stats?.AwayXg ?? 0)
        : null;

    (Row Career, (long Home, long Away) Fixture, Dictionary<long, List<SquadPlayer>> Squads) YourMatch(long fixtureId, bool allowPlayed = false)
    {
        var c = Require();
        var f = _conn.Rows<(long Home, long Away, string Date, long? Goals)>(
            "SELECT home_club_id, away_club_id, date, home_goals FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
        if (f.Date == null) throw new KeyNotFoundException($"no fixture {fixtureId}");
        var mine = new[] { MyClub(c) ?? 0, c.NationClubId ?? 0 }.Concat(SidesYouPlay(c)).ToArray();
        if (!mine.Contains(f.Home) && !mine.Contains(f.Away)) throw new InvalidOperationException("that isn't your match");
        if (f.Goals != null && !allowPlayed) throw new InvalidOperationException("that match has been played");
        if (string.CompareOrdinal(f.Date, c.GameDate) > 0) throw new InvalidOperationException($"that match is on {f.Date}; continue until then");
        var squads = Squads(c.CompetitionId, c.Date);
        // a cup tie brings a club from another division, which your league's squads don't hold;
        // a country brings no club at all — its side is the players its window called up
        var countries = NationsAmong([f.Home, f.Away]).ToHashSet();
        foreach (var club in new[] { f.Home, f.Away }.Where(club => !squads.ContainsKey(club)))
            squads[club] = countries.Contains(club) ? NationalSquadOn(club, c.Date) : Squad(club, c.Date);
        // the two sides of the match, with their reserve sides' rule applied (CareerGame.Family)
        WithFamilies(squads, c.Date, [f.Home, f.Away]);
        return (c, (f.Home, f.Away), squads);
    }

    /// <summary>Your match's consequences: the board, and messages about the result, injuries and bans.</summary>
    void AfterYourMatch(Row c, long fixtureId, long home, long away, SimResult result, Dictionary<long, List<SquadPlayer>> squads)
    {
        // a match of your country's is not your club's board's business
        if (home != c.ClubId && away != c.ClubId) return;
        // whatever the match was, the side played its shape for ninety minutes (CareerGame.MatchDay)
        DrilledInMatch(c.ClubId, c.Formation, c.Date);
        // a friendly is nobody's business but the accountant's and the physio's (CareerGame.Friendlies)
        if (IsClubFriendly(fixtureId)) { AfterFriendly(c, fixtureId, home, away, result, squads); return; }
        var (hg, ag) = (result.HomeGoals, result.AwayGoals);
        var yours = home == c.ClubId ? hg : ag;
        var theirs = home == c.ClubId ? ag : hg;
        var points = yours > theirs ? 3 : yours == theirs ? 1 : 0;
        var rank = StrengthRanks(squads).GetValueOrDefault(c.ClubId, squads.Count);
        var confidence = Board.AfterMatch((int)c.BoardConfidence, points, rank, squads.Count);
        var opponent = ClubName(home == c.ClubId ? away : home);
        // what the board read into it: the result against what a squad ranked like yours takes
        var expected = Board.ExpectedPoints(rank, squads.Count);
        BoardTo(c.Date, confidence,
            $"{(points == 3 ? "Beat" : points == 1 ? "Drew with" : "Lost to")} {opponent} {yours}–{theirs}",
            $"{expected.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} points a match expected of the {Ordinal(rank)}-strongest squad");
        var word = points == 3 ? "Win" : points == 1 ? "Draw" : "Defeat";
        var mine = result.Players.Where(p => p.Home == (home == c.ClubId)).ToList();
        // and what the result did to the dressing room: more to the men who were on the pitch
        // than to the ones who watched it (docs/dressing-room.md)
        MoraleAfterMatch(c.ClubId, c.Date, points, mine.Select(p => p.PlayerId).ToHashSet());
        // and a promise about this match is judged the evening it is played (docs/conversations.md)
        JudgePledges(c.Date);
        // and what it did to the people who paid to watch it (docs/fans.md)
        FansAfterMatch(c.ClubId, home == c.ClubId ? away : home, points, atHome: home == c.ClubId, c.Date, $"{yours}–{theirs}");
        // and what the crowd made of the men in front of it: who they have turned on, and how the
        // ground sent the side home (docs/fans.md)
        FansOnThePlayers(c, fixtureId, home == c.ClubId && !NeutralGround(fixtureId), mine.Select(p => p.PlayerId).ToList());
        // and what it meant beyond the score: a run, a debut, a record (docs/history.md)
        var notes = HistoryAfter(c, fixtureId);
        // and if it gave the press something to ask, they ask it tonight (CareerGame.Press)
        AfterMatchQuestion(c, fixtureId, home, away, yours, theirs, notes);
        // and a veteran's last home match before he stops (CareerGame.Stories)
        if (home == c.ClubId) { SendOffs(c, fixtureId); JeeredOnReturn(c, fixtureId, away); }
        var best = mine.OrderByDescending(p => p.Rating).FirstOrDefault();
        var names = squads.GetValueOrDefault(c.ClubId)?.ToDictionary(p => p.Id, p => p.Name) ?? [];
        var everyone = squads.Values.SelectMany(s => s).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        var (competition, stage) = CardCompetitionOf(fixtureId);
        var bestPlayer = best == null ? null : everyone.GetValueOrDefault(best.PlayerId);
        var matchCard = new
        {
            card = "match", fixtureId, competition, stage,
            home = CardClubOf(home), away = CardClubOf(away), homeGoals = hg, awayGoals = ag,
            homePens = result.HomePens, awayPens = result.AwayPens, yoursAtHome = home == c.ClubId,
            goals = result.Goals.Select(g => new
            {
                minute = g.Minute, home = g.Home,
                scorer = g.Scorer is { } s ? everyone.GetValueOrDefault(s)?.Name : null,
                assist = g.Assist is { } a ? everyone.GetValueOrDefault(a)?.Name : null,
            }).ToList(),
            stats = result.Stats is { } st ? new
            {
                possession = new[] { Math.Round(st.HomePossession), Math.Round(100 - st.HomePossession) },
                shots = new[] { st.HomeShots, st.AwayShots }, onTarget = new[] { st.HomeOnTarget, st.AwayOnTarget },
                xg = new[] { Math.Round(st.HomeXg, 2), Math.Round(st.AwayXg, 2) },
                corners = new[] { st.HomeCorners, st.AwayCorners },
            } : null,
            best = best == null ? null : new
            {
                id = best.PlayerId, name = names.GetValueOrDefault(best.PlayerId, "?"),
                pos = Positions.Names[Math.Clamp(best.Position, 0, Positions.Names.Length - 1)],
                rating = Math.Round(best.Rating, 1), goals = best.Goals, assists = best.Assists,
            },
            confidence, confidenceWas = (int)c.BoardConfidence, mood = Board.Mood(confidence),
            history = notes.Select(n => new { kind = n.Kind, text = n.Text, good = n.Good }).ToList(),
        };
        Send(c.Date, "match", $"{word}: {ClubName(home)} {hg}–{ag} {ClubName(away)}",
            $"{(points == 3 ? "A good day" : points == 1 ? "A point" : "A day to forget")} against {opponent}." +
            (best != null ? $" Your best player: {names.GetValueOrDefault(best.PlayerId, "?")} ({best.Rating:0.0})." : "") +
            $" Board confidence is now {confidence} ({Board.Mood(confidence)}).",
            // you have just watched it: the result is kept for reference, not counted as news
            read: true, data: matchCard);
        if (confidence < Board.WarningBelow && c.BoardConfidence >= Board.WarningBelow)
            Send(c.Date, "board", "The board is losing patience", "Results have to improve, or the board will look for a new manager.",
                 importance: Importance.Alert,
                 data: new { card = "confidence", confidence, confidenceWas = (int)c.BoardConfidence, mood = Board.Mood(confidence),
                             warningBelow = Board.WarningBelow });

        var state = _conn.Rows<(long Id, string? Injury, string? Until, long Banned)>(
            "SELECT player_id, injury, injured_until, banned FROM player_state WHERE player_id IN @ids", new { ids = mine.Select(p => p.PlayerId).ToList() })
            .ToDictionary(s => s.Id);
        foreach (var p in mine.Where(p => p.InjuryDays > 0))
            if (state.TryGetValue(p.PlayerId, out var s))
                Send(c.Date, "medical", $"{names.GetValueOrDefault(p.PlayerId, "A player")} injured",
                    $"{names.GetValueOrDefault(p.PlayerId, "He")} has a {s.Injury?.ToLowerInvariant()} and is out until {s.Until}.", "player", p.PlayerId,
                    data: new { card = "medical", players = new[] { new { player = CardPlayerOf(p.PlayerId, c.Date), what = s.Injury,
                        days = p.InjuryDays, until = s.Until, banned = 0 } } });
        foreach (var s in state.Values.Where(s => s.Banned > 0))
            Send(c.Date, "medical", $"{names.GetValueOrDefault(s.Id, "A player")} is banned",
                $"{names.GetValueOrDefault(s.Id, "He")} misses the next {(s.Banned == 1 ? "match" : $"{s.Banned} matches")}.", "player", s.Id,
                data: new { card = "medical", players = new[] { new { player = CardPlayerOf(s.Id, c.Date), what = (string?)"Suspended",
                    days = 0, until = (string?)null, banned = (int)s.Banned } } });
    }

    /// <summary>A new day: everybody recovers a little, and injuries that are over end.</summary>
    void Recover(DateOnly d)
    {
        var c = Require();
        var back = _conn.Rows<(long Id, string Name)>("""
            SELECT s.player_id, p.name FROM player_state s JOIN player p ON p.id = s.player_id
            WHERE s.injured_until IS NOT NULL AND s.injured_until <= @d AND p.club_id = @club
            """, new { d = Iso(d), club = MyClub(c) });
        // a night's rest gives everybody back a share of what he is short of (Sim.FitnessRules.Recover),
        // as much of it as his club's fitness coach, the week's work and its medical centre make of it
        // (docs/training-and-staff.md, docs/facilities-plan.md): the same rule at every club
        ClubRecovery(d);
        if (Managing(c))
        {
            var (_, intensity) = Plan();
            var club = AtWork(c);
            _conn.Execute("INSERT OR REPLACE INTO temp.club_recovery (club_id, f) VALUES (@club, @f)",
                new { club, f = RecoveryAt(club, intensity) });
        }
        var (freshShare, shareLost, leastShare) = Sim.FitnessRules.SqlArgs;
        _conn.Execute($"""
            UPDATE player_state SET fitness = {Sim.FitnessRules.RecoverSql(
                "coalesce((SELECT r.f FROM temp.club_recovery r JOIN player p ON p.club_id = r.club_id WHERE p.id = player_state.player_id), 1)")};
            UPDATE player_state SET injury = NULL, injured_until = NULL WHERE injured_until IS NOT NULL AND injured_until <= @d;
            """, new { freshShare, shareLost, leastShare, d = Iso(d) });
        if (back.Count > 0)
            Send(d, "medical", "Back from injury", $"Fit again: {string.Join(", ", back.Select(b => b.Name))}.",
                data: new { card = "medical", players = back.Select(b => new { player = CardPlayerOf(b.Id, d), what = (string?)"Fit again", days = 0,
                    until = (string?)null, banned = 0, fit = true }).ToList() });
    }

    /// <summary>How much faster than a club of no particular care a club's players get their fitness back.</summary>
    double RecoveryAt(long club, string intensity) =>
        TrainingRules.Recovery(StaffAt(club), intensity)
        * Sim.Facilities.Recovery(LevelOf(club, Sim.Facilities.Medical), LevelAverage(Sim.Facilities.Medical));

    string? _recoveryMonth;

    /// <summary>
    /// Every club's recovery factor, kept in a table of the connection's own and worked out again
    /// each month (staff and medical centres change slowly); the world's clubs train at a normal
    /// intensity. Yours is put in fresh each night, as your plan can change any day.
    /// </summary>
    void ClubRecovery(DateOnly d)
    {
        _conn.Execute("CREATE TEMP TABLE IF NOT EXISTS club_recovery (club_id INTEGER PRIMARY KEY, f REAL NOT NULL)");
        var month = d.ToString("yyyy-MM");
        if (_recoveryMonth == month && _conn.ExecuteScalar<long>("SELECT count(*) FROM temp.club_recovery") > 0) return;
        var clubs = _conn.Rows<long>("SELECT DISTINCT club_id FROM player WHERE club_id IS NOT NULL").ToList();
        var rows = clubs.Select(club => new { club, f = RecoveryAt(club, Intensity.Normal) }).ToList();
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("DELETE FROM temp.club_recovery", transaction: tx);
            _conn.Execute("INSERT INTO temp.club_recovery (club_id, f) VALUES (@club, @f)", rows, tx);
            tx.Commit();
        }
        _recoveryMonth = month;
    }

    // ---- reading matches ----

    /// <param name="competitionId">The league the fixtures belong to; your own when not given.</param>
    public List<FixtureView> Fixtures(long? clubId = null, int? round = null, long? competitionId = null, int? season = null)
    {
        var c = Require();
        return _conn.Rows<FixtureRow>("""
            SELECT f.id AS Id, f.round AS Round, f.date AS Date, f.home_club_id AS HomeId, h.name AS Home, f.away_club_id AS AwayId, a.name AS Away,
                   f.home_goals AS HomeGoals, f.away_goals AS AwayGoals, f.played_by AS PlayedBy,
                   f.competition_id AS CompetitionId, comp.name AS Competition, f.cup AS Cup, f.cup_round AS CupRound, f.leg AS Leg,
                   f.pens_home AS PensHome, f.pens_away AS PensAway, f.phase AS Phase
            FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
                           LEFT JOIN competition comp ON comp.id = f.competition_id
            WHERE f.season = @s AND f.competition_id IS NOT NULL
              AND (@competition IS NULL OR f.competition_id = @competition)
              AND (@clubId IS NULL OR f.home_club_id = @clubId OR f.away_club_id = @clubId) AND (@round IS NULL OR f.round = @round)
            ORDER BY f.date, f.id
            """, new
            {
                s = season ?? (competitionId is null || competitionId == c.CompetitionId ? YourSeason(c) : (int)c.Season), clubId, round,
                // a club's own matches are all of them, whichever league's competition they belong
                // to: Moldova's second phase is a group the division above owns, and a Liga 1 club
                // playing in it would otherwise see nothing on its calendar for half a season
                // while the matches were played for it. Without a club to go by, it is the
                // league's own fixtures that are wanted.
                competition = competitionId ?? (clubId == null ? c.CompetitionId : (long?)null),
            })
            .Select(f => f.View(MyClub(c))).ToList();
    }

    /// <summary>
    /// What a cup fixture is called on the screens: the cup or the European competition it
    /// belongs to, and the round or stage of it. The <c>cup</c> column holds either kind's id.
    /// </summary>
    FixtureView CupMatch(FixtureView f, string cupId, string? roundId, long? leg)
    {
        // a friendly of the country you manage, which is on the fixture list to be played on match day
        // and your club's own pre-season friendlies, which are the club's (CareerGame.Friendlies)
        if (cupId == Friendly)
            return f with { Competition = "Friendly", Kind = NationsAmong([f.HomeId, f.AwayId]).Any() ? "international" : Friendly,
                            BadgeKind = null, BadgeId = null };
        if (AllCups().FirstOrDefault(w => w.Cup.Id == cupId)?.Cup is { } cup)
        {
            var round = cup.Rounds.FirstOrDefault(r => r.Id == roundId);
            var name = round?.Name ?? roundId;
            return f with
            {
                Competition = cup.Name,
                Stage = round is { Legs: 2 } && leg != null ? $"{name}, {(leg == 1 ? "first" : "second")} leg" : name,
            };
        }
        // a country's qualifier is mirrored the same way, from the national-team competitions
        var european = ContinentalCompetitions().Concat(NationalCompetitions()).FirstOrDefault(x => x.Competition.Id == cupId).Competition;
        if (european == null) return f;
        return f with
        {
            Competition = european.Name,
            Kind = WorldCalendar.Continental,
            Stage = european.Stages.FirstOrDefault(s => s.Id == roundId)?.Name ?? roundId,
        };
    }

    /// <summary>
    /// The next match a club has to play, whatever competition it belongs to: the one the career
    /// is waiting on when Continue stops.
    /// </summary>
    public long? NextToPlay(long clubId) => NextToPlay([clubId]);

    /// <summary>The same, for every side that is yours: your club and the country you manage.</summary>
    public long? NextToPlay(IReadOnlyList<long> sides)
    {
        var c = Require();
        if (sides.Count == 0) return null;
        return _conn.ExecuteScalar<long?>("""
            SELECT id FROM fixture WHERE season IN @s AND home_goals IS NULL
              AND (home_club_id IN @sides OR away_club_id IN @sides)
            ORDER BY date, (home_club_id IN @lower OR away_club_id IN @lower), id LIMIT 1
            """, new { s = MySeasons(c), sides, lower = YourLowerSides(c) });
    }

    /// <summary>
    /// A club's cup ties and European nights that are matches of its own — the ones you play
    /// rather than watch. They are rows of <c>fixture</c>, so they have a report behind them.
    /// With them, the ones of next season already drawn: a qualifying group drawn in June for
    /// September (CareerGame.Continental, DrawOpeningStagesAhead).
    /// </summary>
    public List<FixtureView> YourCupFixtures(long clubId)
    {
        var c = Require();
        return _conn.Rows<CupMatchRow>("""
            SELECT f.id AS Id, f.round AS Round, f.date AS Date, f.home_club_id AS HomeId, h.name AS Home,
                   f.away_club_id AS AwayId, a.name AS Away, f.home_goals AS HomeGoals, f.away_goals AS AwayGoals,
                   f.played_by AS PlayedBy, f.cup AS Cup, f.cup_round AS CupRound, f.leg AS Leg,
                   f.pens_home AS PensHome, f.pens_away AS PensAway
            FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE (f.season IN @s OR f.season = @next AND f.home_goals IS NULL)
              AND f.cup IS NOT NULL AND (f.home_club_id = @clubId OR f.away_club_id = @clubId)
            ORDER BY f.date, f.id
            """, new { s = MySeasons(c), next = MySeasons(c).Max() + 1, clubId })
            .Select(f => CupMatch(
                new FixtureView(f.Id, (int)f.Round, f.Date, f.HomeId, f.Home, f.AwayId, f.Away,
                    (int?)f.HomeGoals, (int?)f.AwayGoals, f.PlayedBy, true, null, f.Cup, WorldCalendar.Cup, null,
                    CupBadge.Kind, CupBadge.IdOf(f.Cup), (int?)f.PensHome, (int?)f.PensAway),
                f.Cup, f.CupRound, f.Leg))
            .ToList();
    }

    sealed record CupMatchRow(long Id, long Round, string Date, long HomeId, string Home, long AwayId, string Away,
                              long? HomeGoals, long? AwayGoals, string? PlayedBy, string Cup, string CupRound, long? Leg,
                              long? PensHome = null, long? PensAway = null);

    /// <param name="Phase">
    /// The part of the season a league match belongs to — an Apertura, a split's championship
    /// group — which is the stage of a league as a round is of a cup, and is what keeps one
    /// tournament's round 1 apart from the other's.
    /// </param>
    sealed record FixtureRow(long Id, long Round, string Date, long HomeId, string Home, long AwayId, string Away, long? HomeGoals, long? AwayGoals,
                             string? PlayedBy, long? CompetitionId = null, string? Competition = null,
                             string? Cup = null, string? CupRound = null, long? Leg = null,
                             long? PensHome = null, long? PensAway = null, string? Phase = null)
    {
        public FixtureView View(long? yours) => new(Id, (int)Round, Date, HomeId, Home, AwayId, Away, (int?)HomeGoals, (int?)AwayGoals, PlayedBy,
            HomeId == yours || AwayId == yours, CompetitionId, Competition, Cup == null ? "league" : WorldCalendar.Cup, Cup == null ? Phase : null,
            Cup == null ? CompetitionId == null ? null : "competitions" : CupBadge.Kind,
            Cup == null ? CompetitionId : CupBadge.IdOf(Cup), (int?)PensHome, (int?)PensAway);
    }

    // SQLite gives every whole number back as a long, so the row is read as longs and narrowed here
    sealed record MatchStatsRow(double HomePossession, long HomeShots, long AwayShots, long HomeOnTarget, long AwayOnTarget,
                                long HomeCorners, long AwayCorners, long HomeFouls, long AwayFouls, double HomeXg, double AwayXg)
    {
        public MatchStatsView View() => new(HomePossession, (int)HomeShots, (int)AwayShots, (int)HomeOnTarget, (int)AwayOnTarget,
            (int)HomeCorners, (int)AwayCorners, (int)HomeFouls, (int)AwayFouls, HomeXg, AwayXg);
    }

    sealed record LineRow(long PlayerId, string Name, long ClubId, long Position, long Started, long MinuteOn, long MinuteOff, long Goals,
                          long Assists, long Yellow, long Red, long Injured, double? Rating);

    /// <summary>One fixture as the screens name it: a cup tie or a European night by its cup and round.</summary>
    FixtureView NamedFixture(long fixtureId)
    {
        var f = FixtureRowOf(fixtureId);
        var yours = MyClub(Require());
        return f.Cup == null ? f.View(yours) : CupMatch(f.View(yours), f.Cup, f.CupRound, f.Leg);
    }

    FixtureRow FixtureRowOf(long fixtureId) =>
        _conn.Rows<FixtureRow>("""
            SELECT f.id AS Id, f.round AS Round, f.date AS Date, f.home_club_id AS HomeId, h.name AS Home, f.away_club_id AS AwayId, a.name AS Away,
                   f.home_goals AS HomeGoals, f.away_goals AS AwayGoals, f.played_by AS PlayedBy,
                   f.competition_id AS CompetitionId, comp.name AS Competition, f.cup AS Cup, f.cup_round AS CupRound, f.leg AS Leg,
                   f.pens_home AS PensHome, f.pens_away AS PensAway, f.phase AS Phase
            FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
                           LEFT JOIN competition comp ON comp.id = f.competition_id
            WHERE f.id = @fixtureId
            """, new { fixtureId }).FirstOrDefault() ?? throw new KeyNotFoundException($"no fixture {fixtureId}");

    public MatchView Match(long fixtureId)
    {
        var c = Require();
        var f = FixtureRowOf(fixtureId);
        var named = f.Cup == null ? f.View(MyClub(c)) : CupMatch(f.View(MyClub(c)), f.Cup, f.CupRound, f.Leg);
        // the country you manage plays its qualifiers as fixtures too, and they are yours to play
        if (c.NationClubId is { } nation && (f.HomeId == nation || f.AwayId == nation)) named = named with { Yours = true };
        var goals = _conn.Rows<(long Minute, long Club, string? Scorer, string? Assist)>("""
            SELECT g.minute, g.club_id, s.name, a.name FROM fixture_goal g
            LEFT JOIN player s ON s.id = g.player_id LEFT JOIN player a ON a.id = g.assist_id
            WHERE g.fixture_id = @fixtureId ORDER BY g.minute
            """, new { fixtureId }).Select(g => new GoalView((int)g.Minute, g.Club, g.Scorer, g.Assist)).ToList();
        var lines = _conn.Rows<LineRow>("""
            SELECT m.player_id AS PlayerId, p.name AS Name, m.club_id AS ClubId, m.position AS Position, m.started AS Started, m.minute_on AS MinuteOn,
                   m.minute_off AS MinuteOff, m.goals AS Goals, m.assists AS Assists, m.yellow AS Yellow, m.red AS Red, m.injured AS Injured, m.rating AS Rating
            FROM player_match m JOIN player p ON p.id = m.player_id WHERE m.fixture_id = @fixtureId ORDER BY m.started DESC, m.minute_on, m.position
            """, new { fixtureId }).Select(l => new PlayerLineView(l.PlayerId, l.Name, l.ClubId, Positions.Names[l.Position], l.Started != 0, (int)l.MinuteOn,
                (int)l.MinuteOff, (int)l.Goals, (int)l.Assists, (int)l.Yellow, (int)l.Red, l.Injured != 0, l.Rating)).ToList();
        var events = _conn.Rows<(long Minute, string Kind, long Club, string Player, string? Other)>("""
            SELECT e.minute, e.kind, e.club_id, p.name, o.name FROM match_event e JOIN player p ON p.id = e.player_id
            LEFT JOIN player o ON o.id = e.other_id WHERE e.fixture_id = @fixtureId ORDER BY e.minute
            """, new { fixtureId }).Select(e => new EventView((int)e.Minute, e.Kind, e.Club, e.Player, e.Other)).ToList();
        double? hs = null, aws = null;
        if (f.HomeGoals == null)
        {
            // before the match: how the two XIs compare
            // a country's side is its call-ups, not a squad of a club's (it has no players of its own)
            var countries = NationsAmong([f.HomeId, f.AwayId]).ToHashSet();
            List<SquadPlayer> SideFor(long team) => countries.Contains(team) ? NationalSquadOn(team, c.Date) : Squad(team, c.Date);
            hs = Math.Round(LineupOf(f.HomeId, SideFor(f.HomeId)).Strength, 1);
            aws = Math.Round(LineupOf(f.AwayId, SideFor(f.AwayId)).Strength, 1);
        }
        var stats = _conn.Rows<MatchStatsRow>("""
            SELECT home_possession AS HomePossession, home_shots AS HomeShots, away_shots AS AwayShots, home_on_target AS HomeOnTarget,
                   away_on_target AS AwayOnTarget, home_corners AS HomeCorners, away_corners AS AwayCorners, home_fouls AS HomeFouls,
                   away_fouls AS AwayFouls, home_xg AS HomeXg, away_xg AS AwayXg
            FROM match_stats WHERE fixture_id = @fixtureId
            """, new { fixtureId }).FirstOrDefault()?.View();
        // what it meant beyond the score, for your side (docs/history.md)
        var notes = MyClub(c) is { } own && (f.HomeId == own || f.AwayId == own) ? NotesOf(fixtureId, own) : [];
        return new MatchView(named, goals, hs, aws, lines, events, stats, ManagerOf(f.HomeId), ManagerOf(f.AwayId), notes);
    }

    /// <summary>The league table: points, goal difference, goals scored, then name.</summary>
    /// <param name="competitionId">The league to count; your own when not given.</param>
    /// <param name="regularOnly">
    /// Only the first phase, for a league that splits: the table the split itself is made from.
    /// Once a league has split, its table is each group's own, best group first, with whatever the
    /// clubs carried in (CareerGame.Phases).
    /// </param>
    /// <param name="phase">
    /// One tournament of a league played in tournaments (an Apertura, a Clausura): its own table.
    /// Without it the table is the season's, over every tournament, which is what promotion and
    /// relegation read.
    /// </param>
    /// <param name="season">The season to read, or the one being played when none is given.</param>
    public List<StandingRow> Table(long? competitionId = null, bool regularOnly = false, string? phase = null, int? season = null)
    {
        var c = Current;
        if (c == null) return [];
        var competition = competitionId ?? c.CompetitionId;
        var year = season ?? (competition == c.CompetitionId ? YourSeason(c) : (int)c.Season);
        var carry = regularOnly ? [] : CarryOf(competition, year);
        // one group's own table still counts what its clubs brought into it
        if (phase != null)
            carry = carry.Where(k => k.Value.Phase == phase).ToDictionary(k => k.Key, k => k.Value);
        var rows = new Dictionary<long, (string Club, int P, int W, int D, int L, int GF, int GA, List<char> Form)>();
        // a tournament played in zones keeps its matches under its zones' phases and its own: its
        // table is all of them, and a zone's is the zone's clubs over all of them, the matches they
        // played against the other zones included (TournamentZones)
        var zoned = phase != null ? ZonedPhase(competition, phase) : null;
        var fixtures = _conn.Rows<(long Home, string HomeName, long Away, string AwayName, long? Hg, long? Ag, string? Phase)>($"""
            SELECT f.home_club_id, h.name, f.away_club_id, a.name, f.home_goals, f.away_goals, f.phase
            FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE f.season = @s AND f.competition_id = @competition
              {(zoned != null ? "AND (f.phase = @tournament OR f.phase LIKE @inZone)" : phase != null ? "AND f.phase = @phase" : "")}
            ORDER BY f.date, f.id
            """, new { s = year, competition, phase, tournament = zoned?.Tournament,
                       inZone = zoned?.Tournament + TournamentZones.Separator + "%" });
        var zoneClubs = zoned?.Zone == null ? null
            : fixtures.Where(f => f.Phase == phase).SelectMany(f => new[] { f.Home, f.Away }).ToHashSet();
        // Once the league has split, a club in a group counts what it carried in plus its group's
        // matches. A club in no group — one the groups don't reach, or one playing in a group of
        // the league below — keeps the record the regular phase left it with. The two are counted
        // a club at a time, because a regular match is one club's history and the other's table.
        var split = carry.Count > 0;
        // the phase each club opened its season in, and the order the league's phases come in.
        // A league that opens in groups has a name on its first matches too, so a phase cannot be
        // read as "the second one" merely by having a name: Moldova's Liga 1 opens in Group A and
        // Group B and goes on into a Relegation Group.
        var opens = new Dictionary<long, string?>();
        var order = new Dictionary<string, int>();
        var started = new HashSet<string>();
        foreach (var f in fixtures)
        {
            opens.TryAdd(f.Home, f.Phase);
            opens.TryAdd(f.Away, f.Phase);
            if (f.Phase is { } named)
            {
                if (!order.ContainsKey(named)) order[named] = order.Count + 1;
                if (f.Hg != null) started.Add(named);
            }
        }
        // the first phase alone: the table the split is made from, whether it was one table or
        // the groups a league like Liga 1 opens in
        if (regularOnly)
        {
            // a league played in stages names its first stage's phases itself. Read off the clubs
            // instead, a club borrowed from another league opens its season here in the group that
            // took it: Liga 1's clubs open their Super Liga matches in its relegation group, which
            // would then count as the Super Liga's regular season.
            var stages = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition) is { } staged
                ? SeasonStages.Of(staged.League) : [];
            var opening = stages.Count > 1
                ? StagePhases(stages[0], 0).OfType<string>().ToHashSet()
                : opens.Values.Where(p => p != null).Select(p => p!).ToHashSet();
            fixtures = fixtures.Where(f => f.Phase == null || opening.Contains(f.Phase)).ToList();
        }

        // The table a club stands on now. A group it carried a record into is its table from the
        // moment it was drawn; a group that starts from nothing is not a table until it kicks
        // off, so until then the club is still read on the phase it last played. A club no group
        // reaches — one playing its second phase in a group of the league below — keeps the
        // record the phase it last played left it with.
        var zero = new PhaseRecord(0, 0, 0, 0, 0, 0, 0);
        var stands = new Dictionary<long, (string? Phase, int Ordinal, PhaseRecord Carried)>();
        (string? Phase, int Ordinal, PhaseRecord Carried) Stands(long club)
        {
            if (stands.TryGetValue(club, out var had)) return had;
            var has = carry.TryGetValue(club, out var k);
            var on = phase != null ? (has ? k : (phase, 1, zero))
                : has && (k.Carried.Played > 0 || started.Contains(k.Phase)) ? k
                : (opens.GetValueOrDefault(club), opens.GetValueOrDefault(club) is { } o ? order.GetValueOrDefault(o) : 0, zero);
            stands[club] = on;
            return on;
        }

        foreach (var f in fixtures)
        {
            rows.TryAdd(f.Home, (f.HomeName, 0, 0, 0, 0, 0, 0, []));
            rows.TryAdd(f.Away, (f.AwayName, 0, 0, 0, 0, 0, 0, []));
            if (f.Hg is not { } hg || f.Ag is not { } ag) continue;
            if (Counts(f.Home)) Add(f.Home, (int)hg, (int)ag);
            if (Counts(f.Away)) Add(f.Away, (int)ag, (int)hg);
            continue;

            // asked for one group, every match fetched is that group's; over the whole league, a
            // club counts the matches of the phase it stands on and no others
            bool Counts(long club) => !split || phase != null || f.Phase == Stands(club).Phase;
        }
        // a club whose group is in another league's competition still belongs to its own table
        foreach (var club in carry.Keys.Where(k => !rows.ContainsKey(k)))
            rows[club] = (ClubName(club), 0, 0, 0, 0, 0, 0, []);
        if (zoneClubs != null)
            foreach (var club in rows.Keys.Where(k => !zoneClubs.Contains(k)).ToList())
                rows.Remove(club);

        var counted = rows.Select(r =>
        {
            var carried = Stands(r.Key);
            var v = r.Value;
            return (Id: r.Key, v.Club, carried.Phase, carried.Ordinal, v.Form,
                P: v.P + carried.Carried.Played, W: v.W + carried.Carried.Won, D: v.D + carried.Carried.Drawn,
                L: v.L + carried.Carried.Lost, GF: v.GF + carried.Carried.GoalsFor, GA: v.GA + carried.Carried.GoalsAgainst,
                Pts: v.W * 3 + v.D + carried.Carried.Points);
        });
        return counted
            .OrderBy(x => x.Ordinal == 0 ? int.MaxValue : x.Ordinal)
            .ThenByDescending(x => x.Pts).ThenByDescending(x => x.GF - x.GA).ThenByDescending(x => x.GF)
            .ThenBy(x => x.Club, StringComparer.OrdinalIgnoreCase)
            // the group a row belongs to is the table it is read from. A league played in stages
            // reads each group's, whether it opened in them or split into them later. A league
            // played in tournaments has one table over all of them — nothing carries between an
            // Apertura and a Clausura — so over the whole season its rows belong to no group:
            // heading that table "Clausura" would name it after half of itself. Asked for one
            // tournament, the table is that tournament's own and says so.
            .Select((x, i) => new StandingRow(i + 1, x.Id, x.Club, x.P, x.W, x.D, x.L, x.GF, x.GA, x.Pts,
                new string(x.Form.TakeLast(5).ToArray()), x.Id == MyClub(c),
                phase == null && InTournaments(competition) ? null : x.Phase))
            .ToList();

        void Add(long club, int scored, int conceded)
        {
            var r = rows[club];
            var result = scored > conceded ? 'W' : scored == conceded ? 'D' : 'L';
            r.Form.Add(result);
            rows[club] = (r.Club, r.P + 1, r.W + (result == 'W' ? 1 : 0), r.D + (result == 'D' ? 1 : 0), r.L + (result == 'L' ? 1 : 0),
                r.GF + scored, r.GA + conceded, r.Form);
        }
    }

    /// <summary>
    /// Whether a league plays its season as two tournaments over the same clubs (an Apertura and a
    /// Clausura, Ecuador's two etapas). Their fixtures carry the tournament's name, as a group's
    /// do, but they are halves of one table rather than tables of their own.
    /// </summary>
    /// <summary>
    /// What a phase is in a league whose tournaments are played in zones: the tournament, and the
    /// zone when it is one. Null for any other league, or a phase that is neither.
    /// </summary>
    internal (string Tournament, string? Zone)? ZonedPhase(long competitionId, string phase) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId) is { } league
            ? TournamentZones.Read(league.League, phase)
            : null;

    bool InTournaments(long competitionId) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId)?.League.Phases
            is { Kind: PhaseKinds.Tournaments, Tournaments.Count: > 0 };

    public List<ScorerRow> Scorers(int limit = 50) =>
        Leaders(limit: 5000).Where(l => l.Goals > 0 || l.Assists > 0).OrderByDescending(l => l.Goals).ThenByDescending(l => l.Assists).Take(limit)
            .Select(l => new ScorerRow(l.PlayerId, l.Player, l.Club, l.Goals, l.Assists)).ToList();

    sealed record LeaderRowDb(long PlayerId, string Player, long ClubId, string Club, long Position, long Apps, long Minutes, long Goals, long Assists,
                              long Yellow, long Red, double? Rating);

    /// <summary>
    /// Every player of a league's season: appearances, minutes, goals, assists, cards, mean rating,
    /// from that league's matches alone. A cup tie or a European night is another competition's
    /// record, so it is not counted here — the screens that show these are a league's own.
    /// </summary>
    public List<LeaderRow> Leaders(int limit = 300, long? competitionId = null, int? season = null)
    {
        var c = Require();
        return _conn.Rows<LeaderRowDb>("""
            SELECT m.player_id AS PlayerId, p.name AS Player, m.club_id AS ClubId, cl.name AS Club, p.registered_position AS Position,
                   count(*) AS Apps, sum(m.minute_off - m.minute_on) AS Minutes, sum(m.goals) AS Goals, sum(m.assists) AS Assists,
                   sum(m.yellow) AS Yellow, sum(m.red) AS Red, round(avg(m.rating), 2) AS Rating
            FROM player_match m JOIN fixture f ON f.id = m.fixture_id JOIN player p ON p.id = m.player_id JOIN club cl ON cl.id = m.club_id
            WHERE f.season = @s AND f.competition_id = @competition GROUP BY m.player_id, m.club_id ORDER BY Rating DESC LIMIT @limit
            """, new { s = season ?? (competitionId is null || competitionId == c.CompetitionId ? YourSeason(c) : (int)c.Season), competition = competitionId ?? c.CompetitionId, limit }).Select(l => new LeaderRow(l.PlayerId, l.Player, l.ClubId, l.Club, Positions.Names[l.Position], (int)l.Apps,
                (int)l.Minutes, (int)l.Goals, (int)l.Assists, (int)l.Yellow, (int)l.Red, l.Rating)).ToList();
    }

    internal sealed record SeasonLine(int Apps, int Starts, int Minutes, int Goals, int Assists, int Yellow, int Red, double? Rating);

    sealed record SeasonLineDb(long PlayerId, long Apps, long Starts, long Minutes, long Goals, long Assists, long Yellow, long Red, double? Rating);

    /// <summary>Each player's season so far.</summary>
    /// <summary>
    /// What each player has done this season. <paramref name="players"/> narrows it to the ones
    /// actually wanted, and all but one screen wants a squad rather than the world: the world
    /// plays every league, so a season is millions of appearances, and adding them all up to read
    /// twenty of them took over a second — on every screen that drew a squad row.
    /// </summary>
    Dictionary<long, SeasonLine> SeasonStats(long season, IReadOnlyCollection<long>? players = null)
    {
        // every player's season as it was added up match by match (player_season): the whole world,
        // not just your league, whose rows alone player_match keeps in full
        if (players is { Count: > 0 })
        {
            var kept = players.Chunk(2000).SelectMany(ids => _conn.Rows<SeasonLineDb>("""
                SELECT player_id AS PlayerId, sum(apps) AS Apps, sum(starts) AS Starts, sum(minutes) AS Minutes, sum(goals) AS Goals,
                       sum(assists) AS Assists, sum(yellow) AS Yellow, sum(red) AS Red,
                       CASE WHEN sum(rated) > 0 THEN round(sum(rating_sum) / sum(rated), 2) END AS Rating
                FROM player_season WHERE season = @season AND player_id IN @ids GROUP BY player_id
                """, new { season, ids })).ToList();
            if (kept.Count > 0)
                return kept.ToDictionary(s => s.PlayerId, s => new SeasonLine((int)s.Apps, (int)s.Starts, (int)s.Minutes, (int)s.Goals,
                    (int)s.Assists, (int)s.Yellow, (int)s.Red, s.Rating));
        }
        var rows = players == null
            ? _conn.Rows<SeasonLineDb>($"""
                SELECT {SeasonLineColumns}
                FROM player_match m JOIN fixture f ON f.id = m.fixture_id WHERE f.season = @season AND {NotFriendly("f")} GROUP BY m.player_id
                """, new { season })
            // from the players in, not from the season's matches in: the index on player_match's
            // player_id then reads a few hundred rows instead of six million. CROSS JOIN is what
            // holds that order — left to itself SQLite starts at the season's 75,000 fixtures and
            // probes the match table once per fixture per player, which took a second and a half
            : players.Count == 0 ? []
            : _conn.Rows<SeasonLineDb>($"""
                SELECT {SeasonLineColumns}
                FROM player_match m CROSS JOIN fixture f ON f.id = m.fixture_id
                WHERE m.player_id IN @players AND f.season = @season AND {NotFriendly("f")} GROUP BY m.player_id
                """, new { season, players });
        return rows.ToDictionary(s => s.PlayerId, s => new SeasonLine((int)s.Apps, (int)s.Starts, (int)s.Minutes, (int)s.Goals, (int)s.Assists,
            (int)s.Yellow, (int)s.Red, s.Rating));
    }

    /// <summary>
    /// The season a club is in, or last played: yours by the career's year, any other by its own
    /// matches — a Spanish club's 2026/27 is season 2026 while a Georgian club is already on 2027.
    /// </summary>
    internal long ClubSeason(long? clubId)
    {
        var c = Require();
        if (clubId is not { } club || club == MyClub(c)) return YourSeason(c);
        return _conn.ExecuteScalar<long?>("SELECT max(season) FROM player_season WHERE club_id = @club", new { club }) ?? YourSeason(c);
    }

    const string SeasonLineColumns =
        """
        m.player_id AS PlayerId, count(*) AS Apps, sum(m.started) AS Starts, sum(m.minute_off - m.minute_on) AS Minutes, sum(m.goals) AS Goals,
        sum(m.assists) AS Assists, sum(m.yellow) AS Yellow, sum(m.red) AS Red, round(avg(m.rating), 2) AS Rating
        """;
}
