namespace FootballLifeModing.Domain.Structures;

/// <summary>A place a league can send clubs to: one league, or the parallel leagues of a level.</summary>
public sealed record MoveTarget(string Id, string Label, int Level, bool IsGroup)
{
    public override string ToString() => Label;
}

/// <summary>One deciding tie or bracket after a league's automatic places: how it's played, when
/// it ends, and the club of the league above that joins it to stay up.</summary>
/// <param name="Width">
/// How many places the tie takes, for a format of no fixed size; 0 lets the format decide.
/// </param>
public sealed record PlayoffTie(string Format, string? To, string? Final, PlayoffOpponent? Against, int Width = 0)
{
    /// <summary>
    /// This league's clubs in it: the format's places, less the one the league above fills. A
    /// format of no fixed size (a seeded knockout) takes as many as its places give it, which
    /// <see cref="Open"/> says and the places themselves then set.
    /// </summary>
    public int Teams => (StructureCatalog.Playoff(Format)?.Teams ?? 0) - (Against == null ? 0 : 1);

    /// <summary>Whether the format takes however many clubs its places give, rather than a fixed number.</summary>
    public bool Open => StructureCatalog.Playoff(Format)?.Teams == 0;
}

/// <summary>
/// How a league's places move, as the database sets them: the top <see cref="Up"/> go up, the
/// next clubs play off for one more place each (a league can carry several ties, as Romania's
/// 13th and 14th meet Liga II's 3rd and 4th), the bottom <see cref="Down"/> go down. Positions
/// are worked out from these counts, so they can't overlap or leave gaps.
/// </summary>
public sealed record LeagueMovement(int Up, string? UpTo, IReadOnlyList<PlayoffTie> Playoffs, int Down, string? DownTo, bool Bottom)
{
    /// <summary>This league's clubs in its play-offs.</summary>
    public int PlayoffTeams => Playoffs.Sum(t => t.Teams);
    /// <summary>Clubs that leave upwards: the automatic places plus one winner from each tie.</summary>
    public int Promoted => Up + Playoffs.Count;
}

public static class StructureRules
{
    /// <summary>Matches a club plays, fewest and most: they differ when the season splits into groups of different sizes.</summary>
    public static (int Min, int Max) MatchesPerClub(LeagueStructure l)
    {
        if (l.Phases is not { } ph) return ((l.Clubs - 1) * l.Rounds, (l.Clubs - 1) * l.Rounds);
        if (ph.Kind == PhaseKinds.Tournaments)
        {
            var zones = TournamentZones.Of(l).Count;
            if (zones >= 2)
            {
                var each = ph.Tournaments.Select(t => TournamentZones.MatchesPerTournament(l.Clubs, zones, t.Rounds, ph.Interzonal)).ToList();
                return (each.Sum(x => x.Min), each.Sum(x => x.Max));
            }
            var all = ph.Tournaments.Sum(t => (l.Clubs - 1) * t.Rounds);
            return (all, all);
        }
        var regular = (l.Clubs - 1) * l.Rounds;
        var inGroup = ph.Groups.Where(g => g.Places.Count == 2).Select(g => (g.Places[1] - g.Places[0]) * g.Rounds).ToList();
        return inGroup.Count == 0 ? (regular, regular) : (regular + inGroup.Min(), regular + inGroup.Max());
    }

    /// <summary>
    /// Reads a league's movement as counts. Null when its rows don't fit the top / next / bottom
    /// pattern (it was written by hand), so the database can say so instead of rewriting it.
    /// </summary>
    public static LeagueMovement? Movement(LeagueStructure l)
    {
        // a row that reads a group's table rather than the league's own is outside the top / next
        // / bottom pattern by nature — Moldova settles both divisions in one group — so it is
        // left where it is and counted by neither the editor nor the check
        // a play-off whose rounds are written out says who enters each one itself, so it has no
        // run of places to follow either
        var promotion = l.Promotion.Where(m => m.Group == null).ToList();
        var relegation = l.Relegation.Where(m => m.Group == null).ToList();
        // and a continental play-off moves nobody between divisions: it is a country's business
        // with its confederation, not part of the run of places up and down
        // nor does one that another league's clubs join: the Regionalliga Nord champion plays the
        // Bayern champion, one place of each table, which no run of this table's places describes
        var playoffs = l.Playoffs.Where(p => p.Group == null && p.Stages.Count == 0 && p.For != PlayoffPurposes.Continental
                                             && !JoinsAnotherLeague(l, p)).ToList();
        if (promotion.Count > 1 || relegation.Count > 1) return null;
        var up = promotion.FirstOrDefault();
        var down = relegation.FirstOrDefault();
        if (up != null && (up.Places.Count != 2 || up.Places[0] != 1)) return null;
        var upCount = up == null ? 0 : up.Places[1];
        var ties = new List<PlayoffTie>();
        var next = upCount + 1;
        foreach (var po in playoffs)
        {
            var tie = new PlayoffTie(po.Format, po.To, po.Final, po.Against,
                po.Places.Count == 2 ? po.Places[1] - po.Places[0] + 1 : 0);
            // the ties follow the automatic places, one after another, each as wide as its format
            // (a seeded knockout is as wide as its own places say)
            var width = po.Places.Count == 2 ? po.Places[1] - po.Places[0] + 1 : -1;
            if (po.Places.Count != 2 || po.Places[0] != next || (tie.Open ? width < 2 : width != tie.Teams)) return null;
            ties.Add(tie);
            next = po.Places[1] + 1;
        }
        if (down != null && (down.Places.Count != 2 || down.Places[1] != l.Clubs)) return null;
        return new LeagueMovement(upCount, up?.To, ties,
            down == null ? 0 : l.Clubs - down.Places[0] + 1, down?.To, l.Bottom);
    }

    /// <summary>A play-off that clubs of another league join: two parallel leagues' champions playing each other.</summary>
    public static bool JoinsAnotherLeague(LeagueStructure l, Playoff p) =>
        p.Join.Any(j => j.League is { Length: > 0 } other && other != l.Id);

    /// <summary>Writes counts back as the league's promotion, play-off and relegation rows.</summary>
    public static void SetMovement(LeagueStructure l, LeagueMovement m)
    {
        var keptUp = l.Promotion.Where(x => x.Group != null).ToList();
        var keptDown = l.Relegation.Where(x => x.Group != null).ToList();
        var keptTies = l.Playoffs.Where(x => x.Group != null || x.Stages.Count > 0 || x.For == PlayoffPurposes.Continental
                                             || JoinsAnotherLeague(l, x)).ToList();
        l.Promotion = (m.Up > 0 && m.UpTo != null ? [new Movement { To = m.UpTo, Places = [1, m.Up] }] : new List<Movement>())
            .Concat(keptUp).ToList();
        var ties = new List<Playoff>();
        var next = m.Up + 1;
        foreach (var t in m.Playoffs.Where(t => t.To != null && (t.Teams > 0 || (t.Open && t.Width >= 2))))
        {
            // a seeded knockout keeps the width it already had; the fixed formats take their own
            var width = t.Open ? t.Width : t.Teams;
            ties.Add(new Playoff { For = "promotion", To = t.To!, Format = t.Format, Places = [next, next + width - 1], Final = t.Final, Against = t.Against });
            next += width;
        }
        l.Playoffs = ties.Concat(keptTies).ToList();
        l.Bottom = m.Bottom;
        l.Relegation = (!m.Bottom && m.Down > 0 && m.DownTo != null
                ? [new Movement { To = m.DownTo, Places = [l.Clubs - m.Down + 1, l.Clubs] }]
                : new List<Movement>())
            .Concat(keptDown).ToList();
    }

    /// <summary>Where a league can send clubs: the leagues one level up (or down), and their group if there are several.</summary>
    public static List<MoveTarget> Targets(CountryStructure s, LeagueStructure from, bool up)
    {
        var level = from.Level + (up ? -1 : 1);
        var leagues = s.Leagues.Where(l => l.Level == level).OrderBy(l => l.Name).ToList();
        var list = leagues.Select(l => new MoveTarget(l.Id, $"{l.Name}  (level {level})", level, false)).ToList();
        var group = s.Groups.FirstOrDefault(g => g.Level == level);
        if (leagues.Count > 1 && group != null)
            list.Add(new MoveTarget(group.Id, $"Level {level}: the league each club played in last", level, true));
        return list;
    }

    /// <summary>
    /// Keeps the parallel-league groups in step with the leagues: one group per level that has
    /// more than one league, and its feeders taken from the leagues below that promote into one
    /// of its leagues by name.
    /// </summary>
    public static void SyncGroups(CountryStructure s, string prefix)
    {
        var levels = s.Leagues.GroupBy(l => l.Level).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.Select(l => l.Id).ToList());
        var keep = new List<LeagueGroup>();
        foreach (var (level, members) in levels.OrderBy(kv => kv.Key))
        {
            var g = s.Groups.FirstOrDefault(x => x.Level == level) ?? new LeagueGroup { Id = $"{prefix}-{level}", Level = level };
            g.Leagues = members;
            g.Feeders = [];
            foreach (var below in s.Leagues.Where(l => l.Level == level + 1))
            {
                var to = below.Promotion.Select(m => m.To).Concat(below.Playoffs.Select(p => p.To)).Distinct().ToList();
                var fed = to.Contains(g.Id) ? members : to.Where(members.Contains).ToList();
                if (fed.Count > 0) g.Feeders[below.Id] = fed;
            }
            keep.Add(g);
        }
        // a group that disappeared can't stay a target
        var gone = s.Groups.Select(g => g.Id).Except(keep.Select(g => g.Id)).ToHashSet();
        s.Groups = keep;
        foreach (var l in s.Leagues)
        {
            l.Promotion.RemoveAll(m => gone.Contains(m.To));
            l.Relegation.RemoveAll(m => gone.Contains(m.To));
            l.Playoffs.RemoveAll(p => gone.Contains(p.To));
        }
    }

    /// <summary>The short id prefix of a country's leagues ("eng" for eng-1), or one made from its name.</summary>
    public static string Prefix(CountryStructure s)
    {
        if (s.Leagues.Select(l => l.Id.Split('-')[0]).FirstOrDefault(p => p.Length > 0) is { } used) return used;
        var fromName = new string(s.Name.ToLowerInvariant().Where(char.IsLetter).Take(3).ToArray());
        return fromName.Length > 0 ? fromName : $"c{s.Country}";
    }

    public static string NewLeagueId(CountryStructure s, int level)
    {
        var prefix = Prefix(s);
        var id = $"{prefix}-{level}";
        for (var i = 2; s.Leagues.Any(l => l.Id == id) || s.Groups.Any(g => g.Id == id); i++) id = $"{prefix}-{level}-{i}";
        return id;
    }

    /// <summary>
    /// A first structure for a country from its leagues in the data: one league per source name,
    /// levels in order of player strength, club counts as the data has them, everything marked to
    /// verify. Movement is left empty: it has to be looked up.
    /// </summary>
    public static CountryStructure Draft(int country, string name, IEnumerable<(string Source, long Clubs, double Strength)> sources, int seasonYear)
    {
        var s = new CountryStructure
        {
            Country = country, Name = name,
            Season = new SeasonDates { Starts = $"{seasonYear}-07-01", Ends = $"{seasonYear + 1}-06-30", Verify = ["season dates and transfer windows"] },
        };
        var level = 0;
        foreach (var src in sources.OrderByDescending(x => x.Strength))
        {
            level++;
            s.Leagues.Add(new LeagueStructure
            {
                Id = NewLeagueId(s, level), Name = src.Source, Source = [src.Source], Level = level, Clubs = (int)src.Clubs, Rounds = 2,
                Dates = new MatchDates { First = $"{seasonYear}-08-08", Last = $"{seasonYear + 1}-05-15" },
                Tiebreakers = [.. StructureCatalog.TiebreakerPresets[0].Keys],
                Verify = ["drafted from the data: level, size, dates and movement"],
            });
        }
        if (s.Leagues.Count > 0) s.Leagues[^1].Bottom = true;
        return s;
    }
}
