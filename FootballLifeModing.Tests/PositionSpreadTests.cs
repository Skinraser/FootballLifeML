using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using FootballLifeModing.Import.Additions;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

/// <summary>
/// A player a source knows only as a defender, midfielder or forward is given a real position
/// when his club comes in, so the squad has a normal shape (PositionSpread).
/// </summary>
public class PositionSpreadTests
{
    static PositionSpread.Player P(string position, string name, int? height = null, string? foot = null) => new(position, height, foot, name);

    [Fact]
    public void Group_only_players_fill_the_positions_the_squad_lacks()
    {
        // two real centre-backs and a real left-back: the five other defenders fill the rest
        var squad = new List<PositionSpread.Player> { P("CB", "a"), P("CB", "b"), P("LB", "c") };
        squad.AddRange(Enumerable.Range(0, 5).Select(i => P("DF", $"d{i}")));
        squad.AddRange(Enumerable.Range(0, 9).Select(i => P("MF", $"m{i}")));
        squad.AddRange(Enumerable.Range(0, 7).Select(i => P("FW", $"f{i}")));
        var spread = PositionSpread.Spread(squad);

        Assert.Equal(21, spread.Count);
        var positions = squad.Select((p, i) => spread.TryGetValue(i, out var s) ? s.Main : p.Position).ToList();
        Assert.Equal(4, positions.Count(p => p == "CB"));
        Assert.Equal(2, positions.Count(p => p == "LB"));
        Assert.Equal(2, positions.Count(p => p == "RB"));
        Assert.Equal(new[] { 3, 2, 2, 1, 1 }, new[] { "CMF", "DMF", "AMF", "LMF", "RMF" }.Select(x => positions.Count(p => p == x)));
        Assert.Equal(new[] { 3, 2, 2 }, new[] { "CF", "LWF", "RWF" }.Select(x => positions.Count(p => p == x)));
        // each can play the positions next to his own
        Assert.All(spread.Values, s => Assert.NotEmpty(s.Others));
        // the same squad always gets the same positions
        Assert.Equal(spread, PositionSpread.Spread(squad));
    }

    [Fact]
    public void A_left_footed_player_goes_left_and_a_tall_one_central()
    {
        var spread = PositionSpread.Spread([P("DF", "lefty", foot: "Left"), P("DF", "tall", height: 190), P("FW", "lefty forward", 170, "Left")]);
        Assert.Equal("LB", spread[0].Main);
        Assert.Equal("CB", spread[1].Main);
        Assert.Equal("LWF", spread[2].Main);
    }

    [Fact]
    public void Players_nothing_is_known_about_fill_what_the_squad_still_lacks_a_goalkeeper_first()
    {
        // twenty real midfielders' worth of guesses would leave no defence and no keeper
        var squad = new List<PositionSpread.Player> { P("MF", "known mid"), P("DF", "known def"), P("FW", "known fw") };
        squad.AddRange(Enumerable.Range(0, 19).Select(i => P("?", $"u{i}")));
        var spread = PositionSpread.Spread(squad);
        var positions = squad.Select((p, i) => spread[i].Main).ToList();
        Assert.Equal(2, positions.Count(p => p == "GK"));
        Assert.True(positions.Count(p => p is "CB" or "LB" or "RB") >= 6);
        Assert.True(positions.Count(p => p is "CF" or "LWF" or "RWF") >= 5);
    }

    static (TempDir Tmp, WorldDb Db) Imported()
    {
        var tmp = new TempDir();
        var src = tmp.Sub("NewLife");
        NewLifeFixture.Write(src, "Europe",
            [new("100", "Arsenal", 204, "Premier League")],
            Enumerable.Range(0, 20).Select(i => new Player($"{1000 + i}", $"Player {i}", "2000-05-17", "100", Ability: 60 + i)));
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        NewLifeImporter.Import(db, src);
        return (tmp, db);
    }

    static AdditionsFile File(string group) => new()
    {
        Country = 204, Name = "England", Researched = "2026-11-25",
        Leagues =
        [
            new LeagueAdditions
            {
                League = "Premier League", Level = 1, RealClubs = 2,
                MissingClubs =
                [
                    new ClubAddition
                    {
                        Name = "Chelsea",
                        Players = [.. Enumerable.Range(0, 8).Select(i => new PlayerAddition
                        {
                            Name = $"Defender {i}", BirthDate = $"{1995 + i}-01-01", Position = group, Nationality = "England",
                        })],
                    },
                ],
            },
        ],
    };

    static List<string> Positions(WorldDb db) => db.Connection.Query<long>("""
        SELECT p.registered_position FROM player p JOIN club c ON c.id = p.club_id WHERE c.name = 'Chelsea' ORDER BY p.name
        """).Select(x => Schemas.Positions[(int)x]).ToList();

    [Fact]
    public void A_club_accepted_with_group_only_players_gets_a_defence()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = File("DF");
            var plan = AdditionsImporter.Plan(db, file);
            Assert.All(plan.Players, p => Assert.Equal(AdditionStatus.Pending, p.Status));
            AdditionsImporter.Apply(db, file, [.. plan.Clubs.Select(c => c.Key), .. plan.Players.Select(p => p.Key)]);
            var positions = Positions(db);
            Assert.Equal((4, 2, 2), (positions.Count(p => p == "CB"), positions.Count(p => p == "LB"), positions.Count(p => p == "RB")));
        }
    }

    [Fact]
    public void Players_accepted_as_centre_backs_before_are_spread_once()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            // accepted when the file still called every defender a centre-back
            var old = File("CB");
            var plan = AdditionsImporter.Plan(db, old);
            AdditionsImporter.Apply(db, old, [.. plan.Clubs.Select(c => c.Key), .. plan.Players.Select(p => p.Key)]);
            Assert.All(Positions(db), p => Assert.Equal("CB", p));
            // one of them the user has since made a right-back himself
            var edited = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE name = 'Defender 0'");
            db.Update(Schemas.Player, edited, new Dictionary<string, object?> { ["registered_position"] = 3L });

            var now = File("DF");
            Assert.Equal(7, AdditionsImporter.Respread(db, now));
            var positions = Positions(db);
            Assert.Equal("RB", positions[0]);
            Assert.Equal((4, 2, 2), (positions.Count(p => p == "CB"), positions.Count(p => p == "LB"), positions.Count(p => p == "RB")));
            Assert.Equal(0, AdditionsImporter.Respread(db, now));
        }
    }

    [Fact]
    public void A_club_the_file_has_renamed_since_still_has_its_players_spread()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var old = File("CB");
            var plan = AdditionsImporter.Plan(db, old);
            AdditionsImporter.Apply(db, old, [.. plan.Clubs.Select(c => c.Key), .. plan.Players.Select(p => p.Key)]);
            // the file now calls the club by a shorter name, and knows nothing of the players' positions
            var now = File("?");
            now.Leagues[0].MissingClubs[0].Name = "Chelsea FC";
            Assert.Equal(8, AdditionsImporter.Respread(db, now));
            Assert.Contains("GK", Positions(db));
            Assert.Equal(0, AdditionsImporter.Respread(db, now));
        }
    }

    [Fact]
    public void Players_spread_when_accepted_are_not_spread_again()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = File("DF");
            var plan = AdditionsImporter.Plan(db, file);
            AdditionsImporter.Apply(db, file, [.. plan.Clubs.Select(c => c.Key), .. plan.Players.Select(p => p.Key)]);
            Assert.Equal(0, AdditionsImporter.Respread(db, file));
        }
    }
}
