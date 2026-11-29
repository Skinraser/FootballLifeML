using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The national teams (docs/national-teams.md). A country is a row of the club table with its kind
// set to "national team": that way a fixture, the match engine, goals, bookings and ratings all
// take it without knowing it is not a club. It is a club in no other sense — it plays no league,
// owns no players, has no money and is never in the transfer market, which is why nothing else had
// to learn about it: a national team has no competition_id, so every league query passes it by,
// and no player's club_id points at it, so every squad and market query does too.
//
// Nobody is contracted to a country. A squad is picked when an international window opens, kept
// for that window so the same side plays all the way through it, and picked again next time —
// which is how form, growth, injury and retirement feed in without any machinery of their own.

public sealed partial class CareerGame
{
    /// <summary>A country needs this many players in the game before it can field a side.</summary>
    internal const int MinPlayersForANation = 23;

    /// <summary>How many a country takes to a window: three keepers and twenty outfield players.</summary>
    internal const int SquadSize = 23;

    /// <summary>How many of each line a squad wants, before the best of the rest fill it up.</summary>
    static readonly (string Line, int Want)[] SquadShape =
        [("Goalkeepers", 3), ("Defenders", 7), ("Midfielders", 8), ("Forwards", 5)];

    /// <summary>
    /// Gives every country with players enough for a side a team of its own, once. Called when a
    /// career starts; safe to call again, which is what lets an old save catch up.
    /// </summary>
    internal int EnsureNationalTeams()
    {
        return _conn.Execute("""
            INSERT INTO club (name, short_name, nation_id, competition_id, kind)
            SELECT n.name, n.code, n.id, NULL, @kind FROM nation n
            WHERE (SELECT count(*) FROM player p WHERE p.nation_id = n.id) >= @least
              AND NOT EXISTS (SELECT 1 FROM club c WHERE c.kind = @kind AND c.nation_id = n.id)
            """, new { kind = Schemas.ClubKindNation, least = MinPlayersForANation });
    }

    bool _nationsChecked;

    /// <summary>
    /// Gives the countries their teams if they have none yet, once per instance. A career started
    /// before there were national teams gets them the next time it is played, without having to
    /// be started again.
    /// </summary>
    internal void EnsureNationalTeamsOnce()
    {
        if (_nationsChecked) return;
        _nationsChecked = true;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM club WHERE kind = @kind", new { kind = Schemas.ClubKindNation }) == 0)
            EnsureNationalTeams();
    }

    public sealed record NationalTeamView(long Id, string Name, long NationId, string Confederation, int Players);

    /// <summary>
    /// Every national team, by confederation and then by name. A country plays cups and
    /// tournaments, never a league, so the confederation is all the grouping there is.
    /// </summary>
    public List<NationalTeamView> NationalTeams(string? confederation = null)
    {
        var rows = _conn.Rows<(long Id, string Name, long NationId, long Confederation, long Players)>("""
            SELECT c.id, c.name, c.nation_id, n.confederation, (SELECT count(*) FROM player p WHERE p.nation_id = n.id)
            FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = @kind
            """, new { kind = Schemas.ClubKindNation });
        return rows
            .Select(r => new NationalTeamView(r.Id, r.Name, r.NationId, ConfederationName(r.Confederation), (int)r.Players))
            .Where(t => confederation == null || string.Equals(t.Confederation, confederation, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Confederation, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal)
            .ToList();
    }

    static string ConfederationName(long index) =>
        index > 0 && index < Schemas.Confederations.Length ? Schemas.Confederations[index] : "";

    /// <summary>Which of these clubs are countries rather than clubs.</summary>
    internal List<long> NationsAmong(IReadOnlyList<long> ids) => ids.Count == 0
        ? []
        : _conn.Rows<long>("SELECT id FROM club WHERE kind = @kind AND id IN @ids",
            new { kind = Schemas.ClubKindNation, ids });

    /// <summary>
    /// The side a country puts out on a day: the squad picked for the window, if the day is in
    /// one, and otherwise the side it would pick — a tournament runs on past the window that
    /// opened it, and the squad that started it plays it out.
    /// </summary>
    internal List<SquadPlayer> NationalSquadOn(long teamId, DateOnly at)
    {
        if (WindowOn(at) is { } window) return NationalSquad(teamId, window.Id, at);
        var tournament = Calendar().Tournaments.FirstOrDefault(t =>
            string.CompareOrdinal(t.From, Iso(at)) <= 0 && string.CompareOrdinal(Iso(at), t.To) <= 0);
        return tournament != null ? NationalSquad(teamId, tournament.Id, at) : Pick(teamId, at);
    }

    /// <summary>The national team of a country, if it has one.</summary>
    internal long? NationalTeamOf(long nationId) => _conn.ExecuteScalar<long?>(
        "SELECT id FROM club WHERE kind = @kind AND nation_id = @nationId", new { kind = Schemas.ClubKindNation, nationId });

    // ---- the windows ----

    /// <summary>The international window a day falls in, if any.</summary>
    internal MatchWindow? WindowOn(DateOnly day)
    {
        var iso = Iso(day);
        return Calendar().Windows.FirstOrDefault(w =>
            string.CompareOrdinal(w.From, iso) <= 0 && string.CompareOrdinal(iso, w.To) <= 0);
    }

    // ---- who is picked ----

    /// <param name="Unavailable">Why he cannot be taken, when he cannot: hurt, or banned.</param>
    /// <param name="MinutesShare">His share of his club's minutes this season, 0-100; null with no club or no matches.</param>
    /// <param name="LastCalled">The last window he was in the squad for, before this one.</param>
    /// <param name="BestSlot">Where he would play in your XI: the place he is best at.</param>
    /// <param name="Occupant">Who has that place in your XI now, and how good he is there.</param>
    /// <param name="ClubPlaysInWindow">His club has a match during the window.</param>
    public sealed record NationalPlayerView(long Id, string Name, string Position, string Line, string Club, int Level, int Age,
                                            bool Available, string? Unavailable = null,
                                            long ClubId = 0, string? League = null, int Caps = 0, int IntlGoals = 0,
                                            double Form = 6.5, int Fitness = 100, int? MinutesShare = null, int SeasonApps = 0,
                                            int SeasonGoals = 0, string? LastCalled = null, bool InXi = false, string? BestSlot = null,
                                            int? LevelThere = null, string? Occupant = null, int? OccupantLevel = null,
                                            bool ClubPlaysInWindow = false);

    /// <summary>
    /// A country's squad. Inside an international window it is the side picked for that window,
    /// kept so it is the same all the way through; outside one it is who would be picked today,
    /// worked out and not kept, so looking at it changes nothing.
    /// </summary>
    public List<NationalPlayerView> NationalSquad(long teamId, string? window = null)
    {
        var at = Current?.Date ?? DateOnly.FromDateTime(DateTime.Today);
        var id = window ?? WindowOn(at)?.Id;
        var squad = id == null ? Pick(teamId, at) : NationalSquad(teamId, id, at);
        var clubs = ClubNamesOf(squad.Select(p => p.ClubId));
        return squad
            .Select(p => new NationalPlayerView(p.Id, p.Name, Positions.Names[p.Position], Positions.Line(p.Position),
                clubs.GetValueOrDefault(p.ClubId, FreeAgent), p.Level, p.Age, p.Available, p.Out))
            .ToList();
    }

    /// <summary>How a squad list names the club of a player who has none.</summary>
    internal const string FreeAgent = "Free agent";

    Dictionary<long, string> ClubNamesOf(IEnumerable<long> ids)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0
            ? []
            : _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club WHERE id IN @list", new { list })
                .ToDictionary(x => x.Id, x => x.Name);
    }

    /// <summary>
    /// A country's squad for one window: the ones already picked, or a fresh pick if the window is
    /// new. The pick is kept, so the same players are in it every day of the window.
    /// </summary>
    internal List<SquadPlayer> NationalSquad(long teamId, string window, DateOnly at)
    {
        var picked = _conn.Rows<long>("SELECT player_id FROM career_national_squad WHERE club_id = @teamId AND window = @window",
            new { teamId, window });
        if (picked.Count > 0) return PlayersByNationality(teamId, at).Where(p => picked.Contains(p.Id)).ToList();

        var squad = Pick(teamId, at);
        if (squad.Count == 0) return squad;
        _conn.Execute("""
            INSERT OR REPLACE INTO career_national_squad (club_id, window, player_id, position, picked_at)
            VALUES (@teamId, @window, @player, @position, @at)
            """, squad.Select(p => new { teamId, window, player = p.Id, position = p.Position, at = Iso(at) }));
        return squad;
    }

    /// <summary>
    /// The side a country would pick today: its best keepers, defenders, midfielders and forwards
    /// by the shape above, and then the best left over whatever they play, up to twenty-three.
    /// Nobody hurt or banned is taken.
    /// </summary>
    internal List<SquadPlayer> Pick(long teamId, DateOnly at)
    {
        var pool = PlayersByNationality(teamId, at).Where(p => p.Available).ToList();
        if (pool.Count == 0) return [];
        var squad = new List<SquadPlayer>();
        var taken = new HashSet<long>();
        foreach (var (line, want) in SquadShape)
            foreach (var p in pool.Where(p => Positions.Line(p.Position) == line).OrderByDescending(p => p.Level).Take(want))
                if (taken.Add(p.Id)) squad.Add(p);
        foreach (var p in pool.Where(p => !taken.Contains(p.Id)).OrderByDescending(p => p.Level))
        {
            if (squad.Count >= SquadSize) break;
            squad.Add(p);
            taken.Add(p.Id);
        }
        return squad.OrderBy(p => p.Position).ThenByDescending(p => p.Level).Take(SquadSize).ToList();
    }

    /// <summary>
    /// Everyone a country could pick: the players of its nationality, at their clubs or without
    /// one. The file gives a player one nationality, so there is nobody to choose between two
    /// countries yet. Free agents are in the pool because a small nation's players mostly play
    /// local football the database doesn't have (Bonaire, Martinique…); they come in at club 0.
    /// </summary>
    internal List<SquadPlayer> PlayersByNationality(long teamId, DateOnly at)
    {
        var nationId = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @teamId AND kind = @kind",
            new { teamId, kind = Schemas.ClubKindNation });
        return nationId == null
            ? []
            : Players("p.nation_id = @nationId AND coalesce((SELECT g.retired FROM player_growth g WHERE g.player_id = p.id), 0) = 0",
                new { nationId }, at, free: true);
    }
}
