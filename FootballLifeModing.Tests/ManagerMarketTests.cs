using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// The managers in the transfer market: what a club signs follows the man in its dugout, not a
/// table of how many defenders a squad ought to have (CareerGame.Managers, CareerGame.Market).
/// </summary>
public class ManagerMarketTests
{
    /// <summary>
    /// A league of clubs with a bare 4-4-2 each: whatever their managers play they are short of
    /// somebody, and a crowd of free agents to sign — the same level in every position, half of
    /// them 19 and half of them 33, so the only thing to choose between them is who they are.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, List<long> Clubs) World(int season)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            var competition = db.Insert(Schemas.Competition,
                new Dictionary<string, object?> { ["name"] = "Test League", ["nation_id"] = nation, ["source_name"] = "Test League" }, tx);

            void Player(string name, long? club, int position, int age)
            {
                var values = new Dictionary<string, object?>
                {
                    ["name"] = name, ["birth_date"] = $"{season - age}-01-01", ["nation_id"] = nation, ["club_id"] = club,
                    ["registered_position"] = (long)position, ["height"] = 180L, ["weight"] = 75L,
                };
                foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 70L;
                db.Insert(Schemas.Player, values, tx);
            }

            for (var c = 0; c < 10; c++)
            {
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = nation, ["competition_id"] = competition }, tx);
                clubs.Add(club);
                // a 4-4-2 and nothing spare: a side that plays, so the club's strength is a real
                // 70 and the market is at its level, but one deep everywhere and with nobody at
                // all in the places the other shapes ask for
                int[] eleven =
                [
                    Positions.GK, Positions.CB, Positions.CB, Positions.LB, Positions.RB,
                    Positions.LMF, Positions.CMF, Positions.CMF, Positions.RMF, Positions.CF, Positions.CF,
                ];
                for (var i = 0; i < eleven.Length; i++) Player($"C{c} {Positions.Names[eleven[i]]}{i}", club, eleven[i], 26);
            }
            // the market: two of every position at 19 and two at 30, all the same level. Thirty, not
            // older: past it a buyer marks a man down for his age whoever is in the dugout
            // (CareerGame.AgeWeight), and this is about the manager's eye alone
            foreach (var position in new[] { Positions.GK, Positions.CB, Positions.LB, Positions.RB, Positions.DMF, Positions.CMF,
                                             Positions.LMF, Positions.RMF, Positions.AMF, Positions.LWF, Positions.RWF, Positions.SS, Positions.CF })
            foreach (var age in new[] { 19, 19, 30, 30 })
                Player($"Free {Positions.Names[position]} {age}-{Guid.NewGuid():N}", null, position, age);
            tx.Commit();
        }
        return (tmp, db, clubs);
    }

    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>
    /// The ages the clubs of each style signed over a summer. Free agents only, so what is being
    /// measured is who a manager picked and not what he could afford.
    /// </summary>
    static Dictionary<string, List<int>> SigningsByStyle(CareerGame game, WorldDb db, List<long> clubs)
    {
        var byStyle = new Dictionary<string, List<int>>();
        var signings = db.Connection.Query<(long Club, string BirthDate)>("""
            SELECT t.to_club_id, p.birth_date FROM transfer t JOIN player p ON p.id = t.player_id WHERE t.from_club_id IS NULL
            """);
        foreach (var (club, birth) in signings)
        {
            var style = game.StyleOf(club).Name;
            if (!byStyle.TryGetValue(style, out var ages)) byStyle[style] = ages = [];
            ages.Add(Season - int.Parse(birth[..4]));
        }
        return byStyle;
    }

    /// <summary>
    /// A manager who builds with young players signs young players, and one who wants men who have
    /// done it before signs those. Everything else about the two is identical here — the same
    /// squad, the same money, the same free agents to choose from — so the age they went for is
    /// the manager's eye and nothing else (ManagerStyle.Fit).
    /// </summary>
    [Fact]
    public void Who_a_club_signs_follows_the_man_in_its_dugout()
    {
        var (tmp, db, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        // a seed whose league has managers of both minds in it, the young-minded and the old
        game.Start("Manager", clubs[0], season: Season, seed: 3);
        // money enough that nobody is priced out of a free transfer
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 100000000, wage_budget = 100000000");

        // the summer window, Monday by Monday (CareerGame.Market)
        for (var i = 0; i < 60; i++)
        {
            if (game.Info().SeasonOver) break;
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } fixtureId) game.Simulate(fixtureId);
            if (string.CompareOrdinal(r.Date, $"{Season}-09-02") >= 0) break;
        }

        var byStyle = SigningsByStyle(game, db, clubs);
        Assert.NotEmpty(byStyle);

        // a youth project's signings are younger than a low block's, wherever both did business
        var young = new[] { "Youth project", "Gegenpress" }.Where(byStyle.ContainsKey).SelectMany(s => byStyle[s]).ToList();
        var old = new[] { "Low block", "Counter-attack" }.Where(byStyle.ContainsKey).SelectMany(s => byStyle[s]).ToList();
        Assert.NotEmpty(young);
        Assert.NotEmpty(old);
        // with this seed it comes out absolute: the young-minded sign the nineteen-year-olds and
        // the old-minded the thirty-year-olds, of players identical in every other way
        Assert.True(young.Average() < old.Average(),
            $"the young-minded signed at {young.Average():0.0}, the old-minded at {old.Average():0.0}");
    }

    /// <summary>
    /// And what position they go for follows the shape: these squads are eleven men of two
    /// positions, so every club is short of whatever else its manager's shape asks for — and that
    /// is what each of them signed.
    /// </summary>
    [Fact]
    public void What_a_club_signs_is_a_place_its_shape_asks_for()
    {
        var (tmp, db, clubs) = World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], season: Season, seed: 5);
        db.Connection.Execute("UPDATE career_club SET transfer_budget = 100000000, wage_budget = 100000000");

        for (var i = 0; i < 60; i++)
        {
            if (game.Info().SeasonOver) break;
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } fixtureId) game.Simulate(fixtureId);
            if (string.CompareOrdinal(r.Date, $"{Season}-09-02") >= 0) break;
        }

        var signings = db.Connection.Query<(long Club, long Position, string Name)>("""
            SELECT t.to_club_id, p.registered_position, p.name FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.from_club_id IS NULL AND t.to_club_id <> @mine
            """, new { mine = clubs[0] }).ToList();
        Assert.NotEmpty(signings);
        Assert.All(signings, s => Assert.Contains((int)s.Position, game.StyleOf(s.Club).Wants.Keys));
    }
}
