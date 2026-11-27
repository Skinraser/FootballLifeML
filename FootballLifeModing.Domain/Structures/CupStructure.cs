namespace FootballLifeModing.Domain.Structures;

// A country's cups (docs/league-structures.md, "Cups"). A knockout cup is a list of rounds and a
// list of who enters at which round; a super cup is one match between two places earned
// elsewhere (a league title, a cup win).

public sealed class CupStructure
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary><see cref="CupKinds.Knockout"/> or <see cref="CupKinds.SingleMatch"/>.</summary>
    public string Kind { get; set; } = CupKinds.Knockout;
    /// <summary>In order; the last one is the final.</summary>
    public List<CupRound> Rounds { get; set; } = [];
    /// <summary>Knockout: which clubs enter, and at which round. A club takes the first entry that selects it.</summary>
    public List<CupEntry> Entries { get; set; } = [];
    /// <summary>Single match: the two places that meet.</summary>
    public List<CupSlot> Participants { get; set; } = [];
    /// <summary>Single match: who takes the second place when both places name the same club.</summary>
    public CupSlot? Fallback { get; set; }
    /// <summary>
    /// Knockout: what the winner earns over the whole run, in euros, from the round the cup's top
    /// division enters — the real figure, where it is known. Each round won pays half the next,
    /// so the final is about half of it. Null: estimated from what the clubs entering it earn
    /// (ClubFinance.CupWinnerShare), a second cup of the same clubs at a quarter of that.
    /// </summary>
    public long? Prize { get; set; }
    public List<string> Verify { get; set; } = [];
}

public sealed class CupRound
{
    /// <summary>Short and stable inside the cup (q1, r3, sf), so entries can name it.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The first match day (the first leg for two legs).</summary>
    public string Date { get; set; } = "";
    public int Legs { get; set; } = 1;
    /// <summary>Two legs: the second leg's day.</summary>
    public string? SecondDate { get; set; }
    /// <summary>What decides a tie level after 90 minutes (after the second leg, on aggregate): <see cref="CupLevelRules"/>.</summary>
    public string IfLevel { get; set; } = CupLevelRules.ExtraTime;
    /// <summary>home (the first club drawn plays at home) or neutral.</summary>
    public string Venue { get; set; } = "home";
    /// <summary>open, or regional (north / south sections).</summary>
    public string Draw { get; set; } = "open";
}

/// <summary>Clubs of one league (or parallel-league group) entering a cup at a round.</summary>
public sealed class CupEntry
{
    public string Round { get; set; } = "";
    public string League { get; set; } = "";
    /// <summary>Which of the league's clubs: <see cref="CupSelections"/>.</summary>
    public string Selection { get; set; } = CupSelections.All;
    /// <summary>How many clubs, for every selection but "all" (for in_continental, the number expected, used by the preview).</summary>
    public int? Count { get; set; }
    /// <summary>
    /// Clubs named one by one, by the name the data has for them, from whatever league they play
    /// in, instead of a league's: Liechtenstein's cup is played by its clubs in the Swiss leagues.
    /// A club named here belongs to this country's association, not its league's: it plays this
    /// cup and not its league country's, and takes this country's continental places, not that
    /// one's. <see cref="League"/> is left empty.
    /// </summary>
    public List<string> Clubs { get; set; } = [];
}

/// <summary>A place that qualifies for a super cup.</summary>
public sealed class CupSlot
{
    /// <summary>league_place or cup_winner.</summary>
    public string Kind { get; set; } = "league_place";
    public string? League { get; set; }
    public int? Place { get; set; }
    public string? Cup { get; set; }
}

public static class CupKinds
{
    public const string Knockout = "knockout";
    public const string SingleMatch = "single_match";
}

public static class CupLevelRules
{
    public const string Replay = "replay";
    public const string ExtraTime = "extra_time";
    public const string Penalties = "penalties";
}

public static class CupSelections
{
    public const string All = "all";
    public const string InContinental = "in_continental";
    public const string PromotedIn = "promoted_in";
    public const string Lowest = "lowest";
    public const string Highest = "highest";
}

/// <summary>One round of the bracket preview: who's in it, and how many go on.</summary>
public sealed record CupRoundPreview(string Round, string Name, int Entering, int Clubs, int Matches, int Byes, int Through);

public static class CupRules
{
    /// <summary>
    /// The bracket as the league sizes make it, filled from the top: working back from a final of
    /// 2, each round wants twice the clubs the next one takes from it, so the late rounds stay
    /// full (64, 32, 16…). A round with more clubs than that plays as many ties as it needs and
    /// gives the rest byes; one with fewer plays only some ties, or none. This is where a cup's
    /// missing lower-level clubs show: as byes in the early rounds, not odd numbers in the late ones.
    /// </summary>
    public static List<CupRoundPreview> Preview(CountryStructure s, CupStructure cup)
    {
        var entering = Entrants(s, cup);
        var rounds = cup.Rounds;
        var n = rounds.Count;
        // the clubs each round should send on: the final sends 1, the round before it 2 less its entrants, …
        var wanted = new int[n];
        if (n > 0) wanted[n - 1] = 1;
        for (var k = n - 2; k >= 0; k--)
            wanted[k] = Math.Max(0, 2 * wanted[k + 1] - entering.GetValueOrDefault(rounds[k + 1].Id));

        var list = new List<CupRoundPreview>();
        var survivors = 0;
        for (var k = 0; k < n; k++)
        {
            var r = rounds[k];
            var enter = entering.GetValueOrDefault(r.Id);
            var clubs = survivors + enter;
            var matches = Math.Clamp(clubs - wanted[k], 0, clubs / 2);
            var byes = clubs - 2 * matches;
            survivors = matches + byes;
            list.Add(new CupRoundPreview(r.Id, r.Name, enter, clubs, matches, byes, survivors));
        }
        return list;
    }

    /// <summary>How many clubs enter at each round, taking each league's clubs once, in the entries' order.</summary>
    public static Dictionary<string, int> Entrants(CountryStructure s, CupStructure cup)
    {
        var left = s.Leagues.ToDictionary(l => l.Id, l => l.Clubs);
        // a group stands for its leagues, so its clubs are counted where they are: in the leagues
        List<string> Members(string id) => s.Groups.FirstOrDefault(g => g.Id == id)?.Leagues ?? [id];
        var byRound = new Dictionary<string, int>();
        foreach (var e in cup.Entries)
        {
            if (e.Clubs.Count > 0)
            {
                byRound[e.Round] = byRound.GetValueOrDefault(e.Round) + e.Clubs.Count;
                continue;
            }
            var members = Members(e.League);
            var available = members.Sum(id => left.GetValueOrDefault(id));
            var n = e.Selection == CupSelections.All ? available : Math.Min(available, e.Count ?? 0);
            var take = n;
            foreach (var id in members)
            {
                var from = Math.Min(take, left.GetValueOrDefault(id));
                left[id] = left.GetValueOrDefault(id) - from;
                take -= from;
            }
            byRound[e.Round] = byRound.GetValueOrDefault(e.Round) + n;
        }
        return byRound;
    }
}
