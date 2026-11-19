using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// A whole country's season at once: every division it plays, top to bottom, and how each of them
// ended — who was champion, who went up, who went down, who took the continental places.
//
// The Competition screen answers that one division at a time, which is not how promotion and
// relegation are read: they are a country's business, and a club going down from one division is
// the same event as a club coming up into it. So this reads the lot in level order, and the
// screen that shows it (the World tab's country) puts the divisions under one another.
public sealed partial class CareerGame
{
    /// <param name="Rows">As <see cref="SeasonOutcome(long, int?)"/> writes them, for this division alone.</param>
    /// <param name="Up">How many clubs go up out of it, and <paramref name="Down"/> how many go down.</param>
    public sealed record CountryDivision(long CompetitionId, string LeagueId, string Name, int Level, bool Finished,
                                         int Up, int Down, IReadOnlyList<SeasonOutcomeRow> Rows);

    /// <param name="Seasons">Every season the career has, newest first, so the screen can look back.</param>
    /// <param name="Seasons">Every season the career has, newest first, with the name this country gives each.</param>
    public sealed record CountrySeasonView(int Country, string Name, long? NationId, int Season,
                                           IReadOnlyList<SeasonName> Seasons, IReadOnlyList<CountryDivision> Divisions);

    /// <summary>A season of this country: the year it starts in, and what the country calls it.</summary>
    public sealed record SeasonName(int Year, string Label);

    /// <summary>
    /// One country's divisions and what became of them. <paramref name="country"/> is the code the
    /// structure files use (<see cref="CountryStructure.Country"/>), not the nation's id in our
    /// own database.
    /// </summary>
    /// <param name="of">The season to read, or the one being played when none is given.</param>
    public CountrySeasonView CountrySeason(int country, int? of = null)
    {
        // a country opens on the season it is playing, which need not be the career's (SeasonNow)
        var now = CountrySeasonNow(country);
        var season = of ?? now;
        var leagues = WorldLeagues()
            .Where(l => l.CountryCode == country)
            .OrderBy(l => l.League.Level)
            .ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // the world's moves once, not once per division: every division of the country reads the
        // same list, and working it out again for each is the same work over and over
        var moves = leagues.Count == 0 ? [] : Moves(season);
        var divisions = leagues.Select(l =>
        {
            var outcome = SeasonOutcome(l.CompetitionId, season, moves);
            return new CountryDivision(l.CompetitionId, l.League.Id, l.Name, l.League.Level, outcome.Finished,
                outcome.Rows.Count(r => r.Kind == OutcomeKinds.Promotion),
                outcome.Rows.Count(r => r.Kind == OutcomeKinds.Relegation),
                outcome.Rows);
        }).ToList();
        var first = leagues.FirstOrDefault();
        // a country names its own seasons: Norway plays 2026, England 2026/27 (WorldCalendar)
        var seasons = CountrySeasons(country, now)
            .Select(y => new SeasonName(y, first == null ? $"{y}/{(y + 1) % 100:00}" : WorldCalendar.SeasonLabel(first.Country, y)))
            .ToList();
        return new CountrySeasonView(country, first?.Country.Name ?? "", first?.NationId, season, seasons, divisions);
    }
}
