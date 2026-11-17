namespace FootballLifeModing.Domain.Structures;

// A season of tournaments played in zones (docs/league-structures.md): the clubs are drawn into
// zones once a season, and each tournament is a round robin inside each zone, plus rounds against
// the other zones. A fixture says which part of the season it is by its phase, as a stage's group
// does: a match inside a zone carries "Apertura · Zona A", a match between two zones carries the
// tournament alone, "Apertura". So the tournament's table is every match whose phase is its name or
// starts with it, and a zone's table is that tournament's matches of the clubs who play in the zone.

public static class TournamentZones
{
    /// <summary>What sits between a tournament's name and its zone's in a fixture's phase.</summary>
    public const string Separator = " · ";

    /// <summary>The zones a league's tournaments are played in; empty when they are one table each.</summary>
    public static List<string> Of(LeagueStructure league) =>
        league.Phases is { Kind: PhaseKinds.Tournaments } ph && ph.Zones.Count(z => z.Trim().Length > 0) >= 2
            ? ph.Zones.Where(z => z.Trim().Length > 0).ToList()
            : [];

    /// <summary>The phase a match inside a zone of a tournament carries.</summary>
    public static string Phase(string tournament, string zone) => tournament + Separator + zone;

    /// <summary>
    /// What a phase names in a league whose tournaments are played in zones: the tournament, and
    /// the zone when it is one. Null when the phase is neither of that league's.
    /// </summary>
    public static (string Tournament, string? Zone)? Read(LeagueStructure league, string phase)
    {
        var zones = Of(league);
        if (zones.Count == 0 || league.Phases is not { } ph) return null;
        foreach (var t in ph.Tournaments)
        {
            if (phase == t.Name) return (t.Name, null);
            foreach (var z in zones)
                if (phase == Phase(t.Name, z)) return (t.Name, z);
        }
        return null;
    }

    /// <summary>The size each zone is dealt, as evenly as they go: thirty clubs in two zones are fifteen each.</summary>
    public static List<int> Sizes(int clubs, int zones) =>
        Enumerable.Range(0, zones).Select(i => clubs / zones + (i < clubs % zones ? 1 : 0)).ToList();

    /// <summary>
    /// The matches a club plays in one tournament, fewest and most: its zone's round robin, a match
    /// against another zone on each of its free days where the zones are of an odd size, and the
    /// interzonal rounds.
    /// </summary>
    public static (int Min, int Max) MatchesPerTournament(int clubs, int zones, int rounds, int interzonal)
    {
        var sizes = Sizes(clubs, zones);
        // a zone of an odd size leaves one club free each round, and that club meets the free club
        // of another zone, so it plays every round of its zone's round robin all the same
        int Of(int n) => (n % 2 == 1 ? n : n - 1) * Math.Max(1, rounds) - (n % 2 == 1 && sizes.Count(x => x % 2 == 1) < 2 ? rounds : 0);
        var each = sizes.Select(n => Of(n) + Math.Max(0, interzonal)).ToList();
        return (each.Min(), each.Max());
    }
}
