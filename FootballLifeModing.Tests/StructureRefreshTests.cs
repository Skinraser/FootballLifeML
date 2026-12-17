using System.Text.Json.Nodes;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>A career's own structure files, taken from the general folder one competition at a time (CareerGame.StructureRefresh).</summary>
public class StructureRefreshTests
{
    const int Season = 2026;

    /// <summary>A career playing from a folder of its own, with a general folder beside it that starts the same.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, string Own, string General) Career()
    {
        var (tmp, db, own, clubs) = ContinentalTests.Continent(Season);
        var general = Path.Combine(tmp.Path, "general");
        CareerGame.CopyFolder(own, general);
        // the first country has a cup, the same in both folders to begin with
        foreach (var dir in new[] { own, general }) Edit(dir, 1, file => file["cups"] = Cup("Test Cup"));
        var game = new CareerGame(db, own).FromGeneral(general);
        game.Start("Manager", clubs[0], seed: 3);
        return (tmp, db, game, own, general);
    }

    static JsonArray Cup(string name) => new(new JsonObject
    {
        ["id"] = "tsa-cup", ["name"] = name, ["entries"] = new JsonArray(),
        ["rounds"] = new JsonArray(
            new JsonObject { ["id"] = "r1", ["name"] = "First round", ["date"] = $"{Season}-09-01" },
            new JsonObject { ["id"] = "f", ["name"] = "Final", ["date"] = $"{Season + 1}-05-01" }),
    });

    static string FileOf(string dir, int country) =>
        new StructureStore(dir).LoadAll().First(f => f.Structure.Country == country).Path;

    static void Edit(string dir, int country, Action<JsonObject> change)
    {
        var path = FileOf(dir, country);
        var file = (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;
        change(file);
        File.WriteAllText(path, file.ToJsonString());
    }

    static JsonObject Read(string dir, int country) => (JsonObject)JsonNode.Parse(File.ReadAllText(FileOf(dir, country)))!;

    [Fact]
    public void A_country_takes_the_general_folder_at_its_season_end_but_a_cup_being_played_keeps_its_own()
    {
        var (tmp, db, game, own, general) = Career();
        using var _t = tmp;
        using var _d = db;
        // the general folder gets a longer league and a renamed cup
        Edit(general, 1, file =>
        {
            file["leagues"]![0]!["rounds"] = 4;
            file["cups"] = Cup("Renamed Cup");
        });
        // and the cup's edition is being played: its first round is drawn and there is no final yet
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club LIMIT 1");
        db.Connection.Execute("INSERT INTO career_cup_entry (season, cup, round, club_id) VALUES (@Season, 'tsa-cup', 'r1', @club)", new { Season, club });
        db.Connection.Execute("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id)
            VALUES (@Season, 'tsa-cup', 'r1', 1, 0, @date, @club)
            """, new { Season, club, date = $"{Season}-09-01" });

        // nothing changes the career's files until a refresh is due
        Assert.Equal(2, (int)Read(own, 1)["leagues"]![0]!["rounds"]!);

        // the country settles: its league takes the new format, its cup keeps the one it is playing
        game.RefreshCountry(1, leagues: true);
        Assert.Equal(4, (int)Read(own, 1)["leagues"]![0]!["rounds"]!);
        Assert.Equal("Test Cup", (string?)Read(own, 1)["cups"]![0]!["name"]);

        // once the final is decided, the cup takes the general folder's version too
        db.Connection.Execute("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, home_club_id, winner_club_id)
            VALUES (@Season, 'tsa-cup', 'f', 2, 0, '2027-05-01', @club, @club)
            """, new { Season, club });
        game.RefreshCountry(1, leagues: false);
        Assert.Equal("Renamed Cup", (string?)Read(own, 1)["cups"]![0]!["name"]);
        // and the general folder itself is never written
        Assert.Equal("Renamed Cup", (string?)Read(general, 1)["cups"]![0]!["name"]);
    }

    [Fact]
    public void A_continental_competition_takes_the_general_folder_only_between_editions()
    {
        var (tmp, db, game, own, general) = Career();
        using var _t = tmp;
        using var _d = db;
        var file = Path.Combine(general, "confederations", "test", "tcl.json");
        var tcl = (JsonObject)JsonNode.Parse(File.ReadAllText(file))!;
        tcl["name"] = "Renamed Champions League";
        File.WriteAllText(file, tcl.ToJsonString());
        string Name() => (string)JsonNode.Parse(File.ReadAllText(Path.Combine(own, "confederations", "test", "tcl.json")))!["name"]!;

        // an edition of it is being played: a stage of it has been drawn (a club edition is drawn
        // as soon as it can be, so the career's first day may have drawn it already)
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club LIMIT 1");
        db.Connection.Execute("INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@Season, 'tcl', 'tcl-grp', @club)", new { Season, club });
        db.Connection.Execute("INSERT OR IGNORE INTO career_cont_drawn (edition, competition, stage) VALUES (@Season, 'tcl', 'tcl-grp')", new { Season });
        game.RefreshBody("test", new DateOnly(Season, 10, 1));
        Assert.Equal("Test Champions League", Name());

        // it is won, and the next edition takes the new version
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@Season, 'tcl', @club)", new { Season, club });
        game.RefreshBody("test", new DateOnly(Season + 1, 6, 1));
        Assert.Equal("Renamed Champions League", Name());
    }

    [Fact]
    public void The_turn_of_the_year_brings_a_country_the_career_has_never_had()
    {
        var (tmp, db, game, own, general) = Career();
        using var _t = tmp;
        using var _d = db;
        var copy = StructureStore.Load(FileOf(general, 1));
        copy.Country = 77;
        copy.Name = "Country New";
        StructureStore.Save(Path.Combine(general, "country-new.json"), copy);

        game.RefreshIdle(new DateOnly(Season + 1, 7, 1));

        Assert.Contains(new StructureStore(own).LoadAll(), f => f.Structure.Country == 77);
    }

    [Fact]
    public void An_edit_mid_season_waits_for_the_next_season()
    {
        var (tmp, db, own, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var general = Path.Combine(tmp.Path, "general");
        CareerGame.CopyFolder(own, general);
        var game = new CareerGame(db, own).FromGeneral(general);
        game.Start("Manager", clubs[0], seed: 3);
        var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[0] });
        long Matches(int season) => db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE competition_id = @league AND season = @season", new { league, season });
        var laidOut = Matches(Season);

        // half way through the season, the general folder has the league play each other four times
        PlayTo(game, clubs[0], $"{Season}-12-01");
        Edit(general, 1, file => file["leagues"]![0]!["rounds"] = 4);
        PlayTo(game, clubs[0], $"{Season + 1}-07-05");

        // the season being played kept its two rounds; the next one is laid out with four
        Assert.Equal(laidOut, Matches(Season));
        Assert.Equal(laidOut * 2, Matches(Season + 1));
        Assert.Equal(4, (int)Read(own, 1)["leagues"]![0]!["rounds"]!);
    }

    static void PlayTo(CareerGame game, long mine, string until)
    {
        for (var i = 0; i < 4000; i++)
        {
            var step = game.Continue();
            if (string.CompareOrdinal(step.Date, until) >= 0) return;
            if (step.Stopped == "match" && game.NextToPlay(mine) is { } f) game.Simulate(f);
        }
    }

    [Fact]
    public void A_career_without_a_general_folder_plays_its_own_as_it_is()
    {
        var (tmp, db, own, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, own);
        game.Start("Manager", clubs[0], seed: 3);
        var before = File.ReadAllText(FileOf(own, 1));
        Assert.False(game.RefreshCountry(1, leagues: true));
        Assert.Equal(before, File.ReadAllText(FileOf(own, 1)));
    }

    /// <summary>
    /// A competition with teams waiting in it from their qualifying, but nothing of it drawn or
    /// played, has not started: an edit to it reaches the career the next day, not on the turn of
    /// the year. Once a stage is drawn it keeps its version; and a version without the stage the
    /// waiting teams were sent to is not taken.
    /// </summary>
    [Fact]
    public void A_competition_not_started_takes_an_edit_the_next_day()
    {
        var (tmp, db, game, own, general) = Career();
        using var _t = tmp;
        using var _d = db;
        var file = Path.Combine(general, "confederations", "test", "tcl.json");
        void Rename(string name, bool dropGroups = false)
        {
            var tcl = (JsonObject)JsonNode.Parse(File.ReadAllText(file))!;
            tcl["name"] = name;
            if (dropGroups) ((JsonObject)tcl["stages"]!.AsArray().First(st => (string?)st!["id"] == "tcl-grp")!)["id"] = "tcl-league";
            File.WriteAllText(file, tcl.ToJsonString());
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(name.Length));
        }
        string Name() => (string)JsonNode.Parse(File.ReadAllText(Path.Combine(own, "confederations", "test", "tcl.json")))!["name"]!;
        var day = new DateOnly(Season, 10, 1);
        // a club edition is drawn as soon as it can be, so the career's first day drew it: undone
        // here, for a competition nothing of which has been drawn yet
        db.Connection.Execute("DELETE FROM career_cont_match WHERE competition = 'tcl'");
        db.Connection.Execute("DELETE FROM career_cont_drawn WHERE competition = 'tcl'");
        db.Connection.Execute("DELETE FROM career_cont_entry WHERE competition = 'tcl'");
        game.RefreshUpcoming(day);

        // teams already sent to its groups, nothing drawn: the edit is taken
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club LIMIT 1");
        db.Connection.Execute("INSERT INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@Season, 'tcl', 'tcl-grp', @club)", new { Season, club });
        Rename("Renamed Champions League");
        game.RefreshUpcoming(day);
        Assert.Equal("Renamed Champions League", Name());

        // a version that no longer has the stage they wait in would leave them nowhere
        Rename("Without its groups", dropGroups: true);
        game.RefreshUpcoming(day);
        Assert.Equal("Renamed Champions League", Name());

        // drawn: it is being played, and keeps what it has
        db.Connection.Execute("INSERT INTO career_cont_drawn (edition, competition, stage) VALUES (@Season, 'tcl', 'tcl-grp')", new { Season });
        Rename("Changed while played");
        game.RefreshUpcoming(day);
        Assert.Equal("Renamed Champions League", Name());
    }

    /// <summary>A domestic cup with its entries in but no tie drawn takes an edit the next day.</summary>
    [Fact]
    public void A_cup_not_drawn_takes_an_edit_the_next_day()
    {
        var (tmp, db, game, own, general) = Career();
        using var _t = tmp;
        using var _d = db;
        game.RefreshUpcoming(new DateOnly(Season, 8, 1));
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club LIMIT 1");
        db.Connection.Execute("INSERT INTO career_cup_entry (season, cup, round, club_id) VALUES (@Season, 'tsa-cup', 'r1', @club)", new { Season, club });
        Edit(general, 1, f => f["cups"] = Cup("Renamed Cup"));
        File.SetLastWriteTimeUtc(FileOf(general, 1), DateTime.UtcNow.AddMinutes(1));

        game.RefreshUpcoming(new DateOnly(Season, 8, 2));

        Assert.Equal("Renamed Cup", (string?)Read(own, 1)["cups"]![0]!["name"]);
    }
}
