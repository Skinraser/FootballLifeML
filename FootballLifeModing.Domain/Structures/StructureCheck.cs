using FootballLifeModing.Domain.Model;

namespace FootballLifeModing.Domain.Structures;

/// <summary>A problem in a country structure, tied to the league it's about (null for the country).</summary>
public sealed record StructureProblem(string? LeagueId, string Message)
{
    public override string ToString() => Message;
}

/// <summary>Problems in a country structure that keep it out of the calendar.</summary>
public static class StructureCheck
{
    /// <param name="clubsBySource">How many clubs the database has under each source league name of this country.</param>
    /// <param name="teams">The country's reserve sides and the teams above them, with the source league each plays in (the reserve rule).</param>
    /// <param name="parentOf">Every club's team above it, for chains through clubs not in <paramref name="teams"/>.</param>
    public static List<StructureProblem> Problems(CountryStructure s, IReadOnlyDictionary<string, long> clubsBySource,
                                                  IReadOnlyList<(string Source, ClubTeam Team)>? teams = null, IReadOnlyDictionary<long, long?>? parentOf = null)
    {
        var p = new List<StructureProblem>();
        if (teams != null) p.AddRange(ReserveProblems(s, teams, parentOf ?? teams.ToDictionary(t => t.Team.Id, t => t.Team.ParentId)));
        var byId = s.Leagues.GroupBy(l => l.Id).ToDictionary(g => g.Key, g => g.First());
        var groups = s.Groups.ToDictionary(g => g.Id);

        foreach (var dup in s.Leagues.GroupBy(l => l.Id).Where(g => g.Count() > 1)) p.Add(new(dup.Key, $"Two leagues share the id {dup.Key}"));

        // the regions the lower leagues are split along, and the leagues that name them
        var regions = s.Regions.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var dup in s.Regions.GroupBy(r => r.Id).Where(g => g.Count() > 1))
            p.Add(new(null, $"Two regions share the id {dup.Key}"));
        foreach (var club in s.Regions.SelectMany(r => r.Clubs.Select(c => (r, c))).GroupBy(x => x.c).Where(g => g.Count() > 1))
            p.Add(new(null, $"'{club.Key}' is in {string.Join(" and ", club.Select(x => x.r.Name))}; a club is from one region"));
        foreach (var l in s.Leagues.Where(l => l.Region is { Length: > 0 } && !regions.ContainsKey(l.Region!)))
            p.Add(new(l.Id, $"{l.Name}: there is no region '{l.Region}' in this country"));
        // a level is split by region or it is not: one league of it naming a region and another
        // not would leave half its clubs placed by where they are from and half by room
        foreach (var level in s.Leagues.GroupBy(l => l.Level).Where(g => g.Count() > 1))
            if (level.Any(l => l.Region is { Length: > 0 }) && level.Any(l => l.Region is not { Length: > 0 }))
                p.Add(new(level.First().Id,
                    $"level {level.Key} is split by region, but {string.Join(", ", level.Where(l => l.Region is not { Length: > 0 }).Select(x => x.Name))} names none"));
        if (!IsDate(s.Season.Starts) || !IsDate(s.Season.Ends)) p.Add(new(null, "The season needs a start and an end date"));
        foreach (var src in s.Leagues.SelectMany(l => l.Source.Select(x => (l, x))).GroupBy(t => t.x).Where(g => g.Count() > 1))
            p.Add(new(src.First().l.Id, $"'{src.Key}' feeds {string.Join(" and ", src.Select(t => t.l.Name))}; a club can only be in one"));

        // a level split into leagues played side by side can be named by the level itself, either
        // as a group the file declares or, where it declares none, by the ids of the leagues that
        // make it up: "bel-3" for bel-3a and bel-3b. The engine reads both (CareerGame.Movement.GroupsOf),
        // so the check has to know both or it calls a level that works an unknown league.
        List<LeagueStructure> Parallel(string id) => s.Leagues
            .Where(x => x.Id.Length > id.Length && x.Id.StartsWith(id, StringComparison.Ordinal) && char.IsLetter(x.Id[id.Length]))
            .ToList();
        string NameOf(string id) => byId.TryGetValue(id, out var l) ? l.Name
            : groups.TryGetValue(id, out var g) ? $"level {g.Level}"
            : LevelOf(id) is { } lv ? $"level {lv}" : $"'{id}'";
        int? LevelOf(string id) => byId.TryGetValue(id, out var l) ? l.Level
            : groups.TryGetValue(id, out var g) ? g.Level
            : Parallel(id) is { Count: > 1 } side && side.Select(x => x.Level).Distinct().Count() == 1
                ? side[0].Level : null;

        foreach (var l in s.Leagues)
        {
            void Add(string m) => p.Add(new(l.Id, $"{l.Name}: {m}"));
            if (l.Clubs < 2) Add("needs at least 2 clubs");
            if (!IsDate(l.Dates.First) || !IsDate(l.Dates.Last)) Add("needs the first and last match dates");
            else if (string.CompareOrdinal(l.Dates.First, l.Dates.Last) >= 0) Add("the last match date is before the first");
            if (l.Source.Count == 0) Add("takes no clubs: choose its league in the data");
            var have = l.Source.Sum(src => clubsBySource.GetValueOrDefault(src));
            if (l.Source.Count > 0 && have != l.Clubs) Add($"set to {l.Clubs} clubs, the data has {have}");
            if (l.Tiebreakers.FirstOrDefault() != "points") Add("tiebreakers should start with points");
            foreach (var t in l.Tiebreakers.Where(t => StructureCatalog.Tiebreakers.All(x => x.Key != t))) Add($"unknown tiebreaker '{t}'");

            var m = StructureRules.Movement(l);
            if (m == null)
            {
                Add("its movement rows don't follow top / next / bottom places; set them again");
                continue;
            }
            if (m.Up + m.PlayoffTeams + (m.Bottom ? 0 : m.Down) > l.Clubs) Add("more places move up and down than it has clubs");
            if (l.Phases is { } phases) CheckPhases(s, l, phases, Add);
            foreach (var tie in m.Playoffs)
            {
                if (StructureCatalog.Playoff(tie.Format) == null) Add($"unknown play-off format '{tie.Format}'");
                if (tie.Against is not { } against) continue;
                var above = s.Leagues.FirstOrDefault(x => x.Id == against.League);
                if (above == null || above.Level != l.Level - 1) Add("its play-off is against a club of a league that isn't one level up");
                else if (against.Place < 1 || against.Place > above.Clubs) Add($"its play-off is against {above.Name}'s {against.Place}th, which it doesn't have");
                else if (StructureRules.Movement(above) is { } am && !am.Bottom && against.Place > above.Clubs - am.Down) Add($"its play-off is against {above.Name}'s {against.Place}th, who is already relegated");
                if (!tie.Open && tie.Teams < 1) Add("its play-off format leaves no place for its own clubs");
            }
            // a bracket is laid out a week apart counting back from its final, and a round can
            // only be drawn once the table that seeds it is finished. A final too close to the
            // last match puts the first round before it, and that round is never played at all —
            // the clubs it would have sent up simply stay where they are.
            // a play-off written as a format is laid out from its final backwards, so without
            // one it is never laid out at all and nobody comes up through it
            foreach (var po in l.Playoffs.Where(x => x.Stages.Count == 0 && !IsDate(x.Final)))
                Add($"its {po.For} play-off has no day for its final, so it would never be played");

            foreach (var po in l.Playoffs.Where(x => x.Stages.Count == 0 && IsDate(x.Final) && IsDate(l.Dates.Last)))
            {
                var rounds = PlayoffStages.Of(po).Count;
                var first = DateOnly.Parse(po.Final).AddDays(-7 * (rounds - 1));
                if (rounds > 0 && first <= DateOnly.Parse(l.Dates.Last))
                    Add($"its play-off ends on {po.Final} and is {rounds} rounds, so it would start on "
                      + $"{first:yyyy-MM-dd}, before its last match on {l.Dates.Last}");
            }

            foreach (var twice in m.Playoffs.Select(t => t.Against).OfType<PlayoffOpponent>()
                         .GroupBy(a => (a.League, a.Place)).Where(g => g.Count() > 1))
                Add($"two of its play-offs are against the same club, {NameOf(twice.Key.League)}'s {twice.Key.Place}th");
            foreach (var to in m.Playoffs.Select(t => t.To).Prepend(m.UpTo).OfType<string>().Distinct())
                if (LevelOf(to) is not { } lv) Add($"promotes to {NameOf(to)}, which isn't in this country");
                else if (lv != l.Level - 1) Add($"promotes to {NameOf(to)}, which is not one level up");
            if (m.DownTo != null)
                if (LevelOf(m.DownTo) is not { } lv) Add($"relegates to {NameOf(m.DownTo)}, which isn't in this country");
                else if (lv != l.Level + 1) Add($"relegates to {NameOf(m.DownTo)}, which is not one level down");
            // a league can settle who moves in a group its two divisions play together, which is
            // a row of its own that the top / next / bottom counts above never see
            // a play-off whose rounds are written out can send clubs down itself, without a
            // relegation row: Moldova's bracket relegates everyone who loses it
            var downInAPlayoff = l.Playoffs.Any(po => PlayoffStages.Leaving(po)
                .Any(x => LevelOf(x.Key) > l.Level));
            var inAGroup = l.Relegation.Any(x => x.Group != null) || downInAPlayoff;
            // and send clubs up the same way: the Torneo Federal A's final and Reválida both go up
            var upInAGroup = l.Promotion.Any(x => x.Group != null) || l.Playoffs.Any(x => x.Group != null)
                || l.Playoffs.Any(x => StructureRules.JoinsAnotherLeague(l, x))
                || l.Playoffs.Any(po => PlayoffStages.Leaving(po).Any(x => LevelOf(x.Key) < l.Level));
            if (!m.Bottom && !l.Closed && m.Down == 0 && !inAGroup && s.Leagues.Any(x => x.Level == l.Level + 1)) Add("relegates nobody, but there's a level below");
            if (l.Closed && (m.Down > 0 || inAGroup)) Add("is closed, but relegates clubs");
            if (!m.Bottom && m.Down == 0 && !inAGroup && s.Leagues.All(x => x.Level != l.Level + 1)) Add("is the lowest level: mark it as the bottom of the pyramid");
            // a league whose clubs play their second phase in another league's groups goes up
            // through those groups rather than on its own (Moldova's Liga 1 Group B)
            var sendsClubsOn = s.Leagues.SelectMany(o => o.Phases?.Groups ?? []).SelectMany(g => g.Join).Any(j => j.League == l.Id)
                || s.Leagues.SelectMany(o => o.Phases?.Stages ?? []).SelectMany(st => st.Groups)
                    .SelectMany(g => g.From).Any(f => f.League == l.Id)
                // or whose 1st joins another league's play-off (the Regionalliga Bayern champion
                // plays the Nord champion, in the bracket the Nord's file writes)
                || s.Leagues.Where(o => o.Id != l.Id).SelectMany(o => o.Playoffs).SelectMany(po => po.Join).Any(j => j.League == l.Id);
            // nobody goes up into a closed league (the A-League), so the level under it keeps its clubs
            var underClosed = s.Leagues.Where(x => x.Level == l.Level - 1).ToList() is { Count: > 0 } upper && upper.All(x => x.Closed);
            if (l.Level > 1 && m.Promoted == 0 && !sendsClubsOn && !upInAGroup && !underClosed) Add("promotes nobody");
            if (underClosed && m.Promoted > 0) Add("promotes into a closed league");
        }

        // Every group name a rule reads, which has to be a group some league of this country
        // really plays: a renamed or deleted group leaves rows pointing at nothing, and a table
        // nobody plays is read as empty, so the clubs it should move simply never move.
        List<string> GroupsOf(string leagueId) =>
            byId.TryGetValue(leagueId, out var of) && of.Phases is { } ph
                ? ph.Stages.SelectMany(st => st.Groups).Select(g => g.Name)
                    .Concat(ph.Groups.Select(g => g.Name))
                    .Where(n => n.Trim().Length > 0).Distinct().ToList()
                : [];

        foreach (var league in s.Leagues)
        {
            void Says(string? group, string? inLeague, string what)
            {
                if (group is not { Length: > 0 }) return;
                var id = inLeague is { Length: > 0 } ? inLeague : league.Id;
                if (!byId.ContainsKey(id)) { p.Add(new(league.Id, $"{league.Name}: {what} reads a group of '{id}', which is not a league of this country")); return; }
                var names = GroupsOf(id);
                if (!names.Any(n => string.Equals(n, group, StringComparison.OrdinalIgnoreCase)))
                    p.Add(new(league.Id, $"{league.Name}: {what} reads a group called '{group}', which {NameOf(id)} doesn't play"
                                         + (names.Count > 0 ? $" (it plays {string.Join(", ", names.Select(n => $"'{n}'"))})" : "")));
            }

            foreach (var m in league.Promotion) Says(m.Group, m.In, "its promotion row");
            foreach (var m in league.Relegation) Says(m.Group, m.In, "its relegation row");
            foreach (var po in league.Playoffs)
            {
                Says(po.Group, po.In, "a play-off");
                Says(po.Join.FirstOrDefault()?.Group, po.Join.FirstOrDefault()?.League, "the clubs joining a play-off");
                foreach (var st in PlayoffStages.Of(po))
                foreach (var f in st.From.Where(f => f.Stage == null))
                    Says(f.Group, f.League, $"the {(st.Name.Length > 0 ? st.Name : st.Id)} of a play-off");
            }
            foreach (var st in league.Phases?.Stages ?? [])
            foreach (var g in st.Groups)
            foreach (var f in g.From.Where(f => f.League is { Length: > 0 }))
                Says(f.Group, f.League, $"its {(g.Name.Length > 0 ? g.Name : st.Name)}");
        }

        foreach (var league in s.Leagues)
        foreach (var po in league.Playoffs)
            foreach (var round in PlayoffStages.Circular(po))
                p.Add(new(league.Id, $"{league.Name}: the {round} of a play-off takes its clubs from a round that takes them back, so it can never be played"));

        CheckCups(s, p, byId.Keys.Concat(groups.Keys).ToHashSet());

        // between two levels, as many clubs go down as come up
        foreach (var level in s.Leagues.Select(l => l.Level).Distinct().Order())
        {
            var upper = s.Leagues.Where(l => l.Level == level).ToList();
            var lower = s.Leagues.Where(l => l.Level == level + 1).ToList();
            if (lower.Count == 0) continue;
            var moves = upper.Concat(lower).Select(StructureRules.Movement).ToList();
            if (moves.Any(x => x == null)) continue;
            // two levels whose clubs play a stage or a play-off round together keep their sizes
            // through that group, not through rows that can be counted: how many of Moldova's
            // six in the promotion/relegation group came from which division is only known once
            // it is played, so counting places here would always be wrong
            var mixed = upper.Concat(lower).Any(l =>
                (l.Phases?.Stages ?? []).SelectMany(st => st.Groups).SelectMany(g => g.From).Select(f => f.League)
                    .Concat(l.Playoffs.SelectMany(po => PlayoffStages.Of(po)).SelectMany(st => st.From).Select(f => f.League))
                    .Any(league => league is { Length: > 0 } id && id != l.Id
                              && (upper.Any(u => u.Id == id) ? lower.Any(d => d.Id == l.Id) : lower.Any(d => d.Id == id))));
            if (mixed) continue;
            // a row that reads a group's table (Liga 1's relegation group's bottom two) isn't
            // counted by StructureRules.Movement, so the two sides can't be weighed against it
            if (upper.Concat(lower).Any(l => l.Promotion.Concat(l.Relegation).Any(m => m.Group != null))) continue;
            // a play-off against a club of the league above may send that club down too
            var down = upper.Sum(l => StructureRules.Movement(l)!.Bottom ? 0 : StructureRules.Movement(l)!.Down)
                       + lower.Sum(l => StructureRules.Movement(l)!.Playoffs.Count(t => t.Against is { } a && upper.Any(u => u.Id == a.League)))
                       // a play-off of the upper league that sends its losers to the lower one:
                       // 19th and 20th may go down directly while 17th and 18th play for their place
                       + upper.Sum(l => l.Playoffs.Sum(po => PlayoffStages.Leaving(po)
                           .Where(x => lower.Any(d => d.Id == x.Key)).Sum(x => x.Value)));
            var up = lower.Sum(l => StructureRules.Movement(l)!.Promoted)
                     // and one of the lower league that sends its winners up
                     + lower.Sum(l => l.Playoffs.Sum(po => PlayoffStages.Leaving(po)
                         .Where(x => upper.Any(u => u.Id == x.Key)).Sum(x => x.Value)))
                     - lower.Sum(l => StructureRules.Movement(l)!.Playoffs.Count(t => t.To != null && upper.Any(u => u.Id == t.To)));
            if (down != up)
                p.Add(new(upper[0].Id, $"Between level {level} and {level + 1}: {Clubs(down)} {(down == 1 ? "goes" : "go")} down but {up} {(up == 1 ? "comes" : "come")} up, so the leagues would change size"));
        }
        // which club takes each continental place, and the play-offs some of them are played for
        p.AddRange(ContinentalCheck.OfCountry(s));
        return p;
    }

    /// <summary>A season in phases: the tournaments, or the groups the clubs split into, which take every place in order.</summary>
    static void CheckPhases(CountryStructure s, LeagueStructure l, SeasonPhases ph, Action<string> Add)
    {
        if (ph.Kind == PhaseKinds.Tournaments)
        {
            if (ph.Groups.Count > 0) Add("a season played in tournaments has no split groups");
            if (ph.Table != PhaseTables.Aggregate && ph.Table != PhaseTables.Each) Add($"unknown table for its tournaments, '{ph.Table}'");
            if (ph.Tournaments.Count < 2) { Add("a season played in tournaments needs at least two of them"); return; }
            foreach (var t in ph.Tournaments)
            {
                var name = t.Name.Trim().Length == 0 ? "a tournament" : $"'{t.Name}'";
                if (t.Name.Trim().Length == 0) Add("each tournament needs a name");
                if (t.Rounds < 1) Add($"{name} needs each pair to meet at least once");
                if (IsDate(t.Dates.First) && IsDate(t.Dates.Last) && string.CompareOrdinal(t.Dates.First, t.Dates.Last) >= 0)
                    Add($"{name}: its last match day is before its first");
                // a tournament played in zones sends the best of each zone into its play-off
                if (TournamentZones.Of(l) is { Count: >= 2 } zones && t.Playoff is { Places.Count: 2 } po
                    && po.Places[1] > TournamentZones.Sizes(l.Clubs, zones.Count).Min())
                    Add($"{name}: its play-off takes the {Ordinal(po.Places[1])} of each zone, and a zone has fewer clubs");
            }
            if (ph.Zones.Count > 0)
            {
                var named = ph.Zones.Where(z => z.Trim().Length > 0).ToList();
                if (named.Count != ph.Zones.Count) Add("each zone needs a name");
                if (named.Count < 2) Add("a season played in zones needs at least two of them");
                if (named.Distinct(StringComparer.Ordinal).Count() != named.Count) Add("two zones have the same name");
                if (named.Any(z => z.Contains(TournamentZones.Separator.Trim(), StringComparison.Ordinal)))
                    Add($"a zone's name cannot contain '{TournamentZones.Separator.Trim()}'");
                if (named.Count >= 2 && l.Clubs < named.Count * 2) Add($"{Clubs(l.Clubs)} are too few for {named.Count} zones");
            }
            if (ph.Interzonal < 0) Add("its interzonal rounds cannot be fewer than none");
            if (ph.Interzonal > 0 && ph.Zones.Count < 2) Add("interzonal rounds need the clubs played in zones");
            return;
        }
        if (ph.Kind == PhaseKinds.Stages) { CheckStages(s, l, ph, Add); return; }
        if (ph.Kind != PhaseKinds.Split) { Add($"unknown kind of season, '{ph.Kind}'"); return; }

        if (ph.Tournaments.Count > 0) Add("a season with a split has no tournaments");
        if (ph.Carry is not (PhaseCarry.Full or PhaseCarry.Halved or PhaseCarry.None)) Add($"unknown rule for the points taken into the split, '{ph.Carry}'");
        foreach (var g in ph.Groups.Where(g => g.Carry is { } c && c is not (PhaseCarry.Full or PhaseCarry.Halved or PhaseCarry.None)))
            Add($"'{g.Name}': unknown rule for the points taken into it, '{g.Carry}'");

        // places of this league that a group of another league takes instead (Moldova's
        // promotion/relegation group, where the top flight's bottom two play in the division below)
        var claimed = s.Leagues.SelectMany(o => o.Phases?.Groups ?? []).SelectMany(g => g.Join)
            .Select(j => (j.League, j.Places))
            .Concat(s.Leagues.SelectMany(o => o.Phases?.Stages ?? []).SelectMany(st => st.Groups)
                .SelectMany(g => g.From).Where(f => f.League != null).Select(f => (f.League!, f.Places)));
        var taken = claimed
            .Where(j => j.Item1 == l.Id && j.Item2.Count == 2)
            .SelectMany(j => Enumerable.Range(j.Item2[0], Math.Max(0, j.Item2[1] - j.Item2[0] + 1)))
            .ToHashSet();

        foreach (var j in ph.Groups.SelectMany(g => g.Join))
        {
            if (j.Places.Count != 2 || j.Places[0] < 1 || j.Places[1] < j.Places[0])
                Add($"the clubs joining from {j.League} have to be a run of places, best first");
            else if (s.Leagues.FirstOrDefault(o => o.Id == j.League) is not { } from)
                Add($"a group takes clubs from '{j.League}', which is not a league of this country");
            else if (j.Places[1] > from.Clubs)
                Add($"{from.Name} has no {Ordinal(j.Places[1])} place for the clubs joining from it");
        }

        if (ph.Groups.Count == 0) { Add("a split needs at least one group"); return; }
        // the groups take what is left in order, from the best place down
        var next = 1;
        while (taken.Contains(next)) next++;
        foreach (var g in ph.Groups)
        {
            var name = g.Name.Trim().Length == 0 ? "a group of the split" : $"'{g.Name}'";
            if (g.Name.Trim().Length == 0) Add("each group of the split needs a name");
            if (g.Places.Count != 2 || g.Places[0] != next || g.Places[1] < g.Places[0] || g.Places[1] > l.Clubs)
            {
                Add("the split's groups have to take the places in order, from 1st down to the last club");
                return;
            }
            var size = g.Places[1] - g.Places[0] + 1 + g.Join.Sum(j => j.Places.Count == 2 ? Math.Max(0, j.Places[1] - j.Places[0] + 1) : 0);
            if (size < 2) Add($"{name} would have fewer than 2 clubs");
            if (g.Rounds < 1) Add($"{name} needs each pair to meet at least once");
            next = g.Places[1] + 1;
            while (taken.Contains(next)) next++;
        }
        // A split need not divide the whole table. Albania's top four play a championship round
        // and 5th to 10th play no more at all: they finish where the regular season left them.
        // So the groups take the places in order from 1st down, and whatever they do not reach
        // simply stops playing — but one group taking every place is no split at all.
        if (next == l.Clubs + 1 && ph.Groups.Count == 1 && taken.Count == 0 && ph.Groups[0].Join.Count == 0)
            Add("a split into one group of every club is not a split: give it two groups, or let the group take only the top places");
    }

    /// <summary>
    /// A season written out stage by stage, for the shapes a split cannot say: three stages or
    /// more, or a first stage already played in groups. Each group names the runs of places it
    /// takes, from this league or from another, so the check is that those runs exist.
    /// </summary>
    static void CheckStages(CountryStructure s, LeagueStructure l, SeasonPhases ph, Action<string> Add)
    {
        if (ph.Groups.Count > 0) Add("a season written out in stages has no split groups");
        if (ph.Tournaments.Count > 0) Add("a season written out in stages has no tournaments");
        // one stage is enough when it is already groups: the Primera Nacional is two zones and
        // nothing after them but the play-offs
        if (ph.Stages.Count == 0 || (ph.Stages.Count == 1 && ph.Stages[0].Groups.Count < 2))
        { Add("a season written out in stages needs at least two of them, or one played in groups"); return; }

        foreach (var (stage, i) in ph.Stages.Select((x, i) => (x, i)))
        {
            var stageName = stage.Name.Trim().Length == 0 ? $"stage {i + 1}" : $"'{stage.Name}'";
            if (stage.Name.Trim().Length == 0) Add($"stage {i + 1} needs a name");
            if (stage.Carry is not (PhaseCarry.Full or PhaseCarry.Halved or PhaseCarry.None))
                Add($"{stageName}: unknown rule for the points taken into it, '{stage.Carry}'");
            if (IsDate(stage.Dates.First) && IsDate(stage.Dates.Last) && string.CompareOrdinal(stage.Dates.First, stage.Dates.Last) >= 0)
                Add($"{stageName}: its last match day is before its first");
            if (stage.Groups.Count == 0) { Add($"{stageName} has no groups to play"); continue; }

            foreach (var g in stage.Groups)
            {
                var name = g.Name.Trim().Length == 0 ? $"a group of {stageName}" : $"'{g.Name}'";
                if (stage.Groups.Count > 1 && g.Name.Trim().Length == 0) Add($"{stageName} is played in groups, so each one needs a name");
                if (g.Rounds < 1) Add($"{name} needs each pair to meet at least once");
                if (g.Carry is { } own && own is not (PhaseCarry.Full or PhaseCarry.Halved or PhaseCarry.None))
                    Add($"{name}: unknown rule for the points taken into it, '{own}'");
                if (i == 0 && (g.Carry != null || g.Among))
                    Add($"{name} is in the first stage, so its clubs bring nothing into it to carry");

                // no places written out means the league as it stands, which only the first stage can mean
                if (g.From.Count == 0)
                {
                    if (i > 0) Add($"{name} doesn't say which clubs play in it");
                    continue;
                }

                var size = 0;
                foreach (var f in g.From)
                {
                    var from = f.League == null ? l : s.Leagues.FirstOrDefault(o => o.Id == f.League);
                    if (from == null) { Add($"{name} takes clubs from '{f.League}', which is not a league of this country"); continue; }
                    if (f.Places.Count != 2 || f.Places[0] < 1 || f.Places[1] < f.Places[0])
                    { Add($"{name}: the clubs taken from {from.Name} have to be a run of places, best first"); continue; }
                    if (f.Places[1] > from.Clubs) Add($"{from.Name} has no {Ordinal(f.Places[1])} place for {name} to take");
                    size += f.Places[1] - f.Places[0] + 1;
                }
                if (size is > 0 and < 2) Add($"{name} would have fewer than 2 clubs");
            }
        }
    }

    static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    static void CheckCups(CountryStructure s, List<StructureProblem> p, HashSet<string> leagues)
    {
        var cupIds = s.Cups.Select(c => c.Id).ToHashSet();
        foreach (var dup in s.Cups.GroupBy(c => c.Id).Where(g => g.Count() > 1 || leagues.Contains(g.Key)))
            p.Add(new(dup.Key, $"The id {dup.Key} is used twice"));

        foreach (var c in s.Cups)
        {
            void Add(string m) => p.Add(new(c.Id, $"{c.Name}: {m}"));
            if (c.Rounds.Count == 0) { Add("has no rounds"); continue; }
            foreach (var dup in c.Rounds.GroupBy(r => r.Id).Where(g => g.Count() > 1)) Add($"two rounds share the id {dup.Key}");

            string? last = null;
            foreach (var r in c.Rounds)
            {
                if (!IsDate(r.Date)) Add($"{r.Name} needs a date");
                else if (last != null && string.CompareOrdinal(r.Date, last) < 0) Add($"{r.Name} is dated before the round before it");
                if (r.Legs == 2 && !IsDate(r.SecondDate ?? "")) Add($"{r.Name} needs the second leg's date");
                if (r.Legs == 2 && r.IfLevel == CupLevelRules.Replay) Add($"{r.Name}: a two-legged round can't have a replay");
                if (IsDate(r.Date)) last = r.Legs == 2 && IsDate(r.SecondDate ?? "") ? r.SecondDate : r.Date;
            }

            if (c.Kind == CupKinds.SingleMatch)
            {
                if (c.Participants.Count != 2) Add("a super cup needs exactly two places");
                foreach (var slot in c.Participants.Append(c.Fallback).OfType<CupSlot>()) CheckSlot(slot, Add, leagues, cupIds, c.Id);
                continue;
            }

            var roundIds = c.Rounds.Select(r => r.Id).ToHashSet();
            if (c.Entries.Count == 0) Add("nobody enters it");
            foreach (var e in c.Entries)
            {
                if (!roundIds.Contains(e.Round)) Add($"an entry names the round '{e.Round}', which it doesn't have");
                if (e.Clubs.Count > 0)
                {
                    if (e.League.Length > 0) Add("an entry names both a league and clubs");
                    if (e.Clubs.Any(n => n.Trim().Length == 0)) Add("an entry names a club with no name");
                    continue;
                }
                if (!leagues.Contains(e.League)) Add($"an entry names '{e.League}', which isn't a league of this country");
                if (e.Selection != CupSelections.All && e.Count is not > 0) Add("an entry that picks some of a league's clubs needs how many");
            }
            var preview = CupRules.Preview(s, c);
            var final = preview[^1];
            if (final.Clubs != 2) Add($"the final would have {final.Clubs} club{(final.Clubs == 1 ? "" : "s")}, not 2: change the rounds or who enters where");
            foreach (var r in preview.SkipLast(1).Where(r => r.Clubs is > 0 and < 2)) Add($"{r.Name} would have only {r.Clubs} club");
        }
    }

    static void CheckSlot(CupSlot slot, Action<string> add, HashSet<string> leagues, HashSet<string> cups, string self)
    {
        if (slot.Kind == "league_place")
        {
            if (slot.League == null || !leagues.Contains(slot.League)) add("a place names a league this country doesn't have");
            if (slot.Place is not > 0) add("a league place needs a position");
        }
        else if (slot.Kind == "cup_winner")
        {
            if (slot.Cup == null || !cups.Contains(slot.Cup) || slot.Cup == self) add("a place names a cup this country doesn't have");
        }
        else add($"unknown kind of place '{slot.Kind}'");
    }

    static string Clubs(int n) => n == 1 ? "1 club" : $"{n} clubs";

    /// <summary>A reserve side at the same level as a team above it, or higher: on the reserve side's league.</summary>
    static IEnumerable<StructureProblem> ReserveProblems(CountryStructure s, IReadOnlyList<(string Source, ClubTeam Team)> teams, IReadOnlyDictionary<long, long?> parentOf)
    {
        var leagueOf = s.Leagues.SelectMany(l => l.Source.Select(src => (src, l))).GroupBy(t => t.src).ToDictionary(g => g.Key, g => g.First().l);
        var placed = teams.Where(t => leagueOf.ContainsKey(t.Source)).ToList();
        var leagueOfTeam = placed.ToDictionary(t => t.Team.Id, t => leagueOf[t.Source]);
        return ReserveTeams.Breaches(placed.Select(t => (t.Team, leagueOf[t.Source].Level)).ToList(), parentOf)
            .Select(b => new StructureProblem(leagueOfTeam[b.LowerId].Id, $"{leagueOfTeam[b.LowerId].Name}: {b.Message}"));
    }

    static bool IsDate(string s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", out _);
}
