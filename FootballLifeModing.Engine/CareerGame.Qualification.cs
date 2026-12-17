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
    /// <summary>One association in a ranking, with how far it has moved since the season before.</summary>
    /// <param name="NationId">Our own nation id, for the flag; 0 when the database has no such country.</param>
    /// <param name="Places">What the association's rank is worth: its places in each of the body's club competitions.</param>
    public sealed record NationRankRow(int Rank, string Code, string Nation, long NationId, IReadOnlyList<double> Values,
                                       double Total, int Moved, bool Yours,
                                       IReadOnlyList<CupPlaces>? Places = null);

    /// <param name="Columns">The seasons the ranking counts, oldest first; the last is the one being played.</param>
    /// <param name="Seasons">The seasons the ranking can be looked at as it stood after, newest first: the
    /// one being played, then every edition before it back to the file's published table.
    /// <see cref="Back"/> is the index of the one shown.</param>
    public sealed record NationRankingView(string BodyId, string BodyName, string RankingId, string Name, string? Region,
                                           IReadOnlyList<string> Columns, IReadOnlyList<NationRankRow> Rows,
                                           IReadOnlyList<ContinentalCompetitionRef> Competitions,
                                           IReadOnlyList<string>? Seasons = null, int Back = 0);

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
    /// <param name="Way">A play-off's direction for the clubs of this table: <see cref="PlayoffWays.Up"/> (a promotion
    /// play-off), <see cref="PlayoffWays.Down"/> (a relegation play-off, to keep the place), or null for one that
    /// moves nobody between divisions (a continental place, a title knockout).</param>
    public sealed record PlaceMark(int Position, string Competition, string Short, string Stage, string Label, string Kind,
                                   string? Group = null, string? Way = null);

    /// <summary>Which way a play-off can move the clubs of the table it is marked on.</summary>
    public static class PlayoffWays
    {
        public const string Up = "up";
        public const string Down = "down";
    }

    /// <summary>
    /// Every confederation's ranking of its associations, as it stands in the career — or, with
    /// <paramref name="nationId"/>, only the ranking that country is in, with only its row: what a
    /// country's own screen shows, without working out the places of every other association.
    /// With <paramref name="bodyId"/>, only that confederation's (a continental competition's screen),
    /// and with <paramref name="rankingId"/> only that one of its rankings (the AFC ranks west and east apart).
    /// </summary>
    /// <param name="back">How many of the latest played editions to leave out: the ranking as it stood
    /// that many seasons ago. A past ranking has no places beside it — they are what next season's
    /// access lists give, not what that season's gave.</param>
    public List<NationRankingView> NationRankings(long? nationId = null, string? bodyId = null, string? rankingId = null, int back = 0)
    {
        var only = nationId is { } id0 ? NationCodeOf(id0) : null;
        if (nationId != null && only == null) return [];
        var names = _conn.Rows<(string Code, string Name, long Id)>("SELECT code, name, id FROM nation WHERE code IS NOT NULL")
            .GroupBy(n => n.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.First().Name, g.First().Id), StringComparer.OrdinalIgnoreCase);
        var yours = YourNationCode();
        var views = new List<NationRankingView>();
        foreach (var body in Bodies().Where(b => b.Kind == "confederation"
                                                 && (bodyId == null || string.Equals(b.Id, bodyId, StringComparison.OrdinalIgnoreCase))))
        foreach (var def in body.Rankings.Where(r => r.Of == "association" && (rankingId == null || r.Id == rankingId)))
        {
            var seasons = RankingSeasons(body, def.Columns.LastOrDefault()?.Label);
            var leaveOut = Math.Clamp(back, 0, seasons.Count - 1);
            var (columns, rows) = LiveAssociation(body, def, leaveOut);
            var live = LiveDef(def, columns, rows);
            var members = body.Regions.FirstOrDefault(r => r.Id == def.Region)?.Members;
            // the places moved since the season before the one shown: that ranking one more edition
            // back, which for the oldest season played is the file's own table; the file's table has none before it
            var was = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (leaveOut + 1 < seasons.Count)
            {
                var (pc, pr) = LiveAssociation(body, def, leaveOut + 1);
                var at = 0;
                foreach (var r in RankingTable.Ranked(LiveDef(def, pc, pr))
                             .Where(r => members == null || members.Contains(r.Row.Code, StringComparer.OrdinalIgnoreCase)))
                    was[r.Row.Code] = ++at;
            }
            // the club competitions this ranking hands places out to, in the file's own order
            var cups = ContinentalCompetitions()
                .Where(x => x.Body.Id == body.Id && x.Competition.Kind == "club")
                .Select(x => x.Competition)
                .ToList();
            var ranked = RankingTable.Ranked(live)
                .Where(r => members == null || members.Contains(r.Row.Code, StringComparer.OrdinalIgnoreCase))
                .Select((r, i) => (Ranked: r, At: i + 1))
                .Where(x => only == null || string.Equals(x.Ranked.Row.Code, only, StringComparison.OrdinalIgnoreCase))
                .Select(x => new NationRankRow(x.At, x.Ranked.Row.Code,
                    names.TryGetValue(x.Ranked.Row.Code, out var n) ? n.Name : x.Ranked.Row.Code,
                    names.TryGetValue(x.Ranked.Row.Code, out var id) ? id.Id : 0,
                    x.Ranked.Row.Values.Select(v => v ?? 0).ToList(), x.Ranked.Total,
                    was.TryGetValue(x.Ranked.Row.Code, out var before) ? before - x.At : 0,
                    string.Equals(x.Ranked.Row.Code, yours, StringComparison.OrdinalIgnoreCase),
                    leaveOut == 0 ? AssociationPlaces(body, cups, x.Ranked.Row.Code) : []))
                .ToList();
            // one country: only the ranking it is in
            if (only != null && ranked.Count == 0) continue;
            views.Add(new NationRankingView(body.Id, body.Name, def.Id, def.Name, def.Region, columns, ranked,
                leaveOut == 0 ? cups.Select(x => new ContinentalCompetitionRef(x.Id, x.Name, ShortName(x))).ToList() : [],
                seasons, leaveOut));
            if (only != null) return views;
        }
        return views;
    }

    /// <summary>
    /// The seasons a ranking of the body can be shown as it stood after, newest first: every edition
    /// the career has played, then the file's own latest season (its published table).
    /// </summary>
    internal List<string> RankingSeasons(BodyStructure body, string? published)
    {
        var all = PlayedEditions(body).AsEnumerable().Reverse().Select(e => EditionLabel(body, e)).ToList();
        // a ranking that counts its competitions apart writes its columns "2024/25 CL": the season alone
        var year = published == null ? null : System.Text.RegularExpressions.Regex.Match(published, @"\d{4}(/\d{2,4})?");
        all.Add(year is { Success: true } ? year.Value : published is { Length: > 0 } ? published : "Published");
        return all;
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
        // the league places handed out so far, so a place that goes to the next club not in yet
        // is named by the position it really falls to (QualificationPlaces does the same)
        var lowest = 0;
        foreach (var competition in cups)
        {
            var seat = competition.Entry.Members.FirstOrDefault(m => m.Code == code);
            if (seat is { Only.Count: 0 }) continue;
            var own = TopLeagueOf(code) is { } top ? OwnRules(top.Country, body.Id) : null;
            var entries = new List<ContinentalEntry>();
            foreach (var row in competition.Entry.Rows.Where(r => r.Edition == null))
            {
                // beside the rank the screen shows, the places that rank is worth
                if (!Covers(body, competition, row, code, now: true)) continue;
                foreach (var place in row.Places)
                {
                    if (seat?.Only is { Count: > 0 } only && !only.Contains(place.Slot)) continue;
                    var stage = competition.Stages.FirstOrDefault(s => s.Id == place.Stage)?.Name ?? place.Stage;
                    var (first, next) = Meaning(body, own, place.Slot);
                    for (var n = 0; n < Math.Max(1, place.Count); n++)
                    {
                        var at = first is { } f ? f + n : next ? lowest + 1 : 0;
                        if (at > 0) lowest = Math.Max(lowest, at);
                        entries.Add(new ContinentalEntry(place.Slot, SlotLabel(body, own, place.Slot, at), stage));
                    }
                }
            }
            // and the places a body hands out by a rule rather than by rank — UEFA's European
            // Performance Spots, which go to the best associations of the season just gone
            foreach (var extra in competition.Entry.Extra.Where(e => e.Count >= 1 && e.From is not { Length: > 0 }))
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

    /// <summary>
    /// A slot in words: what the country's own rule makes of it ("Apertura champions"), else the
    /// body's name for it ("Champions", "Cup winners"), else the place it falls to ("4th").
    /// </summary>
    static string SlotLabel(BodyStructure body, CountryContinental? own, string slot, int place)
    {
        if (own?.Places.FirstOrDefault(r => r.Slots.Contains(slot)) is { } rule)
            return Describe(rule.Source, place);
        if (body.Slots.FirstOrDefault(s => s.Id == slot) is { Label.Length: > 0 } named
            && !(place > 0 && named.Source is { Kind: SourceKinds.Best }))
            return named.Label;
        return slot switch
        {
            "CH" => "Champions",
            "CW" => "Cup winners",
            _ when place > 0 => Ordinal(place),
            _ => slot,
        };
    }

    /// <summary>A source in words, for a place: "Apertura champions", "Cup winners", "5th".</summary>
    static string Describe(PlaceSource s, int place) => s.Kind switch
    {
        SourceKinds.Champion => "Champions",
        SourceKinds.Tournament => $"{s.Tournament} {(s.Result == PlaceResults.RunnerUp ? "runners-up" : "champions")}",
        SourceKinds.Cup => s.Result is PlaceResults.RunnerUp or PlaceResults.Loser ? "Cup runners-up" : "Cup winners",
        SourceKinds.Playoff => s.Result is PlaceResults.Loser or PlaceResults.RunnerUp ? "Play-off losers" : "Play-off winners",
        SourceKinds.Competition => $"{s.Competition} winners",
        _ when place > 0 => Ordinal(place),
        SourceKinds.Table => Ordinal(s.Place ?? 1),
        _ => "Best not yet in",
    };

    /// <summary>
    /// The position on the top league's final table a place name stands for, by the country's rule
    /// or the body's, or whether it goes to the best club not in yet, which falls just below every
    /// place already handed out. A cup's, a tournament's or a play-off's place has no position.
    /// </summary>
    static (int? At, bool Next) Meaning(BodyStructure body, CountryContinental? own, string slot)
    {
        var (source, _, _, _) = SourceOf(body, own, slot);
        var plain = source.League == null && source.Table is null or "final" or "aggregate";
        if (!plain) return (null, false);
        return source.Kind switch
        {
            SourceKinds.Table => (source.Place ?? 1, false),
            SourceKinds.Champion => (1, false),
            // only a run of the league's places by another name has a row to mark: S1 to S6,
            // LMX1, MLS3. "Liga MX clubs" or "ranking" are places of another kind
            SourceKinds.Best => (null, own?.Places.Any(r => r.Slots.Contains(slot)) == true || TakesNextFree(slot)),
            _ => (null, false),
        };
    }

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
        foreach (var (body, competition) in PlaceCompetitions().Where(x => x.Competition.Kind == "club"))
        {
            if (competition.Entry.Members.FirstOrDefault(m => m.Code == code) is { Only.Count: 0 }) continue;
            var own = OwnRules(league.Country, body.Id);
            foreach (var row in competition.Entry.Rows.Where(r => r.Edition == null))
            {
                if (!Covers(body, competition, row, code)) continue;
                var only = competition.Entry.Members.FirstOrDefault(m => m.Code == code)?.Only;
                var free = new List<SlotPlace>();
                foreach (var place in row.Places)
                {
                    if (only != null && !only.Contains(place.Slot)) continue;
                    var (at0, next) = Meaning(body, own, place.Slot);
                    if (at0 is not { } first)
                    {
                        if (next) free.Add(place);
                        continue;
                    }
                    for (var n = 0; n < Math.Max(1, place.Count); n++) Mark(first + n, place);
                }
                // a place that goes to the best club not in yet — the Sudamericana's S1 to S6 —
                // falls just below every place already handed out: the body's senior competition
                // is entered first (CareerGame.Continental, BeginEdition), so Argentina's 7th to
                // 12th go to the Sudamericana once the Libertadores has its first six
                foreach (var place in free)
                    for (var n = 0; n < Math.Max(1, place.Count); n++)
                        Mark(marks.Keys.DefaultIfEmpty(0).Max() + 1, place);

                void Mark(int at, SlotPlace place)
                {
                    var stage = competition.Stages.FirstOrDefault(s => s.Id == place.Stage);
                    var short0 = competition.Short.Length > 0 ? competition.Short : competition.Name;
                    var stageName = stage?.Name ?? place.Stage;
                    marks.TryAdd(at, new PlaceMark(at, competition.Name, short0, stageName,
                        $"{competition.Name} {stageName.ToLowerInvariant()}", competition.Id));
                }
            }
            // the places a body hands out by a rule rather than by rank — UEFA's European
            // Performance Spots, which go to the best associations of the season before. The club
            // is the best one not already in this competition, so on a table the place falls to
            // the position just below the ones this competition has taken (CareerGame.Continental,
            // BeginEdition, which hands them out the same way).
            foreach (var extra in competition.Entry.Extra)
            {
                if (extra.Count < 1 || extra.From is { Length: > 0 }) continue;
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
    /// <param name="now">By the ranking as it stands today, which is what the rankings screen shows
    /// beside each rank, rather than the one the next edition is filled from.</param>
    bool Covers(BodyStructure body, CompetitionDef competition, AccessRow row, string code, bool now = false)
    {
        if (row.Members.Count > 0) return row.Members.Contains(code, StringComparer.OrdinalIgnoreCase);
        if (row.Ranks.Count == 0) return false;
        var order = LiveOrder(body, competition.Entry.Ranking, row.Region, now);
        var rank = order.FindIndex(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) + 1;
        if (rank == 0) return false;
        var from = Math.Max(1, row.Ranks[0]);
        var to = row.Ranks.Count > 1 ? row.Ranks[^1] : from;
        return rank >= from && rank <= to;
    }

    /// <summary>
    /// Whether a slot goes to the best club of the league not in yet, which is how the draw reads
    /// any slot that is neither a league place nor a cup winner's (CareerGame.Continental, ClubForSlot).
    /// </summary>
    /// <remarks>
    /// Only a slot that is a run of the league's places by another name — S1 to S6, LMX1, MLS3,
    /// CPL2 — has a position on the table. "Host club", "ranking" or "Liga MX clubs" are places
    /// of another kind, and a table has no row to mark them on.
    /// </remarks>
    static bool TakesNextFree(string slot) =>
        LeaguePlace(slot) == null && System.Text.RegularExpressions.Regex.IsMatch(slot, "^[A-Z]{1,4}[0-9]+$");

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
