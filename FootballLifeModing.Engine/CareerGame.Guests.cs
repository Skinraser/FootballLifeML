using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// Clubs of one association that play in another's leagues (docs/continental-places.md).
// Liechtenstein has no league: its clubs play in the Swiss pyramid, FC Vaduz in the Swiss top
// flight. They are still Liechtenstein's. They play the Liechtenstein Cup and not the Swiss Cup,
// its winner takes Liechtenstein's place in Europe, and they can't take a Swiss place. A country
// file says so by naming those clubs in a cup entry (CupEntry.Clubs). A country with no league
// of its own is then a file with cups and nothing else.

public sealed partial class CareerGame
{
    List<CountryStructure>? _countryFiles;

    /// <summary>Every country's structure file, with leagues the database knows or not.</summary>
    internal List<CountryStructure> CountryFiles() => _countryFiles ??=
        _structuresDir == null || !Directory.Exists(_structuresDir)
            ? []
            : new StructureStore(_structuresDir).LoadAllShared().Select(f => f.Structure).ToList();

    Dictionary<long, int>? _guestClubs;

    /// <summary>
    /// The clubs a country's cup names one by one, and that country (its file's game id). Where
    /// they play is another country's league, but they belong to this one.
    /// </summary>
    internal Dictionary<long, int> GuestClubs()
    {
        if (_guestClubs != null) return _guestClubs;
        var map = new Dictionary<long, int>();
        foreach (var country in CountryFiles())
        foreach (var name in country.Cups.SelectMany(c => c.Entries).SelectMany(e => e.Clubs).Distinct(StringComparer.OrdinalIgnoreCase))
            if (ClubNamed(name) is { } id) map.TryAdd(id, country.Country);
        return _guestClubs = map;
    }

    /// <summary>A club by the name the data has for it; the one with the most players, if two share it.</summary>
    long? ClubNamed(string name) => _conn.ExecuteScalar<long?>("""
        SELECT c.id FROM club c
        WHERE trim(c.name) = @name COLLATE NOCASE AND c.parent_club_id IS NULL AND c.kind = 0
        ORDER BY (SELECT count(*) FROM player p WHERE p.club_id = c.id) DESC
        LIMIT 1
        """, new { name = name.Trim() });

    /// <summary>Whether a club belongs to another country than the one whose leagues it plays in: not this one's.</summary>
    bool GuestOfAnother(long club, int country) =>
        GuestClubs().TryGetValue(club, out var home) && home != country;

    /// <summary>
    /// A country's named clubs that can play, strongest first: those of every entry of its cups
    /// that names its clubs.
    /// </summary>
    List<long> NamedClubs(CountryStructure country, IEnumerable<string>? names = null)
    {
        var ids = (names ?? country.Cups.SelectMany(c => c.Entries).SelectMany(e => e.Clubs))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(ClubNamed).OfType<long>().Distinct().ToList();
        if (ids.Count == 0) return [];
        return _conn.Rows<(long Club, double? Strength)>("""
                SELECT c.id, s.strength FROM club c LEFT JOIN career_strength s ON s.club_id = c.id
                WHERE c.id IN @ids AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = c.id)
                """, new { ids })
            .OrderByDescending(c => c.Strength ?? DefaultStrength)
            .Select(c => c.Club)
            .ToList();
    }

    /// <summary>
    /// The countries with no league the database knows, but with a cup of named clubs: they play
    /// their cups and take their places in Europe all the same.
    /// </summary>
    internal List<CountryStructure> LeaguelessCountries()
    {
        var withLeagues = WorldLeagues().Select(l => l.CountryCode).ToHashSet();
        return CountryFiles()
            .Where(c => !withLeagues.Contains(c.Country)
                        && c.Cups.Any(cup => cup.Kind == CupKinds.Knockout && cup.Entries.Any(e => e.Clubs.Count > 0)))
            .ToList();
    }

    /// <summary>A league-less country by its association code (LIE).</summary>
    CountryStructure? LeaguelessCountryOf(string code)
    {
        var gameId = _conn.ExecuteScalar<long?>("SELECT game_id FROM nation WHERE code = @code COLLATE NOCASE LIMIT 1", new { code });
        return gameId is { } id ? LeaguelessCountries().FirstOrDefault(c => c.Country == id) : null;
    }
}
