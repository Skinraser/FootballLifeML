using System.Text.Json;
using FootballLifeModing.Data;

namespace FootballLifeModing.GameLink;

/// <summary>
/// Where the game is and what the link put into it: the two slot clubs and their reserved
/// players (FL26 ids). Kept in the database's meta table, so it travels with the career.
/// </summary>
public sealed record GameLinkConfig(string GameDir, string SiderDir, string Root, uint HomeTeam, uint AwayTeam,
                                    List<uint> HomePlayers, List<uint> AwayPlayers, string InstalledAt)
{
    const string MetaKey = "game_link";
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Where the career, the Sider module and the match runner swap files: next_match.lua, squad.json, and results\.</summary>
    public string ExchangeDir => Path.Combine(SiderDir, "career");
    public string ResultsDir => Path.Combine(ExchangeDir, "results");
    public string ImportedDir => Path.Combine(ResultsDir, "imported");
    public string NextMatchFile => Path.Combine(ExchangeDir, "next_match.lua");
    public string SquadFile => Path.Combine(ExchangeDir, "squad.json");
    public string TablesDir => Path.Combine(SiderDir, "livecpk", Root, "common", "etc", "pesdb");

    public static GameLinkConfig? Load(WorldDb db) =>
        db.GetMeta(MetaKey) is { } json ? JsonSerializer.Deserialize<GameLinkConfig>(json, Json) : null;

    public void Save(WorldDb db) => db.SetMeta(MetaKey, JsonSerializer.Serialize(this, Json));

    public static void Forget(WorldDb db) => db.SetMeta(MetaKey, null);
}
