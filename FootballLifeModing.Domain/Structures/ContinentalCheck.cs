namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// Problems in what the files say about continental places (docs/continental-places.md): a
/// body's place names, caps and exclusions; a country's sources, its continental play-offs, and
/// whether what it names exists in its own file and in the body.
/// </summary>
public static class ContinentalCheck
{
    /// <summary>A body's place names, pass-down rule, exclusions and caps.</summary>
    public static List<BodyProblem> OfBody(BodyStructure b)
    {
        var p = new List<BodyProblem>();
        foreach (var d in b.Slots.GroupBy(s => s.Id).Where(g => g.Count() > 1))
            p.Add(new(null, null, $"The place name {d.Key} is defined twice"));
        foreach (var s in b.Slots)
        {
            if (string.IsNullOrWhiteSpace(s.Id)) p.Add(new(null, null, "A place name needs an id"));
            foreach (var src in new[] { s.Source, s.IfTaken, s.IfIneligible }.OfType<PlaceSource>())
                if (KindProblem(src) is { } m) p.Add(new(null, null, $"Place {s.Id}: {m}"));
            // a body's default can't name a league, a cup or a play-off: those belong to a country
            if (s.Source is { } own && (own.League != null || own.Cup is { } cup && !cup.StartsWith('#') || own.Playoff != null || own.Tournament != null))
                p.Add(new(null, null, $"Place {s.Id}: a body's default can only name the top league's table, its champion or its cups by order (#1, #2)"));
        }
        if (b.PassDown is { } pd && KindProblem(pd) is { } pm) p.Add(new(null, null, $"Passing a place down: {pm}"));
        foreach (var e in b.Exclude.Where(e => e != PlaceExclusions.Relegated))
            p.Add(new(null, null, $"Unknown exclusion '{e}': {PlaceExclusions.Relegated}"));
        var clubCups = b.Competitions.Where(c => c.Kind == "club").Select(c => c.Id).ToHashSet();
        foreach (var cap in b.Caps)
        {
            if (cap.Max < 1) p.Add(new(null, null, "A cap needs a maximum of at least 1"));
            foreach (var c in cap.Competitions.Where(c => !clubCups.Contains(c)))
                p.Add(new(c, null, $"A cap counts '{c}', which is not a club competition of this body"));
        }
        foreach (var c in b.Competitions)
        foreach (var h in c.Entry.Holders.Where(h => h.PassesDown && !h.Adds))
            p.Add(new(c.Id, null, $"{c.Name}: a holder's place that passes its league place down has to come on top of the association's"));
        foreach (var c in b.Competitions)
        foreach (var h in c.Entry.Holders.Where(h => h.VacatedFrom is { Count: > 0 }))
        {
            if (!h.Adds || h.PassesDown)
                p.Add(new(c.Id, null, $"{c.Name}: only a holder's place on top of the association's, that does not pass its league place down, can be left empty to move a qualifier up"));
            foreach (var stage in h.VacatedFrom!.Where(st => c.Stages.All(x => x.Id != st)))
                p.Add(new(c.Id, null, $"{c.Name}: a vacated holder's place moves a club up from '{stage}', which is not one of its stages"));
        }
        return p;
    }

    /// <summary>
    /// A country's continental rules against its own file: the leagues, cups, tournaments and
    /// play-offs they name exist, no name has two sources, and every continental play-off can be
    /// pointed at and has a field.
    /// </summary>
    public static List<StructureProblem> OfCountry(CountryStructure s)
    {
        var p = new List<StructureProblem>();
        var playoffs = s.Leagues.SelectMany(l => l.Playoffs.Select(po => (League: l, Playoff: po))).ToList();
        foreach (var (l, po) in playoffs.Where(x => x.Playoff.For == PlayoffPurposes.Continental))
        {
            if (string.IsNullOrWhiteSpace(po.Id)) p.Add(new(l.Id, $"{l.Name}: its continental play-off needs an id for a place to point at"));
            if (PlayoffStages.Entrants(po) < 2) p.Add(new(l.Id, $"{l.Name}: its continental play-off has fewer than two clubs"));
            if (!string.IsNullOrEmpty(po.To)) p.Add(new(l.Id, $"{l.Name}: a continental play-off sends nobody to another league"));
            if (po.Takes != null && po.Takes != PlayoffTakes.Last)
                p.Add(new(l.Id, $"{l.Name}: its continental play-off takes '{po.Takes}': {PlayoffTakes.Last}, or nothing for one a place names"));
            var named = s.Continental.Values.Any(c => c.Places.Any(r => new[] { r.Source, r.IfTaken, r.IfIneligible }
                .Any(x => x is { Kind: SourceKinds.Playoff } && x.Playoff == po.Id)));
            if (po.Takes == null && !named && !string.IsNullOrWhiteSpace(po.Id))
                p.Add(new(l.Id, $"{l.Name}: its continental play-off {po.Id} is played for no place: let it take the last place off the table, or name it under Continental places"));
        }
        foreach (var po in playoffs.Where(x => x.Playoff.For is not (PlayoffPurposes.Promotion or PlayoffPurposes.Relegation or PlayoffPurposes.Continental)))
            p.Add(new(po.League.Id, $"{po.League.Name}: a play-off for '{po.Playoff.For}': promotion, relegation or continental"));
        foreach (var d in playoffs.Where(x => !string.IsNullOrEmpty(x.Playoff.Id)).GroupBy(x => x.Playoff.Id).Where(g => g.Count() > 1))
            p.Add(new(null, $"Two play-offs share the id {d.Key}"));

        foreach (var (bodyId, own) in s.Continental)
        {
            void Add(string m) => p.Add(new(null, $"Continental places ({bodyId}): {m}"));
            foreach (var d in own.Places.SelectMany(r => r.Slots).GroupBy(x => x).Where(g => g.Count() > 1))
                Add($"the place {d.Key} has two sources");
            foreach (var r in own.Places)
            {
                if (r.Slots.Count == 0) Add("a rule names no place");
                foreach (var src in new[] { r.Source, r.IfTaken, r.IfIneligible }.OfType<PlaceSource>())
                    if (SourceProblem(s, src) is { } m) Add($"{string.Join(", ", r.Slots)}: {m}");
            }
            if (own.PassDown is { } pd && SourceProblem(s, pd) is { } pm) Add($"passing a place down: {pm}");
            foreach (var o in own.Override.Where(o => o.Count < 1 || string.IsNullOrWhiteSpace(o.Slot)))
                Add($"a place it gives itself in {o.Competition} needs a name and a count");
        }
        return p;
    }

    /// <summary>
    /// The same against the bodies: the body exists, the names are ones it gives out, the places
    /// a country gives itself are in its competitions, and a continental play-off is over before
    /// the first stage of the edition its season feeds.
    /// </summary>
    /// <param name="code">
    /// The country's code, where the caller knows it: with one, every place the body can give the
    /// country must be described in its own file, because that is what the files promise
    /// (docs/continental-places.md). Without one the places it does describe are still checked.
    /// </param>
    public static List<StructureProblem> AgainstBodies(CountryStructure s, IReadOnlyList<BodyStructure> bodies, string? code = null)
    {
        var p = new List<StructureProblem>();
        foreach (var (bodyId, own) in s.Continental)
        {
            void Add(string m) => p.Add(new(null, $"Continental places ({bodyId}): {m}"));
            var body = bodies.FirstOrDefault(b => b.Id == bodyId);
            if (body == null) { Add("there is no such confederation"); continue; }
            var names = body.Slots.Select(x => x.Id)
                .Concat(body.Competitions.SelectMany(c => c.Entry.Rows.Where(r => r.Edition == null).SelectMany(r => r.Places.Select(pl => pl.Slot))))
                .Concat(own.Override.Select(o => o.Slot))
                .ToHashSet();
            foreach (var slot in own.Places.SelectMany(r => r.Slots).Where(x => !names.Contains(x)))
                Add($"{body.Name} gives out no place called {slot}");
            // every name the body can hand this country means what the country's file says it
            // means, and a name left out means nothing at all
            if (code != null && own.Override.Count == 0)
            {
                var said = own.Places.SelectMany(r => r.Slots).ToHashSet();
                foreach (var slot in BodyPlaces.SlotsFor(body, code).Where(x => !said.Contains(x)))
                    Add($"nothing in the country's file says which club takes {Named(body, slot)}");
            }
            foreach (var o in own.Override)
            {
                var c = body.Competitions.FirstOrDefault(c => c.Id == o.Competition && c.Kind == "club");
                if (c == null) Add($"{body.Name} has no club competition '{o.Competition}'");
                else if (c.Stages.All(st => st.Id != o.Stage)) Add($"{c.Name} has no stage '{o.Stage}'");
            }
            // the play-offs this country's places point at must be decided before the edition's
            // first round: otherwise the place is drawn before anybody has won it
            var first = body.Competitions.Where(c => c.Kind == "club")
                .Select(c => FirstStageDay(c, s, own.SeasonsBefore)).OfType<DateOnly>().DefaultIfEmpty().Min();
            foreach (var id in own.Places.Select(r => r.Source).Where(x => x.Kind == SourceKinds.Playoff).Select(x => x.Playoff).Distinct())
            {
                var po = s.Leagues.SelectMany(l => l.Playoffs).FirstOrDefault(x => x.Id == id);
                if (po == null) continue;
                var final = PlayoffStages.Of(po).Select(st => st.Date).Append(po.Final).Where(d => DateOnly.TryParse(d, out _))
                    .Select(d => DateOnly.Parse(d!)).DefaultIfEmpty().Max();
                if (first != default && final != default && final >= first)
                    Add($"its play-off {id} ends on {final:yyyy-MM-dd}, after the edition it feeds starts on {first:yyyy-MM-dd}");
            }
        }
        return p;
    }

    /// <summary>
    /// The day a competition's first stage is played in the edition a country's season feeds: the
    /// file's own date moved by the whole years between its edition and that one.
    /// </summary>
    static DateOnly? FirstStageDay(CompetitionDef c, CountryStructure s, int seasonsBefore)
    {
        if (!DateOnly.TryParse(s.Season.Starts, out var starts)) return null;
        var fileYear = int.TryParse(c.Edition.Split('/')[0], out var y) ? y : (int?)null;
        var day = c.Stages.SelectMany(st => st.Dates).Where(d => DateOnly.TryParse(d, out _)).Select(DateOnly.Parse)
            .DefaultIfEmpty().Min();
        if (fileYear == null || day == default) return null;
        return day.AddYears(starts.Year + Math.Max(1, seasonsBefore) - fileYear.Value);
    }

    static string? KindProblem(PlaceSource src) =>
        !SourceKinds.All.Contains(src.Kind) ? $"unknown source '{src.Kind}': {string.Join(", ", SourceKinds.All)}"
        : src.Kind == SourceKinds.Table && src.Place is < 1 ? "a table place starts at 1"
        : src.Kind == SourceKinds.Playoff && string.IsNullOrWhiteSpace(src.Playoff) ? "a play-off source needs the play-off's id"
        : src.Kind == SourceKinds.Tournament && string.IsNullOrWhiteSpace(src.Tournament) ? "a tournament source needs the tournament's name"
        : src.Kind == SourceKinds.Competition && string.IsNullOrWhiteSpace(src.Competition) ? "a competition source needs body/competition"
        : null;

    static string? SourceProblem(CountryStructure s, PlaceSource src)
    {
        if (KindProblem(src) is { } k) return k;
        var league = src.League == null ? s.Leagues.OrderBy(l => l.Level).FirstOrDefault() : s.Leagues.FirstOrDefault(l => l.Id == src.League);
        if (src.League != null && league == null) return $"there is no league '{src.League}'";
        if (src.Kind == SourceKinds.Cup && src.Cup is { } cup && !cup.StartsWith('#') && s.Cups.All(c => c.Id != cup))
            return $"there is no cup '{cup}'";
        if (src.Kind == SourceKinds.Playoff && s.Leagues.SelectMany(l => l.Playoffs).All(po => po.Id != src.Playoff))
            return $"there is no play-off '{src.Playoff}'";
        if (src.Kind == SourceKinds.Playoff && s.Leagues.SelectMany(l => l.Playoffs).FirstOrDefault(po => po.Id == src.Playoff) is { } found
            && found.For != PlayoffPurposes.Continental)
            return $"the play-off '{src.Playoff}' is for {found.For}, not a continental place";
        if (src.Kind == SourceKinds.Tournament && league != null
            && league.Phases?.Tournaments.Any(t => string.Equals(t.Name, src.Tournament, StringComparison.OrdinalIgnoreCase)) != true)
            return $"{league.Name} plays no tournament called '{src.Tournament}'";
        return null;
    }

    /// <summary>A place name as it reads to a person: "N3 (3rd)", or just the name where the body gives it none.</summary>
    static string Named(BodyStructure body, string slot) =>
        body.Slots.FirstOrDefault(x => x.Id == slot)?.Label is { Length: > 0 } label ? $"{slot} ({label})" : slot;
}
