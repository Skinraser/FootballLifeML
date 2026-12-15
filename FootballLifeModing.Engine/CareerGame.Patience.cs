using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How much a board will stand before it changes its manager — yours, or the somebody unnamed the
// world keeps at every other club.
//
// None of it is drawn on the day. Each board has a temperament of its own, fixed for that club in
// that career the way a player's is: some sack after a bad month, some ride out a bad season. A
// board acts the day what it has seen passes what it will stand, and a manager who has only just
// walked in is given time first, because nobody is judged on the results of the man before him.
public sealed partial class CareerGame
{
    /// <summary>Days a new manager has before a club can judge him on the table.</summary>
    const int NewManagerDays = 90;

    /// <summary>
    /// Places below where its squad should be that a club stands before it changes its manager:
    /// five for the hastiest board, eight for the most patient.
    /// </summary>
    internal int ClubPatience(Row c, long club) => 5 + Temper(c, club, 4);

    /// <summary>
    /// How far below the warning line a board lets its confidence in you fall, a turned crowd
    /// counted in: eight for the hastiest board, fourteen for the most patient, and then what its
    /// character adds — a hungry board two less, a local one that develops its own up to two more
    /// (docs/board.md). A season begun before boards had a character is read on temperament alone.
    /// </summary>
    internal int BoardPatience(Row c, long club) =>
        8 + Temper(c, club, 7) + (BoardCharacterOf(club, YourSeason(c))?.PatienceLean ?? 0);

    /// <summary>
    /// How many disappointments a country's association stands from its campaigns under one
    /// manager (<see cref="NationVerdicts"/>): 1.25 for the hastiest, 1.75 for the most patient.
    /// Failing to qualify as one of the favourites, or a top seed out in a tournament's groups, is
    /// enough on its own; a campaign a few places short is a fraction of one, and two of them in a
    /// row usually are.
    /// </summary>
    internal double NationPatience(Row c, long team) => 1.25 + 0.25 * Temper(c, team, 3);

    /// <summary>
    /// Whether a country is playing in a final tournament today — a World Cup or a continental
    /// championship, from its first day to its last — which it is if it has a match inside one.
    /// </summary>
    internal bool InATournament(long team, DateOnly day)
    {
        var iso = Iso(day);
        return Calendar().Tournaments
            .Where(t => string.CompareOrdinal(t.From, iso) <= 0 && string.CompareOrdinal(iso, t.To) <= 0)
            .Any(t => _conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_cont_match
                WHERE (home_club_id = @team OR away_club_id = @team) AND date BETWEEN @from AND @to
                """, new { team, from = t.From, to = t.To }) > 0);
    }

    /// <summary>
    /// The countries that have qualified for finals still to come: entered in a World Cup or a
    /// continental championship, at a stage its qualifiers go to (<see cref="FinalsPlaces"/>, so
    /// not a play-off still to win), whose last day has not passed. A manager who took his side
    /// there takes it to the finals: his association neither sacks him nor lets his contract run
    /// out before they are judged. Only he can end it before then, by leaving for another job.
    /// </summary>
    internal HashSet<long> WaitingForFinals(DateOnly day)
    {
        var teams = new HashSet<long>();
        var seen = new HashSet<(string, string, int)>();
        foreach (var (body, competition) in NationalCompetitions().Where(x => IsQualifying(x.Competition)))
        {
            if (FinalsFor(body, competition) is not { } fin || TournamentYear(fin.Competition) is not { } finYear) continue;
            var places = FinalsPlaces(body, competition).Select(BareStage).ToList();
            if (places.Count == 0) continue;
            for (var edition = day.Year - 1; edition <= day.Year + 4; edition++)
            {
                if (!Cycle.Plays(fin.Competition, edition)) continue;
                var days = TournamentSchedule(fin.Competition, edition - finYear).Values.SelectMany(d => d).ToList();
                if (days.Count == 0 || day > days.Max()) continue;
                // two qualifying campaigns can feed one finals (each confederation's World Cup qualifying)
                foreach (var stage in places.Where(p => seen.Add((fin.Competition.Id, p, edition))))
                    teams.UnionWith(_conn.Rows<long>("""
                        SELECT club_id FROM career_cont_entry WHERE competition = @competition AND edition = @edition AND stage = @stage
                        """, new { competition = fin.Competition.Id, edition, stage }));
            }
        }
        return teams;
    }

    /// <summary>A board's temperament: 0 the hastiest, <paramref name="span"/> − 1 the most patient.</summary>
    static int Temper(Row c, long club, int span) => Seeded.Rng(c.Seed, 38, club).Next(span);

    /// <summary>Whether a club's manager came in too recently to be judged yet.</summary>
    internal bool StillNew(long club, DateOnly day, int days)
    {
        var since = _conn.ExecuteScalar<string?>("SELECT date FROM career_manager_change WHERE club_id = @club", new { club });
        return since != null && DateOnly.ParseExact(since, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(days) > day;
    }
}
