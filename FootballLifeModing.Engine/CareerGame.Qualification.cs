using FootballLifeModing.Domain.Structures;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// What the rankings mean on the screens: the confederations' tables of their associations as the
// career has them now, and what each place of a league is worth in Europe, Asia or Africa — read
// off the same access lists the draw itself uses, so a table never promises a place the edition
// would not give.

public sealed partial class CareerGame
{
    /// <summary>One association in a ranking, with how far the career has moved it since the file.</summary>
    /// <param name="NationId">Our own nation id, for the flag; 0 when the database has no such country.</param>
    /// <param name="Places">What the association's rank is worth: its places in each of the body's club competitions.</param>
    public sealed record NationRankRow(int Rank, string Code, string Nation, long NationId, IReadOnlyList<double> Values,
                                       double Total, int Moved, bool Yours,
                                       IReadOnlyList<CupPlaces>? Places = null);

    /// <param name="Columns">The seasons the ranking counts, oldest first; the last is the one being played.</param>
    public sealed record NationRankingView(string BodyId, string BodyName, string RankingId, string Name, string? Region,
                                           IReadOnlyList<string> Columns, IReadOnlyList<NationRankRow> Rows,
                                           IReadOnlyList<ContinentalCompetitionRef> Competitions);

    /// <summary>A club competition of the body, named for the column that counts its places.</summary>
    public sealed record ContinentalCompetitionRef(string Id, string Name, string Short);

    /// <param name="Slot">The place as the access list writes it: CH, N2, N3, CW.</param>
    /// <param name="Label">The same in words: "Champions", "2nd", "Cup winners".</param>
    /// <param name="Stage">Where it enters: "League phase", "Third qualifying round".</param>
    public sealed record ContinentalEntry(string Slot, string Label, string Stage);

    /// <param name="Count">How many clubs of the association the competition takes.</param>
    public sealed record CupPlaces(string CompetitionId, string Competition, string Short, int Count,
                                   IReadOnlyList<ContinentalEntry> Entries);

    /// <param name="Competition">Where the place leads: a continental competition, or for a move the league it goes to.</param>
    /// <param name="Kind">The competition's own id, for the colour a table draws the place in, or promotion | playoff | relegation | group.</param>
    /// <param name="Group">The table the place is read from when it is one group's (Liga 1's Relegation Group): the group's
    /// name as its fixtures carry it. Null for the league's own table.</param>
    public sealed record PlaceMark(int Position, string Competition, string Short, string Stage, string Label, string Kind,
                                   string? Group = null);

    /// <summary>Every confederation's ranking of its associations, as it stands in the career.</summary>
    public List<NationRankingView> NationRankings()
    {
        var names = _conn.Rows<(string Code, string Name, long Id)>("SELECT code, name, id FROM nation WHERE code IS NOT NULL")
            .GroupBy(n => n.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.First().Name, g.First().Id), StringComparer.OrdinalIgnoreCase);
        var yours = YourNationCode();
        var views = new List<NationRankingView>();
        foreach (var body in Bodies().Where(b => b.Kind == "confederation"))
        foreach (var def in body.Rankings.Where(r => r.Of == "association"))
        {
            var (columns, rows) = LiveAssociation(body, def);
            var live = new RankingDef
            {
                Id = def.Id, Method = def.Method, Decimals = def.Decimals, Truncate = def.Truncate,
                Columns = columns.Select(l => new RankingColumn { Label = l, Weight = 1 }).ToList(),
                Table = rows,
            };
            var was = RankingTable.Ranked(def).ToDictionary(r => r.Row.Code, r => r.Rank, StringComparer.OrdinalIgnoreCase);
            var members = body.Regions.FirstOrDefault(r => r.Id == def.Region)?.Members;
            // the club competitions this ranking hands places out to, in the file's own order
            var cups = ContinentalCompetitions()
                .Where(x => x.Body.Id == body.Id && x.Competition.Kind == "club")
                .Select(x => x.Competition)
                .ToList();
            var ranked = RankingTable.Ranked(live)
                .Where(r => members == null || members.Contains(r.Row.Code, StringComparer.OrdinalIgnoreCase))
                .Select((r, i) => new NationRankRow(i + 1, r.Row.Code,
                    names.TryGetValue(r.Row.Code, out var n) ? n.Name : r.Row.Code,
                    names.TryGetValue(r.Row.Code, out var id) ? id.Id : 0,
                    r.Row.Values.Select(v => v ?? 0).ToList(), r.Total,
                    was.TryGetValue(r.Row.Code, out var before) ? before - (i + 1) : 0,
                    string.Equals(r.Row.Code, yours, StringComparison.OrdinalIgnoreCase),
                    AssociationPlaces(body, cups, r.Row.Code)))
                .ToList();
            views.Add(new NationRankingView(body.Id, body.Name, def.Id, def.Name, def.Region, columns, ranked,
                cups.Select(x => new ContinentalCompetitionRef(x.Id, x.Name, ShortName(x))).ToList()));
        }
        return views;
    }

    /// <summary>
    /// What one association's rank is worth: its places in each of a body's club competitions, and
    /// where each of them enters. It is the same reading of the access lists that
    /// <see cref="QualificationPlaces(string)"/> makes for a league's table, but counted for the
    /// country rather than laid on its table — so a cup winner's place is here too, which a table
    /// has no position for.
    /// </summary>
    List<CupPlaces> AssociationPlaces(BodyStructure body, List<CompetitionDef> cups, string code)
    {
        var all = new List<CupPlaces>();
        foreach (var competition in cups)
        {
            var seat = competition.Entry.Members.FirstOrDefault(m => m.Code == code);
            if (seat is { Only.Count: 0 }) continue;
            var entries = new List<ContinentalEntry>();
            foreach (var row in competition.Entry.Rows)
            {
                if (!Covers(body, competition, row, code)) continue;
                foreach (var place in row.Places)
                {
                    if (seat?.Only is { Count: > 0 } only && !only.Contains(place.Slot)) continue;
                    var stage = competition.Stages.FirstOrDefault(s => s.Id == place.Stage)?.Name ?? place.Stage;
                    var first = LeaguePlace(place.Slot);
                    for (var n = 0; n < Math.Max(1, place.Count); n++)
                        entries.Add(new ContinentalEntry(place.Slot,
                            first is { } at ? SlotLabel(place.Slot, at + n) : SlotLabel(place.Slot, 0), stage));
                }
            }
            // and the places a body hands out by a rule rather than by rank — UEFA's European
            // Performance Spots, which go to the best associations of the season just gone
            foreach (var extra in competition.Entry.Extra.Where(e => e.Count >= 1))
            {
                var rank = LiveOrder(body, competition.Entry.Ranking).FindIndex(
                    c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) + 1;
                if (rank == 0 || rank > extra.Count) continue;
                var stage = competition.Stages.FirstOrDefault(s => s.Id == extra.Stage)?.Name ?? extra.Stage;
                entries.Add(new ContinentalEntry("EXTRA", extra.Name.Length > 0 ? extra.Name : "An extra place", stage));
            }
            if (entries.Count > 0)
                all.Add(new CupPlaces(competition.Id, competition.Name, ShortName(competition), entries.Count, entries));
        }
        return all;
    }

    internal static string ShortName(CompetitionDef c) => c.Short.Length > 0 ? c.Short : c.Name;

    /// <summary>A slot in words: "Champions", "Cup winners", "4th".</summary>
    static string SlotLabel(string slot, int place) => slot switch
    {
        "CH" => "Champions",
        "CW" => "Cup winners",
        _ when place > 0 => Ordinal(place),
        _ => slot,
    };

    /// <summary>Your club's association code, so its country can be picked out of a ranking.</summary>
    string? YourNationCode()
    {
        var club = Current is { } c ? MyClub(c) : null;
        return club == null ? null : ClubNations().GetValueOrDefault(club.Value);
    }

    /// <summary>
    /// What each place of a league is worth: the continental places its association holds, from
    /// the access lists of every body it belongs to. Only a country's first tier gives them out —
    /// the places below it are promotion, not Europe. A place that two competitions could fill
    /// keeps the better one, as the access list is read from the top.
    /// </summary>
    public List<PlaceMark> QualificationPlaces(string leagueStructureId)
    {
        if (WorldLeagues().FirstOrDefault(l => l.League.Id == leagueStructureId) is not { } league) return [];
        var code = NationCodeOf(league.NationId);
        if (code == null || TopLeagueOf(code)?.CompetitionId != league.CompetitionId) return [];
        var marks = new Dictionary<int, PlaceMark>();
        foreach (var (body, competition) in ContinentalCompetitions().Where(x => x.Competition.Kind == "club"))
        {
            if (competition.Entry.Members.FirstOrDefault(m => m.Code == code) is { Only.Count: 0 }) continue;
            foreach (var row in competition.Entry.Rows)
            {
                if (!Covers(body, competition, row, code)) continue;
                var only = competition.Entry.Members.FirstOrDefault(m => m.Code == code)?.Only;
                foreach (var place in row.Places)
                {
                    if (only != null && !only.Contains(place.Slot)) continue;
                    if (LeaguePlace(place.Slot) is not { } first) continue;
                    var stage = competition.Stages.FirstOrDefault(s => s.Id == place.Stage);
                    for (var n = 0; n < Math.Max(1, place.Count); n++)
                    {
                        var at = first + n;
                        var short0 = competition.Short.Length > 0 ? competition.Short : competition.Name;
                        var stageName = stage?.Name ?? place.Stage;
                        marks.TryAdd(at, new PlaceMark(at, competition.Name, short0, stageName,
                            $"{competition.Name} {stageName.ToLowerInvariant()}", competition.Id));
                    }
                }
            }
            // the places a body hands out by a rule rather than by rank — UEFA's European
            // Performance Spots, which go to the best associations of the season before. The club
            // is the best one not already in this competition, so on a table the place falls to
            // the position just below the ones this competition has taken (CareerGame.Continental,
            // BeginEdition, which hands them out the same way).
            foreach (var extra in competition.Entry.Extra)
            {
                if (extra.Count < 1) continue;
                var rank = LiveOrder(body, competition.Entry.Ranking).FindIndex(
                    c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) + 1;
                if (rank == 0 || rank > extra.Count) continue;
                var below = marks.Values.Where(m => m.Kind == competition.Id).Select(m => m.Position).DefaultIfEmpty(0).Max() + 1;
                var stage = competition.Stages.FirstOrDefault(s => s.Id == extra.Stage);
                var stageName = stage?.Name ?? extra.Stage;
                var name = extra.Name.Length > 0 ? extra.Name.ToLowerInvariant() : "an extra place";
                marks[below] = new PlaceMark(below, competition.Name,
                    competition.Short.Length > 0 ? competition.Short : competition.Name, stageName,
                    $"{competition.Name} {stageName.ToLowerInvariant()} ({name})", competition.Id);
            }
        }
        return marks.Values.OrderBy(m => m.Position).ToList();
    }

    /// <summary>The same for your own league, whichever country you are managing in.</summary>
    public List<PlaceMark> QualificationPlaces()
    {
        var competition = Current?.CompetitionId;
        if (competition == null) return [];
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition);
        return league == null ? [] : QualificationPlaces(league.League.Id);
    }

    /// <summary>Whether an access row is about this association: it names it, or its rank falls in the row's range.</summary>
    bool Covers(BodyStructure body, CompetitionDef competition, AccessRow row, string code)
    {
        if (row.Members.Count > 0) return row.Members.Contains(code, StringComparer.OrdinalIgnoreCase);
        if (row.Ranks.Count == 0) return false;
        var order = LiveOrder(body, competition.Entry.Ranking, row.Region);
        var rank = order.FindIndex(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) + 1;
        if (rank == 0) return false;
        var from = Math.Max(1, row.Ranks[0]);
        var to = row.Ranks.Count > 1 ? row.Ranks[^1] : from;
        return rank >= from && rank <= to;
    }

    /// <summary>The league place a slot stands for, or null when it isn't one (a cup winner).</summary>
    static int? LeaguePlace(string slot) => slot switch
    {
        "CH" => 1,
        _ when slot.StartsWith('N') && int.TryParse(slot[1..], out var n) => n,
        _ when int.TryParse(slot, out var n) => n,
        _ => null,
    };

    string? NationCodeOf(long nationId) =>
        _conn.ExecuteScalar<string?>("SELECT code FROM nation WHERE id = @nationId", new { nationId });
}
