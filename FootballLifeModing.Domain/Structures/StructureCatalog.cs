namespace FootballLifeModing.Domain.Structures;

/// <summary>A tiebreaker the career knows how to apply, with the words the database shows.</summary>
public sealed record TiebreakerInfo(string Key, string Label, string Description);

/// <summary>A play-off bracket: how many clubs take part, and how it's played.</summary>
public sealed record PlayoffFormat(string Key, string Label, int Teams, string Description);

/// <summary>A choice of a cup setting, with the words the database shows.</summary>
public sealed record Choice(string Key, string Label, string Description = "");

public static class StructureCatalog
{
    public static readonly IReadOnlyList<TiebreakerInfo> Tiebreakers =
    [
        new("points", "Points", "Most points"),
        new("goal_difference", "Goal difference", "Goals scored minus goals conceded, over all matches"),
        new("goals_for", "Goals scored", "Most goals scored, over all matches"),
        new("wins", "Wins", "Most matches won"),
        new("away_goals_for", "Away goals scored", "Most goals scored away from home"),
        new("h2h_points", "Head-to-head points", "Points in the matches between the tied clubs"),
        new("h2h_goal_difference", "Head-to-head goal difference", "Goal difference in the matches between the tied clubs"),
        new("h2h_goals_for", "Head-to-head goals scored", "Goals scored in the matches between the tied clubs"),
        new("h2h_away_goals", "Head-to-head away goals", "Away goals in the matches between the tied clubs"),
        new("fair_play", "Fair play", "Fewest disciplinary points (cards)"),
        new("playoff", "Play-off match", "A deciding match, when the tie matters for a title, promotion or relegation"),
        new("draw_lots", "Drawing of lots", "Decided by lot"),
        // used by continental and world competitions
        new("h2h_reapply", "Head-to-head again", "The head-to-head rules again, among the clubs still tied"),
        new("away_wins", "Away wins", "Most matches won away from home"),
        new("regulation_wins", "Wins in normal time", "Most matches won in 90 minutes"),
        new("goals_against", "Goals conceded", "Fewest goals conceded"),
        new("red_cards", "Red cards", "Fewest red cards"),
        new("yellow_cards", "Yellow cards", "Fewest yellow cards"),
        new("opponents_points", "Opponents' points", "Most points won by the opponents a club played"),
        new("opponents_goal_difference", "Opponents' goal difference", "Best goal difference of the opponents a club played"),
        new("opponents_goals_for", "Opponents' goals scored", "Most goals scored by the opponents a club played"),
        new("shootout", "Penalty shoot-out", "Two clubs tied who met in the last match take penalties straight after it"),
        new("club_ranking", "Club ranking", "The higher club coefficient or ranking"),
        new("fifa_ranking", "FIFA ranking", "The better place in the FIFA ranking"),
    ];

    /// <summary>Common orders, to start from instead of building one up.</summary>
    public static readonly IReadOnlyList<(string Name, string[] Keys)> TiebreakerPresets =
    [
        ("Overall first (England)", ["points", "goal_difference", "goals_for", "h2h_points", "h2h_away_goals", "playoff"]),
        ("Head-to-head first (Spain, Italy)", ["points", "h2h_points", "h2h_goal_difference", "goal_difference", "goals_for", "fair_play", "draw_lots"]),
        ("Germany", ["points", "goal_difference", "goals_for", "h2h_points", "h2h_away_goals", "away_goals_for", "playoff"]),
        ("Simple", ["points", "goal_difference", "goals_for", "draw_lots"]),
    ];

    public static readonly IReadOnlyList<PlayoffFormat> PlayoffFormats =
    [
        new("final1", "Final, one match", 2, "2 clubs play one deciding match"),
        new("final2", "Final, two legs", 2, "2 clubs play home and away"),
        new("semis1-final1", "Semi-finals and final, one match each", 4, "1st v 4th and 2nd v 3rd of the play-off places, then a final"),
        new("semis2-final1", "Two-legged semi-finals, one-match final", 4, "1st v 4th and 2nd v 3rd over two legs, then a final"),
        new("qf1-semis1-final1", "Quarter-finals, top two get a bye", 6, "3rd v 6th and 4th v 5th of the play-off places, the top two join in the semi-finals; one match each"),
        new("eliminator2-semis2-final1", "Eliminators, two-legged semis, final", 6, "3rd v 6th and 4th v 5th of the play-off places in one match, two-legged semi-finals against the top two, then a final"),
        // 0 clubs: as many as the play-off's places give it, for the brackets the fixed formats above can't hold
        new("knockout", "Seeded knockout", 0, "However many clubs its places give, in one-match rounds seeded by where they finished; the best-placed get the byes"),
    ];

    public static readonly IReadOnlyList<Choice> PhaseKinds =
    [
        new("", "One table, all season", "Every pair meets as often as the league says, and that table decides everything"),
        new(Structures.PhaseKinds.Split, "A split after the regular rounds", "The clubs split into a championship group and a relegation group, each playing on"),
        new(Structures.PhaseKinds.Tournaments, "Two tournaments (Apertura and Clausura)", "The same clubs play two separate tournaments, each with its own champion"),
        new(Structures.PhaseKinds.Stages, "Stages written out one by one",
            "For a season a split cannot say: three stages or more, or a first stage already played in groups"),
    ];

    public static readonly IReadOnlyList<Choice> PhaseCarries =
    [
        new(Structures.PhaseCarry.Full, "Points carried over in full"),
        new(Structures.PhaseCarry.Halved, "Points halved at the split"),
        new(Structures.PhaseCarry.None, "The groups start level"),
    ];

    public static readonly IReadOnlyList<Choice> PhaseTables =
    [
        new(Structures.PhaseTables.Aggregate, "One table over both tournaments", "Promotion and relegation are read from the clubs' points across the season"),
        new(Structures.PhaseTables.Each, "Each tournament's own table", "Each tournament stands on its own"),
    ];

    public static readonly IReadOnlyList<Choice> CupKinds =
    [
        new(Structures.CupKinds.Knockout, "Knockout cup", "Rounds of ties; clubs enter at the round their league is given"),
        new(Structures.CupKinds.SingleMatch, "Super cup", "One match between two places earned elsewhere, such as the league champion and the cup winner"),
    ];

    public static readonly IReadOnlyList<Choice> CupLevelRules =
    [
        new(Structures.CupLevelRules.ExtraTime, "Extra time, then penalties"),
        new(Structures.CupLevelRules.Penalties, "Penalties straight away"),
        new(Structures.CupLevelRules.Replay, "A replay at the other ground, then extra time and penalties"),
    ];

    public static readonly IReadOnlyList<Choice> CupSelections =
    [
        new(Structures.CupSelections.All, "All its clubs", "Every club of the league not already entered by an earlier row"),
        new(Structures.CupSelections.InContinental, "Its clubs in a continental competition", "Count: how many to expect, for the preview"),
        new(Structures.CupSelections.PromotedIn, "Its newly promoted clubs", "The clubs that came up into it last season"),
        new(Structures.CupSelections.Lowest, "Its lowest-placed clubs that stayed", "From last season's table, not counting the relegated"),
        new(Structures.CupSelections.Highest, "Its highest-placed clubs", "From last season's table, e.g. the seeds who enter late"),
    ];

    public static readonly IReadOnlyList<Choice> CupVenues =
    [
        new("home", "At the home of the club drawn first"),
        new("neutral", "At a neutral ground"),
    ];

    public static readonly IReadOnlyList<Choice> CupDraws =
    [
        new("open", "Open draw"),
        new("regional", "Regional (north / south)", "Drawn open until clubs have regions"),
    ];

    public static TiebreakerInfo Tiebreaker(string key) =>
        Tiebreakers.FirstOrDefault(t => t.Key == key) ?? new TiebreakerInfo(key, key, "Not a rule the career knows");

    public static PlayoffFormat? Playoff(string key) => PlayoffFormats.FirstOrDefault(f => f.Key == key);
}
