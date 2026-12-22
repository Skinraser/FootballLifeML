using System.Globalization;
using System.Text;
using Dapper;
using FootballLifeModing.Core.Pes;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.GameLink;

/// <summary>One of our players as he goes into a slot of Player.bin.</summary>
public sealed record PlayerExport(long PlayerId, uint GamePlayerId, string Name, int Order, int Shirt, IReadOnlyDictionary<string, object?> Record);

/// <summary>
/// Writes one of our players into his slot's Player.bin record. The names are known
/// (PlayerRec.Name); abilities, positions, skills, height and the rest aren't mapped to Player.bin
/// offsets yet, so the default writer only does the names. Replace it once the layout is known.
/// </summary>
public interface IPlayerRecordWriter
{
    /// <summary>What this writer leaves out, for the export report; null when it writes everything.</summary>
    string? Missing { get; }
    void Write(Span<byte> record, PlayerExport player);
}

public sealed class NamesOnlyWriter : IPlayerRecordWriter
{
    public string? Missing => "abilities, positions and skills (only names are written until the Player.bin layout is filled in)";

    public void Write(Span<byte> record, PlayerExport player)
    {
        for (var k = 0; k < PlayerRec.NameSlots; k++)
            Bin.PutStr(record, PlayerRec.Name + k * PlayerRec.NameLen, player.Name, PlayerRec.NameLen);
    }
}

/// <summary>
/// Before a match you play in FL26: the fixture's two clubs into the slot clubs (names, squads
/// in order: the XI first, then the bench, then the rest), the next-match file the Sider module
/// reads, and the map from slot player ids back to ours for the result.
/// </summary>
/// <param name="gameFor">The career as the app reads it (with the structures its cups come from); a bare one when not given.</param>
public sealed class MatchExporter(WorldDb db, IPlayerRecordWriter? writer = null, Func<long, string, string?>? crestOf = null, Func<WorldDb, CareerGame>? gameFor = null)
{
    readonly IPlayerRecordWriter _writer = writer ?? new NamesOnlyWriter();

    public sealed record Side(string Club, uint GameTeam, int Players, IReadOnlyList<string> Xi);
    public sealed record Report(long FixtureId, Side Home, Side Away, string NextMatchFile, List<string> Warnings);

    /// <param name="mark">The opponent to put tight marking on (the match runner only), by our player id.</param>
    public Report Export(long fixtureId, long? mark = null)
    {
        var config = GameLinkConfig.Load(db) ?? throw new InvalidOperationException("the game link isn't installed yet");
        var game = gameFor?.Invoke(db) ?? new CareerGame(db);
        var plan = game.MatchSquads(fixtureId);
        if (config.Runner != null) return ForRunner(fixtureId, config, plan, mark);
        var teams = PesDb.Load(config.TablesDir, "Team");
        var players = PesDb.Load(config.TablesDir, "Player");
        var warnings = new List<string>();
        if (_writer.Missing is { } missing) warnings.Add($"Not written: {missing}");

        var teamIndex = Index(teams, TeamRec.Id);
        var playerIndex = Index(players, PlayerRec.Id);
        var map = new List<(uint Game, long Player, long Club)>();
        Side Fill(MatchSquad squad, uint gameTeam, List<uint> slots)
        {
            if (!teamIndex.TryGetValue(gameTeam, out var t)) throw new InvalidDataException($"slot club {gameTeam} is missing from {config.TablesDir}: install the game link again");
            var team = teams.Record(t);
            Bin.PutStr(team, TeamRec.Name, squad.Club, TeamRec.NameLen);
            SlotInstaller.PutAbbr(team, squad.ShortName);
            var shown = squad.Players.Take(slots.Count).ToList();
            if (squad.Players.Count > slots.Count) warnings.Add($"{squad.Club}: {squad.Players.Count - slots.Count} players left out (a slot holds {slots.Count})");
            for (var i = 0; i < shown.Count; i++)
            {
                var gid = slots[i];
                if (!playerIndex.TryGetValue(gid, out var at)) throw new InvalidDataException($"slot player {gid} is missing: install the game link again");
                var p = shown[i];
                _writer.Write(players.Record(at), new PlayerExport(p.PlayerId, gid, p.Name, i, p.Shirt, db.Row(FootballLifeModing.Domain.Schema.Schemas.Player, p.PlayerId)));
                map.Add((gid, p.PlayerId, squad.ClubId));
            }
            // empty slots behind a short squad
            for (var i = shown.Count; i < slots.Count; i++)
                if (playerIndex.TryGetValue(slots[i], out var at)) _writer.Write(players.Record(at), new PlayerExport(0, slots[i], "-", i, 99, new Dictionary<string, object?>()));
            return new Side(squad.Club, gameTeam, shown.Count, shown.Take(11).Select(p => p.Name).ToList());
        }

        var home = Fill(plan.Home, config.HomeTeam, config.HomePlayers);
        var away = Fill(plan.Away, config.AwayTeam, config.AwayPlayers);
        PesDb.Save(config.TablesDir, teams);
        PesDb.Save(config.TablesDir, players);

        Directory.CreateDirectory(config.ExchangeDir);
        File.WriteAllText(config.NextMatchFile, NextMatchLua(fixtureId, config, plan), new UTF8Encoding(false));
        RunnerSquad.Write(fixtureId, config, plan, crestOf);
        Remember(fixtureId, map);
        return new Report(fixtureId, home, away, config.NextMatchFile, warnings);
    }

    /// <summary>The match runner's export: the squad file alone, and nothing into the game's files.</summary>
    Report ForRunner(long fixtureId, GameLinkConfig config, MatchPlan plan, long? mark)
    {
        var warnings = new List<string> { "Abilities go into the game's slots as the career has them (typical for the position where it has none), and your eleven play in the game's own 3-5-2" };
        var map = new List<(uint Game, long Player, long Club)>();
        Side Fill(MatchSquad squad, uint gameTeam, List<uint> slots)
        {
            var shown = squad.Players.Take(Math.Min(RunnerSquad.SideSize, slots.Count)).ToList();
            if (squad.Players.Count > shown.Count) warnings.Add($"{squad.Club}: {squad.Players.Count - shown.Count} players left out (the runner takes {shown.Count})");
            if (shown.Count(p => p.Position == "GK") < 2) warnings.Add($"{squad.Club}: fewer than two goalkeepers");
            map.AddRange(RunnerSquad.Arrange(squad, Math.Min(RunnerSquad.SideSize, slots.Count))
                .Select((p, i) => (Slot: i, Man: p)).Where(x => x.Man != null).Select(x => (slots[x.Slot], x.Man!.PlayerId, squad.ClubId)));
            return new Side(squad.Club, gameTeam, shown.Count, shown.Take(11).Select(p => p.Name).ToList());
        }

        var home = Fill(plan.Home, config.HomeTeam, config.HomePlayers);
        var away = Fill(plan.Away, config.AwayTeam, config.AwayPlayers);
        Directory.CreateDirectory(config.ExchangeDir);
        var file = RunnerSquad.Write(fixtureId, config, plan, crestOf, mark);
        if (mark != null && !RunnerSquad.Markable(plan.UserIsHome ? plan.Away : plan.Home).Any(x => x.Player.PlayerId == mark))
            warnings.Add("The man you chose to mark does not start, so nobody is marked");
        Remember(fixtureId, map);
        return new Report(fixtureId, home, away, file, warnings);
    }

    /// <summary>Which of our players each game id stands for, so the result can be read back.</summary>
    void Remember(long fixtureId, List<(uint Game, long Player, long Club)> map)
    {
        using (var tx = db.Connection.BeginTransaction())
        {
            db.Connection.Execute("DELETE FROM game_link_player", transaction: tx);
            db.Connection.Execute("INSERT INTO game_link_player (game_player_id, player_id, club_id, fixture_id) VALUES (@Game, @Player, @Club, @fixtureId)",
                map.Select(m => new { m.Game, m.Player, m.Club, fixtureId }), tx);
            tx.Commit();
        }
        db.SetMeta("game_link_last_export", $"{fixtureId}|{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    }

    /// <summary>The Lua table the Sider module loads with dofile (see fl26career.lua).</summary>
    static string NextMatchLua(long fixtureId, GameLinkConfig config, MatchPlan plan)
    {
        static string Str(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        var inv = CultureInfo.InvariantCulture;
        return $$"""
            -- written by FL26 Career before your match; the fl26career Sider module reads it
            return {
                version = 1,
                fixture = {{Str(fixtureId.ToString(inv))}},
                home_team = {{config.HomeTeam}},
                away_team = {{config.AwayTeam}},
                home_name = {{Str(plan.Home.Club)}},
                away_name = {{Str(plan.Away.Club)}},
                match_minutes = {{plan.MatchMinutes}},
                extra_time = {{(plan.ExtraTime ? "true" : "false")}},
                penalties = {{(plan.Penalties ? "true" : "false")}},
                written_at = {{Str(DateTime.Now.ToString("s", inv))}},
            }

            """;
    }

    static Dictionary<uint, int> Index(PesTable table, int idOffset)
    {
        var index = new Dictionary<uint, int>();
        for (var i = 0; i < table.Count; i++) index[Bin.U32(table.Record(i), idOffset)] = i;
        return index;
    }
}
