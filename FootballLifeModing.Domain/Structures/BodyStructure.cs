namespace FootballLifeModing.Domain.Structures;

// The rules of a confederation (UEFA, AFC, CAF, CONCACAF, CONMEBOL) or of FIFA: its rankings and
// its competitions, each with who enters where and how every stage is played
// (docs/continental-competitions.md). One folder per body in data/structures/confederations,
// beside the country files: body.json and a file per competition (BodyStore). Like those, the files hold rules only: which clubs fill a place
// ("CH", "CW", "3") is decided by the country's own structure and the season's results.

public sealed class BodyStructure
{
    /// <summary>"uefa", "afc", … or "fifa"; other bodies refer to its competitions as "uefa/ucl".</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"confederation" or "world" (FIFA).</summary>
    public string Kind { get; set; } = "confederation";
    /// <summary>The confederation its members have in the database (<see cref="Schema.Schemas.Confederations"/>); null for FIFA.</summary>
    public string? Confederation { get; set; }
    /// <summary>Where the rules are written up with their sources, e.g. docs/continental/uefa.md.</summary>
    public string Reference { get; set; } = "";
    /// <summary>Parts of the body whose clubs only meet each other until a late stage (AFC West and East).</summary>
    public List<Region> Regions { get; set; } = [];
    public List<RankingDef> Rankings { get; set; } = [];
    public List<CompetitionDef> Competitions { get; set; } = [];
    /// <summary>
    /// The names the access lists give places ("CH", "N3", "CW"), each with what it means where a
    /// country's own file does not say (docs/continental-places.md). A name not listed goes to
    /// the best club of the country not yet in.
    /// </summary>
    public List<SlotDef> Slots { get; set; } = [];
    /// <summary>Where a place goes whose club is already in; the best club not yet in when null.</summary>
    public PlaceSource? PassDown { get; set; }
    /// <summary>Clubs that may not take a place: see <see cref="PlaceExclusions"/>.</summary>
    public List<string> Exclude { get; set; } = [];
    /// <summary>At most so many clubs of one association.</summary>
    public List<CapRule> Caps { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

public sealed class Region
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Association codes (FIFA codes, as in data/nations.csv).</summary>
    public List<string> Members { get; set; } = [];
}

/// <summary>A ranking the body keeps: of its associations, its clubs, or national teams.</summary>
public sealed class RankingDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"association", "club" or "national_team".</summary>
    public string Of { get; set; } = "association";
    /// <summary>The formula, one of <see cref="BodyCatalog.RankingMethods"/>.</summary>
    public string Method { get; set; } = "";
    /// <summary>For a ranking kept per region (AFC).</summary>
    public string? Region { get; set; }
    /// <summary>How many seasons (or editions) it covers; null for a running rating.</summary>
    public int? Seasons { get; set; }
    public int? Decimals { get; set; }
    /// <summary>Cut to <see cref="Decimals"/> instead of rounding (UEFA).</summary>
    public bool Truncate { get; set; }
    /// <summary>When the ranking is frozen for use, e.g. "season_end", "mid_december", "before_each_draw".</summary>
    public string Fixed { get; set; } = "";
    /// <summary>What the frozen ranking decides, in words, e.g. "places two seasons later".</summary>
    public string Decides { get; set; } = "";
    /// <summary>
    /// How many seasons on the places it decides are: 1 when a season's ranking sets the next
    /// season's places (CAF), 2 when it sets the season after that (UEFA, AFC: the 2025/26 ranking
    /// sets 2027/28). Null is 1. The career fills an edition from the ranking this many seasons
    /// before it, not from its newest one (CareerGame.LiveOrder).
    /// </summary>
    public int? Delay { get; set; }
    /// <summary>
    /// The competitions that each have a column of their own every season, in the order the table
    /// has them: CAF's Champions League and Confederation Cup ("cl", "cc"). Empty: one column a
    /// season, for all of the body's club competitions together. <see cref="Seasons"/> still counts
    /// seasons, so CAF's 5 seasons are 10 columns.
    /// </summary>
    public List<string> Split { get; set; } = [];
    /// <summary>The formula's numbers by name (points per win, bonuses, competition weights).</summary>
    public Dictionary<string, double> Points { get; set; } = [];
    /// <summary>The table's columns as the body publishes them (oldest season first), each with its weight in the total.</summary>
    public List<RankingColumn> Columns { get; set; } = [];
    /// <summary>The latest published values: the seed of the career, and the order the access list's ranks count with.</summary>
    public List<RankingRow> Table { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

public sealed class RankingColumn
{
    /// <summary>"2025/26", "2025/26 CL", "Historical"…</summary>
    public string Label { get; set; } = "";
    public double Weight { get; set; } = 1;
}

/// <summary>One association, club or league in a ranking.</summary>
public sealed class RankingRow
{
    /// <summary>The association's code (for a club or league, the association it belongs to).</summary>
    public string Code { get; set; } = "";
    /// <summary>The club or league, in a ranking of clubs or leagues.</summary>
    public string? Name { get; set; }
    /// <summary>One value per column; null where it isn't known.</summary>
    public List<double?> Values { get; set; } = [];
    /// <summary>The published total, used only when no values are known.</summary>
    public double? Total { get; set; }
}

public sealed class CompetitionDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Short { get; set; } = "";
    /// <summary>"club", "super_cup" or "national_team".</summary>
    public string Kind { get; set; } = "club";
    /// <summary>The edition the dates are for, e.g. "2026/27" or "2027".</summary>
    public string Edition { get; set; } = "";
    /// <summary>
    /// How many years apart a competition for countries is played: the Euro every 4, the Nations
    /// League every 2, counted from the year its file is written for (<see cref="Cycle"/>). Null:
    /// every year.
    /// </summary>
    public int? Every { get; set; }
    public EntryRules Entry { get; set; } = new();
    /// <summary>
    /// A competition played in tiers that a country keeps from one edition to the next, going up
    /// or down by how it did: the Nations Leagues. The tiers are the stages the entry rows name,
    /// best first. Without this the field is settled afresh every edition.
    /// </summary>
    public bool Tiers { get; set; }
    /// <summary>
    /// How a tiered competition's countries change leagues between editions: who goes up, who
    /// goes down, and who is sent to a play-off that decides it. Applied in order to the last
    /// edition's leagues; anyone no move touches stays where they were.
    /// </summary>
    public List<TierMove> Movements { get; set; } = [];
    /// <summary>
    /// Teams of a league who skip its group stage: the best of the ranking among those in it go
    /// straight to a later stage (the CONCACAF Nations League's top four, into the quarter-finals).
    /// </summary>
    public List<TierBye> Byes { get; set; } = [];
    /// <summary>In the order they're played. A stage's winners, losers or places move on to another stage.</summary>
    public List<StageDef> Stages { get; set; } = [];
    public List<string> Verify { get; set; } = [];
    /// <summary>
    /// Who really won the editions before a career (docs/real-past.md): what a career's first
    /// holders, super cups and FIFA's club competitions are filled from. Null: none given.
    /// </summary>
    public List<PastWinner>? PastWinners { get; set; }
    /// <summary>
    /// The competition's next format, written beside the one being played (docs/structures-next-format.md):
    /// a whole competition of its own, played from the edition its <see cref="Edition"/> names. The
    /// 2026-27 Nations League is four leagues and 2028-29 three of 18; both are in one file, and a
    /// career plays the first until that edition is over and the second from then. Its stages keep
    /// the ids of the ones they replace where something else names them (the leagues, the play-offs,
    /// the quarter-finals), so a country's league carries over. Null: one format for every edition.
    /// </summary>
    public CompetitionDef? Next { get; set; }
    /// <summary>
    /// The format played before this one, when this is a <see cref="Next"/> the career has moved
    /// on to: the rules that move the countries of its last edition into this one's leagues.
    /// Set when the structures are read, never written.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public CompetitionDef? Before { get; set; }
    /// <summary>
    /// What the competition pays its clubs, round by round (docs/economy.md). Null: every match
    /// pays both clubs a flat share of what its entrants earn, as before.
    /// </summary>
    public CompetitionPrizes? Prizes { get; set; }
}

/// <summary>
/// A competition's prize money, in euros, as its organiser publishes it (UEFA's distribution
/// circular): a fixed sum for each stage reached, one for being knocked out of a stage, a bonus
/// for each win and draw of a table stage, a share by final place in it, a share by standing for
/// the clubs that reach it, and one for winning it.
/// </summary>
public sealed class CompetitionPrizes
{
    /// <summary>Paid to every club that plays a stage, when it is drawn: stage id → euros. A qualifying round's fee, a league phase's starting fee, a knockout round's.</summary>
    public Dictionary<string, long> Reach { get; set; } = [];
    /// <summary>Paid to the clubs knocked out of a knockout stage, when it is decided: stage id → euros.</summary>
    public Dictionary<string, long> Out { get; set; } = [];
    /// <summary>Each win of a match in a table stage (league phase, groups).</summary>
    public long Win { get; set; }
    /// <summary>Each draw of a match in a table stage.</summary>
    public long Draw { get; set; }
    /// <summary>Paid by final place in a table stage, when it is played out.</summary>
    public TablePrizes? Table { get; set; }
    /// <summary>
    /// The standing share (UEFA's value pillar): the clubs reaching the first table stage are ranked
    /// on their country's place and their own strength, and the last gets one share of this, the
    /// one above two, and so on. Null or 0: none.
    /// </summary>
    public long Value { get; set; }
    /// <summary>On top of everything else, to the winner.</summary>
    public long Winner { get; set; }
    public List<string> Notes { get; set; } = [];
}

/// <summary>A table stage's prize by final place: shares counted up from the bottom, and bands on top.</summary>
public sealed class TablePrizes
{
    /// <summary>One share to the last club, two to the one above it, and so on.</summary>
    public long Share { get; set; }
    public List<PrizeBand> Bands { get; set; } = [];
}

/// <summary>A sum paid to the clubs finishing in a range of places (1–8: €2m).</summary>
public sealed class PrizeBand
{
    public List<int> Places { get; set; } = [];
    public long Amount { get; set; }
}

/// <summary>Who enters, and at which stage.</summary>
public sealed class EntryRules
{
    /// <summary>The ranking whose order the <see cref="AccessRow.Ranks"/> refer to.</summary>
    public string? Ranking { get; set; }
    public List<AccessRow> Rows { get; set; } = [];
    public List<HolderEntry> Holders { get; set; } = [];
    public List<ExtraPlaces> Extra { get; set; } = [];
    /// <summary>Associations that only get some of their row's places (Liechtenstein: no league, so only its cup winner).</summary>
    public List<MemberRule> Members { get; set; } = [];
    /// <summary>
    /// At most this many clubs of one country, unless more are title holders (the Club World
    /// Cup's two). Null: no limit.
    /// </summary>
    public int? CountryCap { get; set; }
    /// <summary>
    /// Countries, by code, that never enter it: members of the confederation that are not FIFA's
    /// (Martinique, Guadeloupe…) play its own competitions but not World Cup qualifying.
    /// </summary>
    public List<string> Exclude { get; set; } = [];
    public List<string> Notes { get; set; } = [];
}

/// <summary>
/// The places of the associations ranked <see cref="Ranks"/> (in a region, if given), or of the
/// associations named in <see cref="Members"/> (fixed places, as in CONMEBOL and CONCACAF; for
/// FIFA, whole confederations).
/// </summary>
public sealed class AccessRow
{
    public List<int> Ranks { get; set; } = [];
    public string? Region { get; set; }
    public List<string> Members { get; set; } = [];
    public List<SlotPlace> Places { get; set; } = [];
    /// <summary>
    /// Only for the edition the file is written for: the 2027 Asian Cup's real qualifiers, whose
    /// qualifying was over before a career begins. Later editions are filled by the rest of the
    /// rows and by the qualifying that flows in. Competitions for countries only.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool First { get; set; }
    /// <summary>
    /// Only for this edition: the 2026 World Cup's real 48, whose qualifying was over before the
    /// world begins. An edition with rows of its own is filled by them alone; no other row and no
    /// qualifying is read for it. Competitions for countries only.
    /// </summary>
    public int? Edition { get; set; }
    /// <summary>
    /// With an edition, for a club competition: the association's clubs that really entered it, by
    /// the database's names, each into the row's first place's stage (the 2026 Libertadores'
    /// Brazilians, whose places were earned in 2025). The edition is filled by such rows alone.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public List<string>? Clubs { get; set; }
}

/// <summary>
/// One place: which club of the association takes it (a name its structure file fills in:
/// CH champion, N2 runner-up…, CW cup winner, LC league cup winner, or a numbered berth "1", "2"…)
/// and the stage it enters.
/// </summary>
public sealed class SlotPlace
{
    public string Slot { get; set; } = "";
    public string Stage { get; set; } = "";
    /// <summary>More than one club under the same name (FIFA: 16 European teams).</summary>
    public int Count { get; set; } = 1;
}

/// <summary>The winner (or runner-up) of a competition, which enters this one.</summary>
public sealed class HolderEntry
{
    /// <summary>A competition id of this body, or "body/competition" for another body's.</summary>
    public string Of { get; set; } = "";
    /// <summary>"winner" or "runner_up".</summary>
    public string Place { get; set; } = "winner";
    public string Stage { get; set; } = "";
    /// <summary>The stage is per region: "-{region}" is added to <see cref="Stage"/> for the holder's region.</summary>
    public bool ByRegion { get; set; }
    /// <summary>The place comes on top of the association's (UEFA, CONMEBOL), rather than out of them (AFC, CAF).</summary>
    public bool Adds { get; set; } = true;
    /// <summary>
    /// A holder that has a place through its league as well keeps the holder's place, and its
    /// league place passes to the next club of its country (CONMEBOL). Without it the holder's
    /// place is the one left over, for the body to hand out (UEFA).
    /// </summary>
    public bool PassesDown { get; set; }
    /// <summary>
    /// For a place that comes on top (<see cref="Adds"/>) whose holder is in already through its
    /// league: the stages whose best entrant — by its association's rank, then its place in it —
    /// moves up into the holder's place (UEFA: the Champions Path for the Champions League's
    /// holder, both paths for the Europa League's). Empty: the place goes to the best club not in
    /// yet of the best-ranked association.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? VacatedFrom { get; set; }
    /// <summary>
    /// For FIFA's competitions: the winners of this many editions, the latest decided when the
    /// stage is drawn, each club once (the Club World Cup's four Champions League winners). With
    /// <see cref="Adds"/>, a place no new winner fills goes to the best club of the winner's
    /// confederation.
    /// </summary>
    public int Years { get; set; } = 1;
    /// <summary>
    /// For FIFA's competitions: the <see cref="Years"/> editions are those completed in the
    /// <see cref="Years"/> calendar years before this edition's, as FIFA counts them (the 2029 Club
    /// World Cup takes the Champions League winners of 2024/25 – 2027/28, not 2028/29's), rather
    /// than the latest decided by the draw. The same editions are the window of the competition's
    /// club ranking (<see cref="BodyCatalog.RankingMethods"/> "fifa_cwc_club").
    /// </summary>
    public bool Window { get; set; }
    public string Note { get; set; } = "";
}

/// <summary>Places that go each season to associations chosen by a rule (UEFA's European Performance Spots).</summary>
public sealed class ExtraPlaces
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public string Stage { get; set; } = "";
    public string Rule { get; set; } = "";
    /// <summary>
    /// Another competition whose results fill these places, when the stage is drawn — an id of the
    /// body's own, or "body/competition" for another body's (the Copa América's CONCACAF guests),
    /// with teams not already through to where the stage leads: the Euro play-offs take the
    /// best-ranked Nations League group winners who did not qualify; short of teams, the ranking of
    /// the body the competition belongs to fills the rest. Null: the best of the body's
    /// ranking not in yet stand in for them, when the edition begins.
    /// </summary>
    public string? From { get; set; }
    /// <summary>From: its stages, best first (League A, then B, then C); within one, by points, goal difference, goals.</summary>
    public List<string> Stages { get; set; } = [];
    /// <summary>From: the places in each group that count (the group winners: [1, 1]).</summary>
    public List<int> Places { get; set; } = [];
    /// <summary>From: the stages read only when <see cref="Stages"/> leave places empty (League D); then the body's ranking.</summary>
    public List<string> Fallback { get; set; } = [];
    /// <summary>
    /// From: how the fallback stages' teams are ordered: "points" (as <see cref="Stages"/> are) or
    /// "ranking", the body's national-team ranking (UEFA picks a League D group winner by it).
    /// </summary>
    public string FallbackBy { get; set; } = "points";
    /// <summary>
    /// From: which of its editions, in years before this one's (World Cup qualifying from 2029
    /// takes the 2028 Nations League: 1). Null: the one the files' own years pair it with.
    /// </summary>
    public int? YearsBefore { get; set; }
}

public sealed class MemberRule
{
    public string Code { get; set; } = "";
    /// <summary>The only slots it gets; empty when it gets none.</summary>
    public List<string> Only { get; set; } = [];
    public string Note { get; set; } = "";
}

public sealed class StageDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One of <see cref="BodyCatalog.StageKinds"/>.</summary>
    public string Kind { get; set; } = "knockout";
    public string? Region { get; set; }
    /// <summary>A separate path through the rounds, e.g. UEFA's "champions" and "league" paths.</summary>
    public string? Path { get; set; }
    /// <summary>How many clubs play it; null when it depends on the entries (preliminary rounds with byes).</summary>
    public int? Clubs { get; set; }
    /// <summary>Clubs that go through; when unset, half of a knockout round.</summary>
    public int? Advance { get; set; }
    /// <summary>
    /// A knockout round the best-ranked this many of its field do not play: they wait in the round
    /// its winners go to, each drawn there against a winner rather than against each other. FIFA's
    /// play-off tournament sends its two best-ranked teams straight to its two finals.
    /// </summary>
    public int? SeedsThrough { get; set; }
    /// <summary>
    /// A knockout round fed by a group stage, whose ties have a set shape: one per tie, the two
    /// places that meet, "1-3" for a group winner against a third-placed team. Which teams of
    /// those places meet is drawn, never two of one group. The 2026 World Cup's round of 32: four
    /// "1-2", eight "1-3", four "2-2". Null: seeded on the places, the better half against the other.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Bracket { get; set; }

    // knockout ties
    public int Legs { get; set; } = 2;
    public bool ExtraTime { get; set; }
    public bool AwayGoals { get; set; }
    public bool Penalties { get; set; } = true;
    public bool Neutral { get; set; }

    // groups and league phases
    /// <summary>Groups, or separate tables (the Leagues Cup's two leagues).</summary>
    public int? Groups { get; set; }
    /// <summary>How often each pair in a group meets.</summary>
    public int? Meetings { get; set; }
    /// <summary>Matches per club in a league phase.</summary>
    public int? Matches { get; set; }
    public int? Pots { get; set; }
    /// <summary>Points per result, when not 3/1/0 (the Leagues Cup's shoot-outs).</summary>
    public Dictionary<string, int> Points { get; set; } = [];
    public List<string> Tiebreakers { get; set; } = [];

    /// <summary>How it's drawn: one of <see cref="BodyCatalog.Draws"/>.</summary>
    public string Draw { get; set; } = "";
    /// <summary>Restrictions on the draw, from <see cref="BodyCatalog.DrawRules"/>.</summary>
    public List<string> DrawRules { get; set; } = [];
    /// <summary>
    /// Groups: the teams that go in the smaller groups when the groups are not all one size, and
    /// play only the last match days: those who played this stage of another competition of the
    /// body (Euro qualifying's four-team groups take the Nations League quarter-finalists, who are
    /// busy on the first two). Null: the draw makes no difference.
    /// </summary>
    public SmallGroups? SmallGroups { get; set; }
    /// <summary>
    /// Groups of countries: the pots come from the overall ranking of this tiered competition of
    /// the body (Euro qualifying's from the Nations League edition before it): league by league,
    /// then group position, points, goal difference and goals — the league phase only, as UEFA's
    /// interim ranking. Countries it did not rank come after, by the national-team ranking. Null:
    /// the national-team ranking.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SeedFrom { get; set; }
    /// <summary>
    /// Groups: the groups of the file's own edition, by association code, one list per group, as
    /// the real draw made them (the 2026-27 Nations League). A column league: its grid, one list
    /// per column, club names from the top pot down (the 2026-27 ACL Elite). Later editions are
    /// drawn. Empty: every edition is drawn.
    /// </summary>
    public List<List<string>> FirstGroups { get; set; } = [];
    /// <summary>
    /// Groups in which each team plays the other team of its pot home and away and everybody else
    /// once: the Nations League from 2028-29, two of each pot in a group of six, six matches against
    /// five teams. A group of an odd size (League C's seven) plays everybody once instead, on one
    /// more match day, so it starts a window earlier. Meetings are ignored.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PotRivals { get; set; }

    public List<Flow> Out { get; set; } = [];
    /// <summary>Match dates of this edition (each leg or matchday), as yyyy-MM-dd.</summary>
    public List<string> Dates { get; set; } = [];
    /// <summary>
    /// The day this stage is drawn, as yyyy-MM-dd, moved with the edition as its dates are. An
    /// opening stage is drawn that day; a later round not before it, and not before the rounds
    /// that send teams to it are over. Null: an opening stage is drawn three months before its
    /// first match day for national teams, on the season's turn for clubs once their leagues are
    /// over (CareerGame.Continental, DrawOpeningStagesAhead); a later round as soon as its field is.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DrawDate { get; set; }
    public string? Venue { get; set; }
    public List<string> Notes { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

/// <summary>Clubs leaving a stage for another one: its winners, its losers, or the clubs finishing in some places.</summary>
/// <summary>
/// One movement between a tiered competition's leagues: a position in every group of a stage, or
/// the winners or losers of a play-off, going to another league (docs/national-teams.md).
/// </summary>
public sealed class TierMove
{
    /// <summary>The stage they come from: a league, or a play-off of this competition.</summary>
    public string From { get; set; } = "";
    /// <summary>"places" (the default), "winners" or "losers".</summary>
    public string Who { get; set; } = "places";
    /// <summary>For "places": the inclusive range of positions in each group.</summary>
    public List<int> Places { get; set; } = [];
    /// <summary>Only the best this many of them, ranked across the groups (UEFA's own ranking).</summary>
    public int? Best { get; set; }
    /// <summary>Only the worst this many of them, ranked across the groups.</summary>
    public int? Worst { get; set; }
    /// <summary>The league they land in, or the play-off stage that decides it.</summary>
    public string To { get; set; } = "";
    public string Note { get; set; } = "";
}

/// <summary>The best of the ranking in one league, sent past its group stage (<see cref="CompetitionDef.Byes"/>).</summary>
public sealed class TierBye
{
    /// <summary>The league (an entry stage) they belong to.</summary>
    public string Stage { get; set; } = "";
    /// <summary>How many, best in the ranking first.</summary>
    public int Count { get; set; }
    /// <summary>The stage they start in.</summary>
    public string To { get; set; } = "";
    public string Note { get; set; } = "";
}

/// <summary>
/// Who goes in a stage's smaller groups: the teams in stages of another competition (<see cref="StageDef.SmallGroups"/>) —
/// Euro qualifying's four-team groups take every country with Nations League matches in March
/// (quarter-finals and both play-offs), which is why those groups have no March match days.
/// </summary>
public sealed class SmallGroups
{
    /// <summary>A competition of the same body.</summary>
    public string Competition { get; set; } = "";
    /// <summary>One stage: how files written before <see cref="Stages"/> name it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string Stage { get; set; } = "";
    /// <summary>The stages whose teams go in the smaller groups.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Stages { get; set; }
    /// <summary>Every stage named, by either.</summary>
    public IEnumerable<string> AllStages() =>
        (Stages ?? []).Concat(Stage.Length > 0 ? [Stage] : []).Where(x => x.Length > 0).Distinct();
    /// <summary>Which of its editions, in years before this one's; null: the one the files' own years pair it with.</summary>
    public int? YearsBefore { get; set; }
}

public sealed class Flow
{
    /// <summary>"winners", "losers" or "places".</summary>
    public string Who { get; set; } = "winners";
    /// <summary>
    /// For "places": the inclusive range, in each group. For "winners" or "losers": the range of
    /// them ranked against each other on their ties' results — points, goal difference, goals
    /// (the AFC's three best first-round losers: [1, 3]). Empty: all of them.
    /// </summary>
    public List<int> Places { get; set; } = [];
    /// <summary>Only the best this many of them across the groups (best runners-up, best third-placed), or across the ties.</summary>
    public int? Best { get; set; }
    /// <summary>Only the worst this many of them across the groups (the runners-up left after the best ones), or across the ties.</summary>
    public int? Worst { get; set; }
    /// <summary>
    /// Best or worst, where the groups are not all one size: each is ranked on the same number of
    /// matches, leaving out its results against the teams of a bigger group placed below the
    /// smallest group's size (UEFA drops the matches against a five-team group's last team).
    /// </summary>
    public bool SameMatches { get; set; }
    /// <summary>A stage id of this body, or "body/stage".</summary>
    public string To { get; set; } = "";
    /// <summary>The place is in the next edition (a regional cup that qualifies for the Champions Cup).</summary>
    public bool Next { get; set; }
    /// <summary>
    /// The edition it goes to, in years after this one's: the AFC's joint qualifying begun in 2027
    /// fills the 2031 Asian Cup (4). Null: the one the two files' own years pair it with.
    /// </summary>
    public int? Years { get; set; }
}

/// <summary>A real winner of an edition before the career, by the name the database gives the club.</summary>
public sealed class PastWinner
{
    /// <summary>The edition: the year its first stage was played in (2025 for the 2025/26 Champions League).</summary>
    public int Edition { get; set; }
    public string Club { get; set; } = "";
}
