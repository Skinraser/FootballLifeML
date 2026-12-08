using System.Text.Json;
using System.Text.Json.Serialization;
using FootballLifeModing.Engine;

namespace FootballLifeModing.GameLink;

/// <summary>
/// SiderAddons\career\results\&lt;fixture&gt;.json, as career-mode-plan.md's result file contract
/// has it. Player and team ids are the game's (the slot ids the export used). players and events
/// may be missing (score only); unknown fields are ignored, so the game data reader can add more.
/// </summary>
public sealed record ResultFile(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("fixture")] string Fixture,
    [property: JsonPropertyName("home_team")] uint HomeTeam,
    [property: JsonPropertyName("away_team")] uint AwayTeam,
    [property: JsonPropertyName("home_score")] int HomeScore,
    [property: JsonPropertyName("away_score")] int AwayScore,
    [property: JsonPropertyName("pk_home")] int? PkHome,
    [property: JsonPropertyName("pk_away")] int? PkAway,
    [property: JsonPropertyName("period_reached")] int? PeriodReached,
    [property: JsonPropertyName("finished_at")] string? FinishedAt,
    [property: JsonPropertyName("players")] List<ResultPlayer>? Players,
    [property: JsonPropertyName("events")] List<ResultEvent>? Events,
    [property: JsonPropertyName("team_stats")] ResultTeamStats? TeamStats = null)
{
    public const int SupportedVersion = 1;

    static readonly JsonSerializerOptions Options = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static ResultFile Parse(string json)
    {
        var r = JsonSerializer.Deserialize<ResultFile>(json, Options) ?? throw new InvalidDataException("the result file is empty");
        if (r.Version > SupportedVersion) throw new InvalidDataException($"result file version {r.Version} is newer than this app understands ({SupportedVersion})");
        if (string.IsNullOrWhiteSpace(r.Fixture)) throw new InvalidDataException("the result file names no fixture");
        if (r.HomeScore < 0 || r.AwayScore < 0) throw new InvalidDataException("the result file has a negative score");
        return r;
    }
}

public sealed record ResultPlayer(
    [property: JsonPropertyName("player")] uint Player,
    [property: JsonPropertyName("team")] uint Team,
    [property: JsonPropertyName("started")] bool Started,
    [property: JsonPropertyName("minute_on")] int MinuteOn,
    [property: JsonPropertyName("minute_off")] int MinuteOff,
    [property: JsonPropertyName("goals")] int Goals,
    [property: JsonPropertyName("assists")] int Assists,
    [property: JsonPropertyName("yellow")] int Yellow,
    [property: JsonPropertyName("red")] int Red,
    [property: JsonPropertyName("injured")] bool Injured,
    [property: JsonPropertyName("rating")] double? Rating);

/// <param name="Type">goal, penalty, own_goal, yellow, red, injury or sub.</param>
public sealed record ResultEvent(
    [property: JsonPropertyName("minute")] int Minute,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("team")] uint Team,
    [property: JsonPropertyName("player")] uint? Player,
    [property: JsonPropertyName("assist")] uint? Assist,
    [property: JsonPropertyName("player_off")] uint? PlayerOff,
    [property: JsonPropertyName("player_on")] uint? PlayerOn);

/// <summary>The game's team statistics table, a side each: possession, shots, shots_on_target, fouls, offsides, corners, free_kicks, passes, passes_completed, crosses, interceptions, tackles, saves (missing when unreadable).</summary>
public sealed record ResultTeamStats(
    [property: JsonPropertyName("home")] Dictionary<string, double?> Home,
    [property: JsonPropertyName("away")] Dictionary<string, double?> Away)
{
    /// <summary>What the career keeps (match_stats); null when the table was not read well enough (possession and shots of both sides).</summary>
    public GameTeamStats? ToGame()
    {
        int? N(Dictionary<string, double?> d, string k) => d.TryGetValue(k, out var v) && v is { } x ? (int)x : null;
        if (!Home.TryGetValue("possession", out var hp) || hp is not { } pos) return null;
        if (N(Home, "shots") is not { } hs || N(Away, "shots") is not { } aws) return null;
        return new GameTeamStats(pos, hs, aws, N(Home, "shots_on_target") ?? 0, N(Away, "shots_on_target") ?? 0, N(Home, "corners") ?? 0, N(Away, "corners") ?? 0,
                                 N(Home, "fouls") ?? 0, N(Away, "fouls") ?? 0);
    }
}
