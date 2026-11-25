using System.Text.Json;
using System.Text.Json.Serialization;

namespace FootballLifeModing.Import.Additions;

// Clubs and players found on the web for a country's leagues, waiting to be reviewed
// (docs/additions.md). One JSON file per country in data/additions; nothing in it reaches the
// database until it's accepted on the Additions screen.

public sealed class AdditionsFile
{
    public int Country { get; set; }
    public string Name { get; set; } = "";
    public string Researched { get; set; } = "";
    public List<LeagueAdditions> Leagues { get; set; } = [];
    /// <summary>Anything the research couldn't settle, for the reviewer.</summary>
    public List<string> Notes { get; set; } = [];
    /// <summary>
    /// The country's own players, wherever they play: for a nation with no league in the database
    /// (Martinique, Bonaire…), whose players are at clubs of other countries or play local football
    /// the database doesn't have. Each goes to the club he names (any country's) or is a free agent.
    /// </summary>
    public List<PlayerAddition> Players { get; set; } = [];
    /// <summary>The level (PlayerEstimate's scale) of those of <see cref="Players"/> without a club; by default a low one.</summary>
    public int? FreeAgentLevel { get; set; }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static AdditionsFile Load(string path) =>
        JsonSerializer.Deserialize<AdditionsFile>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"{path} is empty");
}

public sealed class LeagueAdditions
{
    /// <summary>The league's name in the database (its source name), exactly.</summary>
    public string League { get; set; } = "";
    /// <summary>Its level in the country's pyramid (1 = top).</summary>
    public int Level { get; set; } = 1;
    /// <summary>How many clubs it really has in 2026/27.</summary>
    public int RealClubs { get; set; }
    public List<string> Sources { get; set; } = [];
    public List<ClubAddition> MissingClubs { get; set; } = [];
    /// <summary>Players missing from clubs the database already has.</summary>
    public List<SquadAddition> SquadAdditions { get; set; } = [];
    /// <summary>
    /// The league isn't in the database yet: it is created, under <see cref="League"/>, when the
    /// first of its clubs (or club moves) is accepted.
    /// </summary>
    public bool New { get; set; }
    /// <summary>Clubs the database has in another league, or in none, that really play this one.</summary>
    public List<ClubMove> MovedClubs { get; set; } = [];
}

/// <summary>A club of the database that plays in this league, wherever the database has it now.</summary>
public sealed class ClubMove
{
    /// <summary>The club's name in the database, exactly.</summary>
    public string Club { get; set; } = "";
    public List<string> Sources { get; set; } = [];
}

public sealed class ClubAddition
{
    public string Name { get; set; } = "";
    public string? ShortName { get; set; }
    /// <summary>As the database stores kits: "plain #rrggbb #rrggbb #rrggbb" (shirt, shorts, socks).</summary>
    public string? HomeKit { get; set; }
    public List<string> Sources { get; set; } = [];
    public List<PlayerAddition> Players { get; set; } = [];
}

public sealed class SquadAddition
{
    /// <summary>The club's name in the database, exactly.</summary>
    public string Club { get; set; } = "";
    public List<string> Sources { get; set; } = [];
    public List<PlayerAddition> Players { get; set; } = [];
}

public sealed class PlayerAddition
{
    public string Name { get; set; } = "";
    /// <summary>yyyy-MM-dd, or just yyyy when only the year is known.</summary>
    public string BirthDate { get; set; } = "";
    /// <summary>The country's name as in data/nations.csv.</summary>
    public string Nationality { get; set; } = "";
    /// <summary>GK CB LB RB DMF CMF LMF RMF AMF LWF RWF SS CF.</summary>
    public string Position { get; set; } = "";
    public List<string> OtherPositions { get; set; } = [];
    /// <summary>Only in a file's own <see cref="AdditionsFile.Players"/>: the database club he plays for (any country's); none: a free agent.</summary>
    public string? Club { get; set; }
    /// <summary>A made-up player, filling a club whose real squad couldn't be found.</summary>
    public bool Generated { get; set; }
    public int? Height { get; set; }
    /// <summary>Right or Left.</summary>
    public string? Foot { get; set; }
    public List<string> Sources { get; set; } = [];
}
