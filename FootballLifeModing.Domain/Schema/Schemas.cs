namespace FootballLifeModing.Domain.Schema;

/// <summary>
/// Every entity the database app and the career know. Player fields are FL26's own field set and
/// scales (see docs/data-model.md, principle 6); <see cref="FieldDef.SourceHeader"/> is the
/// column name in the NewLife CSV files, which use the game's labels.
/// </summary>
public static class Schemas
{
    public static readonly string[] Positions = ["GK", "CB", "LB", "RB", "DMF", "CMF", "LMF", "RMF", "AMF", "LWF", "RWF", "SS", "CF"];
    public static readonly string[] Feet = ["Right", "Left"];
    public static readonly string[] Confederations = ["", "UEFA", "CONMEBOL", "CONCACAF", "CAF", "AFC", "OFC"];

    /// <summary>
    /// What a row of the club table is: 0 for a club, 1 for a national team. It is not a field of
    /// the schema, because it is the career's own and no import ever sets it — the column is added
    /// to the table by Data.SchemaSql, like a player's level (docs/national-teams.md).
    /// </summary>
    public const long ClubKindClub = 0;
    public const long ClubKindNation = 1;

    /// <summary>The 25 abilities (40–99), in the order the game's editor lists them.</summary>
    public static readonly string[] Abilities =
    [
        "Offensive Awareness", "Ball Control", "Dribbling", "Tight Possession", "Low Pass", "Lofted Pass",
        "Finishing", "Heading", "Place Kicking", "Curl", "Speed", "Acceleration", "Kicking Power", "Jump",
        "Physical Contact", "Balance", "Stamina", "Defensive Awareness", "Ball Winning", "Aggression",
        "GK Awareness", "GK Catching", "GK Clearing", "GK Reflexes", "GK Reach",
    ];

    /// <summary>The 20 outfield abilities, the ones an outfield player's level is read from.</summary>
    public static IEnumerable<string> OutfieldAbilities => Abilities.Take(20);

    public static readonly string[] Skills =
    [
        "Scissors Feint", "Double Touch", "Flip Flap", "Marseille Turn", "Sombrero", "Cross Over Turn",
        "Cut Behind & Turn", "Scotch Move", "Step On Skill control", "Heading (skill)", "Long Range Drive",
        "Chip shot control", "Long Range Shooting", "Knuckle Shot", "Dipping Shot", "Rising Shots",
        "Acrobatic Finishing", "Heel Trick", "First-time Shot", "One-touch Pass", "Through Passing",
        "Weighted Pass", "Pinpoint Crossing", "Outside Curler", "Rabona", "No Look Pass", "Low Lofted Pass",
        "GK Low Punt", "GK High Punt", "Long Throw", "GK Long Throw", "Penalty Specialist", "GK Penalty Saver",
        "Gamesmanship", "Man Marking", "Track Back", "Interception", "Acrobatic Clear", "Captaincy",
        "Super-Sub", "Fighting Spirit", "Trickster", "Mazing Run", "Speeding Bullet", "Incisive Run",
        "Long Ball Expert", "Early Cross", "Long Ranger",
    ];

    /// <summary>"Ball Control" -> "ball_control", "Cut Behind & Turn" -> "cut_behind_turn".</summary>
    public static string ColumnOf(string label)
    {
        var chars = label.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        var s = new string(chars);
        while (s.Contains("__")) s = s.Replace("__", "_");
        return s.Trim('_');
    }

    public static string PositionColumn(string position) => "pos_" + position.ToLowerInvariant();
    public static string SkillColumn(string skill) => "skill_" + ColumnOf(skill);

    public static readonly EntitySchema Nation = new("nation", "nation", "Nation",
    [
        new("name", "Name", "Nation", FieldKind.Text),
        new("code", "Code", "Nation", FieldKind.Text, Nullable: true),
        new("confederation", "Confederation", "Nation", FieldKind.Choice, Choices: Confederations),
        // the country's number in the source data; league structures and nations.csv are keyed by it
        new("game_id", "Country number", "Nation", FieldKind.Int, ReadOnly: true, Hidden: true),
    ]);

    public static readonly EntitySchema Competition = new("competition", "competition", "League",
    [
        new("name", "Name", "League", FieldKind.Text),
        new("nation_id", "Nation", "League", FieldKind.Ref, RefEntity: "nation"),
        new("source_name", "Name in the source data", "League", FieldKind.Text, ReadOnly: true),
    ]);

    public static readonly EntitySchema Club = new("club", "club", "Club",
    [
        new("name", "Name", "Club", FieldKind.Text, SourceHeader: "name"),
        new("short_name", "Short name", "Club", FieldKind.Text, Nullable: true),
        new("nation_id", "Nation", "Club", FieldKind.Ref, RefEntity: "nation"),
        new("competition_id", "League", "Club", FieldKind.Ref, Nullable: true, RefEntity: "competition"),
        // a reserve side's team directly above it; see Domain.Model.ReserveTeams
        new("parent_club_id", "Team above (for a reserve side)", "Club", FieldKind.Ref, Nullable: true, RefEntity: "club"),
        // Where it plays, which is what makes a derby a derby (docs/fans.md). Nothing in the
        // source data carries it. Where a club says its town in its own name it is read off at
        // import (Domain.Places); the words two clubs of one country share are "ACS", "Hapoel",
        // "Boldklub" and "Kulübü" far more often than they are a town, so only towns a person has
        // been through are trusted and the rest of the clubs are left for somebody to fill in.
        new("city", "City", "Club", FieldKind.Text, Nullable: true, SourceHeader: "city"),
        new("home_kit", "Home kit", "Kits", FieldKind.Text, Nullable: true, SourceHeader: "home_kit"),
        new("away_kit", "Away kit", "Kits", FieldKind.Text, Nullable: true, SourceHeader: "away_kit"),
        // the kit the GAME dresses the club in: a folder of the kit library (the Megapack) written "League\Club"; filled in by
        // the Kits page of the database ("Assign kits") and used by the match runner (docs/kits.md)
        new("kit_folder", "Game kit (library folder)", "Kits", FieldKind.Text, Nullable: true),
    ]);

    public static readonly EntitySchema Player = new("player", "player", "Player", BuildPlayerFields());

    public static readonly IReadOnlyList<EntitySchema> All = [Nation, Competition, Club, Player];

    public static EntitySchema ByName(string name) => All.First(s => s.Name == name);

    static List<FieldDef> BuildPlayerFields()
    {
        var f = new List<FieldDef>
        {
            new("name", "Name", "Player", FieldKind.Text, SourceHeader: "name"),
            new("birth_date", "Birth date", "Player", FieldKind.Date, SourceHeader: "birth_date"),
            new("birth_date_approx", "Birth date is approximate", "Player", FieldKind.Bool),
            new("nation_id", "Nationality", "Player", FieldKind.Ref, Nullable: true, RefEntity: "nation"),
            new("club_id", "Club", "Player", FieldKind.Ref, Nullable: true, RefEntity: "club"),
            // abilities from PlayerEstimate (a real player found on the web with no published ratings)
            new("ratings_estimated", "Ratings are estimated", "Player", FieldKind.Bool),
            // a made-up player, filling a club whose real squad couldn't be found
            new("generated", "Made-up player", "Player", FieldKind.Bool),
            // in the club's academy rather than its senior squad (docs/youth-and-potential.md).
            // The source data has one list per club with the academy written into it, so this is
            // derived once and then decided by whoever manages the club: a boy is promoted, not
            // re-derived, or he would drop back out of the side the week he had a bad month.
            new("youth", "In the academy", "Player", FieldKind.Bool),

            new("height", "Height (cm)", "Body", FieldKind.Int, 140, 220, SourceHeader: "Height (cm)"),
            new("weight", "Weight (kg)", "Body", FieldKind.Int, 40, 130, SourceHeader: "Weight (kg)"),
            new("stronger_foot", "Stronger foot", "Body", FieldKind.Choice, Choices: Feet, SourceHeader: "Stronger Foot"),
            new("weak_foot_usage", "Weak foot usage", "Body", FieldKind.Int, 0, 3, SourceHeader: "Weak Foot Usage"),
            new("weak_foot_accuracy", "Weak foot accuracy", "Body", FieldKind.Int, 0, 3, SourceHeader: "Weak Foot Accuracy"),
            new("form", "Form", "Body", FieldKind.Int, 0, 7, SourceHeader: "Form"),
            new("injury_resistance", "Injury resistance", "Body", FieldKind.Int, 0, 2, SourceHeader: "Injury Resistance"),

            new("registered_position", "Registered position", "Positions", FieldKind.Choice, Choices: Positions, SourceHeader: "Registered Position"),
            new("playing_style", "Playing style", "Positions", FieldKind.Int, 0, 31, SourceHeader: "Playing Style"),
        };
        f.AddRange(Positions.Select(p => new FieldDef(PositionColumn(p), p, "Positions", FieldKind.Int, 0, 2, SourceHeader: p)));
        f.AddRange(Abilities.Select(a => new FieldDef(ColumnOf(a), a, a.StartsWith("GK") ? "Goalkeeping" : "Abilities", FieldKind.Int, 40, 99, SourceHeader: a)));
        f.AddRange(Skills.Select(s => new FieldDef(SkillColumn(s), s, "Skills", FieldKind.Bool, SourceHeader: s)));
        return f;
    }
}
