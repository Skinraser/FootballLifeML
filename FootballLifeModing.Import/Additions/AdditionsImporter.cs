using System.Globalization;
using System.Text.Json.Serialization;
using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Import.Additions;

/// <summary>What an additions file would add: a club (with its squad) or a player, and where it stands.</summary>
/// <param name="ExistingId">The database's player of the same name and birth date, who can be moved to the club instead.</param>
public sealed record PlannedPlayer(string Key, string Name, string BirthDate, string Position, string Nationality, int Age, string Status, string? Problem,
                                   long? ExistingId = null);

public sealed record PlannedClub(string Key, string Name, string Status, string? Problem, List<string> Sources, List<PlannedPlayer> Players, long? AddedId = null);

public sealed record PlannedSquad(string Club, long? ClubId, string? Problem, List<string> Sources, List<PlannedPlayer> Players);

/// <param name="New">The league isn't in the database yet; accepting a club or a move creates it.</param>
/// <param name="Moves">Clubs of the database that move into this league (a club's Problem says where it is now).</param>
public sealed record PlannedLeague(string League, int Level, int RealClubs, long ClubsInData, string? Problem, int EstimateLevel, List<string> Sources,
                                   List<PlannedClub> Clubs, List<PlannedSquad> Squads, bool New = false, List<PlannedClub>? Moves = null);

public sealed record AdditionsPlan(int Country, string Name, string Researched, List<string> Notes, List<PlannedLeague> Leagues)
{
    [JsonIgnore] public IEnumerable<PlannedClub> Clubs => Leagues.SelectMany(l => l.Clubs.Concat(l.Moves ?? []));
    [JsonIgnore] public IEnumerable<PlannedPlayer> Players => Leagues.SelectMany(l => l.Clubs.SelectMany(c => c.Players).Concat(l.Squads.SelectMany(s => s.Players)));
}

/// <summary>Status of a planned club or player.</summary>
public static class AdditionStatus
{
    public const string Pending = "pending";
    public const string Added = "added";
    /// <summary>The database had the player at another club (or free) and he was moved to this one.</summary>
    public const string Moved = "moved";
    public const string Rejected = "rejected";
    /// <summary>The database already has it (a club of that name in the country, a player of that name and birth date).</summary>
    public const string Exists = "exists";
    /// <summary>It can't be added as it is (an unknown league, nationality or position): see the problem.</summary>
    public const string Invalid = "invalid";
}

/// <summary>
/// Reviews and applies additions files (docs/additions.md). Accepting a club adds it with its whole
/// squad; accepting a player adds him to the club the database already has. Every added player
/// gets abilities from <see cref="PlayerEstimate"/> at his league's average level and is marked
/// ratings_estimated. Decisions are kept in the addition table, so a file can be reviewed in parts.
/// </summary>
public static class AdditionsImporter
{
    public const string Origin = "web research";
    public static string SourceOf(int country) => $"web:{country}";

    /// <param name="names">data/nations.csv: a nationality the database has no nation for yet is still
    /// valid when it's there, and the nation is created when a player of it is added.</param>
    public static AdditionsPlan Plan(WorldDb db, AdditionsFile file, IReadOnlyCollection<NationName>? names = null)
    {
        var source = SourceOf(file.Country);
        var conn = db.Connection;
        var decided = conn.Query<(string Item, string Decision, long? EntityId)>("SELECT item, decision, entity_id FROM addition WHERE source = @source", new { source })
            .ToDictionary(d => d.Item);
        var decisions = decided.ToDictionary(d => d.Key, d => d.Value.Decision);
        var nationId = conn.ExecuteScalar<long?>("SELECT id FROM nation WHERE game_id = @g", new { g = file.Country });
        var nations = conn.Query<(long Id, string Name)>("SELECT id, name FROM nation").ToDictionary(n => n.Name, n => n.Id, StringComparer.OrdinalIgnoreCase);
        var clubs = conn.Query<(long Id, string Name)>("SELECT id, name FROM club WHERE nation_id = @nationId", new { nationId })
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        var leagueOf = conn.Query<(long Id, string? League, long? LeagueId)>("""
                SELECT c.id, co.source_name, c.competition_id FROM club c LEFT JOIN competition co ON co.id = c.competition_id WHERE c.nation_id = @nationId
                """, new { nationId })
            .ToDictionary(c => c.Id);
        var creatable = Creatable(names, nations);
        var existing = ExistingPlayers(conn, file);
        var today = DateOnly.FromDateTime(DateTime.Today);

        PlannedPlayer PlanPlayer(string club, PlayerAddition p, bool own = false)
        {
            var key = PlayerKey(club, p);
            var birth = BirthDate(p.BirthDate);
            string? problem = null;
            if (birth == null) problem = $"birth date '{p.BirthDate}' isn't yyyy-mm-dd or yyyy";
            else if (!Schemas.Positions.Contains(p.Position) && !PositionSpread.IsGroup(p.Position))
                problem = $"position '{p.Position}' isn't one of {string.Join(" ", Schemas.Positions)}, or DF MF FW when only the group is known";
            else if (p.Nationality.Length > 0 && !nations.ContainsKey(p.Nationality) && !creatable.ContainsKey(p.Nationality))
                problem = $"nationality '{p.Nationality}' isn't a nation in the database or data/nations.csv";
            // a bare year can only match on the year
            var match = birth == null ? null : p.BirthDate.Length == 4 ? p.BirthDate : birth;
            var hit = match != null && existing.TryGetValue((p.Name.ToLowerInvariant(), match), out var f) ? f : ((long Id, string? Club, string? Nation)?)null;
            var status = decisions.TryGetValue(key, out var d) ? d
                : problem != null ? AdditionStatus.Invalid
                : hit != null ? AdditionStatus.Exists
                : AdditionStatus.Pending;
            long? existingId = null;
            if (status == AdditionStatus.Exists && hit is { } found)
            {
                problem = (found.Club == null ? "in the database as a free agent" : $"in the database at {found.Club}")
                          + (own && found.Nation != null ? $" ({found.Nation})" : "");
                // someone already at this very club has nothing to move; a country's own player
                // may still need its nationality
                if (!string.Equals(found.Club, club, StringComparison.OrdinalIgnoreCase)
                    || own && !string.Equals(found.Nation, p.Nationality, StringComparison.OrdinalIgnoreCase)) existingId = found.Id;
                else if (own) problem += ", nothing to change";
            }
            var age = birth == null ? 0 : PlayerItem.AgeAt(birth, today);
            return new PlannedPlayer(key, p.Name, p.BirthDate, p.Position, p.Nationality, age, status, problem, existingId);
        }

        var leagues = new List<PlannedLeague>();
        foreach (var l in file.Leagues)
        {
            var competitionId = conn.ExecuteScalar<long?>("SELECT id FROM competition WHERE nation_id = @nationId AND source_name = @name",
                new { nationId, name = l.League });
            var inData = competitionId == null ? 0 : conn.ExecuteScalar<long>("SELECT count(*) FROM club WHERE competition_id = @competitionId", new { competitionId });
            string? leagueProblem = nationId == null ? $"country {file.Country} isn't in the database"
                : competitionId == null && !l.New ? $"'{l.League}' isn't a league of {file.Name} in the database" : null;

            var planned = l.MissingClubs.Select(c =>
            {
                var key = ClubKey(l.League, c.Name);
                var status = decisions.TryGetValue(key, out var d) ? d
                    : leagueProblem != null ? AdditionStatus.Invalid
                    : clubs.ContainsKey(c.Name) ? AdditionStatus.Exists
                    : AdditionStatus.Pending;
                return new PlannedClub(key, c.Name, status, leagueProblem ?? (status == AdditionStatus.Exists ? "a club of this name is already in the country" : null),
                    c.Sources, c.Players.Select(p => PlanPlayer(c.Name, p)).ToList(),
                    status == AdditionStatus.Added && decided.TryGetValue(key, out var a) ? a.EntityId : null);
            }).ToList();

            var squads = l.SquadAdditions.Select(s =>
            {
                long? clubId = clubs.TryGetValue(s.Club, out var id) ? id : null;
                var players = s.Players.Select(p => PlanPlayer(s.Club, p)).ToList();
                if (clubId == null) players = players.Select(p => p.Status == AdditionStatus.Pending ? p with { Status = AdditionStatus.Invalid, Problem = "the club isn't in the database" } : p).ToList();
                return new PlannedSquad(s.Club, clubId, clubId == null ? $"'{s.Club}' isn't a club of {file.Name} in the database" : null, s.Sources, players);
            }).ToList();

            var moves = l.MovedClubs.Select(m =>
            {
                var key = MoveKey(l.League, m.Club);
                long? clubId = clubs.TryGetValue(m.Club, out var id) ? id : null;
                var now = clubId is { } c ? leagueOf[c] : default;
                var status = decisions.TryGetValue(key, out var d) ? d
                    : leagueProblem != null || clubId == null ? AdditionStatus.Invalid
                    : competitionId != null && now.LeagueId == competitionId ? AdditionStatus.Exists
                    : AdditionStatus.Pending;
                var problem = leagueProblem
                    ?? (clubId == null ? $"'{m.Club}' isn't a club of {file.Name} in the database"
                        : status == AdditionStatus.Exists ? "already in this league"
                        : status == AdditionStatus.Pending ? (now.League == null ? "in no league now" : $"in {now.League} now")
                        : null);
                return new PlannedClub(key, m.Club, status, problem, m.Sources, [], clubId);
            }).ToList();

            // the rated players the file finds elsewhere in the database (free agents, mostly) are
            // this league's own: a league new to the database has nobody else to go by
            var found = planned.SelectMany(c => c.Players).Concat(squads.SelectMany(s => s.Players))
                .Where(p => p.Status == AdditionStatus.Exists && p.ExistingId != null).Select(p => p.ExistingId!.Value).ToList();
            leagues.Add(new PlannedLeague(l.League, l.Level, l.RealClubs, inData, leagueProblem, EstimateLevel(conn, competitionId, l.Level, found), l.Sources,
                planned, squads, l.New && competitionId == null, moves));
        }
        if (file.Players.Count > 0)
        {
            // the country's own players, one squad a club (free agents together), listed as a league
            // of their own so the screen shows them like any other squad
            var anywhere = ClubsAnywhere(conn);
            var squads = file.Players.GroupBy(p => p.Club ?? "").Select(g =>
            {
                var club = g.Key;
                var (clubId, clubProblem) = club.Length == 0 ? (null, null) : ResolveClub(anywhere, club);
                var players = g.Select(p => PlanPlayer(club.Length == 0 ? NoClub : club, p, own: true)).ToList();
                if (clubProblem != null) players = players.Select(p => p.Status == AdditionStatus.Pending ? p with { Status = AdditionStatus.Invalid, Problem = clubProblem } : p).ToList();
                return new PlannedSquad(club.Length == 0 ? NoClub : club, clubId, clubProblem, g.SelectMany(p => p.Sources).Distinct().Take(3).ToList(), players);
            }).ToList();
            leagues.Add(new PlannedLeague(OwnPlayers, 0, 0, 0, null, file.FreeAgentLevel ?? FreeAgentDefaultLevel, [], [], squads));
        }
        return new AdditionsPlan(file.Country, file.Name, file.Researched, file.Notes, leagues);
    }

    /// <summary>How the screen names a file's own players (<see cref="AdditionsFile.Players"/>) and those of them without a club.</summary>
    public const string OwnPlayers = "Players of the country";
    public const string NoClub = "Free agents";
    /// <summary>A free agent of a small nation, as the game file's own free agents of the Caribbean go (Anguilla's average 57).</summary>
    const int FreeAgentDefaultLevel = 57;

    static Dictionary<string, NationName> Creatable(IReadOnlyCollection<NationName>? names, Dictionary<string, long> nations) =>
        (names ?? []).Where(n => !nations.ContainsKey(n.Name)).GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Clubs (not national teams) of every country, by name, with their league.</summary>
    static ILookup<string, (long Id, long? LeagueId)> ClubsAnywhere(SqliteConnection conn, SqliteTransaction? tx = null) =>
        conn.Query<(long Id, string Name, long? LeagueId)>("SELECT id, name, competition_id FROM club WHERE coalesce(kind, 0) = 0", transaction: tx)
            .ToLookup(c => c.Name, c => (c.Id, c.LeagueId), StringComparer.OrdinalIgnoreCase);

    static (long? Id, string? Problem) ResolveClub(ILookup<string, (long Id, long? LeagueId)> anywhere, string club) =>
        anywhere[club].ToList() switch
        {
            [] => (null, $"'{club}' isn't a club in the database"),
            [var one] => (one.Id, null),
            _ => (null, $"there are several clubs called '{club}' in the database"),
        };

    /// <summary>
    /// Adds the chosen clubs (each with its whole squad) and players, and moves the chosen players
    /// the database already has elsewhere to their club (a logged edit, so it can be undone).
    /// Keys that can't be acted on are skipped. One transaction: all or nothing.
    /// </summary>
    public static (int Clubs, int Players, int Moved) Apply(WorldDb db, AdditionsFile file, IReadOnlyCollection<string> keys,
                                                            IReadOnlyCollection<NationName>? names = null)
    {
        var plan = Plan(db, file, names);
        var wanted = keys.ToHashSet();
        var conn = db.Connection;
        var source = SourceOf(file.Country);
        var nations = conn.Query<(long Id, string Name)>("SELECT id, name FROM nation").ToDictionary(n => n.Name, n => n.Id, StringComparer.OrdinalIgnoreCase);
        var creatable = Creatable(names, nations);
        var at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        int clubsAdded = 0, playersAdded = 0, playersMoved = 0, clubsMoved = 0;

        using var tx = conn.BeginTransaction();
        // a nation the database doesn't have yet (one with no player in the game file) comes in
        // with its first player, from data/nations.csv
        long? NationOf(string name)
        {
            if (nations.TryGetValue(name, out var id)) return id;
            if (!creatable.TryGetValue(name, out var n)) return null;
            id = db.Insert(Schemas.Nation, new Dictionary<string, object?>
            {
                ["name"] = n.Name, ["code"] = n.Code, ["confederation"] = (long)n.Confederation, ["game_id"] = (long)n.GameId,
            }, tx);
            Record(conn, tx, source, $"nation:{n.Name}", "nation", id, at);
            return nations[n.Name] = id;
        }
        var nationId = conn.ExecuteScalar<long?>("SELECT id FROM nation WHERE game_id = @g", new { g = file.Country }, tx) ?? 0;
        var touched = new HashSet<long>();
        foreach (var (league, plannedLeague) in file.Leagues.Zip(plan.Leagues))
        {
            var competitionId = conn.ExecuteScalar<long?>("SELECT id FROM competition WHERE nation_id = @nationId AND source_name = @name",
                new { nationId, name = league.League }, tx);
            // a new league comes into the database with the first club that is accepted into it
            var wantedHere = plannedLeague.Clubs.Concat(plannedLeague.Moves ?? [])
                .Any(c => wanted.Contains(c.Key) && c.Status == AdditionStatus.Pending);
            if (competitionId == null && league.New && wantedHere)
            {
                competitionId = db.Insert(Schemas.Competition, new Dictionary<string, object?>
                {
                    ["name"] = league.League, ["nation_id"] = nationId, ["source_name"] = league.League,
                }, tx);
                Record(conn, tx, source, LeagueKey(league.League), "competition", competitionId.Value, at);
            }

            foreach (var (club, planned) in league.MissingClubs.Zip(plannedLeague.Clubs))
            {
                long? clubId = planned.AddedId;
                if (wanted.Contains(planned.Key) && planned.Status == AdditionStatus.Pending)
                {
                    clubId = db.Insert(Schemas.Club, new Dictionary<string, object?>
                    {
                        ["name"] = club.Name, ["short_name"] = club.ShortName, ["nation_id"] = nationId,
                        ["competition_id"] = competitionId, ["home_kit"] = club.HomeKit,
                    }, tx);
                    Record(conn, tx, source, planned.Key, "club", clubId.Value, at);
                    clubsAdded++;
                    // the squad comes with the club; players the database has elsewhere only when picked.
                    // Those known only by their group are spread across the squad (PositionSpread)
                    var spread = PositionSpread.Spread(club.Players.Select(Spreadable).ToList());
                    foreach (var (p, pp, i) in club.Players.Zip(planned.Players).Select((x, i) => (x.First, x.Second, i)))
                        if (pp.Status == AdditionStatus.Pending)
                        {
                            AddPlayer(db, tx, source, pp.Key, Placed(p, spread.GetValueOrDefault(i)), clubId.Value, NationOf, plannedLeague.EstimateLevel, at);
                            playersAdded++;
                        }
                }
                if (clubId != null)
                    playersMoved += MovePicked(db, tx, source, planned.Players, wanted, clubId.Value, at);
            }

            // a club the database has elsewhere moves into this league: a logged edit, so it can be undone
            foreach (var planned in plannedLeague.Moves ?? [])
            {
                if (!wanted.Contains(planned.Key) || planned.Status != AdditionStatus.Pending || planned.AddedId is not { } clubId || competitionId == null) continue;
                db.Update(Schemas.Club, clubId, new Dictionary<string, object?> { ["competition_id"] = competitionId }, Origin, tx);
                Record(conn, tx, source, planned.Key, "club", clubId, at, AdditionStatus.Moved);
                clubsMoved++;
            }

            foreach (var (squad, planned) in league.SquadAdditions.Zip(plannedLeague.Squads))
            {
                if (planned.ClubId == null) continue;
                // the club's players already in the database count towards its shape
                var there = SquadOf(conn, tx, planned.ClubId.Value);
                var spread = PositionSpread.Spread(there.Concat(squad.Players.Select(Spreadable)).ToList());
                foreach (var (p, pp, i) in squad.Players.Zip(planned.Players).Select((x, i) => (x.First, x.Second, i)))
                {
                    if (!wanted.Contains(pp.Key) || pp.Status != AdditionStatus.Pending) continue;
                    AddPlayer(db, tx, source, pp.Key, Placed(p, spread.GetValueOrDefault(there.Count + i)), planned.ClubId.Value, NationOf, plannedLeague.EstimateLevel, at);
                    playersAdded++;
                }
                playersMoved += MovePicked(db, tx, source, planned.Players, wanted, planned.ClubId.Value, at);
            }
            if (competitionId != null) touched.Add(competitionId.Value);
        }

        // the country's own players: to the club each names (his league's level) or free; one the
        // database has is moved there and takes this nationality
        if (plan.Leagues.LastOrDefault(l => l.League == OwnPlayers) is { } own)
        {
            var anywhere = ClubsAnywhere(conn, tx);
            var byKey = own.Squads.SelectMany(s => s.Players.Select(p => (Squad: s, Planned: p))).ToDictionary(x => x.Planned.Key);
            foreach (var p in file.Players)
            {
                var (squad, pp) = byKey[PlayerKey(p.Club is { Length: > 0 } c ? c : NoClub, p)];
                if (!wanted.Contains(pp.Key)) continue;
                var leagueId = squad.ClubId is { } cid ? anywhere[squad.Club].First(x => x.Id == cid).LeagueId : null;
                if (pp.Status == AdditionStatus.Pending)
                {
                    var level = squad.ClubId == null ? own.EstimateLevel : EstimateLevel(conn, leagueId, 3, []);
                    var there = squad.ClubId is { } ownClub ? SquadOf(conn, tx, ownClub) : [];
                    var spread = PositionSpread.Spread([.. there, Spreadable(p)]);
                    AddPlayer(db, tx, source, pp.Key, Placed(p, spread.GetValueOrDefault(there.Count)), squad.ClubId, NationOf, level, at);
                    playersAdded++;
                }
                else if (pp.Status == AdditionStatus.Exists && pp.ExistingId is { } existingId)
                {
                    db.Update(Schemas.Player, existingId, new Dictionary<string, object?>
                    {
                        ["club_id"] = squad.ClubId, ["nation_id"] = NationOf(p.Nationality),
                    }, Origin, tx);
                    Record(conn, tx, source, pp.Key, "player", existingId, at, AdditionStatus.Moved);
                    playersMoved++;
                }
                else continue;
                if (leagueId != null) touched.Add(leagueId.Value);
            }
        }
        // the new players' level follows from the rated players now around them (and a move changes those)
        if (playersAdded + playersMoved + clubsMoved > 0)
            EstimatedRatings.Rerate(db, conn.Query<long>("SELECT id FROM club WHERE competition_id IN @touched", new { touched }, tx).ToList(), tx);
        // the group-only players just added were spread already: Respread leaves them alone
        var spreadNow = conn.Query<string>("SELECT item FROM addition WHERE source = @source AND at = @at AND decision = 'added' AND entity = 'player'",
            new { source, at }, tx).ToHashSet();
        var groupKeys = file.Leagues.SelectMany(l => l.MissingClubs.SelectMany(c => c.Players.Select(p => (Club: c.Name, P: p)))
                .Concat(l.SquadAdditions.SelectMany(q => q.Players.Select(p => (Club: q.Club, P: p)))))
            .Concat(file.Players.Select(p => (Club: p.Club is { Length: > 0 } c ? c : NoClub, P: p)))
            .Where(x => PositionSpread.IsGroup(x.P.Position)).Select(x => PlayerKey(x.Club, x.P))
            .Where(spreadNow.Contains).ToList();
        if (groupKeys.Count > 0)
        {
            var doneKey = $"positions_spread:{source}";
            var done = (db.GetMeta(doneKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            db.SetMeta(doneKey, string.Join('\n', done.Union(groupKeys)), tx);
        }
        tx.Commit();
        return (clubsAdded, playersAdded, playersMoved + clubsMoved);
    }

    /// <summary>
    /// Gives the players a file knows only by their group ("DF", "MF", "FW") and that were accepted
    /// before such players were spread (written as CB, CMF or CF then) a position the way a new club
    /// gets them (PositionSpread), and re-estimates their ratings. Each player once; one whose
    /// position has been edited since is left alone. Returns how many were moved.
    /// </summary>
    public static int Respread(WorldDb db, AdditionsFile file)
    {
        var conn = db.Connection;
        var source = SourceOf(file.Country);
        var doneKey = $"positions_spread:{source}";
        var done = (db.GetMeta(doneKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var grouped = file.Leagues.SelectMany(l => l.MissingClubs.SelectMany(c => c.Players.Select(p => (Club: c.Name, P: p)))
                .Concat(l.SquadAdditions.SelectMany(q => q.Players.Select(p => (Club: q.Club, P: p)))))
            .Concat(file.Players.Select(p => (Club: p.Club is { Length: > 0 } c ? c : NoClub, P: p)))
            .Where(x => PositionSpread.IsGroup(x.P.Position))
            .Select(x => (Key: PlayerKey(x.Club, x.P), x.P))
            .Where(x => !done.Contains(x.Key))
            .ToList();
        if (grouped.Count == 0) return 0;
        var ids = conn.Query<(string Item, long Id)>("SELECT item, entity_id FROM addition WHERE source = @source AND decision = 'added' AND entity_id IS NOT NULL",
            new { source }).GroupBy(x => x.Item).ToDictionary(g => g.Key, g => g.First().Id);
        // a club the file has since renamed ("Berane" for "FK Berane 1920"): its players by name and
        // birth date, when only one accepted player of the country has them
        static string Person(string key) => string.Join('/', key.Split('/').TakeLast(2));
        var byPerson = ids.GroupBy(x => Person(x.Key)).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().Value);
        foreach (var (key, _) in grouped)
            if (!ids.ContainsKey(key) && byPerson.TryGetValue(Person(key), out var id))
                ids[key] = id;
        var edited = conn.Query<long>("SELECT DISTINCT entity_id FROM edit_log WHERE entity = 'player' AND field = 'registered_position' AND undone = 0 AND origin <> @Origin", new { Origin }).ToHashSet();
        // the accepted ones, with the group they really have
        var targets = grouped.Where(x => ids.ContainsKey(x.Key) && !edited.Contains(ids[x.Key]))
            .ToDictionary(x => ids[x.Key], x => x.P);

        var moved = 0;
        var clubs = new HashSet<long>();
        using var tx = conn.BeginTransaction();
        foreach (var club in conn.Query<(long Id, long? Club)>("SELECT id, club_id FROM player WHERE id IN @ids", new { ids = targets.Keys }, tx)
                     .GroupBy(x => x.Club))
        {
            var squad = conn.Query<(long Id, long Position, string Name)>(
                    club.Key is { } cid ? "SELECT id, registered_position, name FROM player WHERE club_id = @cid"
                                        : "SELECT id, registered_position, name FROM player WHERE id IN @ids",
                    new { cid = club.Key, ids = club.Select(x => x.Id) }, tx)
                .ToList();
            // what the file knows of a player steers him (the database's foot and height are estimates)
            var spread = PositionSpread.Spread(squad.Select(x => targets.TryGetValue(x.Id, out var p)
                ? Spreadable(p) : new PositionSpread.Player(Schemas.Positions[(int)x.Position], null, null, x.Name)).ToList());
            foreach (var (i, (main, others)) in spread)
            {
                var changes = new Dictionary<string, object?> { ["registered_position"] = (long)Array.IndexOf(Schemas.Positions, main) };
                foreach (var pos in Schemas.Positions)
                    changes[Schemas.PositionColumn(pos)] = pos == main ? 2L : others.Contains(pos) ? 1L : 0L;
                db.Update(Schemas.Player, squad[i].Id, changes, Origin, tx);
                moved++;
            }
            if (club.Key is { } c) clubs.Add(c);
        }
        if (clubs.Count > 0) EstimatedRatings.Rerate(db, clubs.ToList(), tx);
        // a player not accepted yet is spread when he is
        db.SetMeta(doneKey, string.Join('\n', done.Concat(grouped.Where(x => ids.ContainsKey(x.Key)).Select(x => x.Key))), tx);
        tx.Commit();
        return moved;
    }

    /// <summary>Marks clubs or players as rejected, so they stop showing as pending. Returns how many.</summary>
    public static int Reject(WorldDb db, int country, IReadOnlyCollection<string> keys)
    {
        var at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        using var tx = db.Connection.BeginTransaction();
        var n = keys.Sum(k => db.Connection.Execute("""
            INSERT INTO addition (source, item, decision, at) VALUES (@source, @k, 'rejected', @at)
            ON CONFLICT(source, item) DO NOTHING
            """, new { source = SourceOf(country), k, at }, tx));
        tx.Commit();
        return n;
    }

    /// <summary>Takes back rejections, so the items are pending again.</summary>
    public static int Unreject(WorldDb db, int country, IReadOnlyCollection<string> keys) =>
        keys.Sum(k => db.Connection.Execute("DELETE FROM addition WHERE source = @source AND item = @k AND decision = 'rejected'",
            new { source = SourceOf(country), k }));

    static void AddPlayer(WorldDb db, SqliteTransaction tx, string source, string key, PlayerAddition p, long? clubId,
                          Func<string, long?> nationOf, int level, string at)
    {
        var birth = BirthDate(p.BirthDate)!;
        var age = PlayerItem.AgeAt(birth, DateOnly.FromDateTime(DateTime.Today));
        var (height, weight) = PlayerEstimate.Build(p.Position, p.Height);
        var values = new Dictionary<string, object?>
        {
            ["name"] = p.Name, ["birth_date"] = birth, ["birth_date_approx"] = p.BirthDate.Length == 4 ? 1L : 0L,
            ["nation_id"] = p.Nationality.Length > 0 ? nationOf(p.Nationality) : null, ["club_id"] = clubId, ["ratings_estimated"] = 1L, ["generated"] = p.Generated ? 1L : 0L,
            ["height"] = (long)height, ["weight"] = (long)weight, ["stronger_foot"] = p.Foot == "Left" ? 1L : 0L,
            ["weak_foot_usage"] = 1L, ["weak_foot_accuracy"] = 1L, ["form"] = 4L, ["injury_resistance"] = 1L,
            ["registered_position"] = (long)Array.IndexOf(Schemas.Positions, p.Position),
        };
        foreach (var pos in Schemas.Positions)
            values[Schemas.PositionColumn(pos)] = pos == p.Position ? 2L : p.OtherPositions.Contains(pos) ? 1L : 0L;
        foreach (var (column, value) in PlayerEstimate.Abilities(p.Position, level, age, $"{p.Name}|{birth}")) values[column] = value;
        var id = db.Insert(Schemas.Player, values, tx);
        Record(db.Connection, tx, source, key, "player", id, at);
    }

    /// <summary>Moves the picked players the database has at another club (or free) to this one.</summary>
    static int MovePicked(WorldDb db, SqliteTransaction tx, string source, List<PlannedPlayer> players, HashSet<string> wanted, long clubId, string at)
    {
        var moved = 0;
        foreach (var pp in players.Where(p => p.Status == AdditionStatus.Exists && p.ExistingId != null && wanted.Contains(p.Key)))
        {
            db.Update(Schemas.Player, pp.ExistingId!.Value, new Dictionary<string, object?> { ["club_id"] = clubId }, Origin, tx);
            Record(db.Connection, tx, source, pp.Key, "player", pp.ExistingId.Value, at, AdditionStatus.Moved);
            moved++;
        }
        return moved;
    }

    static void Record(SqliteConnection conn, SqliteTransaction tx, string source, string key, string entity, long id, string at,
                       string decision = AdditionStatus.Added)
    {
        conn.Execute("""
            INSERT INTO addition (source, item, decision, at, entity, entity_id) VALUES (@source, @key, @decision, @at, @entity, @id)
            ON CONFLICT(source, item) DO UPDATE SET decision = excluded.decision, at = excluded.at, entity = excluded.entity, entity_id = excluded.entity_id
            """, new { source, key, decision, at, entity, id }, tx);
        conn.Execute("INSERT OR IGNORE INTO source_link (entity, entity_id, source, source_id) VALUES (@entity, @id, @source, @key)",
            new { entity, id, source, key }, tx);
    }

    /// <summary>The level new players of a league get: the league's average, else a default for its level.</summary>
    static int EstimateLevel(SqliteConnection conn, long? competitionId, int level, IReadOnlyCollection<long> found)
    {
        var avg = competitionId == null ? null : conn.ExecuteScalar<double?>("""
            SELECT avg(p.level) FROM player p JOIN club c ON c.id = p.club_id WHERE c.competition_id = @competitionId AND p.ratings_estimated = 0
            """, new { competitionId });
        // a league with no rated players of its own yet (Myanmar's, new to the database) goes by
        // the rated players the file found elsewhere, whose clubs it is: they are the league's
        // real level, where the default for a top flight would put it among Africa's best
        avg ??= found.Count == 0 ? null : conn.ExecuteScalar<double?>(
            "SELECT avg(level) FROM player WHERE id IN @found AND ratings_estimated = 0", new { found });
        return avg is { } a ? (int)Math.Round(a) : PlayerEstimate.DefaultLevel(level);
    }

    /// <summary>The file's players the database already has (same name and birth date, or birth year when the file gives only that), with the club each is at (null: a free agent).</summary>
    static Dictionary<(string, string), (long Id, string? Club, string? Nation)> ExistingPlayers(SqliteConnection conn, AdditionsFile file)
    {
        var names = file.Leagues.SelectMany(l => l.MissingClubs.SelectMany(c => c.Players).Concat(l.SquadAdditions.SelectMany(s => s.Players)))
            .Concat(file.Players).Select(p => p.Name).Distinct().ToList();
        var found = new Dictionary<(string, string), (long, string?, string?)>();
        foreach (var chunk in names.Chunk(500))
            foreach (var (id, name, birth, club, nation) in conn.Query<(long, string, string, string?, string?)>("""
                         SELECT p.id, p.name, p.birth_date, c.name, n.name FROM player p LEFT JOIN club c ON c.id = p.club_id
                         LEFT JOIN nation n ON n.id = p.nation_id WHERE p.name IN @chunk
                         """, new { chunk }))
            {
                found.TryAdd((name.ToLowerInvariant(), birth), (id, club, nation));
                if (birth.Length >= 4) found.TryAdd((name.ToLowerInvariant(), birth[..4]), (id, club, nation));
            }
        return found;
    }

    /// <summary>yyyy-MM-dd as it is; a bare year becomes 1 July of it (marked approximate).</summary>
    static string? BirthDate(string s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", out _) ? s
        : s.Length == 4 && int.TryParse(s, out var y) && y is > 1950 and < 2015 ? $"{y}-07-01"
        : null;

    static string ClubKey(string league, string club) => $"club:{league}/{club}";
    static string MoveKey(string league, string club) => $"move:{league}/{club}";
    static string LeagueKey(string league) => $"league:{league}";
    static string PlayerKey(string club, PlayerAddition p) => $"player:{club}/{p.Name}/{p.BirthDate}";

    static PositionSpread.Player Spreadable(PlayerAddition p) => new(p.Position, p.Height, p.Foot, p.Name);

    /// <summary>A club's players in the database, as the spread counts them.</summary>
    static List<PositionSpread.Player> SquadOf(SqliteConnection conn, SqliteTransaction tx, long clubId) =>
        conn.Query<(long Position, string Name)>(
                "SELECT registered_position, name FROM player WHERE club_id = @clubId", new { clubId }, tx)
            .Select(x => new PositionSpread.Player(Schemas.Positions[(int)x.Position], null, null, x.Name))
            .ToList();

    /// <summary>The player with the position the spread gave him, if he had only a group.</summary>
    static PlayerAddition Placed(PlayerAddition p, (string Main, string[] Others) at) =>
        at.Main is not { Length: > 0 } ? p : new PlayerAddition
        {
            Name = p.Name, BirthDate = p.BirthDate, Nationality = p.Nationality, Club = p.Club, Generated = p.Generated,
            Height = p.Height, Foot = p.Foot, Sources = p.Sources,
            Position = at.Main, OtherPositions = [.. at.Others.Union(p.OtherPositions).Where(x => x != at.Main && !PositionSpread.IsGroup(x))],
        };
}
