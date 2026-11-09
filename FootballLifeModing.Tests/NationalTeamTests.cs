using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The national teams: a country is a row of the club table of its own kind, it owns no players,
/// and its squad is picked from everyone of its nationality (docs/national-teams.md).
/// </summary>
public class NationalTeamTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>
    /// One league of four clubs in Alphaland. Two of them are Alphaland's own, two are Betaland's,
    /// so each country has forty players to pick from and neither can pick the other's.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, long Alpha, long Beta, List<long> Clubs) World()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        long alpha, beta;
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            alpha = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Alphaland", ["code"] = "ALP", ["confederation"] = 1L, ["game_id"] = 1L }, tx);
            beta = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Betaland", ["code"] = "BET", ["confederation"] = 2L, ["game_id"] = 2L }, tx);
            var league = db.Insert(Schemas.Competition,
                new Dictionary<string, object?> { ["name"] = "Alpha Liga", ["nation_id"] = alpha, ["source_name"] = "Alpha Liga" }, tx);
            for (var c = 0; c < 4; c++)
            {
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = alpha, ["competition_id"] = league }, tx);
                clubs.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"Player {c}-{i}", ["birth_date"] = $"{1995 + i % 10}-03-01",
                        // the first two clubs are staffed by Alphalanders, the last two by Betalanders
                        ["nation_id"] = c < 2 ? alpha : beta, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities)
                        values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 55 + c * 4 + i % 7);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            tx.Commit();
        }
        return (tmp, db, alpha, beta, clubs);
    }

    [Fact]
    public void Every_country_with_players_enough_gets_a_team_of_its_own()
    {
        var (tmp, db, _, _, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0]);

        var teams = game.NationalTeams();
        Assert.Equal(2, teams.Count);
        Assert.Equal(["Alphaland", "Betaland"], teams.Select(t => t.Name).Order());
        // a country is grouped by its confederation, which is all the grouping there is
        Assert.Equal("UEFA", teams.First(t => t.Name == "Alphaland").Confederation);
        Assert.Equal("CONMEBOL", teams.First(t => t.Name == "Betaland").Confederation);
        // it plays no league and owns nobody: nothing in the club table points at it
        Assert.All(teams, t => Assert.Null(db.Connection.ExecuteScalar<long?>(
            "SELECT competition_id FROM club WHERE id = @id", new { id = t.Id })));
        Assert.All(teams, t => Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM player WHERE club_id = @id", new { id = t.Id })));
        // starting again changes nothing: a country gets one team, not one per career
        game.End();
        game.Start("Manager", clubs[0]);
        Assert.Equal(2, game.NationalTeams().Count);
    }

    [Fact]
    public void A_country_picks_the_players_of_its_own_nationality()
    {
        var (tmp, db, alpha, _, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0]);

        var alphaTeam = game.NationalTeams().First(t => t.NationId == alpha);
        var squad = game.NationalSquad(alphaTeam.Id);
        Assert.Equal(23, squad.Count);
        // everyone picked is an Alphalander, which here means he plays for one of the first two clubs
        var theirs = db.Connection.Query<long>("SELECT id FROM player WHERE nation_id = @alpha", new { alpha }).ToHashSet();
        Assert.All(squad, p => Assert.Contains(p.Id, theirs));
        // a side needs keepers and players of every line, not just the twenty-three best
        Assert.Equal(3, squad.Count(p => p.Line == "Goalkeepers"));
        Assert.All(new[] { "Defenders", "Midfielders", "Forwards" }, line => Assert.Contains(squad, p => p.Line == line));
    }

    [Fact]
    public void A_windows_squad_is_picked_once_and_stays_picked()
    {
        var (tmp, db, alpha, _, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0]);
        var team = game.NationalTeams().First(t => t.NationId == alpha).Id;

        var first = game.NationalSquad(team, "2026-11").Select(p => p.Id).Order().ToList();
        Assert.Equal(23, first.Count);
        Assert.Equal(23, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_national_squad WHERE club_id = @team AND window = '2026-11'", new { team }));
        // the same window gives the same side back, even after the best player is hurt
        db.Connection.Execute("INSERT INTO player_state (player_id, injured_until) VALUES (@p, '2099-01-01')", new { p = first[0] });
        Assert.Equal(first, game.NationalSquad(team, "2026-11").Select(p => p.Id).Order().ToList());
        // a new window picks again, and the injured man is not in it
        var next = game.NationalSquad(team, "2027-03").Select(p => p.Id).ToList();
        Assert.DoesNotContain(first[0], next);
    }

    [Fact]
    public void A_national_team_is_not_a_club_the_editor_lists()
    {
        var (tmp, db, _, _, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0]);

        Assert.Equal(4, db.Clubs().Count);
        Assert.Equal(4, db.Counts().Clubs);
        Assert.DoesNotContain(db.Clubs(), c => c.Name == "Alphaland");
        // and when the career ends the countries go with it
        game.End();
        Assert.Empty(game.NationalTeams());
        Assert.Equal(4, db.Counts().Clubs);
    }
}
