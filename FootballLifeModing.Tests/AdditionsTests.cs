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
}
