using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.GameLink;

/// <summary>
/// Takes a result file from the Sider module into the career: checks it's the exported fixture
/// with the slot clubs, maps the game's player ids back to ours, and plays it as your result.
/// A file that can't be used stays where it is, and the reason is reported.
/// </summary>
public sealed class ResultImporter(WorldDb db, Func<WorldDb, CareerGame>? gameFor = null)
{
    public sealed record Outcome(string File, bool Imported, string Message, long? FixtureId = null);

    /// <summary>Every result file waiting in the results folder, oldest first.</summary>
    public List<Outcome> ImportAll()
    {
        var config = GameLinkConfig.Load(db);
        if (config == null || !Directory.Exists(config.ResultsDir)) return [];
        return Directory.GetFiles(config.ResultsDir, "*.json").OrderBy(File.GetLastWriteTimeUtc).Select(Import).ToList();
    }

    public Outcome Import(string path)
    {
        var name = Path.GetFileName(path);
        var config = GameLinkConfig.Load(db) ?? throw new InvalidOperationException("the game link isn't installed");
        try
        {
            var file = ResultFile.Parse(File.ReadAllText(path));
            var fixtureId = long.Parse(file.Fixture);
            if (file.HomeTeam != config.HomeTeam || file.AwayTeam != config.AwayTeam)
                return new Outcome(name, false, $"the teams in the file ({file.HomeTeam} v {file.AwayTeam}) aren't Career Home v Career Away: pick those two in Kick Off", fixtureId);
            var map = db.Connection.Rows<(long Game, long Player, long Club, long Fixture)>("SELECT game_player_id, player_id, club_id, fixture_id FROM game_link_player")
                .ToDictionary(m => (uint)m.Game);
            if (map.Count > 0 && map.Values.First().Fixture != fixtureId)
                return new Outcome(name, false, $"the last export was for another match ({map.Values.First().Fixture}); export this one and play it again", fixtureId);

            // the career with its structure files: without them a cup tie has no rules, and a shoot-out won leaves it with no winner
            var game = gameFor?.Invoke(db) ?? new CareerGame(db);
            // the fixture's own two clubs (not its squads: the match may already be kept as a score)
            var clubs = db.Connection.Rows<(long Home, long Away)>("SELECT home_club_id, away_club_id FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
            if (clubs.Home == 0) return new Outcome(name, false, $"no fixture {fixtureId}", fixtureId);
            long Club(uint team) => team == config.HomeTeam ? clubs.Home : clubs.Away;
            long? Ours(uint? gid) => gid is { } g && map.TryGetValue(g, out var m) ? m.Player : null;
            var players = file.Players?.Where(p => map.ContainsKey(p.Player))
                .Select(p => new GamePlayerLine(map[p.Player].Player, Club(p.Team), p.Started, p.MinuteOn, p.MinuteOff, p.Goals, p.Assists, p.Yellow, p.Red,
                    p.Injured, p.Rating)).ToList();
            var events = file.Events?.Select(e => new GameEvent(e.Minute, e.Type, Club(e.Team), Ours(e.Player), Ours(e.Assist), Ours(e.PlayerOff), Ours(e.PlayerOn)))
                .ToList();
            var result = new GameResult(file.HomeScore, file.AwayScore, file.PkHome, file.PkAway, players, events, file.TeamStats?.ToGame());
            // a match already kept as a score gets the game's lines when they come later (a first read of the stats that failed)
            var addsDetail = players is { Count: > 0 } && game.CanAddGameDetail(fixtureId, file.HomeScore, file.AwayScore);
            var view = addsDetail ? game.AddGameDetail(fixtureId, result) : game.ApplyResult(fixtureId, result);

            Directory.CreateDirectory(config.ImportedDir);
            File.Move(path, Path.Combine(config.ImportedDir, $"{Path.GetFileNameWithoutExtension(path)}-{DateTime.Now:yyyyMMdd-HHmmss}.json"), overwrite: true);
            var detail = players is { Count: > 0 } ? $"with {players.Count} players' stats" : "score only; the sim filled in the detail";
            return new Outcome(name, true, $"{view.Fixture.Home} {file.HomeScore}–{file.AwayScore} {view.Fixture.Away} ({detail})", fixtureId);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or KeyNotFoundException or FormatException
                                      or ArgumentException or System.Text.Json.JsonException or IOException)
        {
            return new Outcome(name, false, e.Message);
        }
    }
}
