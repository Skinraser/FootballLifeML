using FootballLifeModing.Domain.Schema;

namespace FootballLifeModing.Domain.Structures;

/// <summary>A problem in a body's rules, tied to the competition and stage it's about when there is one.</summary>
public sealed record BodyProblem(string? CompetitionId, string? StageId, string Message)
{
    public override string ToString() => Message;
}

/// <summary>
/// The clubs that come into a stage: how many are known, whether more come from a stage whose
/// size depends on the entries (<see cref="Open"/>), and where they come from, in words.
/// </summary>
public sealed record StageInput(int Known, bool Open, IReadOnlyList<string> Parts);

/// <summary>
/// Checks a body's rules. Most of it is arithmetic: every stage must get exactly as many clubs as
/// it's set to have, from the access list, the title holders, extra places and the stages before
/// it, which is what keeps a qualifying path playable when the rules or the members change.
/// </summary>
public static class BodyCheck
{
    /// <param name="all">Every body loaded (this one included), for references like "uefa/ucl".</param>
    public static List<BodyProblem> Problems(BodyStructure b, IReadOnlyList<BodyStructure> all)
    {
        var p = new List<BodyProblem>();
        if (string.IsNullOrWhiteSpace(b.Id)) p.Add(new(null, null, "The body needs an id"));
        if (b.Kind is not ("confederation" or "world")) p.Add(new(null, null, $"Unknown kind '{b.Kind}': confederation or world"));
        if (b.Kind == "confederation" && (b.Confederation is null || Array.IndexOf(Schemas.Confederations, b.Confederation) < 1))
            p.Add(new(null, null, $"'{b.Confederation}' isn't a confederation the database knows"));
        foreach (var d in b.Regions.GroupBy(r => r.Id).Where(g => g.Count() > 1)) p.Add(new(null, null, $"Two regions share the id {d.Key}"));

        foreach (var d in b.Rankings.GroupBy(r => r.Id).Where(g => g.Count() > 1)) p.Add(new(null, null, $"Two rankings share the id {d.Key}"));
        foreach (var r in b.Rankings)
        {
            void Add(string m) => p.Add(new(null, null, $"{r.Name}: {m}"));
            if (!BodyCatalog.Has(BodyCatalog.RankingMethods, r.Method)) Add($"unknown formula '{r.Method}'");
            if (r.Of is not ("association" or "club" or "national_team")) Add($"ranks '{r.Of}': association, club or national_team");
            foreach (var row in r.Table.Where(x => x.Values.Count > r.Columns.Count))
                Add($"{row.Name ?? row.Code} has {row.Values.Count} values for {r.Columns.Count} columns");
            if (r.Region != null && b.Regions.All(x => x.Id != r.Region)) Add($"is for region '{r.Region}', which isn't defined");
            if (r.Of == "association")
                foreach (var d in r.Table.GroupBy(x => x.Code).Where(g => g.Count() > 1)) Add($"lists {d.Key} twice");
            if (r.Delay is < 1) Add($"its places are {r.Delay} seasons on; 1 is the next season, 2 the one after");
            foreach (var id in r.Split.Where(id => b.Competitions.All(c => c.Id != id || c.Kind != "club")))
                Add($"has a column a season for '{id}', which isn't one of its club competitions");
            // a season of a split ranking is a column for each of its competitions
            if (r.Split.Count > 1 && r.Seasons is { } seasons && r.Columns.Count != seasons * r.Split.Count)
                Add($"counts {seasons} seasons of {r.Split.Count} columns, but has {r.Columns.Count} columns");
        }

        var stages = AllStages(b).ToList();
        foreach (var d in b.Competitions.GroupBy(c => c.Id).Where(g => g.Count() > 1)) p.Add(new(d.Key, null, $"Two competitions share the id {d.Key}"));
        foreach (var d in stages.GroupBy(x => x.Stage.Id).Where(g => g.Count() > 1)) p.Add(new(null, d.Key, $"Two stages share the id {d.Key}"));

        foreach (var c in b.Competitions)
        {
            if (!BodyCatalog.Has(BodyCatalog.CompetitionKinds, c.Kind)) p.Add(new(c.Id, null, $"{c.Name}: unknown kind '{c.Kind}'"));
            if (c.Stages.Count == 0) p.Add(new(c.Id, null, $"{c.Name}: has no stages"));
            CheckCycle(b, all, c, p);
            CheckEntry(b, all, c, p);
            for (var i = 0; i < c.Stages.Count; i++) CheckStage(b, all, c, c.Stages[i], last: i == c.Stages.Count - 1, p);
        }

        // every stage gets as many clubs as it has
        var inputs = Inputs(b, all);
        foreach (var (c, s) in stages)
        {
            var input = inputs[s.Id];
            var from = input.Parts.Count == 0 ? "" : $" ({string.Join(", ", input.Parts)})";
            void Add(string m) => p.Add(new(c.Id, s.Id, $"{Label(c, s)}: {m}"));
            if (s.Clubs is { } n)
            {
                if (!input.Open && input.Known != n) Add($"{Clubs(input.Known)} come in{from}, but it's set to {n}");
                else if (input.Open && input.Known > n) Add($"at least {Clubs(input.Known)} come in{from}, more than its {n}");
            }
            else if (!input.Open && input.Known == 0) Add("nobody comes in");
        }
        // the place names it gives out and what each means where a country does not say
        p.AddRange(ContinentalCheck.OfBody(b));
        // a competition's next format is checked as the body will be once a career plays it
        foreach (var c in b.Competitions.Where(c => c.Next != null).ToList())
        {
            var next = c.Next!;
            if (!int.TryParse(next.Edition.Split('/')[0], out var from) || !int.TryParse(c.Edition.Split('/')[0], out var now) || from <= now)
                p.Add(new(c.Id, null, $"{c.Name}: its next format has to name a later edition than '{c.Edition}' (it names '{next.Edition}')"));
            var was = b.Competitions;
            var played = new CompetitionDef
            {
                Id = c.Id, Kind = c.Kind, Name = next.Name.Length > 0 ? next.Name : c.Name, Short = next.Short.Length > 0 ? next.Short : c.Short,
                Edition = next.Edition, Every = next.Every ?? c.Every, Entry = next.Entry, Stages = next.Stages, Tiers = next.Tiers,
                Movements = next.Movements, Byes = next.Byes, Verify = next.Verify, Next = next.Next,
            };
            b.Competitions = was.Select(x => ReferenceEquals(x, c) ? played : x).ToList();
            try
            {
                p.AddRange(Problems(b, all.Select(x => ReferenceEquals(x, b) ? b : x).ToList())
                    .Where(x => x.CompetitionId == c.Id)
                    .Select(x => x with { Message = $"next format ({next.Edition}): {x.Message}" }));
            }
            finally { b.Competitions = was; }
        }
        return p;
    }

    /// <summary>
    /// How often it is played, and that the competitions it reads from or sends teams to are played
    /// in the years it needs them: a Euro every four years can't send its play-offs to a stage of
    /// a competition played in other years.
    /// </summary>
    static void CheckCycle(BodyStructure b, IReadOnlyList<BodyStructure> all, CompetitionDef c, List<BodyProblem> p)
    {
        void Add(string m) => p.Add(new(c.Id, null, $"{c.Name}: {m}"));
        if (c.Every is { } every)
        {
            if (every < 1) Add("it can't be played less than a year apart");
            if (c.Kind != "national_team" && b.Kind != "world")
                Add("only competitions for countries, and FIFA's (the Club World Cup), are played every few years");
        }
        if (c.Kind != "national_team") return;
        foreach (var x in c.Entry.Extra.Where(x => x.From is { Length: > 0 }))
            if (FindCompetition(b, all, x.From!) is { } from && Cycle.Mismatch(c, from, x.YearsBefore) is { } m)
                Add($"{x.Name} come from {from.Name}, but {m}");
        foreach (var s in c.Stages)
        {
            if (s.SmallGroups is { } small && b.Competitions.FirstOrDefault(o => o.Id == small.Competition) is { } other
                && Cycle.Mismatch(c, other, small.YearsBefore) is { } m)
                Add($"{s.Name}'s smaller groups come from {other.Name}, but {m}");
            foreach (var f in s.Out)
                if (CompetitionOfStage(b, all, f.To) is { } to && to.Id != c.Id && Cycle.Mismatch(c, to, -f.Years) is { } sent)
                    Add($"{s.Name} sends its {f.Who} to {to.Name}, but {sent}");
        }
    }

    /// <summary>The competition a stage reference belongs to: one of the body's own, or "body/stage" for another body's.</summary>
    static CompetitionDef? CompetitionOfStage(BodyStructure b, IReadOnlyList<BodyStructure> all, string reference)
    {
        if (reference.Length == 0) return null;
        var (owner, id) = reference.Contains('/') ? (all.FirstOrDefault(x => x.Id == Split(reference).Body), Split(reference).Id) : (b, reference);
        return owner?.Competitions.FirstOrDefault(o => o.Stages.Any(st => st.Id == id));
    }

    static void CheckEntry(BodyStructure b, IReadOnlyList<BodyStructure> all, CompetitionDef c, List<BodyProblem> p)
    {
        var e = c.Entry;
        void Add(string m) => p.Add(new(c.Id, null, $"{c.Name}: {m}"));
        var taken = new Dictionary<string, List<(int From, int To)>>();
        foreach (var row in e.Rows)
        {
            if (row.Ranks.Count > 0)
            {
                if (row.Ranks.Count != 2 || row.Ranks[0] < 1 || row.Ranks[0] > row.Ranks[1]) { Add($"ranks [{string.Join(", ", row.Ranks)}] should be [from, to]"); continue; }
                var ranking = RankingOf(b, e, row);
                if (ranking == null) Add(row.Region == null ? $"ranks need a ranking, and '{e.Ranking}' isn't one" : $"no association ranking for region '{row.Region}'");
                else if (ranking.Table.Count < row.Ranks[1]) Add($"places go to rank {row.Ranks[1]}, but {ranking.Name} lists {ranking.Table.Count} associations");
                var key = row.Region ?? "";
                var ranges = taken.TryGetValue(key, out var list) ? list : taken[key] = [];
                if (ranges.Any(x => x.From <= row.Ranks[1] && row.Ranks[0] <= x.To)) Add($"ranks {row.Ranks[0]}–{row.Ranks[1]} are in two rows");
                ranges.Add((row.Ranks[0], row.Ranks[1]));
            }
            // a competition for countries can say "the best of the ranking" and name nobody: the
            // field is the body's own members, in the order the ranking puts them
            else if (row.Members.Count == 0 && !ByRanking(c)) Add("a row has neither ranks nor members");
            if (row.First && !ByRanking(c)) Add("only a competition for countries has rows for its first edition alone");
            foreach (var place in row.Places)
            {
                if (string.IsNullOrWhiteSpace(place.Slot)) Add("a place has no slot (CH, CW, 1 …)");
                if (place.Count < 1) Add($"place {place.Slot} has a count below 1");
                if (Local(b, place.Stage) == null) Add($"place {place.Slot} enters '{place.Stage}', which isn't a stage of {b.Name}");
            }
        }
        foreach (var h in e.Holders)
        {
            if (FindCompetition(b, all, h.Of) == null) Add($"its holder comes from '{h.Of}', which isn't a known competition");
            if (h.Place is not ("winner" or "runner_up")) Add($"holder place '{h.Place}': winner or runner_up");
            if (h.Years < 1) Add($"its holder from '{h.Of}' counts {h.Years} editions: at least 1");
            var targets = h.ByRegion ? b.Regions.Select(r => $"{h.Stage}-{r.Id}").ToList() : [h.Stage];
            if (h.ByRegion && b.Regions.Count == 0) Add("a holder enters by region, but there are no regions");
            foreach (var t in targets.Where(t => Local(b, t) == null)) Add($"its holder enters '{t}', which isn't a stage of {b.Name}");
        }
        foreach (var x in e.Extra.Where(x => Local(b, x.Stage) == null)) Add($"{x.Name} enter '{x.Stage}', which isn't a stage of {b.Name}");
        foreach (var x in e.Extra.Where(x => x.From is { Length: > 0 }))
        {
            var from = FindCompetition(b, all, x.From!);
            if (from == null) { Add($"{x.Name} come from '{x.From}', which isn't a known competition"); continue; }
            if (x.Stages.Count == 0) Add($"{x.Name} name no stage of {from.Name} to come from");
            foreach (var st in x.Stages.Concat(x.Fallback).Where(st => from.Stages.All(o => o.Id != st)))
                Add($"{x.Name} come from '{st}', which isn't a stage of {from.Name}");
            if (x.YearsBefore is < 0) Add($"{x.Name}: years before can't be negative");
            if (x.FallbackBy is not ("points" or "ranking")) Add($"{x.Name}: the fallback is ordered by points or ranking, not '{x.FallbackBy}'");
            if (x.Places.Count != 2 || x.Places[0] < 1 || x.Places[0] > x.Places[1])
                Add($"{x.Name}: places [{string.Join(", ", x.Places)}] should be [from, to]");
        }
        // an edition the file names rows for is filled by them alone: they have to fill its stages
        foreach (var named in e.Rows.Where(r => r.Edition != null).GroupBy(r => r.Edition!.Value))
        {
            if (!Cycle.Plays(c, named.Key)) Add($"names rows for {named.Key}, an edition it doesn't play");
            foreach (var r in named.Where(r => r.Clubs is { Count: > 0 }))
            {
                if (c.Kind == "national_team") Add($"names clubs for {named.Key}, but it is a competition for countries");
                if (r.Places.Count == 0) Add($"names clubs for {named.Key} without a stage for them to enter");
                foreach (var dup in r.Clubs!.GroupBy(x => x.Trim(), StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
                    Add($"names {dup.Key} twice for {named.Key}");
            }
            foreach (var dup in named.Where(r => r.Clubs != null).SelectMany(r => r.Clubs!).GroupBy(x => x.Trim(), StringComparer.OrdinalIgnoreCase)
                         .Where(x => x.Count() > 1 && named.Count(r => r.Clubs != null && r.Clubs.Contains(x.Key, StringComparer.OrdinalIgnoreCase)) > 1))
                Add($"names {dup.Key} in more than one row for {named.Key}");
            foreach (var g in named.SelectMany(r => r.Places.Select(pl => (r, pl))).GroupBy(x => x.pl.Stage))
            {
                var n = g.Sum(x => x.r.Clubs is { Count: > 0 } named ? (x.pl == x.r.Places[0] ? named.Count : 0)
                    : x.r.Members.Count > 0 ? x.r.Members.Count : x.pl.Count);
                // a stage others flow into as well may take fewer; one whose best go on with a bye
                // (League A's four, straight to the quarter-finals) takes those on top of its size
                var byes = c.Byes.Where(y => y.Stage == g.Key).Sum(y => y.Count);
                if (Local(b, g.Key) is { Clubs: { } size } && n > size + byes)
                    Add($"its {named.Key} edition puts {n} into '{g.Key}', which is set to {size}");
            }
        }
        // the file's own edition is filled by its rows alone, the first-edition ones included
        if (e.Rows.Any(r => r.First))
            foreach (var g in e.Rows.Where(r => r.Edition == null).SelectMany(r => r.Places.Select(pl => (r, pl))).Where(x => x.pl.Slot != "all").GroupBy(x => x.pl.Stage))
            {
                var n = g.Sum(x => x.r.Members.Count > 0 ? x.r.Members.Count : x.pl.Count);
                if (Local(b, g.Key) is { Clubs: { } size } && n != size)
                    Add($"its first edition puts {n} into '{g.Key}', which is set to {size}");
            }
        var known = b.Rankings.SelectMany(r => r.Table.Select(x => x.Code)).ToHashSet();
        foreach (var m in e.Members.Where(m => !known.Contains(m.Code))) Add($"has a rule for {m.Code}, which no ranking lists");
        if (e.Ranking != null && b.Rankings.All(r => r.Id != e.Ranking)) Add($"uses the ranking '{e.Ranking}', which isn't defined");
    }

    static void CheckStage(BodyStructure b, IReadOnlyList<BodyStructure> all, CompetitionDef c, StageDef s, bool last, List<BodyProblem> p)
    {
        void Add(string m) => p.Add(new(c.Id, s.Id, $"{Label(c, s)}: {m}"));
        var knockout = s.Kind is "knockout" or "final";
        var table = s.Kind is "groups" or "league_phase" or "column_league";
        if (!BodyCatalog.Has(BodyCatalog.StageKinds, s.Kind)) Add($"unknown kind '{s.Kind}'");
        if (s.Draw.Length > 0 && !BodyCatalog.Has(BodyCatalog.Draws, s.Draw)) Add($"unknown draw '{s.Draw}'");
        foreach (var r in s.DrawRules.Where(r => !BodyCatalog.Has(BodyCatalog.DrawRules, r))) Add($"unknown draw rule '{r}'");
        foreach (var t in s.Tiebreakers.Where(t => StructureCatalog.Tiebreakers.All(x => x.Key != t))) Add($"unknown tiebreaker '{t}'");
        if (s.Region != null && b.Regions.All(r => r.Id != s.Region)) Add($"is for region '{s.Region}', which isn't defined");
        if (s.FirstGroups.Count > 0)
        {
            if (s.Kind is not ("groups" or "column_league")) Add("only groups and column leagues can have their first edition's draw set");
            else if (s.Kind == "groups" && s.Groups is { } g && s.FirstGroups.Count != g) Add($"its first edition has {s.FirstGroups.Count} groups, but it's set to {g}");
            // a column league's grid: one line per column, a club of each pot in it
            else if (s.Kind == "column_league" && s.Pots is { } rows && s.Clubs is { } n)
            {
                if (s.FirstGroups.Count * rows != n) Add($"its first edition's grid has {s.FirstGroups.Count} columns of {rows}, but it's set to {n} clubs");
                foreach (var col in s.FirstGroups.Where(col => col.Count != rows)) Add($"a column of its first edition's grid has {col.Count} clubs, not one per pot ({rows})");
            }
            foreach (var dup in s.FirstGroups.SelectMany(x => x).GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
                Add($"{dup.Key} is in two of its first edition's groups");
        }
        if (s.SeedFrom is { Length: > 0 } seedFrom)
        {
            if (s.Kind != "groups") Add("only groups are seeded from another competition");
            if (b.Competitions.FirstOrDefault(o => o.Id == seedFrom) is not { } seeds)
                Add($"its pots come from '{seedFrom}', which isn't a competition of {b.Name}");
            else if (!seeds.Tiers) Add($"its pots come from {seeds.Name}, which isn't played in leagues");
        }
        if (s.SmallGroups is { } small)
        {
            if (s.Kind != "groups") Add("only groups have smaller groups");
            if (small.YearsBefore is < 0) Add("its smaller groups' years before can't be negative");
            if (b.Competitions.FirstOrDefault(o => o.Id == small.Competition) is not { } other)
                Add($"its smaller groups take the teams of '{small.Competition}', which isn't a competition of {b.Name}");
            else
            {
                if (!small.AllStages().Any()) Add("its smaller groups name no stage");
                foreach (var st in small.AllStages().Where(st => other.Stages.All(o => o.Id != st)))
                    Add($"its smaller groups take the teams of '{st}', which isn't a stage of {other.Name}");
            }
        }

        if (knockout)
        {
            if (s.Legs is not (1 or 2)) Add("ties have one or two legs");
            if (s.Kind == "final" && s.Clubs is { } f && f != 2) Add("a single tie has 2 clubs");
            if (s.Kind == "knockout" && s.Clubs is { } k && s.Advance == null && k % 2 != 0) Add($"{k} clubs can't be paired");
            if (s.Advance is { } a && s.Clubs is { } total && a >= total) Add($"{a} of {total} clubs go through");
            // one round sends on its winners (and a bye's club): a field needing more rounds to get
            // down to its places is several stages, or the round plays every tie and sends all of them on
            else if (s.Kind == "knockout" && s.SeedsThrough == null && s.Advance is { } on && s.Clubs is { } played
                     && on != (played + 1) / 2)
                Add($"one round of {played} clubs sends on {(played + 1) / 2}, not {on}: make it several stages");
            // the best-ranked wait in the next round: the rest pair off, and all of them go on
            if (s.SeedsThrough is { } seeds && s.Clubs is { } field)
            {
                if (s.Kind != "knockout") Add("only a knockout round can let its best wait in the next one");
                else if (seeds >= field || (field - seeds) % 2 != 0) Add($"{field - seeds} clubs left to play can't be paired");
                else if (s.Advance != seeds + (field - seeds) / 2) Add($"{seeds} waiting and {(field - seeds) / 2} winners make {seeds + (field - seeds) / 2} going through");
            }
        }
        if (table)
        {
            var groups = s.Groups ?? 1;
            // a confederation's qualifying really does have groups of different sizes (Euro
            // qualifying: twelve groups over fifty-four countries), so only clubs must divide
            if (s.Clubs is { } n && n % groups != 0 && !ByRanking(c)) Add($"{n} clubs don't split into {groups} equal groups");
            if (s.Tiebreakers.Count == 0) Add("needs tiebreakers");
            else if (s.Tiebreakers[0] != "points") Add("tiebreakers should start with points");
            if (s.Kind == "groups" && s.Meetings is not (1 or 2)) Add("pairs in a group meet once or twice");
            if (s.Kind != "groups" && s.Matches is not > 0) Add("needs the number of matches per club");
        }

        string? prev = null;
        foreach (var d in s.Dates)
        {
            if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", out _)) Add($"'{d}' isn't a date (yyyy-MM-dd)");
            else if (prev != null && string.CompareOrdinal(d, prev) < 0) Add($"the dates go back in time at {d}");
            prev = d;
        }

        foreach (var f in s.Out)
        {
            if (f.Who is not ("winners" or "losers" or "places")) { Add($"unknown flow '{f.Who}': winners, losers or places"); continue; }
            if (f.Who == "places" && !table) Add("only groups and league stages send clubs by place");
            if (f.Who != "places" && !knockout) Add($"a {s.Kind} stage has no {f.Who}");
            if (f.Best != null && f.Worst != null) Add("a flow keeps the best or the worst, not both");
            if (f.Years is < 0) Add($"sends its {f.Who} to an edition {-f.Years} year(s) back");
            if (f.Years != null && f.Next) Add($"sends its {f.Who} to the next edition and {f.Years} year(s) on: one or the other");
            if (f.Who == "places")
            {
                var size = s.Clubs / (s.Groups ?? 1);
                if (f.Places.Count != 2 || f.Places[0] < 1 || f.Places[0] > f.Places[1]) Add($"places [{string.Join(", ", f.Places)}] should be [from, to]");
                else if (size is { } z && f.Places[1] > z) Add($"sends place {f.Places[1]}, but its groups have {z} clubs");
            }
            // winners or losers ranked against each other across the ties: a range of them
            else if (f.Places.Count > 0)
            {
                var whole = FlowCount(s, new Flow { Who = f.Who });
                if (f.Places.Count != 2 || f.Places[0] < 1 || f.Places[0] > f.Places[1]) Add($"places [{string.Join(", ", f.Places)}] should be [from, to]");
                else if (whole is { } w && f.Places[1] > w) Add($"sends its {f.Who} ranked {f.Places[0]}–{f.Places[1]}, but it has {w}");
            }
            if (FindStage(b, all, f.To) == null) Add($"sends its {f.Who} to '{f.To}', which isn't a stage");
        }
        // a tiered competition's play-off decides which league its teams are in next edition, not
        // where they go in this one, so its winners rightly go nowhere within it
        var decidesALeague = c.Movements.Any(m => m.From == s.Id);
        if (!last && knockout && s.Kind == "knockout" && !decidesALeague && s.Out.All(f => f.Who != "winners"))
            Add("its winners go nowhere");
        // and a league of one that sends everybody up or down between editions (League D of the
        // 2026-27 Nations League, all of whose teams go up) plays for its next league, not a round
        if (!last && table && !decidesALeague && s.Out.All(f => f.Who != "places")) Add("nobody goes on from it");
    }

    /// <summary>Every stage's incoming clubs: from the access lists, holders, extra places and other stages.</summary>
    /// <summary>Whether a competition's field is countries taken from a ranking rather than clubs from leagues.</summary>
    static bool ByRanking(CompetitionDef c) => c.Kind == "national_team";

    public static Dictionary<string, StageInput> Inputs(BodyStructure b, IReadOnlyList<BodyStructure>? all = null)
    {
        var acc = AllStages(b).GroupBy(x => x.Stage.Id).ToDictionary(g => g.Key, _ => (Known: 0, Open: false, Parts: new Dictionary<string, int>()));
        void Add(string stage, int n, string what)
        {
            if (!acc.TryGetValue(stage, out var a)) return;
            a.Parts[what] = a.Parts.GetValueOrDefault(what) + n;
            acc[stage] = (a.Known + n, a.Open, a.Parts);
        }
        void Open(string stage)
        {
            if (acc.TryGetValue(stage, out var a)) acc[stage] = (a.Known, true, a.Parts);
        }

        foreach (var c in b.Competitions)
        {
            var e = c.Entry;
            var rules = e.Members.ToDictionary(m => m.Code);
            // rows for the first edition alone are checked with the entry (CheckEntry): the stage
            // sizes are checked on the editions after it, which the qualifying fills
            foreach (var row in e.Rows.Where(r => !r.First && r.Edition == null))
            foreach (var member in RowMembers(b, e, row))
            foreach (var place in row.Places)
            {
                if (rules.TryGetValue(member, out var rule) && !rule.Only.Contains(place.Slot)) continue;
                Add(place.Stage, place.Count, row.Members.Count > 0 ? "fixed places" : "places by rank");
            }
            // the countries taken straight off the ranking, which name no member to be counted per
            foreach (var row in e.Rows.Where(r => !r.First && r.Edition == null && r.Ranks.Count == 0 && r.Members.Count == 0 && ByRanking(c)))
            foreach (var place in row.Places)
                if (place.Slot == "all") Open(place.Stage);
                else Add(place.Stage, place.Count, "places by ranking");
            // FIFA's holders always have a place of their own: there is no association's for it to come out of
            foreach (var h in e.Holders.Where(h => h.Adds || b.Kind == "world"))
                if (h.ByRegion) foreach (var r in b.Regions) Open($"{h.Stage}-{r.Id}");
                else Add(h.Stage, Math.Max(1, h.Years), "title holders");
            foreach (var x in e.Extra) Add(x.Stage, x.Count, x.Name);
            // a league's best in the ranking skip its groups and start in a later stage
            foreach (var bye in c.Byes.Where(y => y.Count > 0))
            {
                Add(bye.Stage, -bye.Count, "byes");
                Add(bye.To, bye.Count, "byes");
            }
        }

        foreach (var (_, s) in AllStages(b))
        foreach (var f in s.Out)
        {
            if (f.To.Contains('/')) continue;
            if (FlowCount(s, f) is { } n) Add(f.To, n, $"{f.Who} of {s.Name}");
            else Open(f.To);
        }

        // what another body sends here: the confederations' qualifying fills FIFA's World Cup
        foreach (var other in (all ?? []).Where(o => o.Id != b.Id))
        foreach (var (_, s) in AllStages(other))
        foreach (var f in s.Out.Where(f => f.To.StartsWith(b.Id + "/", StringComparison.OrdinalIgnoreCase)))
        {
            var stageId = f.To[(f.To.IndexOf('/') + 1)..];
            if (FlowCount(s, f) is { } n) Add(stageId, n, $"{f.Who} of {other.Name}");
            else Open(stageId);
        }
        return acc.ToDictionary(kv => kv.Key, kv => new StageInput(kv.Value.Known, kv.Value.Open,
            kv.Value.Parts.Select(x => $"{x.Value} {x.Key}").ToList()));
    }

    /// <summary>How many clubs a flow carries, or null when the stage's size depends on its entries.</summary>
    public static int? FlowCount(StageDef s, Flow f)
    {
        var winners = s.Advance ?? (s.Kind == "final" ? 1 : s.Clubs / 2);
        // a range of the winners or losers, ranked across the ties
        if (f.Who is "winners" or "losers" && (f.Places.Count == 2 || f.Best != null || f.Worst != null))
            return f.Best ?? f.Worst ?? f.Places[1] - f.Places[0] + 1;
        return f.Who switch
        {
            "winners" => winners,
            "losers" => s.Clubs - winners,
            "places" when f.Places.Count == 2 => f.Best ?? f.Worst ?? (f.Places[1] - f.Places[0] + 1) * (s.Groups ?? 1),
            _ => 0,
        };
    }

    /// <summary>The associations a row gives places to: its members, or those at its ranks in the ranking's order.</summary>
    static IEnumerable<string> RowMembers(BodyStructure b, EntryRules e, AccessRow row)
    {
        if (row.Members.Count > 0) return row.Members;
        if (row.Ranks.Count != 2 || RankingOf(b, e, row) is not { } ranking) return [];
        return RankingTable.Order(ranking).Skip(row.Ranks[0] - 1).Take(row.Ranks[1] - row.Ranks[0] + 1);
    }

    static RankingDef? RankingOf(BodyStructure b, EntryRules e, AccessRow row) => row.Region != null
        ? b.Rankings.FirstOrDefault(r => r.Of == "association" && r.Region == row.Region)
        : b.Rankings.FirstOrDefault(r => r.Id == e.Ranking);

    public static IEnumerable<(CompetitionDef Competition, StageDef Stage)> AllStages(BodyStructure b) =>
        b.Competitions.SelectMany(c => c.Stages.Select(s => (c, s)));

    static StageDef? Local(BodyStructure b, string id) => AllStages(b).Select(x => x.Stage).FirstOrDefault(s => s.Id == id);

    static StageDef? FindStage(BodyStructure b, IReadOnlyList<BodyStructure> all, string reference)
    {
        if (!reference.Contains('/')) return Local(b, reference);
        var (body, stage) = Split(reference);
        return all.FirstOrDefault(x => x.Id == body) is { } other ? Local(other, stage) : null;
    }

    static CompetitionDef? FindCompetition(BodyStructure b, IReadOnlyList<BodyStructure> all, string reference)
    {
        if (!reference.Contains('/')) return b.Competitions.FirstOrDefault(c => c.Id == reference);
        var (body, id) = Split(reference);
        return all.FirstOrDefault(x => x.Id == body)?.Competitions.FirstOrDefault(c => c.Id == id);
    }

    static (string Body, string Id) Split(string reference)
    {
        var i = reference.IndexOf('/');
        return (reference[..i], reference[(i + 1)..]);
    }

    static string Label(CompetitionDef c, StageDef s) => $"{(c.Short.Length > 0 ? c.Short : c.Name)} {s.Name}";

    static string Clubs(int n) => n == 1 ? "1 club" : $"{n} clubs";
}
