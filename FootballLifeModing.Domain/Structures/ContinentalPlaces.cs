namespace FootballLifeModing.Domain.Structures;

// Which club takes each continental place a country has (docs/continental-places.md).
//
// A place keeps its name end to end. The confederation's file says how many places a country
// gets and what each is called ("CH", "N3", "CW", "S1"), by rank or by member; the country's own
// file says which club each name means, for every name the body can hand it. Where a country
// says nothing the confederation's default for the name stands, so an unfinished file still
// plays, but no file in the repo leans on that: the check and the sweep want every place named.

/// <summary>The kinds of <see cref="PlaceSource"/>.</summary>
public static class SourceKinds
{
    /// <summary>A position on a table: the final one, the aggregate, a tournament's or a group's.</summary>
    public const string Table = "table";
    /// <summary>The league's champion, whatever decides it (a table, a split, a champion play-off).</summary>
    public const string Champion = "champion";
    /// <summary>The champion of one tournament of a season played in tournaments (an Apertura).</summary>
    public const string Tournament = "tournament";
    /// <summary>A domestic cup's winner or runner-up.</summary>
    public const string Cup = "cup";
    /// <summary>The result of a continental play-off of the country's (<see cref="PlayoffPurposes.Continental"/>).</summary>
    public const string Playoff = "playoff";
    /// <summary>The best club of a table that has no place yet.</summary>
    public const string Best = "best";
    /// <summary>The winner of another competition of a body (Leagues Cup, Central American Cup).</summary>
    public const string Competition = "competition";

    public static readonly string[] All = [Table, Champion, Tournament, Cup, Playoff, Best, Competition];
}

/// <summary>How a body hands out its places.</summary>
public static class BodyPlaces
{
    /// <summary>
    /// Whether a body gives its places by the ranking of its associations (UEFA, the AFC, the CAF)
    /// rather than naming the countries (CONMEBOL, CONCACAF). A ranked body's places are the
    /// ranking's business alone: what each name means is the body's, and no country's file can
    /// change it.
    /// </summary>
    public static bool ByRank(BodyStructure b)
    {
        var rows = b.Competitions.Where(c => c.Kind == "club").SelectMany(c => c.Entry.Rows.Where(r => r.Edition == null)).ToList();
        return rows.Any(r => r.Ranks.Count > 0) && !rows.Any(r => r.Members.Count > 0);
    }

    /// <summary>
    /// Every place name a body can give a country, at any rank it may come to hold: the names of
    /// the rows that name it as a member, and of every rank row of a ranking it stands in. A rank
    /// moves from season to season, so a country describes the places of all of them, not only
    /// the ones its rank gives it today.
    /// </summary>
    public static List<string> SlotsFor(BodyStructure body, string code)
    {
        var slots = new List<string>();
        foreach (var c in body.Competitions.Where(c => c.Kind == "club"))
        {
            // an association that only gets some of its row's places (Liechtenstein: its cup winner)
            var only = c.Entry.Members.FirstOrDefault(m => string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase))?.Only;
            foreach (var row in c.Entry.Rows.Where(r => r.Edition == null))
            {
                if (!row.Members.Contains(code, StringComparer.OrdinalIgnoreCase))
                {
                    if (row.Ranks.Count == 0) continue;
                    // a body whose ranking is kept per region (the AFC's west and east) names none
                    // on the competition: the row's region picks it, as a live order does
                    if (row.Region != null && body.Regions.FirstOrDefault(x => x.Id == row.Region) is { } region
                        && !region.Members.Contains(code, StringComparer.OrdinalIgnoreCase)) continue;
                    var ranking = RankingOf(body, c.Entry.Ranking, row.Region);
                    if (ranking == null
                        || !RankingTable.Ranked(ranking).Any(r => string.Equals(r.Row.Code, code, StringComparison.OrdinalIgnoreCase)))
                        continue;
                }
                // "all" is a national-team entry, not a place an association fills
                foreach (var place in row.Places.Where(p => p.Slot != "all" && !slots.Contains(p.Slot)
                                                            && (only is not { Count: > 0 } || only.Contains(p.Slot))))
                    slots.Add(place.Slot);
            }
        }
        return slots;
    }

    /// <summary>The association ranking an access row is read against: the competition's, else the row's region's, else the body's one.</summary>
    public static RankingDef? RankingOf(BodyStructure body, string? rankingId, string? region) =>
        body.Rankings.FirstOrDefault(r => r.Id == rankingId && r.Of == "association" && (region == null || r.Region == region))
        ?? body.Rankings.FirstOrDefault(r => r.Of == "association" && r.Region == region)
        ?? body.Rankings.FirstOrDefault(r => r.Id == rankingId && r.Of == "association")
        ?? body.Rankings.FirstOrDefault(r => r.Of == "association");
}

/// <summary>Which place a continental play-off is played for, where no country's rule names it.</summary>
public static class PlayoffTakes
{
    /// <summary>
    /// The last place the country's ranking gives off its league table, whatever that is: the 4th
    /// for the Netherlands at 7th, the 3rd for Austria at 17th. How a ranked body's place is
    /// played off at home without the country naming it.
    /// </summary>
    public const string Last = "last";
}

/// <summary>What a play-off is played for.</summary>
public static class PlayoffPurposes
{
    public const string Promotion = "promotion";
    public const string Relegation = "relegation";
    /// <summary>A continental place: its results fill the places a country's file points at it.</summary>
    public const string Continental = "continental";

    public static readonly string[] All = [Promotion, Relegation, Continental];
}

/// <summary>The results a source can read: of a cup, a tournament or a play-off.</summary>
public static class PlaceResults
{
    public const string Winner = "winner";
    public const string RunnerUp = "runner_up";
    /// <summary>A play-off's losing finalist's other name: the club that lost the last tie.</summary>
    public const string Loser = "loser";
}

/// <summary>Where the club of a place comes from.</summary>
public sealed class PlaceSource
{
    /// <summary>One of <see cref="SourceKinds"/>.</summary>
    public string Kind { get; set; } = SourceKinds.Table;
    /// <summary>The league (its structure id); the country's top league when not given.</summary>
    public string? League { get; set; }
    /// <summary>
    /// Table, best: which table. Not given, the season's final table; otherwise a tournament's
    /// name (Apertura) or a group's, as the league's fixtures carry it.
    /// </summary>
    public string? Table { get; set; }
    /// <summary>Table: the position. Playoff: the place a club finished the play-off in, when <see cref="Result"/> is not given.</summary>
    public int? Place { get; set; }
    /// <summary>Tournament: its name.</summary>
    public string? Tournament { get; set; }
    /// <summary>Cup, tournament, playoff, competition: winner, runner_up (or loser). Winner when not given.</summary>
    public string? Result { get; set; }
    /// <summary>Cup: its id; the country's first knockout cup when not given, its second when "#2".</summary>
    public string? Cup { get; set; }
    /// <summary>Playoff: its id (<see cref="Playoff.Id"/>).</summary>
    public string? Playoff { get; set; }
    /// <summary>Competition: "body/competition".</summary>
    public string? Competition { get; set; }
}

/// <summary>A name a body gives a place, with what it means wherever a country does not say.</summary>
public sealed class SlotDef
{
    public string Id { get; set; } = "";
    /// <summary>The name in words: "Champions", "Cup winners", "3rd".</summary>
    public string Label { get; set; } = "";
    /// <summary>What the name means by default; null leaves it to the best club not yet in.</summary>
    public PlaceSource? Source { get; set; }
    /// <summary>Where the place goes by default when its club is in already.</summary>
    public PlaceSource? IfTaken { get; set; }
    /// <summary>Where the place goes by default when its club cannot enter.</summary>
    public PlaceSource? IfIneligible { get; set; }
}

/// <summary>At most this many clubs of one association in these competitions (the AFC's, the CAF's).</summary>
public sealed class CapRule
{
    /// <summary>The competitions it counts over; every club competition of the body when empty.</summary>
    public List<string> Competitions { get; set; } = [];
    public int Max { get; set; }
    /// <summary>Whether a title holder counts towards it.</summary>
    public bool Holders { get; set; } = true;
    public string Note { get; set; } = "";
}

/// <summary>What a club may not be to take a place.</summary>
public static class PlaceExclusions
{
    /// <summary>Relegated at the end of the season that earned the place (CONMEBOL).</summary>
    public const string Relegated = "relegated";
}

/// <summary>A country's places in one body's competitions: which club each name means.</summary>
public sealed class CountryContinental
{
    /// <summary>The source of each name. Names it does not list keep the body's default.</summary>
    public List<PlaceRule> Places { get; set; } = [];
    /// <summary>Where a place goes whose club is already in; the body's own rule when null.</summary>
    public PlaceSource? PassDown { get; set; }
    /// <summary>
    /// Places the country gives itself, replacing what the body's rows give it: for the sandbox,
    /// or a country the body has no row for. Empty leaves the body's rows to say.
    /// </summary>
    public List<PlaceOverride> Override { get; set; } = [];
    /// <summary>
    /// How many years before an edition the season that feeds it starts: 1 for most countries
    /// (the 2026/27 season feeds the 2027/28 edition, Brazil's 2026 the 2027 Libertadores), 2
    /// where a season of two tournaments ends after the edition has begun (Mexico's Apertura 2025
    /// and Clausura 2026 feed the 2027 Champions Cup).
    /// </summary>
    public int SeasonsBefore { get; set; } = 1;
    /// <summary>A season that feeds an edition other than the usual one: a country changing calendars.</summary>
    public List<FeedRule> Feeds { get; set; } = [];
    public List<string> Verify { get; set; } = [];
}

/// <summary>One or more names and the source that fills them, in that order.</summary>
public sealed class PlaceRule
{
    public List<string> Slots { get; set; } = [];
    public PlaceSource Source { get; set; } = new();
    /// <summary>Where the place goes when its club is in already; the pass-down rule when null.</summary>
    public PlaceSource? IfTaken { get; set; }
    /// <summary>Where it goes when its club cannot enter (relegated); the pass-down rule when null.</summary>
    public PlaceSource? IfIneligible { get; set; }
    public string Note { get; set; } = "";
}

/// <summary>A place a country gives itself (<see cref="CountryContinental.Override"/>).</summary>
public sealed class PlaceOverride
{
    public string Competition { get; set; } = "";
    public string Slot { get; set; } = "";
    public string Stage { get; set; } = "";
    public int Count { get; set; } = 1;
}

/// <summary>The country's season that feeds an edition, where it is not the one before it.</summary>
public sealed class FeedRule
{
    /// <summary>The edition: the year its first stage is played in.</summary>
    public int Edition { get; set; }
    /// <summary>The country's season, by the year it starts in.</summary>
    public int Season { get; set; }
}
