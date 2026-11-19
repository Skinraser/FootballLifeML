namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// One group of one stage, as the file will play it: where its clubs come from, how many there
/// are, how often they meet and how many matches that is.
/// </summary>
/// <param name="From">In words, where the clubs come from; empty for a league's own first table.</param>
/// <param name="Note">What is wrong with it, if anything: too few clubs, a source that is not there.</param>
public sealed record LeagueGroupPreview(int Stage, string StageName, string Group, string From,
                                        int Clubs, int Rounds, int Matches, int PerClub,
                                        string? First, string? Last, string? Note);

/// <summary>
/// What a league's season will actually look like, read from its own file alone. A cup has had
/// this since it was written (<see cref="CupRules.Preview"/>); a league is harder to hold in the
/// head — groups taking places off other groups, a division lending its clubs to another's stage
/// — and so needs it more.
/// </summary>
/// <summary>One stage of one play-off, as the file will play it.</summary>
/// <param name="Winners">Where the clubs that win it go: a league, another stage, or nowhere.</param>
public sealed record PlayoffStagePreview(string Playoff, string Stage, string From, int Clubs, int Legs,
                                         string? Date, string Winners, string Losers, string? Note);

public static class LeagueRules
{
    /// <summary>
    /// What a league's play-offs will play, stage by stage: who enters each one, how many clubs
    /// that is, and what becomes of those that win and lose it. A bracket is the hardest part of
    /// a structure file to picture, and the only one whose mistakes cost clubs their division.
    /// </summary>
    public static List<PlayoffStagePreview> Playoffs(CountryStructure s, LeagueStructure league)
    {
        var rows = new List<PlayoffStagePreview>();
        foreach (var (po, i) in league.Playoffs.Select((x, i) => (x, i)))
        {
            var stages = PlayoffStages.Of(po);
            var byId = stages.ToDictionary(st => st.Id, StringComparer.OrdinalIgnoreCase);
            var name = po.For == PlayoffPurposes.Relegation ? $"Relegation play-off {i + 1}"
                     : po.For == PlayoffPurposes.Continental ? $"Continental play-off {po.Id ?? (i + 1).ToString()}"
                     : $"Promotion play-off {i + 1}";
            foreach (var stage in stages)
            {
                var clubs = PlayoffStages.Size(stage, byId, stages);
                string? note = null;
                if (clubs < 2) note = "fewer than two clubs: this round cannot be played";
                else if (clubs % 2 == 1 && stage.From.Any(f => f.Stage != null))
                    note = $"{clubs} clubs: one of them has nobody to play";
                foreach (var from in stage.From.Where(f => f.Stage != null))
                    if (!byId.ContainsKey(from.Stage!)) note ??= $"no round of this play-off called {from.Stage}";
                // a continental play-off's last round is won for the place its country points at it
                var winners = po.For == PlayoffPurposes.Continental && stage == stages[^1] && stage.WinnersTo == null
                    ? "take the continental place it is played for"
                    : Went(s, league, stage.WinnersTo, byId);
                rows.Add(new PlayoffStagePreview(name, stage.Name.Length > 0 ? stage.Name : stage.Id,
                    Sources(s, league, stage, byId), clubs, Math.Max(1, stage.Legs), Blank(stage.Date),
                    winners, Went(s, league, stage.LosersTo, byId), note));
            }
        }
        return rows;
    }

    /// <summary>Where a round's clubs come from, in words.</summary>
    static string Sources(CountryStructure s, LeagueStructure league, PlayoffStage stage,
                          Dictionary<string, PlayoffStage> byId)
    {
        // a run of no places is the empty one a best-clubs play-off is written with; it says nothing
        var parts = stage.From.Where(f => f.Stage != null || f.Best is > 0 || f.Places.Count > 0).Select(f => f.Stage != null
            ? $"{(f.Of == StageOutcome.Losers ? "losers" : "winners")} of {(byId.TryGetValue(f.Stage, out var st) ? st.Name : f.Stage)}"
            : f.Best is > 0 ? $"the best {f.Best} of {Where(s, league, f.League, f.Group)} with no continental place yet"
            : $"{Places(f.Places)} of {Where(s, league, f.League, f.Group)}");
        return string.Join(" + ", parts);
    }

    static string Where(CountryStructure s, LeagueStructure league, string? other, string? group)
    {
        var of = other is { Length: > 0 } ? s.Leagues.FirstOrDefault(l => l.Id == other)?.Name ?? $"?{other}" : league.Name;
        return group is { Length: > 0 } ? $"{group} of {of}" : of;
    }

    /// <summary>What a destination means: another round of the same play-off, a league, or staying put.</summary>
    static string Went(CountryStructure s, LeagueStructure league, string? to, Dictionary<string, PlayoffStage> byId)
    {
        if (to is not { Length: > 0 }) return "stay where they are";
        if (byId.TryGetValue(to, out var stage)) return $"into the {(stage.Name.Length > 0 ? stage.Name : stage.Id)}";
        var other = s.Leagues.FirstOrDefault(l => l.Id == to);
        if (other == null) return $"to {to} — no league of this country has that id";
        return other.Level == league.Level ? $"to {other.Name}"
             : other.Level < league.Level ? $"up to {other.Name}" : $"down to {other.Name}";
    }

    public static List<LeagueGroupPreview> Preview(CountryStructure s, LeagueStructure league)
    {
        var stages = SeasonStages.Of(league);
        var rows = new List<LeagueGroupPreview>();
        // how many clubs each group of each stage ends up with, so a later stage can read them
        var sizes = new List<Dictionary<string, int>>();
        for (var i = 0; i < stages.Count; i++)
        {
            var stage = stages[i];
            var here = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            // the first stage deals the league's own clubs out between its groups, as evenly as
            // the file allows; every later stage takes named places off the stage before
            var dealt = i == 0 ? Deal(Math.Max(0, league.Clubs), stage.Groups.Count) : [];
            for (var g = 0; g < stage.Groups.Count; g++)
            {
                var group = stage.Groups[g];
                var name = group.Name.Trim().Length > 0 ? group.Name
                         : stage.Name.Trim().Length > 0 ? stage.Name
                         : league.Name;
                var (clubs, from, note) = i == 0 && group.From.Count == 0
                    ? (dealt[g], "", null)
                    : Taken(s, league, group, i > 0 ? sizes[i - 1] : [], stages, i);
                var rounds = Math.Max(1, group.Rounds);
                var matches = rounds * clubs * (clubs - 1) / 2;
                var perClub = rounds * Math.Max(0, clubs - 1);
                if (note == null && clubs < 2) note = "fewer than two clubs: this group cannot be played";
                here[name] = clubs;
                var dates = stage.Dates.First.Length > 0 ? stage.Dates : i == 0 ? league.Dates : stage.Dates;
                rows.Add(new LeagueGroupPreview(i + 1, StageName(stage, i), name, from, clubs, rounds, matches, perClub,
                                                Blank(dates.First), Blank(dates.Last), note));
            }
            sizes.Add(here);
        }
        return rows;
    }

    static string StageName(SeasonStage stage, int index) =>
        stage.Name.Trim().Length > 0 ? stage.Name : index == 0 ? "Regular phase" : $"Stage {index + 1}";

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>The league's clubs shared between the groups of its first stage, biggest first.</summary>
    static List<int> Deal(int clubs, int groups)
    {
        if (groups <= 1) return [clubs];
        var each = clubs / groups;
        var over = clubs % groups;
        return Enumerable.Range(0, groups).Select(i => each + (i < over ? 1 : 0)).ToList();
    }

    /// <summary>What a group takes from the stage before it, and from any other league it names.</summary>
    static (int Clubs, string From, string? Note) Taken(CountryStructure s, LeagueStructure league, StageGroup group,
                                                       Dictionary<string, int> before, List<SeasonStage> stages, int index)
    {
        var clubs = 0;
        var parts = new List<string>();
        string? note = null;
        foreach (var entry in group.From)
        {
            var span = Span(entry.Places);
            var where = entry.League is { Length: > 0 } other
                ? (s.Leagues.FirstOrDefault(l => l.Id == other)?.Name ?? $"?{other}")
                : entry.Group is { Length: > 0 } g ? g : "the table before";
            if (entry.League is { Length: > 0 } id && s.Leagues.All(l => l.Id != id))
                note ??= $"no league with the id {id}";
            else if (entry.League == null && entry.Group is { Length: > 0 } name && before.Count > 0 && !before.ContainsKey(name))
                note ??= $"no group called {name} in the stage before";
            if (span <= 0) note ??= $"the places taken from {where} are empty or the wrong way round";
            clubs += Math.Max(0, span);
            parts.Add($"{Places(entry.Places)} of {where}");
        }
        return (clubs, string.Join(" + ", parts), note);
    }

    static int Span(List<int> places) =>
        places.Count == 0 ? 0 : places.Count == 1 ? 1 : places[^1] - places[0] + 1;

    static string Places(List<int> places) =>
        places.Count == 0 ? "no places"
        : places.Count == 1 || places[0] == places[^1] ? $"place {places[0]}"
        : $"places {places[0]}–{places[^1]}";
}
