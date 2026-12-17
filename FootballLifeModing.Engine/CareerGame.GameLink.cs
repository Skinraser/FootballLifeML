using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>A player as the game link exports him: his place in the squad order and his shirt.</summary>
/// <param name="Role">xi, bench or reserve.</param>
/// <param name="Abilities">His 25 abilities, when the career has them.</param>
/// <param name="Fitness">His fitness on the day (Sim.FitnessRules), for information: the game tires its players itself, so his abilities go to it as they are.</param>
public sealed record MatchSquadPlayer(long PlayerId, string Name, string Position, int Shirt, string Role, int Level, PlayerAbilities? Abilities = null,
                                      double Fitness = 100);

/// <param name="Instructions">The side's instructions: yours, or its manager's.</param>
/// <param name="ManagerStyle">The manager's style by name; null for the side you manage.</param>
public sealed record MatchSquad(long ClubId, string Club, string ShortName, IReadOnlyList<MatchSquadPlayer> Players, string Formation = "4-3-3", string? KitFolder = null,
                                TeamPlan? Instructions = null, string? ManagerStyle = null);

/// <summary>What FL26 needs for one of your matches: both squads in order, and the competition's rules.</summary>
/// <param name="UserIsHome">Whether the user's own club is the home side (it is the away side in an away match, and the pad has to be given to it).</param>
public sealed record MatchPlan(long FixtureId, MatchSquad Home, MatchSquad Away, int MatchMinutes, bool ExtraTime, bool Penalties, bool UserIsHome = true,
                               MatchCompetition? Competition = null, int Leg = 1, int Carry = 0);

/// <summary>The competition a match belongs to, as the runner needs it to dress the game for it (its name and logo, scoreboard, ball).</summary>
/// <param name="Kind">league, cup or continental.</param>
/// <param name="Id">The league's competition id; null for a cup or a European competition.</param>
/// <param name="Code">The cup's or European competition's code (eng-fa, ucl); null for a league.</param>
public sealed record MatchCompetition(string Kind, long? Id, string? Code, string Name);

// What the game link (FootballLifeModing.GameLink) asks of the career.
public sealed partial class CareerGame
{
    /// <summary>
    /// Your next (or any unplayed) match's two squads as they'd play now: the XI first in
    /// formation order (so the game's first eleven are the XI), the bench, then the rest by level.
    /// Players who can't play go last.
    /// </summary>
    public MatchPlan MatchSquads(long fixtureId)
    {
        var c = Require();
        var f = _conn.Rows<(long Home, long Away, long? Goals)>(
            "SELECT home_club_id, away_club_id, home_goals FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
        if (f.Home == 0) throw new KeyNotFoundException($"no fixture {fixtureId}");
        // your club's matches, and the country's you manage: its qualifiers, tournaments and friendlies
        var mine = new[] { MyClub(c), c.NationClubId }.OfType<long>().FirstOrDefault(side => side == f.Home || side == f.Away);
        if (mine == 0) throw new InvalidOperationException("only your own matches are played in FL26");
        if (f.Goals != null) throw new InvalidOperationException("that match has been played");
        // a league match is over at ninety minutes; a knockout tie that has to have a winner
        // today is played to a finish, so the game is told to allow extra time and penalties
        var rules = RulesFor(fixtureId);
        var leg = (int)(_conn.ExecuteScalar<long?>("SELECT leg FROM fixture WHERE id = @fixtureId", new { fixtureId }) ?? 1);
        return new MatchPlan(fixtureId, SquadFor(f.Home), SquadFor(f.Away), rules.Minutes, rules.ExtraTime, rules.Penalties, f.Home == mine,
                             CompetitionOf(fixtureId), leg, rules.Carry);
    }

    /// <summary>What a fixture is a match of: its league, or the cup or European competition its <c>cup</c> column names.</summary>
    MatchCompetition? CompetitionOf(long fixtureId)
    {
        var f = _conn.Rows<(long? CompetitionId, string? Cup, string? Name)>("""
            SELECT f.competition_id, f.cup, comp.name FROM fixture f LEFT JOIN competition comp ON comp.id = f.competition_id WHERE f.id = @fixtureId
            """, new { fixtureId }).FirstOrDefault();
        if (f.Cup == Friendly) return new MatchCompetition("friendly", null, null, "Friendly");
        if (f.Cup is { } cupId)
        {
            if (AllCups().FirstOrDefault(w => w.Cup.Id == cupId)?.Cup is { } cup) return new MatchCompetition("cup", null, cupId, cup.Name);
            var european = ContinentalCompetitions().Concat(NationalCompetitions()).FirstOrDefault(x => x.Competition.Id == cupId).Competition;
            // a cup the structures don't name still has its code, which is what the runner looks it up by
            return european == null ? new MatchCompetition("cup", null, cupId, cupId) : new MatchCompetition("continental", null, cupId, european.Name);
        }
        return f.CompetitionId is { } id && f.Name != null ? new MatchCompetition("league", id, null, f.Name) : null;
    }

    MatchSquad SquadFor(long clubId)
    {
        var c = Require();
        // a country's side is the players its window called up, not a club's books
        var squad = NationsAmong([clubId]).Any() ? NationalSquadOn(clubId, c.Date) : Squad(clubId, c.Date);
        var side = SideOf(clubId, squad);
        var xi = side.Lineup.Filled.ToList();
        var used = xi.Select(x => x.Player.Id).Concat(side.Bench.Select(b => b.Id)).ToHashSet();
        var rest = squad.Where(p => !used.Contains(p.Id)).OrderBy(p => p.Available ? 0 : 1).ThenByDescending(p => p.Level);
        var ordered = xi.Select(x => (x.Player, Position: x.Slot.Position, Role: "xi"))
            .Concat(side.Bench.Select(b => (Player: b, b.Position, Role: "bench")))
            .Concat(rest.Select(p => (Player: p, p.Position, Role: "reserve")))
            .Select((x, i) => new MatchSquadPlayer(x.Player.Id, x.Player.Name, Positions.Names[x.Position], i + 1, x.Role, x.Player.Level, x.Player.Abilities, x.Player.Fitness)).ToList();
        var names = _conn.QuerySingle<(string Name, string? Short, string? Kit)>("SELECT name, short_name, kit_folder FROM club WHERE id = @clubId", new { clubId });
        var shortName = string.IsNullOrWhiteSpace(names.Short) ? new string(names.Name.Where(char.IsLetter).Take(3).ToArray()) : names.Short!;
        var style = clubId == MyClub(c) || clubId == c.NationClubId ? null : StyleOf(clubId).Name;
        return new MatchSquad(clubId, names.Name, shortName.ToUpperInvariant(), ordered, side.Lineup.Formation.Name, names.Kit, side.Plan, style);
    }
}
