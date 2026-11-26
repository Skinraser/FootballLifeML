using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// FIFA's competitions for clubs: the Club World Cup and the Intercontinental Cup
// (data/structures/confederations/fifa, docs/continental-competitions.md).
//
// They are drawn and played like any confederation's cup. What differs is the field. A
// confederation's cup takes clubs from its associations' leagues; FIFA's take them from the
// confederations' own cups. That is why the field is not settled once, when the edition begins,
// but stage by stage, when each is drawn: the Intercontinental Cup's first round is in September,
// and the Libertadores winner it waits for in December has not been crowned by then.
//
//   a holder is the winner of another body's competition, the latest one decided by the time the
//   stage is drawn; with "years" it is the winners of that many editions, each club once;
//
//   a row's places go to the best clubs of the confederations it names, not in yet, by their
//   results in that confederation's own club competitions over the competition's cycle (four
//   years for the Club World Cup, one for the Intercontinental Cup). Short of results — a
//   career's first years, or a confederation whose club competitions are not played (Oceania) —
//   the champions of its associations, best association first, fill the rest;
//
//   no country has more than the competition's cap of clubs (entry.cap), unless more are holders.
//
// A place nobody can fill is simply left: a knockout round with one side sends it straight on.

public sealed partial class CareerGame
{
    /// <summary>The places a FIFA competition hands out at this stage, filled when it is drawn.</summary>
    void FillWorldStage(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        var taken = _conn.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition",
            new { edition, competition = competition.Id }).ToHashSet();
        var nations = ClubNations();
        var perCountry = taken.Where(nations.ContainsKey).GroupBy(c => nations[c]).ToDictionary(g => g.Key, g => g.Count());
        var cap = competition.Entry.CountryCap;
        var rows = new List<object>();

        bool Add(long club, bool holder)
        {
            if (taken.Contains(club)) return false;
            var code = nations.GetValueOrDefault(club);
            if (!holder && cap is > 0 && code != null && perCountry.GetValueOrDefault(code) >= cap) return false;
            taken.Add(club);
            if (code != null) perCountry[code] = perCountry.GetValueOrDefault(code) + 1;
            rows.Add(new { edition, competition = competition.Id, stage = stage.Id, club });
            return true;
        }

        // the holders first, so the clubs that won something are in before anybody is picked by results
        var short0 = new List<string>();
        foreach (var holder in competition.Entry.Holders.Where(h => h.Stage == stage.Id))
        {
            var won = WinnersOf(holder, Math.Max(1, holder.Years));
            var got = won.Count(club => Add(club, holder: true));
            // a place no new winner fills goes to the best of the winner's confederation (the
            // Club World Cup's), or is left (the Intercontinental Cup's single holder)
            if (holder.Adds)
                for (var n = got; n < Math.Max(1, holder.Years); n++)
                    if (ConfederationOf(holder.Of) is { } conf) short0.Add(conf);
        }

        var years = Cycle.YearsOf(competition);
        foreach (var row in competition.Entry.Rows.Where(r => r.Edition == null))
        foreach (var place in row.Places.Where(p => p.Stage == stage.Id))
        foreach (var member in row.Members)
            for (var n = 0; n < Math.Max(1, place.Count); n++)
                short0.Add(member);

        foreach (var conf in short0)
            foreach (var club in BestOfConfederation(conf, edition, years))
                if (Add(club, holder: false)) break;

        Enter(rows);
    }

    /// <summary>
    /// The clubs that won a competition in its last <paramref name="editions"/> editions decided so
    /// far, latest first, each once.
    /// </summary>
    List<long> WinnersOf(HolderEntry holder, int editions)
    {
        var id = holder.Of.Contains('/') ? holder.Of[(holder.Of.IndexOf('/') + 1)..] : holder.Of;
        // only a winner is recorded; a runner-up place is left for the confederation to fill
        if (holder.Place != "winner") return [];
        return _conn.Rows<long>(
                "SELECT club_id FROM career_cont_won WHERE competition = @id ORDER BY edition DESC LIMIT @editions",
                new { id, editions })
            .Distinct().ToList();
    }

    /// <summary>The confederation a "body/competition" reference belongs to, by its body's file.</summary>
    string? ConfederationOf(string of)
    {
        var bodyId = of.Contains('/') ? of[..of.IndexOf('/')] : null;
        return Bodies().FirstOrDefault(b => b.Id == bodyId && b.Kind == "confederation")?.Confederation;
    }

    /// <summary>
    /// A confederation's clubs, best first: by points won in its own club competitions over the
    /// <paramref name="years"/> editions before this one (3 a win, 1 a draw), then its associations'
    /// champions, best association first.
    /// </summary>
    IEnumerable<long> BestOfConfederation(string confederation, int edition, int years)
    {
        var body = Bodies().FirstOrDefault(b => b.Kind == "confederation"
            && string.Equals(b.Confederation, confederation, StringComparison.OrdinalIgnoreCase));
        var nations = ClubNations();
        var members = AssociationsOfConfederation(confederation);

        if (body != null)
        {
            var ids = body.Competitions.Where(c => c.Kind == "club").Select(c => c.Id).ToList();
            var results = _conn.Rows<(long Home, long Away, long HomeGoals, long AwayGoals)>("""
                SELECT home_club_id, away_club_id, home_goals, away_goals FROM career_cont_match
                WHERE competition IN @ids AND edition >= @from AND edition < @edition AND home_goals IS NOT NULL
                """, new { ids, from = edition - years, edition });
            var points = new Dictionary<long, int>();
            foreach (var m in results)
            {
                var (h, a) = m.HomeGoals > m.AwayGoals ? (3, 0) : m.HomeGoals < m.AwayGoals ? (0, 3) : (1, 1);
                points[m.Home] = points.GetValueOrDefault(m.Home) + h;
                points[m.Away] = points.GetValueOrDefault(m.Away) + a;
            }
            var strengths = Strengths(points.Keys);
            // a guest of another confederation's league (Vaduz) is ranked with its own association
            foreach (var club in points.Where(p => p.Value > 0 && nations.TryGetValue(p.Key, out var code) && members.Contains(code))
                         .OrderByDescending(p => p.Value).ThenByDescending(p => strengths.GetValueOrDefault(p.Key)).Select(p => p.Key))
                yield return club;
        }

        // the champions, then the clubs below them, association by association
        var order = body != null ? LiveOrder(body, null) : [];
        var codes = order.Where(members.Contains).Concat(members.Where(m => !order.Contains(m, StringComparer.OrdinalIgnoreCase))).ToList();
        var tables = codes.Select(c => TopLeagueOf(c)).Where(l => l != null)
            .Select(l => FinalOrder(l!.CompetitionId, edition)).ToList();
        var depth = tables.Count == 0 ? 0 : tables.Max(t => t.Count);
        for (var i = 0; i < depth; i++)
            foreach (var table in tables.Where(t => i < t.Count))
                yield return table[i];
    }

    /// <summary>The FIFA codes of a confederation's associations.</summary>
    HashSet<string> AssociationsOfConfederation(string confederation)
    {
        var index = Array.FindIndex(Schemas.Confederations, c => string.Equals(c, confederation, StringComparison.OrdinalIgnoreCase));
        return _conn.Rows<string>("SELECT code FROM nation WHERE confederation = @index AND code IS NOT NULL", new { index })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
