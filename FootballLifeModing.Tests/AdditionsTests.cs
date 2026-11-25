using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using FootballLifeModing.Import.Additions;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

public class AdditionsTests
{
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

    static PlayerAddition P(string name, string birth, string position = "CB", string nationality = "England") =>
        new() { Name = name, BirthDate = birth, Position = position, Nationality = nationality };

    static AdditionsFile File() => new()
    {
        Country = 204, Name = "England", Researched = "2026-10-26",
        Leagues =
        [
            new LeagueAdditions
            {
                League = "Premier League", Level = 1, RealClubs = 2,
                MissingClubs =
                [
                    new ClubAddition { Name = "Chelsea", Players = [P("New Keeper", "1996-02-03", "GK"), P("Young Winger", "2008", "LWF"), P("Player 3", "2000-05-17")] },
                    new ClubAddition { Name = "Arsenal", Players = [P("Someone", "1999-01-01")] },
                ],
                SquadAdditions = [new SquadAddition { Club = "Arsenal", Players = [P("Missing Back", "1998-04-04", "RB"), P("Bad Position", "1998-04-04", "Sweeper")] }],
            },
            new LeagueAdditions { League = "No Such League", Level = 2, MissingClubs = [new ClubAddition { Name = "Ghost FC" }] },
        ],
    };

    [Fact]
    public void Plan_shows_what_can_be_added_and_why_not()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var plan = AdditionsImporter.Plan(db, File());
            var top = plan.Leagues[0];
            Assert.Null(top.Problem);
            Assert.Equal(1, top.ClubsInData);
            Assert.Equal(70, top.EstimateLevel);                     // Arsenal's players are 60 … 79

            Assert.Equal(AdditionStatus.Pending, top.Clubs[0].Status);
            Assert.Equal(AdditionStatus.Exists, top.Clubs[1].Status);
            var existing = top.Clubs[0].Players[2];
            Assert.Equal((AdditionStatus.Exists, "in the database at Arsenal"), (existing.Status, existing.Problem));

            Assert.Equal(AdditionStatus.Exists, AdditionsImporter.Plan(db, new AdditionsFile
            {
                Country = 204, Name = "England",
                Leagues = [new LeagueAdditions { League = "Premier League", SquadAdditions = [new SquadAddition { Club = "Arsenal", Players = [P("Player 4", "2000")] }] }],
            }).Leagues[0].Squads[0].Players[0].Status);                           // a bare year matches on the year

            var squad = top.Squads.Single();
            Assert.NotNull(squad.ClubId);
            Assert.Equal(AdditionStatus.Pending, squad.Players[0].Status);
            Assert.Equal(AdditionStatus.Invalid, squad.Players[1].Status);
            Assert.Contains("position", squad.Players[1].Problem);

            var missing = plan.Leagues[1];
            Assert.Contains("isn't a league", missing.Problem);
            Assert.Equal(AdditionStatus.Invalid, missing.Clubs.Single().Status);
        }
    }

    [Fact]
    public void Accepting_adds_clubs_with_squads_and_players_with_estimated_ratings()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = File();
            var plan = AdditionsImporter.Plan(db, file);
            var keys = new[] { plan.Leagues[0].Clubs[0].Key, plan.Leagues[0].Squads[0].Players[0].Key, plan.Leagues[0].Squads[0].Players[1].Key };

            Assert.Equal((1, 3, 0), AdditionsImporter.Apply(db, file, keys));   // the club, its 2 new players and Missing Back

            var chelsea = db.Clubs("Chelsea").Single();
            Assert.Equal(2, chelsea.Players);
            var keeper = db.Players("New Keeper").Single();
            var row = db.Row(Schemas.Player, keeper.Id);
            Assert.Equal(1L, row["ratings_estimated"]);
            Assert.Equal(0L, row["registered_position"]);
            Assert.InRange(keeper.Level, 68, 72);
            Assert.InRange(db.Players("Young Winger").Single().Level, 63, 69);   // under 21: a few below the league
            Assert.Equal(1L, db.Row(Schemas.Player, db.Players("Young Winger").Single().Id)["birth_date_approx"]);
            Assert.Equal(21, db.Clubs("Arsenal").Single().Players);

            var after = AdditionsImporter.Plan(db, file);
            Assert.Equal(AdditionStatus.Added, after.Leagues[0].Clubs[0].Status);
            Assert.Equal(AdditionStatus.Added, after.Leagues[0].Squads[0].Players[0].Status);
            Assert.Equal((0, 0, 0), AdditionsImporter.Apply(db, file, keys));     // nothing twice
        }
    }

    [Fact]
    public void Players_the_database_has_elsewhere_move_only_when_picked_and_the_move_can_be_undone()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = File();
            var plan = AdditionsImporter.Plan(db, file);
            var club = plan.Leagues[0].Clubs[0];
            var existing = club.Players[2];                                  // Player 3, at Arsenal
            Assert.NotNull(existing.ExistingId);

            Assert.Equal((1, 2, 0), AdditionsImporter.Apply(db, file, [club.Key]));
            Assert.Equal("Arsenal", db.Players("Player 3").Single().Club);

            // picked later, once the club is in
            Assert.Equal((0, 0, 1), AdditionsImporter.Apply(db, file, [existing.Key]));
            Assert.Equal("Chelsea", db.Players("Player 3").Single().Club);
            Assert.Equal(AdditionStatus.Moved, AdditionsImporter.Plan(db, file).Leagues[0].Clubs[0].Players[2].Status);

            db.Undo(db.EditLog().Single(e => e.Field == "club_id").Id);
            Assert.Equal("Arsenal", db.Players("Player 3").Single().Club);
        }
    }

    /// <summary>
    /// A league the database doesn't have yet (Moldova's Liga 2) is created with the first club
    /// accepted into it, and a club the database has elsewhere moves into it when its move is picked.
    /// </summary>
    [Fact]
    public void A_new_league_is_created_with_its_first_club_and_clubs_move_into_it_when_picked()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var known = P("Player 2", "2000-05-17", "CF", "Martinique");
            known.Club = "Arsenal";
            var file = new AdditionsFile
            {
                Country = 204, Name = "England",
                Leagues =
                [
                    new LeagueAdditions
                    {
                        League = "Northern League", Level = 2, RealClubs = 2, New = true,
                        MissingClubs = [new ClubAddition { Name = "Darlington", Players = [P("Quaker Keeper", "1995-01-01", "GK")] }],
                        MovedClubs = [new ClubMove { Club = "Arsenal" }, new ClubMove { Club = "Nobody FC" }],
                    },
                ],
            };
            var plan = AdditionsImporter.Plan(db, file).Leagues[0];
            Assert.Null(plan.Problem);
            Assert.True(plan.New);
            Assert.Equal(AdditionStatus.Pending, plan.Clubs[0].Status);
            var moves = plan.Moves!;
            Assert.Equal((AdditionStatus.Pending, "in Premier League now"), (moves[0].Status, moves[0].Problem));
            Assert.Equal(AdditionStatus.Invalid, moves[1].Status);
            Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT id FROM competition WHERE source_name = 'Northern League'"));

            var (clubs, players, moved) = AdditionsImporter.Apply(db, file, [plan.Clubs[0].Key, moves[0].Key]);
            Assert.Equal((1, 1, 1), (clubs, players, moved));
            var league = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE source_name = 'Northern League'");
            Assert.Equal(["Arsenal", "Darlington"],
                db.Connection.Query<string>("SELECT name FROM club WHERE competition_id = @league ORDER BY name", new { league }));

            var after = AdditionsImporter.Plan(db, file).Leagues[0];
            Assert.False(after.New);
            Assert.Equal(AdditionStatus.Moved, after.Moves![0].Status);
            Assert.Equal(AdditionStatus.Added, after.Clubs[0].Status);
        }
    }

    /// <summary>
    /// A league new to the database has no rated players of its own, so its unrated ones used to
    /// come in at the default for their level: Myanmar's at 70, above most of Africa's top
    /// flights. The players the file finds elsewhere in the database are that league's real ones,
    /// so they set its level instead.
    /// </summary>
    [Fact]
    public void A_new_league_is_estimated_from_its_players_the_database_already_has()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var known = P("Player 2", "2000-05-17", "CF", "Martinique");
            known.Club = "Arsenal";
            var file = new AdditionsFile
            {
                Country = 204, Name = "England",
                Leagues =
                [
                    new LeagueAdditions
                    {
                        League = "Northern League", Level = 2, RealClubs = 1, New = true,
                        MissingClubs = [new ClubAddition { Name = "Darlington", Players =
                            [.. Enumerable.Range(0, 5).Select(i => P($"Player {i}", "2000")), P("Unknown Man", "1997")] }],
                    },
                ],
            };
            Assert.Equal(62, AdditionsImporter.Plan(db, file).Leagues[0].EstimateLevel);   // Players 0 … 4 are 60 … 64

            file.Leagues[0].MissingClubs[0].Players = [P("Unknown Man", "1997")];
            Assert.Equal(PlayerEstimate.DefaultLevel(2), AdditionsImporter.Plan(db, file).Leagues[0].EstimateLevel);
        }
    }

    /// <summary>
    /// An estimated player takes his club's rated level, pulled towards the league's by
    /// EstimatedRatings.Prior players: a club of rated players sets its own level, a club with
    /// none takes the league's, so a league isn't flat at the level of its one rated club.
    /// </summary>
    [Fact]
    public void Estimated_players_follow_the_rated_players_of_their_club_and_league()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = File();
            var plan = AdditionsImporter.Plan(db, file);
            AdditionsImporter.Apply(db, file, [plan.Leagues[0].Clubs[0].Key, plan.Leagues[0].Squads[0].Players[0].Key]);
            Assert.InRange(db.Players("New Keeper").Single().Level, 68, 72);           // Chelsea has no rated players: the league's 69.5

            // Arsenal's best five go to Chelsea: Chelsea's estimate rises towards their 77, Arsenal's falls
            var chelsea = db.Clubs("Chelsea").Single().Id;
            db.Connection.Execute("UPDATE player SET club_id = @chelsea WHERE ratings_estimated = 0 AND level >= 75", new { chelsea });
            Assert.True(EstimatedRatings.Rerate(db) > 0);
            Assert.InRange(db.Players("New Keeper").Single().Level, 71, 75);            // (5 × 77 + 5 × 69.5) / 10
            Assert.InRange(db.Players("Missing Back").Single().Level, 64, 68);          // (15 × 67 + 5 × 69.5) / 20

            // a hand-edited player keeps his abilities
            var back = db.Players("Missing Back").Single();
            db.Update(Schemas.Player, back.Id, new Dictionary<string, object?> { ["speed"] = 99L });
            back = db.Players("Missing Back").Single();
            db.Connection.Execute("UPDATE player SET club_id = (SELECT id FROM club WHERE name = 'Arsenal') WHERE club_id = @chelsea AND ratings_estimated = 0", new { chelsea });
            EstimatedRatings.Rerate(db);
            Assert.Equal(back.Level, db.Players("Missing Back").Single().Level);
            Assert.InRange(db.Players("New Keeper").Single().Level, 68, 72);
        }
    }

    [Fact]
    public void Rejections_stick_until_taken_back()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = File();
            var key = AdditionsImporter.Plan(db, file).Leagues[0].Clubs[0].Key;
            Assert.Equal(1, AdditionsImporter.Reject(db, 204, [key]));
            Assert.Equal(AdditionStatus.Rejected, AdditionsImporter.Plan(db, file).Leagues[0].Clubs[0].Status);
            Assert.Equal((0, 0, 0), AdditionsImporter.Apply(db, file, [key]));

            Assert.Equal(1, AdditionsImporter.Unreject(db, 204, [key]));
            Assert.Equal(AdditionStatus.Pending, AdditionsImporter.Plan(db, file).Leagues[0].Clubs[0].Status);
        }
    }

    [Theory]
    [InlineData("GK")]
    [InlineData("CB")]
    [InlineData("RB")]
    [InlineData("DMF")]
    [InlineData("CMF")]
    [InlineData("LMF")]
    [InlineData("AMF")]
    [InlineData("RWF")]
    [InlineData("SS")]
    [InlineData("CF")]
    public void Estimated_players_come_out_at_the_wanted_level(string position)
    {
        foreach (var level in new[] { 50, 60, 70, 80 })
        foreach (var seed in new[] { "a", "b", "c" })
        {
            var values = PlayerEstimate.Abilities(position, level, 25, seed);
            values["registered_position"] = Array.IndexOf(Schemas.Positions, position);
            Assert.InRange(PlayerLevel.Of(c => values[c]), level - 2, level + 2);
        }
    }
    [Fact]
    public void A_countrys_own_players_bring_their_nation_and_go_to_their_club_or_free()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            // Martinique has no player in the game file, so no nation: data/nations.csv knows it
            NationName[] names = [new(904, "Martinique", "MTQ", Array.IndexOf(Schemas.Confederations, "CONCACAF"))];
            var known = P("Player 2", "2000-05-17", "CF", "Martinique");
            known.Club = "Arsenal";
            var file = new AdditionsFile
            {
                Country = 904, Name = "Martinique", FreeAgentLevel = 58,
                Players =
                [
                    P("Local Keeper", "1995-01-01", "GK", "Martinique"),
                    known,
                    new PlayerAddition { Name = "Abroad", BirthDate = "1999", Position = "CMF", Nationality = "Martinique", Club = "Arsenal" },
                    new PlayerAddition { Name = "Nowhere", BirthDate = "1999", Position = "CMF", Nationality = "Martinique", Club = "Ghost FC" },
                ],
            };

            Assert.Contains("isn't a nation", AdditionsImporter.Plan(db, file).Leagues.Single().Squads[0].Players[0].Problem);
            var own = AdditionsImporter.Plan(db, file, names).Leagues.Single();
            Assert.Equal(AdditionsImporter.OwnPlayers, own.League);
            var all = own.Squads.SelectMany(s => s.Players).ToDictionary(p => p.Name);
            Assert.Equal(AdditionStatus.Pending, all["Local Keeper"].Status);
            Assert.Equal(AdditionStatus.Exists, all["Player 2"].Status);      // at his club already, but English
            Assert.NotNull(all["Player 2"].ExistingId);
            Assert.Equal(AdditionStatus.Invalid, all["Nowhere"].Status);

            Assert.Equal((0, 2, 1), AdditionsImporter.Apply(db, file, all.Values.Select(p => p.Key).ToList(), names));

            var nation = db.Connection.QuerySingle<(long Id, string Code, long GameId)>("SELECT id, code, game_id FROM nation WHERE name = 'Martinique'");
            Assert.Equal(("MTQ", 904L), (nation.Code, nation.GameId));
            var keeper = db.Row(Schemas.Player, db.Players("Local Keeper").Single().Id);
            Assert.Null(keeper["club_id"]);
            Assert.Equal(nation.Id, keeper["nation_id"]);
            var arsenal = db.Clubs("Arsenal").Single().Id;
            Assert.Equal(arsenal, db.Row(Schemas.Player, db.Players("Abroad").Single().Id)["club_id"]);
            var moved = db.Row(Schemas.Player, db.Players("Player 2").Single().Id);
            Assert.Equal((arsenal, nation.Id), ((long)moved["club_id"]!, (long)moved["nation_id"]!));
            Assert.Equal(1, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM nation WHERE name = 'Martinique'"));
        }
    }
}
