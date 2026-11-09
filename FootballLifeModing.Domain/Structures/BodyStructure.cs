namespace FootballLifeModing.Domain.Structures;

// The rules of a confederation (UEFA, AFC, CAF, CONCACAF, CONMEBOL) or of FIFA: its rankings and
// its competitions, each with who enters where and how every stage is played
// (docs/continental-competitions.md). One JSON file per body in data/structures/confederations,
// beside the country files. Like those, the files hold rules only: which clubs fill a place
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
    /// <summary>In the order they're played. A stage's winners, losers or places move on to another stage.</summary>
    public List<StageDef> Stages { get; set; } = [];
    public List<string> Verify { get; set; } = [];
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
    public string Note { get; set; } = "";
}

/// <summary>Places that go each season to associations chosen by a rule (UEFA's European Performance Spots).</summary>
public sealed class ExtraPlaces
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public string Stage { get; set; } = "";
    public string Rule { get; set; } = "";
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

    public List<Flow> Out { get; set; } = [];
    /// <summary>Match dates of this edition (each leg or matchday), as yyyy-MM-dd.</summary>
    public List<string> Dates { get; set; } = [];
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

public sealed class Flow
{
    /// <summary>"winners", "losers" or "places".</summary>
    public string Who { get; set; } = "winners";
    /// <summary>For "places": the inclusive range, in each group.</summary>
    public List<int> Places { get; set; } = [];
    /// <summary>Only the best this many of them across the groups (best runners-up, best third-placed).</summary>
    public int? Best { get; set; }
    /// <summary>A stage id of this body, or "body/stage".</summary>
    public string To { get; set; } = "";
    /// <summary>The place is in the next edition (a regional cup that qualifies for the Champions Cup).</summary>
    public bool Next { get; set; }
}
