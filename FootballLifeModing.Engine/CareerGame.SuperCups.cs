using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The super cups: one match between two places earned last season — the champions against the cup
// winners — played before the new season has properly begun.
//
// They are in nearly every country's file (`kind: "single_match"`) and until now none of them was
// ever played: `WorldCups` takes knockouts only, so a Community Shield, a Supercopa and two
// hundred others sat in the structures as a competition the world knew about and never staged.
// A career could not win one, and the board could not ask for one.
//
// A super cup is not a small knockout and is deliberately not run as one. A knockout settles who
// enters when the season is laid out and draws each round when its day comes; a super cup has no
// draw at all — its two clubs are named by last season's table and last season's cup, and they
// are only knowable once that season has been written up. So the sides are worked out on the day
// it is played, and written down then as the entries of a two-club cup, which is what lets the
// rest of the career — the objectives, the trophy cabinet, your own fixture list — treat it as
// the cup it is (docs/objectives.md).
public sealed partial class CareerGame
{
    List<WorldCup>? _superCups;

    /// <summary>Every single-match super cup whose country has leagues the database knows.</summary>
    internal List<WorldCup> SuperCups()
    {
        if (_superCups != null) return _superCups;
        return _superCups = WorldLeagues().Select(l => l.Country).DistinctBy(c => c.Country)
            .SelectMany(c => c.Cups
                .Where(cup => cup.Kind == CupKinds.SingleMatch && cup.Rounds.Count == 1 && cup.Participants.Count == 2)
                .Select(cup => new WorldCup(c, cup)))
            .ToList();
    }

    /// <summary>The cups of the world of either kind, for anything that reads a cup by its id.</summary>
    internal List<WorldCup> AllCups() => [.. WorldCups(), .. SuperCups()];

    /// <summary>Every super cup whose day is today: its two clubs settled, and the match played.</summary>
    internal int PlaySuperCupDay(DateOnly day)
    {
        var cups = SuperCups();
        if (cups.Count == 0) return 0;
        var c = Require();
        var season = c.SeasonYear;
        var shift = FileSeason() == 0 ? 0 : season - FileSeason();
        var played = 0;
        foreach (var (country, cup) in cups.Select(w => (w.Country, w.Cup)))
        {
            var round = cup.Rounds[0];
            // a super cup is one match on a named day, so it is not moved to a midweek the way a
            // cup round is: the file's day is the day, and it falls before the league has started
            if (RoundDate(round.Date, shift) != day || Drawn(season, cup.Id, round.Id)) continue;
            played += PlaySuperCup(c, country, cup, round, season, day);
        }
        return played;
    }

    int PlaySuperCup(Row c, CountryStructure country, CupStructure cup, CupRound round, int season, DateOnly day)
    {
        if (SuperCupSides(country, cup, season) is not ({ } home, { } away)) return 0;
        // the two places are written down as the cup's entries, so a two-club cup has a field like
        // any other and everything that reads one — the objective, the screens — finds it there
        _conn.Execute("INSERT OR IGNORE INTO career_cup_entry (season, cup, round, club_id) VALUES (@season, @cup, @round, @club)",
            new[] { home, away }.Select(club => new { season, cup = cup.Id, round = round.Id, club }));

        // a super cup of yours is a match you play, like any other tie of yours
        if (home == MyClub(c) || away == MyClub(c))
        {
            var tie = Record(season, cup.Id, round, 0, 0, day, home, away, null, null, null, null);
            Schedule(tie, season, cup, round, 0, day, home, away, 1);
            return 0;
        }
        var rng = Seeded.Rng(c.Seed, 44, HashOf(cup.Id));
        var m = PlayTieMatch(home, away, SquadsOf([home, away], day), rng, round.IfLevel,
                             settles: true, neutral: round.Venue == "neutral");
        Record(season, cup.Id, round, 0, 0, day, home, away, m.Home, m.Away, m.HomeWent == true ? home : away, m.Decided,
               extra: (m.ExtraHome, m.ExtraAway), pens: (m.PensHome, m.PensAway));
        return 1;
    }

    /// <summary>
    /// The two clubs a super cup is between, from the places its file names: a league's champions,
    /// a cup's winners. Where both places come down to the same club — the double — the file's
    /// fallback takes the second place, which is what really happens. A career's first season has
    /// no cup winners yet, and the same fallback covers that.
    /// </summary>
    (long? Home, long? Away) SuperCupSides(CountryStructure country, CupStructure cup, int season)
    {
        var taken = new HashSet<long>();
        var home = Side(cup.Participants[0]);
        var away = Side(cup.Participants[1]) ?? Side(cup.Fallback) ?? NextOf(cup.Participants[0]);
        return home == null || away == null || home == away ? (null, null) : (home, away);

        long? Side(CupSlot? slot)
        {
            if (slot == null) return null;
            var club = slot.Kind == "cup_winner"
                ? slot.Cup is { } id ? CupWinner(id, season) : null
                : Place(slot.League, Math.Max(1, slot.Place ?? 1));
            return club is { } found && taken.Add(found) ? found : null;
        }

        // the next club of the first place's league that is not in already: a last resort, for a
        // file with no fallback whose two places have come down to one club. FirstOrDefault would
        // answer 0 for a league with nobody left in it, and 0 is a club id nothing has.
        long? NextOf(CupSlot slot)
        {
            foreach (var club in Order(slot.League))
                if (taken.Add(club))
                    return club;
            return null;
        }

        long? Place(string? league, int place)
        {
            var order = Order(league);
            return place - 1 < order.Count ? order[place - 1] : null;
        }

        List<long> Order(string? league) =>
            WorldLeagues().FirstOrDefault(l => l.League.Id == league && l.CountryCode == country.Country) is { } found
                ? FinalOrder(found.CompetitionId, season)
                : [];
    }
}
