using System.Text.Json;
using System.Text.Json.Serialization;

namespace FootballLifeModing.Domain.Structures;

// One country's league rules (docs/league-structures.md). Kept as one JSON file per country in
// data/structures until the database app stores them in the world.

public sealed class CountryStructure
{
    public int Country { get; set; }
    public string Name { get; set; } = "";
    public SeasonDates Season { get; set; } = new();
    public List<LeagueStructure> Leagues { get; set; } = [];
    public List<LeagueGroup> Groups { get; set; } = [];
    /// <summary>
    /// The regions the country's lower leagues are split along, where they are: a club belongs to
    /// one of them wherever it is playing, so when it drops into a level played side by side it
    /// goes to its own region's league and not to whichever has room (<see cref="ClubRegion"/>).
    /// </summary>
    public List<ClubRegion> Regions { get; set; } = [];
    /// <summary>The country's cups: knockout cups and single-match super cups (docs/league-structures.md).</summary>
    public List<CupStructure> Cups { get; set; } = [];
    /// <summary>
    /// Which club takes each continental place, by body id ("uefa", "conmebol"):
    /// docs/continental-places.md. Every place a body can give the country is named here, for
    /// every body; a name left out falls back on the body's own default for it.
    /// </summary>
    public Dictionary<string, CountryContinental> Continental { get; set; } = [];
    /// <summary>
    /// What a player of the top division really earns a week on average, in euros, where it is
    /// known. The country's money — what its clubs take and so what they pay — is brought down to
    /// it where the game's own reckoning comes out well above (CareerGame.PlanCountryMoney). Null:
    /// what a league of its strength pays (ClubFinance.TargetWage).
    /// </summary>
    public long? AverageWage { get; set; }
    public List<ExcludedLeague> Excluded { get; set; } = [];
    /// <summary>
    /// How the season before a career's first one really ended: what that first season's places
    /// (Europe, the super cup) are handed out from. Null: by the clubs' strength.
    /// </summary>
    public PastSeason? Before { get; set; }
}

/// <summary>
/// The real season before the career: the final tables of the country's leagues and who won its
/// cups, by the names the database gives the clubs (docs/real-past.md).
/// </summary>
public sealed class PastSeason
{
    /// <summary>Which season it was, as the country names it ("2025/26", "2026"). Only shown.</summary>
    public string Label { get; set; } = "";
    public List<PastTable> Tables { get; set; } = [];
    public List<PastCup> Cups { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

/// <summary>A league's final table, champion first.</summary>
public sealed class PastTable
{
    /// <summary>The id of a league of this file (eng-1).</summary>
    public string League { get; set; } = "";
    public List<string> Clubs { get; set; } = [];
}

/// <summary>Who won a cup of this file, and who lost its final.</summary>
public sealed class PastCup
{
    /// <summary>The id of a cup of this file (eng-fa).</summary>
    public string Cup { get; set; } = "";
    public string Winner { get; set; } = "";
    public string? RunnerUp { get; set; }
}

public sealed class SeasonDates
{
    public string Starts { get; set; } = "";
    public string Ends { get; set; } = "";
    public List<TransferWindow> Windows { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

public sealed class TransferWindow
{
    public string Opens { get; set; } = "";
    public string Closes { get; set; } = "";
}

public sealed class LeagueStructure
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The league name(s) in the source data whose clubs make up this league.</summary>
    public List<string> Source { get; set; } = [];
    public int Level { get; set; } = 1;
    public int Clubs { get; set; } = 20;
    /// <summary>How often each pair meets.</summary>
    public int Rounds { get; set; } = 2;
    /// <summary>
    /// A season played in phases: two tournaments over the same clubs (Apertura/Clausura), or a
    /// split into a championship and a relegation group after the rounds above. Null for a plain
    /// round robin.
    /// </summary>
    public SeasonPhases? Phases { get; set; }
    public MatchDates Dates { get; set; } = new();
    public PointsRule Points { get; set; } = new();
    public List<string> Tiebreakers { get; set; } = [];
    public List<Movement> Promotion { get; set; } = [];
    public List<Playoff> Playoffs { get; set; } = [];
    public List<Movement> Relegation { get; set; } = [];
    /// <summary>
    /// The play-off that decides the season's champion, over the tournaments the season is made of:
    /// Uruguay's Apertura and Clausura winners, Ecuador's two stage winners.
    /// </summary>
    public ChampionPlayoff? Champion { get; set; }
    /// <summary>
    /// The group whose table the league's final places are read from, where its season ends in
    /// groups: Moldova's Super Liga decides Europe and the title in its championship group, not
    /// in the regular season that precedes it. A movement row that names its own group is read
    /// from that one instead; null leaves every place on the league's own table, which is right
    /// for a league that is one table from start to finish.
    /// </summary>
    public string? PlacesGroup { get; set; }
    /// <summary>The bottom of the pyramid in the career: nobody goes down from it.</summary>
    public bool Bottom { get; set; }
    /// <summary>
    /// A closed league: nobody goes down from it and nobody comes up into it, whatever is played
    /// below — the A-League, which has no promotion from the state leagues under it.
    /// </summary>
    public bool Closed { get; set; }
    /// <summary>
    /// The region this league is the league of, for a level played side by side by one league per
    /// region (<see cref="CountryStructure.Regions"/>). A club dropping into such a level joins the
    /// league of its own region. Null where the level is not split that way.
    /// </summary>
    public string? Region { get; set; }
    /// <summary>
    /// What this league's clubs take from broadcasting on average, as a share of what a club of
    /// the country's top division takes (docs/economy.md). Real leagues differ a lot here: the
    /// 2. Bundesliga gets about a fifth of the Bundesliga's money because the DFL shares one pot,
    /// and the Championship about a sixteenth of the Premier League's. Null below the top:
    /// <c>1 / level³</c>, an eighth at the second level. Ignored on a top division.
    /// </summary>
    public double? TvOfTop { get; set; }
    /// <summary>
    /// Parachute payments, on a top division: what a club relegated from it is still paid in each
    /// season it spends below, as a share of a top-division club's broadcasting money, in order
    /// from the first season down. [0.55, 0.45] pays 55% in the first season and 45% in the
    /// second, then nothing. Null: no parachutes.
    /// </summary>
    public List<double>? Parachute { get; set; }
    public List<string> Verify { get; set; } = [];
}

public static class PhaseKinds
{
    /// <summary>One regular phase, then a championship group and a relegation group.</summary>
    public const string Split = "split";
    /// <summary>Two or more separate tournaments over the same clubs, each with its own champion.</summary>
    public const string Tournaments = "tournaments";
    /// <summary>
    /// A season played in named stages, in the order they come: the general form, for a league
    /// whose first stage is already groups, or which has a third stage after the split. A
    /// <see cref="Split"/> season is the same thing said shortly, and reads as two stages.
    /// </summary>
    public const string Stages = "stages";
}

/// <summary>What the regular phase's points are worth in the split.</summary>
public static class PhaseCarry
{
    public const string Full = "full";
    public const string Halved = "halved";
    public const string None = "none";
}

/// <summary>Which table the movement rows of a league played in tournaments read.</summary>
public static class PhaseTables
{
    /// <summary>One table over both tournaments (the usual Apertura/Clausura relegation table).</summary>
    public const string Aggregate = "aggregate";
    /// <summary>Each tournament's own table.</summary>
    public const string Each = "each";
}

/// <summary>A season that isn't one round robin: see <see cref="PhaseKinds"/> (docs/league-structures.md).</summary>
public sealed class SeasonPhases
{
    public string Kind { get; set; } = PhaseKinds.Split;
    /// <summary>Split: the groups the clubs split into, best places first. They take every place in order.</summary>
    public List<PhaseGroup> Groups { get; set; } = [];
    /// <summary>Split: what the regular phase's points are worth once the split starts.</summary>
    public string Carry { get; set; } = PhaseCarry.Full;
    /// <summary>Tournaments: the half-seasons, in order.</summary>
    public List<SeasonTournament> Tournaments { get; set; } = [];
    /// <summary>Tournaments: the table the promotion and relegation rows read.</summary>
    public string Table { get; set; } = PhaseTables.Aggregate;
    /// <summary>
    /// Tournaments: the zones the clubs are drawn into for the whole season, the same zones for
    /// every tournament, each tournament then played inside them (the Liga Profesional's two zones
    /// of fifteen). Empty for a tournament played as one table. See <see cref="TournamentZones"/>.
    /// </summary>
    public List<string> Zones { get; set; } = [];
    /// <summary>
    /// Tournaments with zones: rounds of each tournament in which every club meets one of another
    /// zone, on top of its zone's round robin (the Liga Profesional's derby round). A zone of an
    /// odd size has a club free every round, and those are paired across the zones as well.
    /// </summary>
    public int Interzonal { get; set; }
    /// <summary>Stages: the stages of the season, in the order they are played.</summary>
    public List<SeasonStage> Stages { get; set; } = [];
}

/// <summary>
/// One stage of a season played in stages: the groups it is played in, and what each club brings
/// into it from the stage before (docs/league-structures.md).
/// </summary>
public sealed class SeasonStage
{
    /// <summary>What the stage is called: "Phase I", "Championship group", "Play-offs".</summary>
    public string Name { get; set; } = "";
    /// <summary>What a club carries in from the stage before: its record, its points halved, or nothing.</summary>
    public string Carry { get; set; } = PhaseCarry.None;
    /// <summary>The groups it is played in. One unnamed group is a stage played as a single table.</summary>
    public List<StageGroup> Groups { get; set; } = [];
    /// <summary>
    /// The days it is played over. Left empty, a stage takes its share of what the league's own
    /// dates leave after the stages before it.
    /// </summary>
    public MatchDates Dates { get; set; } = new();
}

/// <summary>One group of a stage: who is in it, and how often its pairs meet.</summary>
public sealed class StageGroup
{
    public string Name { get; set; } = "";
    /// <summary>How often each pair meets inside the group.</summary>
    public int Rounds { get; set; } = 1;
    /// <summary>
    /// Where its clubs come from. Empty in the first stage, which deals the league's own clubs
    /// into its groups; afterwards, the places of the stage before that it takes.
    /// </summary>
    public List<GroupEntry> From { get; set; } = [];
    /// <summary>
    /// Only the matches against the clubs that come into this group with it count towards what a
    /// club carries in: its results against the clubs that went to the other groups are struck
    /// out. Moldova's championship group does this, and then halves what is left (the stage's
    /// <see cref="SeasonStage.Carry"/>), so six clubs arrive with the points they took off each
    /// other and nothing of what they took off the two who went down.
    /// </summary>
    public bool Among { get; set; }
    /// <summary>
    /// What this group's clubs carry in, where that is not what the stage says: Moldova's
    /// relegation group starts everyone at nothing while its championship group carries half.
    /// Null leaves it to the stage's own <see cref="SeasonStage.Carry"/>.
    /// </summary>
    public string? Carry { get; set; }
    /// <summary>
    /// The region whose clubs play in this group, for a first stage split by where its clubs are
    /// from rather than dealt evenly: Liga 3 opens in a northern série and a southern one
    /// (<see cref="CountryStructure.Regions"/>). A club the regions do not name joins the group
    /// with the fewest, so a file need only name the clubs it knows.
    /// </summary>
    public string? Region { get; set; }
    /// <summary>
    /// Points each club starts the group on, by the order it comes into it: the first club of the
    /// group's first run of places gets the first number. Liga 3's relegation phase starts the
    /// fifth of each série on six points and the tenth on one, so the first phase still counts for
    /// something without being carried whole. Empty leaves the clubs to the group's
    /// <see cref="Carry"/>.
    /// </summary>
    public List<int> Bonus { get; set; } = [];
}

/// <summary>
/// Clubs a group takes from the stage before: a run of places of a group of that stage, or of its
/// table where it had one. <see cref="League"/> names another league to take them from, which is
/// how Moldova's Phase II Group 1 holds four clubs of Liga 1 and the top flight's bottom two.
/// </summary>
public sealed class GroupEntry
{
    /// <summary>The league they come from; null for this one.</summary>
    public string? League { get; set; }
    /// <summary>The group of the stage before; null when that stage was one table.</summary>
    public string? Group { get; set; }
    /// <summary>The places it takes, first and last, inclusive.</summary>
    public List<int> Places { get; set; } = [];
}

/// <summary>One group of a split: the places of the regular table it takes, and how often its pairs then meet.</summary>
public sealed class PhaseGroup
{
    public string Name { get; set; } = "";
    public List<int> Places { get; set; } = [];
    public int Rounds { get; set; } = 1;
    /// <summary>
    /// Clubs of another league that play this group too: Moldova's promotion/relegation group,
    /// where the top flight's bottom two join four clubs of the division below. A club that joins
    /// a group this way plays no second phase in its own league.
    /// </summary>
    public List<PhaseJoin> Join { get; set; } = [];
    /// <summary>Only the matches among this group's own clubs count towards what it carries in
    /// (<see cref="StageGroup.Among"/>).</summary>
    public bool Among { get; set; }
    /// <summary>This group's own carry rule, where it differs from the stage's (<see cref="StageGroup.Carry"/>).</summary>
    public string? Carry { get; set; }
}

/// <summary>Clubs another league sends into a group: the places of its regular table, inclusive.</summary>
public sealed class PhaseJoin
{
    public string League { get; set; } = "";
    public List<int> Places { get; set; } = [];
}

/// <summary>One tournament of a season played in tournaments (Apertura, Clausura).</summary>
public sealed class SeasonTournament
{
    public string Name { get; set; } = "";
    /// <summary>How often each pair meets inside this tournament.</summary>
    public int Rounds { get; set; } = 1;
    public MatchDates Dates { get; set; } = new();
    /// <summary>The knockout that decides this tournament's champion (Mexico's liguilla), if it has one.</summary>
    public ChampionPlayoff? Playoff { get; set; }
}

/// <summary>Where the clubs of a champion play-off come from.</summary>
public static class ChampionEntry
{
    /// <summary>The places of the table the play-off ends: a tournament's own, or the league's.</summary>
    public const string Table = "table";
    /// <summary>Each tournament's champion (Ecuador's two stage winners, Uruguay's two).</summary>
    public const string Winners = "winners";
}

/// <summary>
/// A knockout that decides who is champion rather than who changes division: Mexico's liguilla,
/// Uruguay's championship play-offs, the final between Ecuador's two stage winners. The clubs are
/// seeded by where they finished, the best-placed take the byes, and the winner is the champion
/// (docs/league-structures.md).
/// </summary>
public sealed class ChampionPlayoff
{
    /// <summary>What it is called: "Liguilla", "Championship play-off", "Final".</summary>
    public string Name { get; set; } = "";
    /// <summary>See <see cref="ChampionEntry"/>.</summary>
    public string From { get; set; } = ChampionEntry.Table;
    /// <summary>Table: the places that take part, first and last, inclusive.</summary>
    public List<int> Places { get; set; } = [];
    /// <summary>
    /// Winners: the place of the season's own table whose club enters at the final, waiting for the
    /// winners to settle who will play it (Uruguay's annual table leader). 0 for nobody.
    /// </summary>
    public int Annual { get; set; }
    /// <summary>Which rounds are played over two legs: "legs2", "final2", "semis2" (StructureCatalog).</summary>
    public string Format { get; set; } = "";
    /// <summary>The day the final is played; the rounds before it are a week apart.</summary>
    public string? Final { get; set; }
}

public sealed class MatchDates
{
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
}

public sealed class PointsRule
{
    public int Win { get; set; } = 3;
    public int Draw { get; set; } = 1;
    public int Loss { get; set; }
}

/// <summary>Clubs in final places From..To (inclusive) go to the league or group <see cref="To"/>.</summary>
public sealed class Movement
{
    public string To { get; set; } = "";
    public List<int> Places { get; set; } = [];
    /// <summary>
    /// The group whose table the places are read off, rather than the league's own: Moldova's
    /// promotion and relegation are settled in a group its two divisions play together.
    /// </summary>
    public string? Group { get; set; }
    /// <summary>The league that group belongs to, when it is not this one.</summary>
    public string? In { get; set; }
}

public sealed class Playoff
{
    /// <summary>What it is played for: <see cref="PlayoffPurposes"/>.</summary>
    public string For { get; set; } = "promotion";
    /// <summary>
    /// The name a continental place points at it by (<see cref="PlaceSource.Playoff"/>). Only a
    /// continental play-off needs one.
    /// </summary>
    public string? Id { get; set; }
    /// <summary>
    /// A continental play-off's field taken as the best clubs of the table with no place yet,
    /// rather than fixed positions: the Eredivisie's play-off moves down when the cup winner
    /// finishes high. The places before the first one this play-off fills are settled first.
    /// </summary>
    public int? Best { get; set; }
    /// <summary>
    /// A continental play-off's place where no country's rule points at it: <see cref="PlayoffTakes.Last"/>,
    /// the last place the country's ranking gives off its table. How a ranked body's place
    /// (UEFA's) is played off at home.
    /// </summary>
    public string? Takes { get; set; }
    public string To { get; set; } = "";
    public List<int> Places { get; set; } = [];
    /// <summary>The group whose table its clubs are taken from, rather than the league's own.</summary>
    public string? Group { get; set; }
    /// <summary>The league that group belongs to, when it is not this one.</summary>
    public string? In { get; set; }
    /// <summary>
    /// Further runs of places that join the same bracket, from other groups or other leagues:
    /// Moldova's promotion play-off is the five of Phase II Group 1 that did not go up together
    /// with the five best of Phase II Group 2. They are seeded after <see cref="Places"/>.
    /// </summary>
    public List<GroupEntry> Join { get; set; } = [];
    public string Format { get; set; } = "";
    public string? Final { get; set; }
    /// <summary>
    /// The rounds written out, with what becomes of the winners and the losers of each. When this
    /// is empty the <see cref="Format"/> says the shape instead, and it is read as stages all the
    /// same (<c>PlayoffStages.Of</c>), so both kinds of file are played by one piece of code.
    /// </summary>
    public List<PlayoffStage> Stages { get; set; } = [];
    /// <summary>seeded (by where they finished) or drawn; see <see cref="PlayoffSeeding"/>.</summary>
    public string Seeding { get; set; } = PlayoffSeeding.Seeded;
    /// <summary>
    /// A club of the league above that joins the play-off to stay up (Bundesliga 16th v 2. Bundesliga
    /// 3rd): one of the format's places is its, so this league sends one club fewer.
    /// </summary>
    public PlayoffOpponent? Against { get; set; }
}

/// <summary>How a play-off's pool is put into its bracket.</summary>
public static class PlayoffSeeding
{
    /// <summary>By where they finished: the best-placed take the byes and meet last.</summary>
    public const string Seeded = "seeded";
    /// <summary>Drawn, from the career's own seed, so a save replays the same draw.</summary>
    public const string Drawn = "drawn";
}

/// <summary>Which clubs of an earlier stage a later one takes.</summary>
public static class StageOutcome
{
    public const string Winners = "winners";
    public const string Losers = "losers";
}

/// <summary>
/// Where one stage of a play-off gets its clubs: a run of places off a table, as a movement row
/// reads one, or what an earlier stage of the same play-off produced.
/// </summary>
public sealed class StageSource
{
    /// <summary>The league whose table the places are read off, when it is not this one.</summary>
    public string? League { get; set; }
    /// <summary>The group of that league, when it is not the league's own table.</summary>
    public string? Group { get; set; }
    public List<int> Places { get; set; } = [];
    /// <summary>An earlier stage of this play-off, instead of a table.</summary>
    public string? Stage { get; set; }
    /// <summary>Which of that stage's clubs: winners or losers.</summary>
    public string? Of { get; set; }
    /// <summary>
    /// A continental play-off's clubs taken as the best of the final table with no continental
    /// place yet, rather than fixed positions (<see cref="Playoff.Best"/>).
    /// </summary>
    public int? Best { get; set; }
}

/// <summary>
/// One round of a play-off, and what becomes of the clubs that win and lose it. A destination is
/// either another stage of the same play-off or a league of this country, which is what lets one
/// play-off send some clubs up, some down, and the rest into its next round.
/// </summary>
public sealed class PlayoffStage
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One match or two legs.</summary>
    public int Legs { get; set; } = 1;
    /// <summary>The day it is played, or the second leg's day; worked out from the final when absent.</summary>
    public string? Date { get; set; }
    public List<StageSource> From { get; set; } = [];
    /// <summary>A stage id of this play-off, or a league id; null leaves them where they were.</summary>
    public string? WinnersTo { get; set; }
    /// <summary>The same for the clubs it knocks out.</summary>
    public string? LosersTo { get; set; }
}

public sealed class PlayoffOpponent
{
    public string League { get; set; } = "";
    public int Place { get; set; }
    /// <summary>
    /// A group of that league whose table the place is read from (Moldova's Liga 1 sends the 7th
    /// of its Relegation Group); the league's own table when null.
    /// </summary>
    public string? Group { get; set; }
}

/// <summary>Parallel leagues at one level, which share clubs by league history (docs/league-structures.md).</summary>
/// <summary>
/// A region of a country, and the clubs that belong to it. Lower leagues are split by region in
/// much of the world — Belgium's third level is a Flemish league and a Francophone one, England's
/// sixth is North and South — and which of them a club plays in is decided by where it is from,
/// not by where there is room. A league of such a level names its region with
/// <see cref="LeagueStructure.Region"/>; a club this names nowhere falls back to the league with
/// the most room, so a file can name only the clubs that need naming.
/// </summary>
public sealed class ClubRegion
{
    /// <summary>What a league's <see cref="LeagueStructure.Region"/> names: "vv", "north".</summary>
    public string Id { get; set; } = "";
    /// <summary>What it is called: "Flemish", "North".</summary>
    public string Name { get; set; } = "";
    /// <summary>The clubs of the region, by the name the data has for them.</summary>
    public List<string> Clubs { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

public sealed class LeagueGroup
{
    public string Id { get; set; } = "";
    public int Level { get; set; }
    public List<string> Leagues { get; set; } = [];
    public string Allocation { get; set; } = "by_league_history";
    /// <summary>A lower league -> the league(s) of this group it sends clubs up to.</summary>
    public Dictionary<string, List<string>> Feeders { get; set; } = [];
    public bool KeepSizes { get; set; } = true;
    public List<string> Verify { get; set; } = [];
}

public sealed class ExcludedLeague
{
    public string Source { get; set; } = "";
    public string Reason { get; set; } = "";
}

public static class StructureFormats
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}
