using System.Net.Http.Json;
using System.Text.Json;
using FootballLifeModing.Api;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

/// <summary>The career's world calendar over HTTP: what is being played on a day, and one competition's rounds.</summary>
public sealed class WorldCalendarApiTests : IAsyncLifetime
{
    readonly TempDir _tmp = new();
    WebApplication _app = null!;
    HttpClient _http = null!;
    string _db = null!;

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    static string Checkout()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) dir = Path.GetDirectoryName(dir)!;
        return dir;
    }

    public async Task InitializeAsync()
    {
        var src = _tmp.Sub("NewLife");
        NewLifeFixture.Write(src, "Europe",
            [new("100", "Arsenal", 204, "Premier League"), new("101", "Chelsea", 204, "Premier League")],
            Enumerable.Range(0, 24).Select(i => new Player($"{1000 + i}", $"Player {i:00}", "2000-05-17", i < 12 ? "100" : "101", Ability: 55 + i)));
        var db = _db = Path.Combine(_tmp.Path, "world.fl26db");
        using (var w = WorldDb.Open(db)) NewLifeImporter.Import(w, src);

        // the real structure files, so the calendar is the one the career plays
        var structures = Path.Combine(Checkout(), "data", "structures");

        _app = ApiHost.Build(new ApiOptions(db, structures, "http://127.0.0.1:0", null, _tmp.Sub("snapshots"), ApiApp.Career));
        await _app.StartAsync();
        var url = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(url) };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _tmp.Dispose();
    }

    async Task<JsonElement> Get(string url) => await _http.GetFromJsonAsync<JsonElement>(url, Json);

    [Fact]
    public async Task A_day_in_October_has_the_leagues_underway_and_the_summer_cups_not_yet()
    {
        var season = DateOnly.FromDateTime(DateTime.Today).Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var view = await Get($"/api/career/world?date={season}-10-17");
        Assert.Equal($"{season}-10-17", view.GetProperty("date").GetString());
        Assert.True(view.GetProperty("underway").GetInt32() > 20);

        var all = view.GetProperty("competitions").EnumerateArray().ToList();
        var premier = all.Single(c => c.GetProperty("id").GetString() == "eng-1");
        Assert.Equal("underway", premier.GetProperty("state").GetString());
        Assert.Equal("England", premier.GetProperty("scope").GetString());
        // our own nation id, which the flag is drawn by, not the 204 FL26 writes in the structure file
        Assert.Equal(1, premier.GetProperty("nationId").GetInt32());
        Assert.Equal(38, premier.GetProperty("stages").GetInt32());
        Assert.StartsWith("Matchday ", premier.GetProperty("stage").GetString());

        // the underway ones come first, and every row says where it has got to
        Assert.Equal("underway", all[0].GetProperty("state").GetString());
        Assert.All(all.Where(c => c.GetProperty("state").GetString() == "underway"),
            c => Assert.False(string.IsNullOrEmpty(c.GetProperty("stage").GetString())));
    }

    [Fact]
    public async Task The_day_before_a_season_starts_has_nothing_underway_in_that_country()
    {
        var season = DateOnly.FromDateTime(DateTime.Today).Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var view = await Get($"/api/career/world?date={season}-07-02&scope=england");
        var all = view.GetProperty("competitions").EnumerateArray().ToList();
        Assert.NotEmpty(all);
        Assert.All(all, c => Assert.Equal("England", c.GetProperty("scope").GetString()));
        Assert.Equal(0, view.GetProperty("underway").GetInt32());
    }

    [Fact]
    public async Task A_competition_gives_its_rounds_with_the_one_being_played()
    {
        var season = DateOnly.FromDateTime(DateTime.Today).Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var view = await Get($"/api/career/world/competition?id=eng-fa&date={season}-10-17");
        Assert.Equal("FA Cup", view.GetProperty("competition").GetProperty("name").GetString());
        var stages = view.GetProperty("stages").EnumerateArray().ToList();
        Assert.Equal("Final", stages[^1].GetProperty("name").GetString());
        Assert.Contains(stages, s => s.GetProperty("state").GetString() == "finished");
        Assert.Contains(stages, s => s.GetProperty("state").GetString() == "upcoming");

        // a body's competition, whose id carries a slash
        var ucl = await Get($"/api/career/world/competition?id=uefa/ucl&date={season}-10-17");
        Assert.Equal("underway", ucl.GetProperty("competition").GetProperty("state").GetString());
        Assert.NotEmpty(ucl.GetProperty("stages").EnumerateArray());
    }

    /// <summary>
    /// A calendar-year country on the calendar: Argentina's file describes its 2027, England's its
    /// 2026/27, and both are the football of the same moment. Shifted by one year for every file,
    /// read off whichever came first, Argentina's October was the Clausura of the year after.
    /// </summary>
    [Fact]
    public async Task A_calendar_year_league_is_the_edition_it_is_playing()
    {
        var season = DateOnly.FromDateTime(DateTime.Today).Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        async Task<List<JsonElement>> Stages(string date) =>
            (await Get($"/api/career/world/competition?id=arg-1&date={date}")).GetProperty("stages").EnumerateArray().ToList();

        // October: the Clausura of the year the career began in, with that year's Apertura behind it
        var october = await Stages($"{season}-10-17");
        Assert.StartsWith($"{season}-01", october[0].GetProperty("date").GetString());
        Assert.Contains(october, s => s.GetProperty("state").GetString() == "upcoming");

        // March, with the career still in its year: the next one has begun, and it is that one
        var march = await Stages($"{season + 1}-03-10");
        Assert.StartsWith($"{season + 1}-01", march[0].GetProperty("date").GetString());
        Assert.Contains(march, s => s.GetProperty("state").GetString() == "finished");
        Assert.Contains(march, s => s.GetProperty("state").GetString() == "upcoming");
    }

    /// <summary>
    /// The world begins on 1 January, and a July-to-June season already going then is never
    /// played: its real results stand. The calendar once showed it "under way" by its file's dates
    /// — the Premier League, the DFB-Pokal, the Champions League with no fixtures and no results
    /// — while opening one showed next season's. It shows next season's, still to come.
    /// </summary>
    [Fact]
    public async Task A_season_under_way_when_the_world_began_is_not_shown_as_being_played()
    {
        var season = DateOnly.FromDateTime(DateTime.Today).Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        using (var w = WorldDb.Open(_db)) w.SetMeta("career.world_began", $"{season + 1}-01-01");
        var view = await Get($"/api/career/world?date={season + 1}-04-15");
        var all = view.GetProperty("competitions").EnumerateArray()
            .ToDictionary(c => c.GetProperty("id").GetString()!);

        foreach (var id in new[] { "eng-1", "eng-fa", "ger-pokal", "uefa/ucl" })
        {
            Assert.Equal("upcoming", all[id].GetProperty("state").GetString());
            Assert.StartsWith($"{season + 1}-", all[id].GetProperty("starts").GetString());
        }
        // a calendar-year country plays its season from the world's first day
        Assert.Equal("underway", all["nor-1"].GetProperty("state").GetString());
        Assert.Equal("underway", all["conmebol/lib"].GetProperty("state").GetString());
    }

    /// <summary>
    /// A national-team tournament comes round on its own cycle from the edition its file is
    /// written for. Moved with the clubs' season instead, the World Cup written for 2030 was put
    /// in 2025 and shown as long finished while the career was about to play the 2026 one.
    /// </summary>
    [Fact]
    public async Task A_national_team_tournament_is_the_edition_of_its_cycle()
    {
        var view = await Get("/api/career/world?date=2026-05-29&kind=national_team");
        var all = view.GetProperty("competitions").EnumerateArray()
            .ToDictionary(c => c.GetProperty("id").GetString()!);

        // the 2026 World Cup is still to come: its real 48 start at the groups, so the
        // play-off tournament its file has in March is not played that year
        var wc = all["fifa/wc"];
        Assert.Equal("upcoming", wc.GetProperty("state").GetString());
        Assert.StartsWith("2026-06", wc.GetProperty("starts").GetString());
        Assert.StartsWith("2028-06", all["uefa/euro"].GetProperty("starts").GetString());

        // during it, it is being played; a year on it is the 2030 one
        Assert.Equal("underway", (await Get("/api/career/world/competition?id=fifa/wc&date=2026-06-20"))
            .GetProperty("competition").GetProperty("state").GetString());
        Assert.StartsWith("2030-", (await Get("/api/career/world/competition?id=fifa/wc&date=2027-07-15"))
            .GetProperty("competition").GetProperty("starts").GetString());
    }

    [Fact]
    public async Task The_states_and_kinds_can_be_filtered()
    {
        var season = DateOnly.FromDateTime(DateTime.Today).Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var cups = await Get($"/api/career/world?date={season}-10-17&state=underway&kind=cup");
        var all = cups.GetProperty("competitions").EnumerateArray().ToList();
        Assert.NotEmpty(all);
        Assert.All(all, c =>
        {
            Assert.Equal("underway", c.GetProperty("state").GetString());
            Assert.Equal("cup", c.GetProperty("kind").GetString());
        });
    }
}
