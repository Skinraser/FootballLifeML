using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// The real world before the career (docs/real-past.md).
//
// A career's first season hands out places that the season before it earned: the Champions League
// field comes from last season's tables, a super cup from last season's champion and cup winner,
// the Intercontinental Cup from the continental cups' last winners. The career never played that
// season, so without anything else it can only guess, by the clubs' strength. The structure files
// say how it really ended instead:
//
//   a country file's "before": its leagues' final tables and its cups' winners;
//   a competition's "past_winners": who won its editions before the career.
//
// At the start of a career these are written down as if the career had played them — the same
// tables the career fills itself every season after — so everything that reads a past season
// finds the real one.

public sealed partial class CareerGame
{
    /// <summary>Writes down the real season before <paramref name="firstSeason"/>, and the real winners of the editions before it.</summary>
    void RecordRealPast(int firstSeason)
    {
        var season = firstSeason - 1;
        var leagues = WorldLeagues();
        using var tx = _conn.BeginTransaction();
        foreach (var country in CountryFiles().Where(c => c.Before != null))
        {
            foreach (var table in country.Before!.Tables)
            {
                if (leagues.FirstOrDefault(l => l.Country.Country == country.Country && l.League.Id == table.League) is not { } league)
                    continue;
                var order = new List<long>();
                foreach (var name in table.Clubs)
                    if (PastClub(name, league.CompetitionId, tx) is { } club && !order.Contains(club))
                        order.Add(club);
                if (order.Count == 0) continue;
                // the league's clubs the table doesn't name (promoted since) come after, by strength,
                // so the table is whole
                foreach (var club in _conn.Rows<long>("""
                             SELECT c.id FROM club c LEFT JOIN career_strength s ON s.club_id = c.id
                             WHERE c.competition_id = @id AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = c.id)
                             ORDER BY coalesce(s.strength, 0) DESC, c.id
                             """, new { id = league.CompetitionId }, tx))
                    if (!order.Contains(club)) order.Add(club);
                _conn.Execute("""
                    INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position)
                    VALUES (@season, @competition, @club, @position)
                    """, order.Select((club, i) => new { season, competition = league.CompetitionId, club, position = i + 1 }), tx);
            }
            foreach (var cup in country.Before.Cups)
                if (country.Cups.Any(c => c.Id == cup.Cup) && PastClub(cup.Winner, null, tx) is { } winner)
                    _conn.Execute("INSERT OR REPLACE INTO career_cup_won (season, cup, club_id) VALUES (@season, @cup, @winner)",
                        new { season, cup = cup.Cup, winner }, tx);
        }

        // the confederations' and FIFA's winners of the editions before the world begins: an edition
        // of the career's own year (the 2026 Libertadores, the 2026/27 Champions League) is played
        // by the world, whoever really won it
        foreach (var competition in Bodies().SelectMany(b => b.Competitions).Where(c => c.PastWinners is { Count: > 0 }))
            foreach (var past in competition.PastWinners!.Where(p => p.Edition < firstSeason))
                if (PastClub(past.Club, null, tx) is { } club)
                    _conn.Execute("INSERT OR IGNORE INTO career_cont_won (edition, competition, club_id) VALUES (@edition, @competition, @club)",
                        new { edition = past.Edition, competition = competition.Id, club }, tx);
        tx.Commit();
    }

    /// <summary>A club by the name the database gives it: one of the league's own first, then any club.</summary>
    long? PastClub(string name, long? competitionId, System.Data.IDbTransaction? tx = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (competitionId is { } id && _conn.ExecuteScalar<long?>("""
                SELECT id FROM club WHERE competition_id = @id AND trim(name) = @name COLLATE NOCASE AND kind = 0 LIMIT 1
                """, new { id, name = name.Trim() }, tx) is { } own)
            return own;
        return _conn.ExecuteScalar<long?>("""
            SELECT c.id FROM club c
            WHERE trim(c.name) = @name COLLATE NOCASE AND c.parent_club_id IS NULL AND c.kind = 0
            ORDER BY (SELECT count(*) FROM player p WHERE p.club_id = c.id) DESC
            LIMIT 1
            """, new { name = name.Trim() }, tx);
    }

    /// <summary>
    /// A club an edition names, of the association <paramref name="code"/>: its top league's first,
    /// then the association's other clubs (a club since relegated), then the one club anywhere that has the name.
    /// </summary>
    long? NamedClub(string name, string? code)
    {
        if (code == null) return PastClub(name, null);
        if (TopLeagueOf(code) is { } league && _conn.ExecuteScalar<long?>("""
                SELECT id FROM club WHERE competition_id = @id AND trim(name) = @name COLLATE NOCASE AND kind = 0 LIMIT 1
                """, new { id = league.CompetitionId, name = name.Trim() }) is { } own)
            return own;
        return _conn.ExecuteScalar<long?>("""
            SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id
            WHERE trim(c.name) = @name COLLATE NOCASE AND n.code = @code COLLATE NOCASE AND c.parent_club_id IS NULL AND c.kind = 0
            ORDER BY (SELECT count(*) FROM player p WHERE p.club_id = c.id) DESC
            LIMIT 1
            """, new { name = name.Trim(), code })
            // a club that plays in another association's league (Liechtenstein's Vaduz, in
            // Switzerland's): by its name, when only one club has it
            ?? _conn.ExecuteScalar<long?>("""
                SELECT min(id) FROM club WHERE trim(name) = @name COLLATE NOCASE AND parent_club_id IS NULL AND kind = 0
                HAVING count(*) = 1
                """, new { name = name.Trim() });
    }
}
