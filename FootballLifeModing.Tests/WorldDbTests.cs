using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

public class WorldDbTests
{
    static (TempDir Tmp, WorldDb Db) Imported()
    {
        var tmp = new TempDir();
        var src = tmp.Sub("NewLife");
        NewLifeFixture.Write(src, "Europe",
            [new("100", "Arsenal", 204, "Premier League"), new("98304", "Arsenal", 204, "Premier League"), new("98305", "Bude Town", 204, "")],
            Enumerable.Range(0, 20).Select(i => new Player($"{1000 + i}", $"Player {i}", "2000-05-17", "100", Ability: 60 + i))
                .Append(new Player("2000", "No Nation", "1990-01-01", "98304", Nationality: ""))
                .Append(new Player("2001", "Wrong Age", "2000-05-17", "98304", Age: "40", GameId: "5778", Position: "GK")));
        NewLifeFixture.Write(src, "Free agents", [], [new Player("3000", "Free Man", "1999-08-31", "", Nationality: "236")]);
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var result = NewLifeImporter.Import(db, src);
        Assert.Equal(2, result.Parts);
        return (tmp, db);
    }

    [Fact]
    public void Imports_clubs_leagues_players_and_records_what_is_odd()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var c = db.Counts();
            Assert.Equal((2L, 1L, 3L, 23L, 1L), (c.Nations, c.Competitions, c.Clubs, c.Players, c.FreeAgents));
            Assert.Equal("England", db.Nations().Single(n => n.GameId == 204).Name);

            var arsenal = db.Clubs("Arsenal").First(x => x.Players == 20);
            Assert.DoesNotContain("game_team_id", db.Row(Schemas.Club, arsenal.Id).Keys);
            var best = db.Players(clubId: arsenal.Id, limit: 1).Single();
            Assert.Equal(("Player 19", 79L), (best.Name, best.Level));

            var free = db.Players(freeAgents: true).Single();
            Assert.Equal(1L, db.Row(Schemas.Player, free.Id)["birth_date_approx"]);

            var kinds = db.ImportIssueKinds().ToDictionary(k => k.Kind, k => k.Count);
            Assert.Equal(2, kinds["club_small_squad"]);            // the second Arsenal and Bude Town
            Assert.Equal(1, kinds["club_duplicate_name"]);
            Assert.Equal(1, kinds["club_no_league"]);
            Assert.Equal(1, kinds["player_no_nationality"]);
            Assert.Equal(1, kinds["player_age_mismatch"]);

            var again = Assert.Throws<InvalidOperationException>(() => NewLifeImporter.Import(db, Path.Combine(tmp.Path, "NewLife")));
            Assert.Contains("already has a NewLife import", again.Message);
        }
    }

    [Fact]
    public void Edits_are_validated_logged_and_can_be_undone()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var p = db.Players("Player 3").Single();
            Assert.Throws<ArgumentException>(() => db.Update(Schemas.Player, p.Id, new Dictionary<string, object?> { ["speed"] = 120L }));

            db.Update(Schemas.Player, p.Id, new Dictionary<string, object?> { ["speed"] = 90L, ["name"] = "Renamed" });
            Assert.Equal(90L, db.Row(Schemas.Player, p.Id)["speed"]);
            Assert.Equal(66L, db.Players("Renamed").Single().Level);   // best 10 outfield: nine 63s and the 90
            var log = db.EditLog();
            Assert.Equal(2, log.Count);
            Assert.All(log, e => Assert.Equal("Renamed", e.EntityName));

            var speed = log.Single(e => e.Field == "speed");
            Assert.Equal(("63", "90"), (speed.OldValue, speed.NewValue));
            db.Undo(speed.Id);
            Assert.Equal(63L, db.Row(Schemas.Player, p.Id)["speed"]);
            Assert.Throws<InvalidOperationException>(() => db.Undo(speed.Id));

            // a field changed again since can't be undone past the later change
            var name = db.EditLog().Single(e => e.Field == "name" && e.Origin == "editor");
            db.Update(Schemas.Player, p.Id, new Dictionary<string, object?> { ["name"] = "Renamed Again" });
            Assert.Throws<InvalidOperationException>(() => db.Undo(name.Id));
        }
    }

    [Fact]
    public void A_nations_file_names_countries_and_each_rename_can_be_undone()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            Assert.Equal("Spain", db.Nations().Single(n => n.GameId == 236).Name);   // known without a file
            var file = Path.Combine(tmp.Path, "nations.csv");
            File.WriteAllText(file, "fl26_id,name,code,confederation,confidence\n236,España,ESP,UEFA,high\n999,Nowhere,NOW,UEFA,low\n204,,,,unknown\n");
            var names = CountryNames.Load(file);
            Assert.Equal([new NationName(236, "España", "ESP", 1), new NationName(999, "Nowhere", "NOW", 1)], names);

            Assert.Equal(1, CountryNames.Apply(db, names));        // 999 isn't in the database, 204 has no name
            var spain = db.Nations().Single(n => n.GameId == 236);
            Assert.Equal(("España", "ESP", "UEFA"), (spain.Name, spain.Code, spain.ConfederationName));
            Assert.Equal(0, CountryNames.Apply(db, names));        // nothing left to change

            var rename = db.EditLog().Single(e => e.Field == "name");
            Assert.Equal(CountryNames.Origin, rename.Origin);
            db.Undo(rename.Id);
            Assert.Equal("Spain", db.Nations().Single(n => n.GameId == 236).Name);
        }
    }

    [Fact]
    public void The_import_takes_names_codes_and_confederations_from_the_nations_file()
    {
        using var tmp = new TempDir();
        var src = tmp.Sub("NewLife");
        NewLifeFixture.Write(src, "Asia", [new("500", "Kashima Antlers", 13, "J1 League")], [new Player("1", "Japanese Player", "2000-01-02", "500", Nationality: "13")]);
        var file = Path.Combine(tmp.Path, "nations.csv");
        File.WriteAllText(file, "fl26_id,name,code,confederation\n13,Japan,JPN,AFC\n");
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        NewLifeImporter.Import(db, src, nationsFile: file);

        var japan = db.Nations().Single();
        Assert.Equal(("Japan", "JPN", "AFC"), (japan.Name, japan.Code, japan.ConfederationName));
        Assert.DoesNotContain(db.ImportIssueKinds(), k => k.Kind == "nation_unnamed");
    }

    [Fact]
    public void A_version_1_database_loses_its_FL26_columns_and_keeps_its_data()
    {
        var (tmp, db) = Imported();
        using (tmp)
        {
            var path = db.Path;
            var players = db.Counts().Players;
            // put the database back the way version 1 made it
            db.Connection.Execute("""
                ALTER TABLE club ADD COLUMN in_game INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE club ADD COLUMN game_team_id INTEGER;
                ALTER TABLE player ADD COLUMN game_player_id INTEGER;
                """);
            db.SetMeta("schema_version", "1");
            db.Dispose();

            using var upgraded = WorldDb.Open(path);
            Assert.Equal(WorldDb.SchemaVersion.ToString(), upgraded.GetMeta("schema_version"));
            Assert.Equal(1L, upgraded.Connection.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'ratings_estimated'"));
            Assert.Equal(players, upgraded.Counts().Players);
            Assert.Equal(0L, upgraded.Connection.ExecuteScalar<long>(
                "SELECT count(*) FROM pragma_table_info('club') WHERE name IN ('in_game', 'game_team_id')"));
            Assert.Equal(0L, upgraded.Connection.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'game_player_id'"));
        }
    }

    [Fact]
    public void A_save_stamped_with_todays_version_but_missing_a_career_table_gets_it_on_open()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Path, "save.fl26db");
        using (var db = WorldDb.Open(path))
            db.Connection.Execute("DROP TABLE career_world_request");

        using var reopened = WorldDb.Open(path);
        Assert.Equal(WorldDb.SchemaVersion.ToString(), reopened.GetMeta("schema_version"));
        Assert.Equal(1L, reopened.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_world_request'"));
    }

    [Fact]
    public void Snapshots_copy_the_whole_database()
    {
        var (tmp, db) = Imported();
        using (tmp)
        using (db)
        {
            var file = db.Snapshot(tmp.Sub("snapshots"), "before bulk edit");
            Assert.EndsWith("-before-bulk-edit.fl26db", file);
            using var copy = WorldDb.Open(file);
            Assert.Equal(db.Counts(), copy.Counts());
        }
    }

    [Fact]
    public void An_old_save_gets_continental_extra_time_put_into_the_score()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "world.fl26db");
        using (var db = WorldDb.Open(file))
        {
            void Leg(long tie, long leg, long home, long away, long hg, long ag, long? eh, long? ea, string? decided) => db.Connection.Execute("""
                INSERT INTO career_cont_match (edition, competition, stage, tie, leg, date, home_club_id, away_club_id,
                                               home_goals, away_goals, extra_home_goals, extra_away_goals, winner_club_id, decided_by)
                VALUES (2027, 'xcl', 'x-sf', @tie, @leg, '2027-04-01', @home, @away, @hg, @ag, @eh, @ea, 2, @decided)
                """, new { tie, leg, home, away, hg, ag, eh, ea, decided });
            // level after both legs' ninety minutes and played out afterwards: extra time written beside the score
            Leg(1, 1, 1, 2, 1, 0, null, null, "extra time");
            Leg(1, 2, 2, 1, 1, 0, 1, 0, "extra time");
            // extra time played on the pitch: already in the score
            Leg(2, 1, 1, 2, 0, 0, null, null, "extra time");
            Leg(2, 2, 2, 1, 2, 1, 1, 0, "extra time");
            db.Connection.Execute("DELETE FROM meta WHERE key = 'cont_extra_in_score'");
        }
        using (var db = WorldDb.Open(file))
        {
            var scores = db.Connection.Query<(long Tie, long Leg, long Hg, long Ag)>(
                "SELECT tie, leg, home_goals, away_goals FROM career_cont_match ORDER BY tie, leg").ToList();
            Assert.Equal([(1L, 1L, 1L, 0L), (1L, 2L, 2L, 0L), (2L, 1L, 0L, 0L), (2L, 2L, 2L, 1L)], scores);
        }
        // and only once
        using (var db = WorldDb.Open(file))
            Assert.Equal(2, db.Connection.ExecuteScalar<long>("SELECT home_goals FROM career_cont_match WHERE tie = 1 AND leg = 2"));
    }
}
