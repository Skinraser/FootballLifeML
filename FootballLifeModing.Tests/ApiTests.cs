using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FootballLifeModing.Api;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Import;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

/// <summary>The API the Angular UI uses, over HTTP, on a small imported world.</summary>
public sealed class ApiTests : IAsyncLifetime
{
    readonly TempDir _tmp = new();
    WebApplication _app = null!;
    HttpClient _http = null!;

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task InitializeAsync()
    {
        var src = _tmp.Sub("NewLife");
        NewLifeFixture.Write(src, "Europe",
            [new("100", "Arsenal", 204, "Premier League"), new("101", "Chelsea", 204, "Premier League"), new("300", "Ajax", 224, "Eredivisie")],
            Enumerable.Range(0, 24).Select(i => new Player($"{1000 + i}", $"Player {i:00}", "2000-05-17", i < 12 ? "100" : i < 20 ? "101" : "300", Ability: 55 + i)));
        var db = Path.Combine(_tmp.Path, "world.fl26db");
        using (var w = WorldDb.Open(db)) NewLifeImporter.Import(w, src);
        var structures = _tmp.Sub("structures");
        File.Copy(Path.Combine(Checkout(), "data", "structures", "england.json"), Path.Combine(structures, "england.json"));

        _app = ApiHost.Build(new ApiOptions(db, structures, "http://127.0.0.1:0", null, _tmp.Sub("snapshots")));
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

    static string Checkout()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) dir = Path.GetDirectoryName(dir)!;
        return dir;
    }

    async Task<JsonElement> Get(string url) => await _http.GetFromJsonAsync<JsonElement>(url, Json);

    [Fact]
    public async Task A_copy_not_installed_says_so_and_has_nothing_to_install()
    {
        var status = await Get("/api/update");
        Assert.False(status.GetProperty("installed").GetBoolean());
        Assert.Equal("none", status.GetProperty("state").GetString());
        Assert.Equal(AppVersion.Current, status.GetProperty("current").GetString());

        var apply = await _http.PostAsync("/api/update/apply", null);
        Assert.Equal(HttpStatusCode.BadRequest, apply.StatusCode);
    }

    [Fact]
    public async Task Records_are_listed_edited_checked_and_undone()
    {
        var best = (await Get("/api/players?limit=1"))[0];
        Assert.Equal("Player 23", best.GetProperty("name").GetString());
        var id = best.GetProperty("id").GetInt64();

        var bad = await _http.PutAsJsonAsync($"/api/records/player/{id}", new { speed = 150 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("Speed must be between 40 and 99", (await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        (await _http.PutAsJsonAsync($"/api/records/player/{id}", new { speed = 99, name = "Renamed" })).EnsureSuccessStatusCode();
        var rec = await Get($"/api/records/player/{id}");
        Assert.Equal(99, rec.GetProperty("values").GetProperty("speed").GetInt64());
        Assert.Equal("Ajax", rec.GetProperty("refNames").GetProperty("club_id").GetString());

        var changes = await Get("/api/changes");
        Assert.Equal(2, changes.GetArrayLength());
        var speed = changes.EnumerateArray().Single(e => e.GetProperty("field").GetString() == "speed");
        (await _http.PostAsync($"/api/changes/{speed.GetProperty("id").GetInt64()}/undo", null)).EnsureSuccessStatusCode();
        Assert.Equal(78, (await Get($"/api/records/player/{id}")).GetProperty("values").GetProperty("speed").GetInt64());
    }

    [Fact]
    public async Task Structures_are_listed_checked_saved_and_started()
    {
        var countries = await Get("/api/structures");
        var england = countries.EnumerateArray().Single(c => c.GetProperty("gameId").GetInt32() == 204);
        Assert.Equal("in-progress", england.GetProperty("state").GetString());   // the small world has 2 clubs, not 20

        var data = await Get("/api/structures/204");
        var s = data.GetProperty("structure").Deserialize<CountryStructure>(Json)!;
        Assert.Contains(data.GetProperty("problems").EnumerateArray(), p => p.GetProperty("message").GetString() == "Premier League: set to 20 clubs, the data has 2");

        // one more down from the Championship than League One sends up
        StructureRules.SetMovement(s.Leagues.Single(l => l.Id == "eng-2"), new LeagueMovement(2, "eng-1", [new PlayoffTie("eliminator2-semis2-final1", "eng-1", null, null)], 4, "eng-3", false));
        var checkedData = await (await _http.PostAsJsonAsync("/api/structures/204/check", s, Json)).Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Contains(checkedData.GetProperty("problems").EnumerateArray(),
            p => p.GetProperty("message").GetString()!.StartsWith("Between level 2 and 3: 4 clubs go down but 3 come up"));
        Assert.Equal(1, checkedData.GetProperty("structure").GetProperty("groups").GetArrayLength());

        (await _http.PutAsJsonAsync("/api/structures/204", s, Json)).EnsureSuccessStatusCode();
        var saved = StructureStore.Load(Path.Combine(_tmp.Path, "structures", "england.json"));
        Assert.Equal([21, 24], saved.Leagues.Single(l => l.Id == "eng-2").Relegation.Single().Places);

        // a country with no file yet is drafted from its leagues in the data
        var draft = await (await _http.PostAsJsonAsync("/api/structures/224/start", new { draft = true }, Json)).Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Eredivisie", draft.GetProperty("structure").GetProperty("leagues")[0].GetProperty("name").GetString());
        Assert.True(File.Exists(draft.GetProperty("file").GetString()));
    }

    [Fact]
    public async Task Leagues_too_small_to_play_are_flagged_and_can_be_deleted_whole()
    {
        var leagues = (await Get("/api/competitions")).EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!);
        var premier = leagues["Premier League"];
        Assert.Equal(["only 2 clubs (needs 8)", "2 clubs with fewer than 16 players"],
            premier.GetProperty("problems").EnumerateArray().Select(p => p.GetString()));

        async Task<JsonElement> Delete(params long[] ids) =>
            await (await _http.PostAsJsonAsync("/api/competitions/delete", new { ids }, Json)).Content.ReadFromJsonAsync<JsonElement>(Json);

        var gone = await Delete(premier.GetProperty("id").GetInt64());
        Assert.Equal((1, 2, 20), (gone.GetProperty("leagues").GetInt32(), gone.GetProperty("clubs").GetInt32(), gone.GetProperty("players").GetInt32()));
        Assert.True(File.Exists(gone.GetProperty("snapshot").GetString()));

        Assert.Equal(["Eredivisie"], (await Get("/api/competitions")).EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(0, (await Get("/api/competitions?text=Premier")).GetArrayLength());     // nothing found is an empty list
        Assert.Equal(["Ajax"], (await Get("/api/clubs")).EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(4, (await Get("/api/players")).GetArrayLength());
        Assert.Single((await Get("/api/issues?kind=club_small_squad")).EnumerateArray());    // Ajax's is left

        // a league already gone stops the whole batch; the next one reuses the snapshot
        var ajax = leagues["Eredivisie"].GetProperty("id").GetInt64();
        Assert.Contains("no longer exist", (await Delete(ajax, premier.GetProperty("id").GetInt64())).GetProperty("error").GetString());
        var next = await Delete(ajax);
        Assert.Equal(gone.GetProperty("snapshot").GetString(), next.GetProperty("snapshot").GetString());
        Assert.Single(Directory.GetFiles(Path.Combine(_tmp.Path, "snapshots")));
        Assert.Equal(0, (await Get("/api/competitions")).GetArrayLength());
    }

    [Fact]
    public async Task Pad_presses_reach_the_pages_listening()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stream = await _http.GetStreamAsync("/api/pad/events", cts.Token);
        using var reader = new StreamReader(stream);
        Assert.Equal(": connected", await reader.ReadLineAsync(cts.Token));
        await reader.ReadLineAsync(cts.Token);

        (await _http.PostAsync("/api/pad/press/RB", null, cts.Token)).EnsureSuccessStatusCode();
        Assert.Equal("data: RB", await reader.ReadLineAsync(cts.Token));
    }
}
