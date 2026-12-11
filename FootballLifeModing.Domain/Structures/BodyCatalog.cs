namespace FootballLifeModing.Domain.Structures;

/// <summary>A value a body file can use, with the words the database shows.</summary>
public sealed record CatalogEntry(string Key, string Label, string Description);

/// <summary>The stage kinds, draws and ranking formulas the career knows (docs/continental-competitions.md).</summary>
public static class BodyCatalog
{
    public static readonly IReadOnlyList<CatalogEntry> StageKinds =
    [
        new("knockout", "Knockout round", "Ties of one or two legs; the winners go through"),
        new("final", "Single tie", "One tie that decides something: a final, a third place, a super cup"),
        new("groups", "Groups", "Round-robin groups; places in each group move on"),
        new("league_phase", "League phase", "One table, each club playing a set number of drawn opponents (UEFA's Swiss model)"),
        new("column_league", "Column league", "A league where each club plays the clubs of the columns beside it in a grid draw (AFC Champions League Elite)"),
    ];

    public static readonly IReadOnlyList<CatalogEntry> Draws =
    [
        new("seeded", "Seeded", "Seeded clubs drawn against unseeded ones"),
        new("pots", "Pots", "One club from each pot in every group, or opponents from each pot"),
        new("open", "Open", "Anyone can meet anyone"),
        new("regional", "Regional", "Pots by geography, ranked clubs against unranked ones (CAF)"),
        new("fixed", "Fixed", "No draw: a bracket or the places decide who meets whom"),
    ];

    public static readonly IReadOnlyList<CatalogEntry> DrawRules =
    [
        new("same_association_apart", "Same association apart", "Clubs of one association don't meet"),
        new("same_association_apart_if_possible", "Same association apart if possible", "Clubs of one association are kept apart unless the draw can't be made otherwise"),
        new("max_two_per_association", "At most two per association", "At most two clubs (or opponents) from one association"),
        new("region_only", "Own region only", "Clubs only meet clubs of their own region"),
        new("banned_pairs", "Banned pairs", "Associations that may not be drawn together for political reasons"),
        new("same_group_apart", "Same group apart", "Clubs from the same group don't meet"),
        new("seeded_by_record", "Seeded by record", "No draw: seeds by group-stage record, the best against the worst (1 v 16)"),
        new("holder_pot_one", "Holder in pot 1", "The title holder is in the top pot"),
        new("cross_league", "Other league only", "Clubs only meet clubs of the other league"),
        new("grid_columns", "Grid columns", "Clubs of one association never in neighbouring columns, and at most three in one column"),
        new("confederations_apart", "Confederations apart", "At most one team per confederation in a group (two for UEFA)"),
    ];

    public static readonly IReadOnlyList<CatalogEntry> RankingMethods =
    [
        new("uefa_association", "UEFA association coefficient", "Points of an association's clubs divided by the clubs it entered, summed over 5 seasons"),
        new("uefa_club", "UEFA club coefficient", "A club's points over 5 seasons, at least 20% of its association's coefficient"),
        new("afc_association", "AFC association ranking", "Preliminary points plus the average main-stage points of an association's clubs, 8 seasons weighted"),
        new("caf_association", "CAF association ranking", "Points for the stage each club reached, 5 seasons weighted 5 to 1"),
        new("caf_club", "CAF club ranking", "The same stage points per club"),
        new("conmebol_club", "CONMEBOL club ranking", "10 editions depreciated, a historical coefficient and a domestic champion bonus"),
        new("concacaf_elo", "CONCACAF club ranking", "A running Elo rating, continental, regional and domestic matches weighted"),
        new("fifa_sum", "FIFA ranking (SUM)", "A running Elo rating of national teams, matches weighted by importance"),
        new("fifa_cwc_club", "FIFA Club World Cup ranking", "Per confederation, its top cup over the window: points per win and draw from the main stage on, and a bonus per round reached (UEFA: the club coefficient's)"),
    ];

    public static readonly IReadOnlyList<CatalogEntry> CompetitionKinds =
    [
        new("club", "Club competition", ""),
        new("super_cup", "Super cup", ""),
        new("national_team", "National team competition", ""),
    ];

    public static bool Has(IReadOnlyList<CatalogEntry> list, string key) => list.Any(e => e.Key == key);
}
