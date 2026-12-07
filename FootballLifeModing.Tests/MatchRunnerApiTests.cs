using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FootballLifeModing.Api;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace FootballLifeModing.Tests;

public class MatchRunnerApiTests
{
    [Fact]
    public async Task The_career_api_sets_the_runner_up_and_reports_it()
    {
        using var tmp = new TempDir();
        var game = tmp.Sub("game");
        Directory.CreateDirectory(Path.Combine(game, "SiderAddons"));
        var runner = tmp.Sub("runner");
        File.WriteAllText(Path.Combine(runner, "run_match.ps1"), "");

        var app = ApiHost.Build(new ApiOptions(Path.Combine(tmp.Path, "world.fl26db"), tmp.Sub("structures"), "http://127.0.0.1:0", null,
            tmp.Sub("snapshots"), ApiApp.Career));
        await app.StartAsync();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()) };

            var bad = await http.PostAsJsonAsync("/api/career/gamelink/install-runner", new { gameDir = tmp.Path, runnerDir = runner });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

            var set = await http.PostAsJsonAsync("/api/career/gamelink/install-runner", new { gameDir = game, runnerDir = runner });
            Assert.True(set.IsSuccessStatusCode, await set.Content.ReadAsStringAsync());

            var status = await http.GetFromJsonAsync<JsonElement>("/api/career/gamelink");
            Assert.Equal(runner, status.GetProperty("config").GetProperty("runnerDir").GetString());
            Assert.False(status.GetProperty("play").GetProperty("running").GetBoolean());

            // no career, so no match to play
            var play = await http.PostAsync("/api/career/gamelink/play/999", null);
            Assert.Equal(HttpStatusCode.BadRequest, play.StatusCode);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
