using System.Globalization;

namespace FootballLifeModing.Domain.Structures;

// Every competition the structure files describe, on a timeline: when it starts, when it ends and
// which round or stage is being played on a given day. The files hold one edition's real dates
// (England 2026/27, UEFA 2026/27), so a career in another season shifts them by whole years; only
// the season's own start and end have to be right, match dates are approximate (docs/league-structures.md).

/// <summary>Where a competition stands on a day.</summary>
public enum CompetitionState { Upcoming, Underway, Finished }

/// <summary>One round of a cup, one matchday of a league, one stage of a continental competition.</summary>
public sealed record CalendarStage(string Id, string Name, DateOnly From, DateOnly To);

/// <summary>A competition's season: its stages in order, and where it stands on a date.</summary>
public sealed record CalendarCompetition(
    string Id,
    string Name,
    /// <summary>league, cup, super_cup, continental or national_team.</summary>
    string Kind,
    /// <summary>The country or body it belongs to.</summary>
    string Scope,
    string ScopeId,
    /// <summary>
    /// The country's id in FL26's own data, as the structure file writes it. It is not the
    /// nation's id in our database — the flag is drawn by that one, so whoever shows a flag
    /// looks this up first (WorldCalendarEndpoints).
    /// </summary>
    int? CountryCode,
    int? Level,
    DateOnly Starts,
    DateOnly Ends,
    IReadOnlyList<CalendarStage> Stages)
{
    public CompetitionState StateOn(DateOnly d) =>
        d < Starts ? CompetitionState.Upcoming : d > Ends ? CompetitionState.Finished : CompetitionState.Underway;

    /// <summary>The stage being played on a day, else the one just gone (so an underway competition always shows where it is).</summary>
    public CalendarStage? StageOn(DateOnly d) =>
        Stages.FirstOrDefault(s => d >= s.From && d <= s.To) ?? Stages.LastOrDefault(s => s.To < d);

    public CalendarStage? NextStage(DateOnly d) => Stages.FirstOrDefault(s => s.From > d);

    /// <summary>The same competition with its dates moved on by whole years, for a later season.</summary>
    public CalendarCompetition Shift(int years) => years == 0
        ? this
        : this with
        {
            Starts = WorldCalendar.AddYears(Starts, years),
            Ends = WorldCalendar.AddYears(Ends, years),
            Stages = Stages.Select(s => s with { From = WorldCalendar.AddYears(s.From, years), To = WorldCalendar.AddYears(s.To, years) }).ToList(),
        };
}

public static class WorldCalendar
{
    public const string League = "league";
    public const string Cup = "cup";
    public const string SuperCup = "super_cup";
    public const string Continental = "continental";
    public const string NationalTeam = "national_team";
    public const string Playoff = "playoff";

    /// <summary>Every competition of the countries and bodies given, in the edition their files describe.</summary>
    public static List<CalendarCompetition> All(
        IEnumerable<CountryStructure> countries, IEnumerable<BodyStructure> bodies, IReadOnlyDictionary<string, int>? nationIds = null)
    {
        var all = new List<CalendarCompetition>();
        foreach (var c in countries) all.AddRange(Of(c));
        foreach (var b in bodies) all.AddRange(Of(b, nationIds));
        return all.OrderBy(c => c.Starts).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>One country's leagues and cups.</summary>
    public static IEnumerable<CalendarCompetition> Of(CountryStructure country)
    {
        foreach (var l in country.Leagues)
        {
            var stages = LeagueStages(l);
            if (stages.Count == 0) continue;
            yield return new CalendarCompetition(l.Id, l.Name, League, country.Name, Slug(country.Name), country.Country, l.Level,
                stages[0].From, stages[^1].To, stages);
            // the knockout that decides who is champion rather than who changes division: a
            // tournament's own (Mexico's two liguillas) or the season's (the final between
            // Ecuador's two stage winners). Each is a competition in its own right.
            var tournaments = l.Phases is { Kind: PhaseKinds.Tournaments } ph ? ph.Tournaments : [];
            foreach (var (t, n) in tournaments.Select((t, n) => (t, n)))
                if (t.Playoff is { } rules
                    && ChampionStages(rules, tournaments.Count) is { Count: > 0 } ts)
                    yield return new CalendarCompetition($"{l.Id}-ch{n + 1}",
                        ChampionName(l.Name, rules, tournaments.Count > 1 ? t.Name : null), Playoff,
                        country.Name, Slug(country.Name), country.Country, l.Level, ts[0].From, ts[^1].To, ts);
            if (l.Champion is { } season && ChampionStages(season, tournaments.Count) is { Count: > 0 } ss)
                yield return new CalendarCompetition($"{l.Id}-ch", ChampionName(l.Name, season, null), Playoff,
                    country.Name, Slug(country.Name), country.Country, l.Level, ss[0].From, ss[^1].To, ss);
        }

        foreach (var l in country.Leagues)
        foreach (var (po, i) in l.Playoffs.Select((p, i) => (p, i)))
        {
            var stages = PlayoffStages(l, po);
            if (stages.Count == 0) continue;
            // the id a play-off's knockout is kept under, so its row opens the bracket the career
            // actually played (CareerGame.Playoffs, Bracket)
            yield return new CalendarCompetition($"{l.Id}-po{i + 1}", PlayoffName(l, po), Playoff,
                country.Name, Slug(country.Name), country.Country, l.Level, stages[0].From, stages[^1].To, stages);
        }
        foreach (var cup in country.Cups)
        {
            var stages = CupStages(cup);
            if (stages.Count == 0) continue;
            yield return new CalendarCompetition(cup.Id, cup.Name, cup.Kind == CupKinds.SingleMatch ? SuperCup : Cup,
                country.Name, Slug(country.Name), country.Country, null, stages[0].From, stages[^1].To, stages);
        }
    }

    /// <summary>What a league's play-off is called, as the career names its knockout.</summary>
    static string PlayoffName(LeagueStructure l, Playoff po) =>
        $"{l.Name} {(po.For == PlayoffPurposes.Relegation ? "relegation" : po.For == PlayoffPurposes.Continental ? "continental" : "promotion")} play-off";

    /// <summary>
    /// A play-off's rounds, counted back from its final a week apart. The career works the real
    /// days out for itself, around international windows and a league that overran; these are the
    /// file's own dates, which is what the rest of this calendar shows.
    /// </summary>
    static List<CalendarStage> PlayoffStages(LeagueStructure l, Playoff po)
    {
        // a play-off whose rounds are written out is those rounds, on their own days where they
        // name one and a week apart where they don't — the same walk the career makes of them
        if (Structures.PlayoffStages.Of(po) is { Count: > 0 } written && po.Stages.Count > 0)
        {
            var end = Parse(po.Final);
            if (end == null && written.LastOrDefault(st => Parse(st.Date) != null) is { } dated) end = Parse(dated.Date);
            if (end == null && Parse(l.Dates.Last) is { } last) end = last.AddDays(7 * written.Count);
            if (end is not { } day) return [];
            var walked = new List<CalendarStage>();
            var cursor = day;
            for (var k = written.Count - 1; k >= 0; k--)
            {
                var on = Parse(written[k].Date) ?? cursor;
                walked.Insert(0, new CalendarStage(written[k].Id, written[k].Name, on, on));
                cursor = on.AddDays(-7);
            }
            return walked;
        }
        if (Parse(po.Final) is not { } final) return [];
        var teams = Span(po.Places) + po.Join.Sum(j => Span(j.Places));
        if (teams + (po.Against == null ? 0 : 1) < 2) return [];
        var own = teams < 2 ? 0 : (int)Math.Ceiling(Math.Log2(teams));
        var rounds = Math.Max(1, own + (po.Against == null ? 0 : 1));
        var stages = new List<CalendarStage>();
        for (var back = rounds - 1; back >= 0; back--)
        {
            var day = final.AddDays(-7 * back);
            var name = back switch { 0 => "Final", 1 => "Semi-finals", 2 => "Quarter-finals", _ => $"Round {rounds - back}" };
            stages.Add(new CalendarStage($"r{rounds - back}", name, day, day));
        }
        return stages;
    }

    /// <summary>How many places a run covers, first to last inclusive.</summary>
    static int Span(List<int> places)
    {
        var from = places.Count > 0 ? places[0] : 0;
        var to = places.Count > 1 ? places[^1] : from;
        return from == 0 ? 0 : Math.Max(0, to - from + 1);
    }

    /// <summary>What a champion play-off is called, with the tournament it ends where there is more than one.</summary>
    static string ChampionName(string league, ChampionPlayoff p, string? tournament)
    {
        var own = p.Name.Trim().Length > 0 ? p.Name.Trim() : "Championship play-off";
        return tournament is { Length: > 0 } t ? $"{league} {own} ({t})" : $"{league} {own}";
    }

    /// <summary>
    /// A champion play-off's rounds, counted back from its final a week apart. A play-off between
    /// the tournaments' winners is as wide as there are tournaments; one read off a table is as
    /// wide as its places. A club that waits at the final for them adds the round it waits for.
    /// </summary>
    static List<CalendarStage> ChampionStages(ChampionPlayoff p, int tournaments)
    {
        if (Parse(p.Final) is not { } final) return [];
        var entrants = p.From == ChampionEntry.Winners ? tournaments : Span(p.Places);
        var rounds = (entrants < 2 ? 0 : (int)Math.Ceiling(Math.Log2(entrants))) + (p.Annual > 0 ? 1 : 0);
        if (rounds < 1) return [];
        var stages = new List<CalendarStage>();
        for (var back = rounds - 1; back >= 0; back--)
        {
            var day = final.AddDays(-7 * back);
            var name = back switch { 0 => "Final", 1 => "Semi-finals", 2 => "Quarter-finals", _ => $"Round {rounds - back}" };
            stages.Add(new CalendarStage($"r{rounds - back}", name, day, day));
        }
        return stages;
    }

    /// <summary>One body's competitions, stage by stage.</summary>
    public static IEnumerable<CalendarCompetition> Of(BodyStructure body, IReadOnlyDictionary<string, int>? nationIds = null)
    {
        foreach (var comp in body.Competitions)
        {
            var stages = comp.Stages
                .Select(s => (Stage: s, Dates: s.Dates.Select(Parse).Where(d => d != null).Select(d => d!.Value).Order().ToList()))
                .Where(x => x.Dates.Count > 0)
                .Select(x => new CalendarStage(x.Stage.Id, x.Stage.Name, x.Dates[0], x.Dates[^1]))
                .OrderBy(s => s.From).ToList();
            if (stages.Count == 0) continue;
            yield return new CalendarCompetition($"{body.Id}/{comp.Id}", comp.Name,
                comp.Kind == "national_team" ? NationalTeam : comp.Kind == "super_cup" ? SuperCup : Continental,
                body.Name, body.Id, null, null, stages[0].From, stages[^1].To, stages);
        }
    }

    /// <summary>
    /// A league's matchdays: its first and last match day with the rounds spread evenly between
    /// them, the same way the career lays a season out. A season played in tournaments or a split
    /// keeps each phase's own dates.
    /// </summary>
    static List<CalendarStage> LeagueStages(LeagueStructure l)
    {
        if (l.Phases is { Kind: PhaseKinds.Tournaments, Tournaments.Count: > 0 })
            return l.Phases.Tournaments
                .SelectMany((t, i) => Matchdays(t.Dates, Rounds(l.Clubs, t.Rounds), $"t{i + 1}", t.Name.Length > 0 ? t.Name : $"Phase {i + 1}"))
                .OrderBy(s => s.From).ToList();
        return Matchdays(l.Dates, Rounds(l.Clubs, l.Rounds), "md", null);
    }

    static int Rounds(int clubs, int rounds) => Math.Max(1, (Math.Max(2, clubs) - 1) * Math.Max(1, rounds));

    static List<CalendarStage> Matchdays(MatchDates dates, int rounds, string prefix, string? phase)
    {
        var first = Parse(dates.First);
        var last = Parse(dates.Last);
        if (first == null) return [];
        var to = last ?? first.Value;
        if (to < first) to = first.Value;
        var span = to.DayNumber - first.Value.DayNumber;
        return Enumerable.Range(0, rounds)
            .Select(i =>
            {
                var at = first.Value.AddDays(rounds == 1 ? 0 : (int)Math.Round(i * span / (double)(rounds - 1)));
                var name = phase == null ? $"Matchday {i + 1}" : $"{phase}, matchday {i + 1}";
                return new CalendarStage($"{prefix}{i + 1}", name, at, at);
            })
            .ToList();
    }

    static List<CalendarStage> CupStages(CupStructure cup)
    {
        if (cup.Kind == CupKinds.SingleMatch)
        {
            var only = cup.Rounds.Select(r => Parse(r.Date)).FirstOrDefault(d => d != null);
            return only == null ? [] : [new CalendarStage("final", "Final", only.Value, only.Value)];
        }
        return cup.Rounds
            .Select(r => (Round: r, From: Parse(r.Date), To: Parse(r.SecondDate ?? r.Date)))
            .Where(x => x.From != null)
            .Select(x => new CalendarStage(x.Round.Id, x.Round.Name, x.From!.Value, x.To ?? x.From!.Value))
            .OrderBy(s => s.From).ToList();
    }

    /// <summary>The season a file's dates describe: the year its season starts in.</summary>
    public static int? BaseSeason(CountryStructure country) => Parse(country.Season.Starts)?.Year;

    /// <summary>
    /// Whether a country plays its season inside one calendar year — Norway, Sweden, Brazil — which
    /// is how its seasons are named: "2026", not "2026/27". A season that runs over the turn of the
    /// year carries both.
    /// </summary>
    public static bool CalendarYear(CountryStructure country) =>
        Parse(country.Season.Starts) is { } from && Parse(country.Season.Ends) is { } to && from.Year == to.Year;

    /// <summary>What a country calls the season that starts in this year: "2026" or "2026/27".</summary>
    public static string SeasonLabel(CountryStructure country, int season) =>
        CalendarYear(country) ? season.ToString(CultureInfo.InvariantCulture) : $"{season}/{(season + 1) % 100:00}";

    /// <summary>A date moved on by whole years; 29 February becomes 28 February in a common year.</summary>
    public static DateOnly AddYears(DateOnly d, int years)
    {
        var year = d.Year + years;
        var day = Math.Min(d.Day, DateTime.DaysInMonth(year, d.Month));
        return new DateOnly(year, d.Month, day);
    }

    static DateOnly? Parse(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>A country's or body's id as every screen refers to it: "england", "ivory-coast".</summary>
    public static string Slug(string name) =>
        new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
}
