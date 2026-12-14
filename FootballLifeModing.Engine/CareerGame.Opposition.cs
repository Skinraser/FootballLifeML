using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Reading the other side before you play them (docs/opposition.md).
//
// Every match in the world is played by the real engine, and every one of them leaves behind
// possession, shots on and off target, corners, fouls and expected goals (match_stats), plus every
// player's minutes, goals, assists and rating (player_match). Almost none of it was ever read
// back: you walked into a match knowing the other club's name and where it sat in the table.
//
// Nothing here invents anything. Every number in a report is one the world actually produced, and
// what the report SAYS is drawn from those numbers. How much of it you are given depends on your
// scouting department, and the players in it are read through the same knowledge the transfer
// search uses (docs/scouting.md) — a danger man at a club nobody has watched is a range, like
// anybody else.
public sealed partial class CareerGame
{
    /// <param name="Level">How his level reads: a number for a man you know, a range for one you do not.</param>
    public sealed record DangerMan(long PlayerId, string Name, string Position, int Age, string Level,
                                   int Goals, int Assists, int Apps, double? Rating);

    /// <param name="Form">Their last five, most recent last.</param>
    public sealed record OppositionNumbers(double Scored, double Conceded, double XgFor, double XgAgainst,
                                           double Shots, double ShotsAgainst, double Possession, double Corners,
                                           double Fouls, int Matches);

    /// <param name="Depth">How much your people could tell you: thin, fair or full.</param>
    /// <param name="Shape">The formation they set up in, when you know that much.</param>
    /// <param name="Instructions">What they do with it, in words, when you know that much.</param>
    /// <param name="Numbers">What their season has actually been worth. Null when nobody has watched them.</param>
    public sealed record OppositionReport(long FixtureId, string Date, long ClubId, string Club, bool Home,
                                          string Competition, string Manager, string How, string Depth, string Says,
                                          int? Position, string Form, int Played, int Won, int Drawn, int Lost,
                                          int GoalsFor, int GoalsAgainst,
                                          string? Shape, string? Instructions, OppositionNumbers? Numbers,
                                          IReadOnlyList<DangerMan> Danger, IReadOnlyList<DangerMan> LikelyXi,
                                          IReadOnlyList<string> Verdict, IReadOnlyList<string> GoalsFrom,
                                          /// <summary>
                                          /// Whether every appearance of theirs is written down. Outside your own
                                          /// division only the matches somebody did something in are kept
                                          /// (docs/match-detail.md), so apps and ratings would be a count of
                                          /// their good days rather than of their season.
                                          /// </summary>
                                          bool FullRecord);

    /// <summary>
    /// The report on whoever you play next, or on the fixture asked for. Null between jobs, or
    /// when there is no match to read.
    /// </summary>
    public OppositionReport? Opposition(long? fixtureId = null)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return null;
        var id = fixtureId ?? NextToPlay(c.NationClubId is { } nation ? [mine, nation] : [mine]);
        if (id is not { } fid) return null;

        var f = _conn.Rows<(long Id, string Date, long Home, long Away, long? Competition, long? Goals)>("""
            SELECT f.id, f.date, f.home_club_id, f.away_club_id, f.competition_id, f.home_goals
            FROM fixture f WHERE f.id = @fid
            """, new { fid }).FirstOrDefault();
        // a match of the country you manage is read the same way, your club's staff doing the looking
        if (f.Id != 0 && f.Home != mine && f.Away != mine && c.NationClubId is { } country && (f.Home == country || f.Away == country))
            mine = country;
        if (f.Id == 0 || (f.Home != mine && f.Away != mine)) return null;
        var them = f.Home == mine ? f.Away : f.Home;
        var atHome = f.Home == mine;

        var staff = StaffAt(MyClub(c)!.Value);
        var depth = Sim.Opposition.DepthOf(staff.With(StaffRole.Scout));
        var style = StyleOf(them);

        // ---- the table, which anybody can read ----
        var standing = TableRowFor(them, f.Competition);

        // ---- what their season has actually been worth ----
        var numbers = depth == Depth.Thin ? null : SeasonNumbers(them, YourSeason(c));

        // ---- who hurts you, and who is likely to play ----
        // a country has no players of its own: its side is the men it calls up
        var squad = NationsAmong([them]).Any() ? NationalSquadOn(them, c.Date) : Squad(them, c.Date);
        var danger = depth == Depth.Thin ? [] : DangerMen(them, YourSeason(c), squad);
        var xi = depth == Depth.Full ? LikelyEleven(them, squad) : [];

        var verdict = numbers == null || numbers.Matches == 0
            ? []
            : Sim.Opposition.Verdict(style.Plan, numbers.Scored, numbers.XgFor, numbers.Conceded, numbers.XgAgainst,
                numbers.Possession, numbers.Fouls, standing?.Form ?? "", knowsPlan: depth == Depth.Full);

        return new OppositionReport(fid, f.Date, them, ClubName(them), atHome,
            f.Competition is { } comp ? db.NameOf("competition", comp) ?? "" : "",
            style.Name, style.How, depth.ToString().ToLowerInvariant(), Sim.Opposition.Says(depth),
            standing?.Position, standing?.Form ?? "", standing?.Played ?? 0, standing?.Won ?? 0,
            standing?.Drawn ?? 0, standing?.Lost ?? 0, standing?.GoalsFor ?? 0, standing?.GoalsAgainst ?? 0,
            depth == Depth.Thin ? null : ShapeOf(them),
            depth == Depth.Full ? Sim.Opposition.Read(style.Plan) : null,
            numbers, danger, xi, verdict,
            depth == Depth.Full ? GoalsFrom(them, YourSeason(c)) : [],
            FullyRecorded(them));
    }

    StandingRow? TableRowFor(long club, long? competitionId) =>
        competitionId is { } comp ? Table(comp).FirstOrDefault(r => r.ClubId == club) : null;

    /// <summary>
    /// What their matches this season have actually been worth. Every club in the world plays
    /// through the real engine, so this is measured, not modelled: it is the same match_stats the
    /// match report draws your own game from.
    /// </summary>
    OppositionNumbers SeasonNumbers(long club, int season)
    {
        var rows = _conn.Rows<(long Home, double Possession, long Shots, long ShotsAgainst, long Corners,
                               long Fouls, double Xg, double XgAgainst, long Scored, long Conceded)>($"""
            SELECT f.home_club_id = @club,
                   CASE WHEN f.home_club_id = @club THEN s.home_possession ELSE 100 - s.home_possession END,
                   CASE WHEN f.home_club_id = @club THEN s.home_shots ELSE s.away_shots END,
                   CASE WHEN f.home_club_id = @club THEN s.away_shots ELSE s.home_shots END,
                   CASE WHEN f.home_club_id = @club THEN s.home_corners ELSE s.away_corners END,
                   CASE WHEN f.home_club_id = @club THEN s.home_fouls ELSE s.away_fouls END,
                   CASE WHEN f.home_club_id = @club THEN s.home_xg ELSE s.away_xg END,
                   CASE WHEN f.home_club_id = @club THEN s.away_xg ELSE s.home_xg END,
                   CASE WHEN f.home_club_id = @club THEN f.home_goals ELSE f.away_goals END,
                   CASE WHEN f.home_club_id = @club THEN f.away_goals ELSE f.home_goals END
            FROM fixture f JOIN match_stats s ON s.fixture_id = f.id
            WHERE f.season = @season AND f.home_goals IS NOT NULL AND (f.home_club_id = @club OR f.away_club_id = @club)
              AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            """, new { club, season });
        if (rows.Count == 0) return new OppositionNumbers(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        double Per(Func<(long Home, double Possession, long Shots, long ShotsAgainst, long Corners, long Fouls,
                         double Xg, double XgAgainst, long Scored, long Conceded), double> of) => rows.Average(of);
        return new OppositionNumbers(Per(r => r.Scored), Per(r => r.Conceded), Per(r => r.Xg), Per(r => r.XgAgainst),
            Per(r => r.Shots), Per(r => r.ShotsAgainst), Per(r => r.Possession), Per(r => r.Corners),
            Per(r => r.Fouls), rows.Count);
    }

    /// <summary>The men who have actually done the damage, by goals and assists this season.</summary>
    List<DangerMan> DangerMen(long club, int season, IReadOnlyList<SquadPlayer> squad)
    {
        var rows = _conn.Rows<(long Player, string Name, long Position, string BirthDate, long Level, long Goals,
                               long Assists, long Apps, double? Rating)>($"""
            SELECT m.player_id, p.name, p.registered_position, p.birth_date, p.level,
                   sum(m.goals), sum(m.assists), count(*), avg(m.rating)
            FROM player_match m JOIN fixture f ON f.id = m.fixture_id JOIN player p ON p.id = m.player_id
            WHERE f.season = @season AND m.club_id = @club AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            GROUP BY m.player_id
            HAVING sum(m.goals) + sum(m.assists) > 0
            ORDER BY sum(m.goals) * 2 + sum(m.assists) DESC LIMIT 4
            """, new { club, season });
        // only the men still there: a top scorer sold in January is not a danger to anybody now
        var here = squad.Select(p => p.Id).ToHashSet();
        return rows.Where(r => here.Contains(r.Player)).Select(r => Man(r.Player, r.Name, (int)r.Position,
            r.BirthDate, (int)r.Level, (int)r.Goals, (int)r.Assists, (int)r.Apps, r.Rating)).ToList();
    }

    /// <summary>The side they will most likely put out, which is the one their manager's shape asks for.</summary>
    List<DangerMan> LikelyEleven(long club, IReadOnlyList<SquadPlayer> squad)
    {
        var c = Require();
        var season = SeasonStats(ClubSeason(club), squad.Select(p => p.Id).ToList());
        var xi = BestXi(club, squad);
        // the position each man would be asked to fill, not the one on his registration: a report
        // that lists two left backs because both are registered there tells you nothing about the
        // shape they will stand in
        return xi.Players
            .Select((p, slot) => (Player: p, Position: xi.Formation.Slots[slot].Position))
            .Where(x => x.Player != null)
            .Select(x =>
            {
                var p = x.Player!;
                var line = season.GetValueOrDefault(p.Id);
                return Man(p.Id, p.Name, x.Position, null, p.Level, line?.Goals ?? 0, line?.Assists ?? 0,
                    line?.Apps ?? 0, line?.Rating, p.Age);
            })
            .ToList();
    }

    DangerMan Man(long id, string name, int position, string? birthDate, int level, int goals, int assists,
                  int apps, double? rating, int? age = null)
    {
        var c = Require();
        var known = KnowledgeOf(id);
        return new DangerMan(id, name, Positions.Names[position],
            age ?? (birthDate == null ? 0 : PlayerItem.AgeAt(birthDate, c.Date)),
            ReadLevel(level, id, known), goals, assists, apps, rating);
    }

    /// <summary>
    /// Where their goals come from, by the position of whoever scored them. The engine knows what
    /// kind of chance each goal was — a cross, a counter, a set piece — but nothing writes it
    /// down, so this reads the next best thing that IS written down (docs/opposition.md).
    /// </summary>
    List<string> GoalsFrom(long club, int season)
    {
        var rows = _conn.Rows<(long Position, long Goals)>($"""
            SELECT p.registered_position, sum(m.goals)
            FROM player_match m JOIN fixture f ON f.id = m.fixture_id JOIN player p ON p.id = m.player_id
            WHERE f.season = @season AND m.club_id = @club AND m.goals > 0 AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            GROUP BY p.registered_position
            """, new { club, season });
        var total = rows.Sum(r => r.Goals);
        if (total == 0) return [];
        // the lines a report would talk in, not eleven separate positions
        var lines = rows
            .GroupBy(r => r.Position <= Positions.RB ? "the back"
                        : r.Position <= Positions.AMF ? "midfield"
                        : "the front")
            .Select(g => (Line: g.Key, Goals: g.Sum(x => x.Goals)))
            .OrderByDescending(x => x.Goals)
            .ToList();
        return lines.Select(l => $"{l.Goals * 100 / total}% from {l.Line}").ToList();
    }
}
