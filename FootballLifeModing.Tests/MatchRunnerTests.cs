using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using FootballLifeModing.GameLink;

namespace FootballLifeModing.Tests;

public partial class CareerTests
{
    // stands in for run_match.ps1: no game, but the same files in and out. A fail.txt beside it makes the run fail.
    const string StubRunMatch = """
        param([string]$SquadJson, [string]$Out, [string]$Status, [int]$MatchTimeoutMin, [switch]$NativeWrite)
        if (Test-Path "$PSScriptRoot\fail.txt") { exit 5 }
        $sq = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
        '{"state":"done","message":"match finished"}' | Set-Content $Status -Encoding UTF8
        $sides = foreach ($side in $sq.home, $sq.away) {
            @{ name = $side.name; players = @(@{ player_id = $side.players[0].id; is_substitute = $false; minutes = 90; goals = 0; assists = 0 },
                                              @{ player_id = $side.players[10].id; is_substitute = $false; minutes = 90; goals = 1; assists = 0 }) }
        }
        $lag = Test-Path "$PSScriptRoot\lag.txt"
        @{ ok = (-not $lag); exit_code = $(if ($lag) { 7 } else { 0 }); error = $(if ($lag) { 'could not reach the first row of the list' } else { $null }); finished_at = (Get-Date).ToString('o'); home_club = $sq.home.name; away_club = $sq.away.name
           result = @{ stats = @{ home_score = 1; away_score = 1; clock_minutes = 90; period = 3; pk_home_score = 0; pk_away_score = 0 } }
           stats = $(if ($lag) { @() } else { @($sides) }) } | ConvertTo-Json -Depth 8 | Set-Content $Out -Encoding UTF8
        exit $(if ($lag) { 7 } else { 0 })
        """;

    static async Task<MatchRunner.State> Ended(MatchRunner runner)
    {
        for (var i = 0; i < 600 && runner.Running; i++) await Task.Delay(100);
        Assert.False(runner.Running, "the runner script didn't end");
        return runner.Current();
    }

    [Fact]
    public void The_runners_ability_slots_carry_our_abilities_in_the_games_order()
    {
        var a = PlayerAbilities.From(Enumerable.Range(0, 25).Select(i => 50 + i).ToArray());
        var slots = RunnerSquad.Abilities(Positions.CMF, 40, a);          // level 40: nothing to lift
        Assert.Equal(25, slots.Length);
        Assert.Equal([a.OffensiveAwareness, a.DefensiveAwareness, a.GkAwareness], slots.Take(3));
        Assert.Equal((a.Finishing, a.Heading, a.BallWinning, a.Aggression, a.Stamina), (slots[6], slots[9], slots[10], slots[11], slots[24]));
        Assert.Equal(a.ToArray().Order(), slots.Order());          // none lost, none doubled

        // a player whose abilities aren't known shows what his position usually does
        var striker = RunnerSquad.Abilities(Positions.CF, 70, null);
        var keeper = RunnerSquad.Abilities(Positions.GK, 70, null);
        Assert.True(striker[6] > striker[10] + 10, "a striker finishes better than he wins the ball");
        Assert.True(keeper[2] > striker[2] + 20 && keeper[16] > striker[16] + 20, "a keeper has the goalkeeping slots");
    }

    [Theory]
    [InlineData(Positions.CMF, 62)]
    [InlineData(Positions.CB, 70)]
    [InlineData(Positions.CF, 75)]
    public void An_outfield_player_shows_the_level_the_career_gives_him_in_the_game(int position, int level)
    {
        // the game's lineup screen showed 63-68 for players the app rated 70; the abilities are lifted until its overall is the level
        var slots = RunnerSquad.Abilities(position, level, null);
        var outfield = Enumerable.Range(0, 25).Where(i => RunnerSquad.OurAbilityInSlot[i] < 20).Select(i => slots[i]);
        Assert.InRange(RunnerSquad.GameOverall(outfield), level - 1.5, level + 1.5);
        Assert.All(slots, s => Assert.InRange(s, 40, 99));
    }

    [Fact]
    public void The_runner_takes_the_ids_the_world_was_built_with()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (tmp, db, _) = League();
        using (tmp)
        using (db)
        {
            var (gameDir, _) = FakeGame(tmp);
            var runnerDir = Path.Combine(gameDir, "runner");
            Directory.CreateDirectory(runnerDir);
            File.WriteAllText(Path.Combine(runnerDir, "run_match.ps1"), StubRunMatch);
            var world = Path.Combine(gameDir, "SiderAddons", "livecpk", "_FL26AppWorld");
            Directory.CreateDirectory(world);
            File.WriteAllText(Path.Combine(world, "leaguebuilder-plan.json"), """{"leagues":[{"name":"Test League","teams":[80001,80002,80003]}]}""");
            File.WriteAllText(Path.Combine(world, "fl26playerids.json"), """{"clubs":{"Test League/0":{"0":900101,"1":900100},"Test League/1":{"0":900200,"1":900201}}}""");
            var config = RunnerInstaller.Install(db, gameDir, runnerDir).Config;
            Assert.Equal((80001u, 80002u, 900100u, 900200u), (config.HomeTeam, config.AwayTeam, config.HomePlayers[0], config.AwayPlayers[0]));

            // a world that can't be read leaves the ids the runner was written for
            File.WriteAllText(Path.Combine(world, "fl26playerids.json"), "not json");
            var fallback = RunnerInstaller.Install(db, gameDir, runnerDir).Config;
            Assert.Equal(71583u, fallback.HomeTeam);
        }
    }

    [Fact]
    public async Task A_score_kept_alone_takes_the_games_lines_when_they_come_later()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var (gameDir, _) = FakeGame(tmp);
            var runnerDir = Path.Combine(gameDir, "runner");
            Directory.CreateDirectory(runnerDir);
            File.WriteAllText(Path.Combine(runnerDir, "run_match.ps1"), StubRunMatch);
            var config = RunnerInstaller.Install(db, gameDir, runnerDir).Config;
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 5);
            for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
            var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);
            new MatchExporter(db).Export(fixture.Id);

            // the stats could not be read (the game lagged): the score alone is delivered and kept, the sim filling in the rest
            File.WriteAllText(Path.Combine(runnerDir, "lag.txt"), "");
            var runner = new MatchRunner();
            runner.Start(config, fixture.Id);
            var first = await Ended(runner);
            Assert.True(first.ExitCode == 0, string.Join('\n', first.Output));
            long Apps() => db.Connection.ExecuteScalar<long>("SELECT coalesce(sum(apps), 0) FROM player_season");
            var before = Apps();
            Assert.True(new ResultImporter(db).ImportAll().Single().Imported);
            Assert.Equal("fl26", game.Match(fixture.Id).Fixture.PlayedBy);
            Assert.True(Apps() > before + 11, "the sim's lines are in the seasons");

            // the stats read on a second try: the game's lines take the place of the sim's, and nothing is counted twice
            File.Delete(Path.Combine(runnerDir, "lag.txt"));
            runner.Start(config, fixture.Id);
            var second = await Ended(runner);
            Assert.True(second.ExitCode == 0, string.Join('\n', second.Output));
            var again = Assert.Single(new ResultImporter(db).ImportAll());
            Assert.True(again.Imported, again.Message);
            Assert.Contains("players' stats", again.Message);
            var match = game.Match(fixture.Id);
            Assert.Equal((1, 1, "fl26-detail"), (match.Fixture.HomeGoals!.Value, match.Fixture.AwayGoals!.Value, match.Fixture.PlayedBy!));
            Assert.Equal((4, 2), (match.Players.Count, match.Players.Sum(p => p.Goals)));
            Assert.Equal(before + 4, Apps());     // the sim's lines left the seasons, the game's four came in
        }
    }
    [Fact]
    public async Task The_match_runner_plays_an_export_and_its_result_comes_back()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (tmp, db, clubs) = League();
        using (tmp)
        using (db)
        {
            var (gameDir, tables) = FakeGame(tmp);
            var runnerDir = Path.Combine(gameDir, "runner");
            Directory.CreateDirectory(runnerDir);
            File.WriteAllText(Path.Combine(runnerDir, "run_match.ps1"), StubRunMatch);
            var teams = File.ReadAllBytes(Directory.GetFiles(tables, "Team.bin")[0]);
            var ini = File.ReadAllText(Path.Combine(gameDir, "SiderAddons", "sider.ini"));

            var config = RunnerInstaller.Install(db, gameDir, runnerDir).Config;
            Assert.Equal((71583u, 71584u), (config.HomeTeam, config.AwayTeam));
            Assert.Equal((186775u, 186805u, 30), (config.HomePlayers[0], config.AwayPlayers[0], config.AwayPlayers.Count));
            Assert.Equal(config.Runner, GameLinkConfig.Load(db)!.Runner);

            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 5);
            for (var i = 0; i < 60 && game.Continue().Stopped != "match"; i++) { }
            var fixture = game.Fixtures(clubs[2]).First(f => f.HomeGoals == null);
            var export = new MatchExporter(db).Export(fixture.Id);
            Assert.Equal(config.SquadFile, export.NextMatchFile);
            Assert.False(File.Exists(config.NextMatchFile));
            Assert.Equal(teams, File.ReadAllBytes(Directory.GetFiles(tables, "Team.bin")[0]));
            Assert.Equal(ini, File.ReadAllText(Path.Combine(gameDir, "SiderAddons", "sider.ini")));

            // our eleven are in the slots the game starts, the keeper in its keeper's, and each id stands for the man in its slot
            var plan = game.MatchSquads(fixture.Id);
            using (var squad = System.Text.Json.JsonDocument.Parse(File.ReadAllText(config.SquadFile)))
            {
                var home = squad.RootElement.GetProperty("home").GetProperty("players").EnumerateArray().ToList();
                string Name(int slot) => home[slot].GetProperty("name").GetString()!;
                var code = squad.RootElement.GetProperty("home").GetProperty("code").GetString()!;
                Assert.Matches("^[A-Z0-9]{3}$", code);
                Assert.Equal(plan.UserIsHome ? "home" : "away", squad.RootElement.GetProperty("user_side").GetString());
                // the competition the match belongs to, for the runner to dress the game with (a league match: its id and name)
                var comp = squad.RootElement.GetProperty("competition");
                Assert.Equal("league", comp.GetProperty("kind").GetString());
                Assert.Equal(plan.Competition!.Id, comp.GetProperty("id").GetInt64());
                Assert.Equal(plan.Competition.Name, comp.GetProperty("name").GetString());
                // what a level match does (a league match: nothing; the leg and the first leg's carry are named)
                var rules = squad.RootElement.GetProperty("rules");
                Assert.Equal(plan.ExtraTime, rules.GetProperty("extra_time").GetBoolean());
                Assert.Equal(plan.Penalties, rules.GetProperty("penalties").GetBoolean());
                Assert.Equal(plan.MatchMinutes, rules.GetProperty("minutes").GetInt32());
                Assert.Equal(plan.Leg, rules.GetProperty("leg").GetInt32());
                Assert.Equal(plan.Carry, rules.GetProperty("aggregate_carry").GetInt32());
                // each side's own formation, as eleven places for the game's table, and nothing left to set in the menus
                foreach (var (side, squadOf) in new[] { ("home", plan.Home), ("away", plan.Away) })
                {
                    var shown = squad.RootElement.GetProperty(side).GetProperty("formation");
                    Assert.Equal(0, shown.GetProperty("row").GetInt32());
                    Assert.Equal(squadOf.Formation, shown.GetProperty("name").GetString());
                    Assert.Equal(RunnerSquad.PlacesOf(squadOf.Formation).Select(p => $"{p.Position},{p.Depth},{p.Width}"),
                        shown.GetProperty("places").EnumerateArray().Select(p => string.Join(",", p.EnumerateArray().Select(v => v.GetInt32()))));
                }
                // our eleven are in the slots the game starts, each in his own place, and each id stands for the man in its slot
                var starting = RunnerSquad.StartSlots;
                Assert.Equal(plan.Home.Players.Take(11).Select(p => p.Name), starting.Select(Name));
                // the substitutes are the game's substitutes, in the career's order
                var subs = plan.Home.Players.Skip(11).Take(RunnerSquad.BenchSlots.Length).Select(p => p.Name).ToList();
                Assert.Equal(subs, RunnerSquad.BenchSlots.Take(subs.Count).Select(Name));
                foreach (var slot in starting)
                {
                    var id = home[slot].GetProperty("id").GetUInt32();
                    Assert.Equal(config.HomePlayers[slot], id);
                    var ours = db.Connection.ExecuteScalar<long>("SELECT player_id FROM game_link_player WHERE game_player_id = @id", new { id = (long)id });
                    Assert.Equal(plan.Home.Players.Single(p => p.Name == Name(slot)).PlayerId, ours);
                }
            }

            // tight marking: one of theirs by our id becomes the place the game knows him by, on your side only
            var theirs = plan.UserIsHome ? plan.Away : plan.Home;
            var markable = RunnerSquad.Markable(theirs);
            Assert.Equal(Enumerable.Range(1, 10), markable.Select(x => x.Place));
            var (place, man) = markable[^1];
            Assert.Equal(theirs.Players[10].PlayerId, man.PlayerId);
            new MatchExporter(db).Export(fixture.Id, man.PlayerId);
            using (var squad = System.Text.Json.JsonDocument.Parse(File.ReadAllText(config.SquadFile)))
            {
                var (mine, other) = plan.UserIsHome ? ("home", "away") : ("away", "home");
                var mark = squad.RootElement.GetProperty(mine).GetProperty("mark");
                Assert.Equal((place, man.Name), (mark.GetProperty("place").GetInt32(), mark.GetProperty("name").GetString()!));
                Assert.Equal(System.Text.Json.JsonValueKind.Null, squad.RootElement.GetProperty(other).GetProperty("mark").ValueKind);
            }
            // somebody who does not start is not marked, and you are told
            Assert.Contains(new MatchExporter(db).Export(fixture.Id, theirs.Players[11].PlayerId).Warnings, w => w.Contains("nobody is marked"));
            new MatchExporter(db).Export(fixture.Id);

            // every formation of the career has its eleven places, the keeper's first, nobody on top of anybody
            foreach (var formation in Formations.All)
            {
                var places = RunnerSquad.PlacesOf(formation.Name);
                Assert.Equal((11, Positions.GK), (places.Length, places[0].Position));
                Assert.Equal(11, places.Select(p => (p.Depth, p.Width)).Distinct().Count());
            }
            var runner = new MatchRunner();
            File.WriteAllText(Path.Combine(runnerDir, "fail.txt"), "");
            runner.Start(config, fixture.Id);
            var failed = await Ended(runner);
            Assert.Equal(5, failed.ExitCode);
            Assert.Contains(failed.Output, l => l.Contains("nothing delivered"));
            Assert.Empty(Directory.GetFiles(config.ResultsDir, "*.json"));

            File.Delete(Path.Combine(runnerDir, "fail.txt"));
            runner.Start(config, fixture.Id);
            Assert.Throws<InvalidOperationException>(() => runner.Start(config, fixture.Id));
            var done = await Ended(runner);
            Assert.True(done.ExitCode == 0, string.Join('\n', done.Output));
            Assert.Equal("done", done.Stage);

            var outcome = Assert.Single(new ResultImporter(db).ImportAll());
            Assert.True(outcome.Imported, outcome.Message);
            var match = game.Match(fixture.Id);
            Assert.Equal((1, 1, "fl26-detail"), (match.Fixture.HomeGoals!.Value, match.Fixture.AwayGoals!.Value, match.Fixture.PlayedBy!));
            Assert.Equal((4, 2), (match.Players.Count, match.Players.Sum(p => p.Goals)));
        }
    }
}
