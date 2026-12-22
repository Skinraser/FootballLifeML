using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using System.Globalization;
using System.Text;

namespace FootballLifeModing.Tests;

/// <summary>
/// What the biggest squads of a career are made of: each man's place in his club's plan, and how he
/// came. Does nothing unless FL26_SQUADS names a COPY of a career file (opening one writes to it);
/// FL26_SQUADS_OUT is where the report goes.
/// </summary>
public class SquadSizeRunTests
{
    [Fact]
    public void Report_the_biggest_squads()
    {
        if (Environment.GetEnvironmentVariable("FL26_SQUADS") is not { Length: > 0 } path) return;
        using var db = WorldDb.Open(path);
        var game = new CareerGame(db);
        var d = DateOnly.Parse(db.Connection.ExecuteScalar<string>("SELECT game_date FROM career")!, CultureInfo.InvariantCulture);
        File.WriteAllText(Environment.GetEnvironmentVariable("FL26_SQUADS_OUT")!, Describe(db, game, d));
    }

    /// <summary>The squads over sixty and the world's roles, for a career on its day.</summary>
    internal static string Describe(WorldDb db, CareerGame game, DateOnly d, int top = 15)
    {
        var c = db.Connection;
        var r = new StringBuilder();
        var clubs = c.Query<long>("SELECT id FROM club WHERE competition_id IS NOT NULL AND kind = 0").ToList();
        var made = c.Query<long>("SELECT id FROM player WHERE generated = 1").ToHashSet();
        var came = c.Query<(long Player, long Club)>("SELECT DISTINCT player_id, to_club_id FROM transfer WHERE to_club_id IS NOT NULL").ToHashSet();
        var lent = c.Query<long>("SELECT player_id FROM loan").ToHashSet();
        var names = c.Query<(long Id, string Name, string League)>("SELECT k.id, k.name, co.name FROM club k JOIN competition co ON co.id = k.competition_id")
            .ToDictionary(x => x.Id);
        var rows = clubs.Select(club => (club, squad: game.Squad(club, d))).Where(x => x.squad.Count >= 11).Select(x =>
        {
            var (club, squad) = x;
            var plan = game.PlanOf(club, d);
            int Role(SquadRole role) => plan.Values.Count(x => x == role);
            return (Club: club, Squad: squad, Prospects: Role(SquadRole.Prospect), Surplus: Role(SquadRole.Surplus),
                Eleven: squad.OrderByDescending(p => p.Level).Take(11).Average(p => p.Level));
        }).OrderByDescending(x => x.Squad.Count).ToList();
        r.Append($"-- squads on {d:yyyy-MM-dd}: {rows.Count} clubs, median {rows[rows.Count / 2].Squad.Count}, over 60: {rows.Count(x => x.Squad.Count > 60)}, "
               + $"over 100: {rows.Count(x => x.Squad.Count > 100)}; a club: prospects {rows.Average(x => x.Prospects):0.0}, surplus {rows.Average(x => x.Surplus):0.0}\n");
        foreach (var (club, squad, prospects, surplus, eleven) in rows.Take(top))
            r.Append($"   {names[club].Name,-28} {names[club].League,-34} {squad.Count,4} seniors, eleven {eleven:0}: "
                   + $"prospects {prospects}, surplus {surplus}; signed {squad.Count(p => came.Contains((p.Id, club)))}, "
                   + $"made here {squad.Count(p => made.Contains(p.Id) && !came.Contains((p.Id, club)))}, on loan here {squad.Count(p => lent.Contains(p.Id))}; "
                   + $"under 24: {squad.Count(p => p.Age < 24)}\n");
        return r.ToString();
    }
}
