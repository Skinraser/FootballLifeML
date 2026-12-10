using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// What each place of a league's table is worth, beyond the continental places of
// CareerGame.Qualification: the ones that go up, the ones that play off for it, the ones that go
// down, and — where a season splits — the group each run of places carries into.

public sealed partial class CareerGame
{
    /// <summary>
    /// The group that finally settles a league's places when its file does not name one, and how
    /// far down the table it settles: the group of the last stage that takes the table from 1st
    /// place, since the title and the continental places are decided there. Such a group's own
    /// table is numbered from 1 like the league's, so a place inside it means the same on both.
    /// </summary>
    /// <summary>
    /// Which group of the last stage settles each place of the league's table: the one whose own
    /// run of places covers it. A split into a championship group and a relegation group settles
    /// its top half in the first and its bottom half in the second, so that is where each of
    /// their places is marked — relegation at the foot of the relegation group, not at the foot
    /// of the table of the phase before it. A place no group covers is settled by the table the
    /// club last played on: Albania's 5th to 10th play no further round.
    /// </summary>
    static Dictionary<int, (string Name, int First)> DecidingGroups(List<SeasonStage> stages)
    {
        var by = new Dictionary<int, (string, int)>();
        if (stages.Count < 2) return by;
        foreach (var g in stages[^1].Groups.Where(g => g.Name.Trim().Length > 0))
        foreach (var own in g.From.Where(e => e.League == null && e.Group == null))
        {
            if (own.Places is not [var from, var to] || from < 1 || to < from) continue;
            for (var at = from; at <= to; at++) by.TryAdd(at, (g.Name, from));
        }
        return by;
    }

    /// <summary>
    /// Where each place of a league is finally settled: the group of the last stage whose own run
    /// of places covers it, and the position that place takes on that group's table (numbered
    /// from its own first row, so the 1st of a championship group holding 1st to 6th is its 1st).
    /// A league that does not split settles every place on its own table, so a place is itself
    /// with no group.
    /// <para>
    /// Shared, because a place has to mean the same wherever the mark comes from: the league's
    /// own file, or a season already played and replayed out of its outcome.
    /// </para>
    /// </summary>
    static Func<int, (int At, string? Group)> SettlesPlaces(LeagueStructure league)
    {
        var byPlace = DecidingGroups(SeasonStages.Of(league));
        var named = league.PlacesGroup is { Length: > 0 } says ? says : null;
        return place => byPlace.TryGetValue(place, out var g) ? (place - g.First + 1, g.Name)
            : named != null ? (place, named)
            : (place, null);
    }

    /// <summary>The kinds of place a table marks, beyond a continental competition's own id.</summary>
    public static class PlaceKinds
    {
        public const string Promotion = "promotion";
        public const string Playoff = "playoff";
        public const string Relegation = "relegation";
        public const string Group = "group";
    }

    /// <summary>
    /// Everything a league's places lead to: Europe, Asia or Africa first, then promotion, the
    /// play-offs, relegation, and the groups a split season divides into. A place can lead to more
    /// than one thing at once — Moldova's 7th and 8th go down and play the division below's first
    /// phase group — so a position may carry several marks, continental ones first.
    /// <para>
    /// Every mark belongs to the table that settles the place, and none of them changes as the
    /// season goes on. A season that splits is read in two: its opening phase's table says which
    /// group each place carries into, and goes on saying it for as long as that table can be
    /// opened; the places the groups finally settle are marked on the group that settles them, so
    /// Europe sits at the top of the championship group. A place no group reaches — Albania's 5th
    /// to 10th, who play no further round — is settled by the table they last played on, which is
    /// the opening phase's own.
    /// </para>
    /// </summary>
    public List<PlaceMark> TablePlaces(string leagueStructureId)
    {
        var marks = QualificationPlaces(leagueStructureId);
        // a play-off for the last place the ranking gives off the table takes that place: it is
        // won in the play-off, not by finishing there, so the table does not mark it
        var playedOff = WorldLeagues().FirstOrDefault(l => l.League.Id == leagueStructureId)?.Country.Leagues
            .SelectMany(l => l.Playoffs).Count(p => p.For == PlayoffPurposes.Continental && p.Takes == PlayoffTakes.Last) ?? 0;
        foreach (var last in marks.OrderByDescending(m => m.Position).Take(playedOff).ToList()) marks.Remove(last);
        // the lowest place the confederations take straight off the table: a continental play-off
        // that takes the best clubs left over starts just below it
        var lowestContinental = marks.Select(m => m.Position).DefaultIfEmpty(0).Max();
        if (WorldLeagues().FirstOrDefault(l => l.League.Id == leagueStructureId) is not { } league) return marks;
        var stages = SeasonStages.Of(league.League);
        // where a season ends in groups, its final places belong to the group that decides them
        // and not to the table of the phase before: Europe is won in Moldova's championship
        // group, so the regular season's table says only which group each place carries into.
        // The file names that group (PlacesGroup); without one the league's own table decides.
        // a league that does not name it has the group deciding each place read off its own shape
        var country = league.Country;
        var clubs = Math.Max(1, league.League.Clubs);

        // The marks never change as the season goes on. The opening phase's table says which
        // group each place carries into, for as long as that table is worth looking at, and the
        // places the groups finally settle are marked on the group that settles them. Before,
        // this read from how far the season had got: the regular phase's own table lost its
        // marks the day the split happened and took on the final ones instead, so a table you
        // could still open said something different every time you did.
        // where a place is settled, and what it is called there. A group's table is numbered from
        // its own first row, so the fourth of a relegation group holding 5th to 8th is marked 4th
        // on it — the same club, counted the way the table it appears on counts.
        var settles = SettlesPlaces(league.League);
        (int At, string? Group) Settled(int place) => settles(place);

        marks = marks.Select(m => { var at = settles(m.Position); return m with { Position = at.At, Group = at.Group }; }).ToList();
        var list = new List<PlaceMark>(marks);

        // a row that names no group of its own is read from whichever table decides its place
        foreach (var m in league.League.Promotion.Where(m => m.Group == null))
            AddDecided(m.Places, PlaceKinds.Promotion, "Promoted", $"Promotion to {NameOf(m.To)}", NameOf(m.To));
        foreach (var p in league.League.Playoffs.Where(p => p.Group == null))
            AddDecided(p.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p), NameOf(p.To), WayOf(p));
        foreach (var p in league.League.Playoffs.Where(p => p.For == PlayoffPurposes.Continental && p.Places.Count == 0))
        {
            var best = (p.Best ?? 0) + p.Stages.SelectMany(st => st.From).Sum(f => f.Best ?? 0);
            if (best > 0) AddDecided([lowestContinental + 1, lowestContinental + best], PlaceKinds.Playoff, "Play-off", PlayoffLabel(p), null);
        }
        foreach (var m in league.League.Relegation.Where(m => m.Group == null))
            AddDecided(m.Places, PlaceKinds.Relegation, "Relegated", $"Relegation to {NameOf(m.To)}", NameOf(m.To));
        // the rows that read one group's table belong to that group's table, whichever stage the
        // season is in: Liga 1's Relegation Group sends its 8th down. A row that names another
        // league (In) is read off that league's group, not this one's: Liga 1 goes up as the
        // first of the Super Liga's relegation group, which is the Super Liga's table to mark —
        // and the two are different tables even where they are named almost alike
        bool Here(string? inLeague) => inLeague == null || inLeague == league.League.Id;
        foreach (var m in league.League.Promotion.Where(m => m.Group != null && Here(m.In)))
            Add(m.Places, PlaceKinds.Promotion, "Promoted", $"Promotion to {NameOf(m.To)}", m.Group, NameOf(m.To));
        foreach (var p in league.League.Playoffs.Where(p => p.Group != null && Here(p.In)))
            Add(p.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p), p.Group, NameOf(p.To), WayOf(p));
        foreach (var m in league.League.Relegation.Where(m => m.Group != null && Here(m.In)))
            Add(m.Places, PlaceKinds.Relegation, "Relegated", $"Relegation to {NameOf(m.To)}", m.Group, NameOf(m.To));
        // the further runs of places a bracket draws on: the Torneo Federal A's championship
        // knockout takes the best four of each of its two second-stage groups, and the second
        // group's table said nothing because only the first was named on the play-off itself
        foreach (var p in league.League.Playoffs)
        foreach (var j in p.Join.Where(j => j.League == null || j.League == league.League.Id))
            if (j.Group != null) Add(j.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p), j.Group, NameOf(p.To), WayOf(p));
            else AddDecided(j.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p), NameOf(p.To), WayOf(p));
        // a play-off of another league against one of this league's places: Liga 2's runner-up
        // plays Liga 1's Relegation Group 7th for its place. One that names a group belongs to
        // that group's table whichever stage the season is in; one that names none means a place
        // in the final table, and that place does not exist until the league has split — the 8th
        // of a season still in its regular phase is not the 8th that plays to keep its place.
        foreach (var other in country.Leagues.Where(l => l.Id != league.League.Id))
        foreach (var p in other.Playoffs.Where(p => p.Against is { } a && a.League == league.League.Id))
        {
            var (on, group) = Settled(p.Against!.Place);
            Add([p.Against.Group != null ? p.Against.Place : on], PlaceKinds.Playoff, "Play-off",
                $"Relegation play-off to keep its place, against {other.Name}'s {Places(p.Places)}",
                p.Against.Group ?? group, other.Name, PlayoffWays.Down);
        }

        // a group of this league that another league's rules read: Liga 1's promotion is the
        // first of the Super Liga's relegation group, so that group's table is where the mark
        // belongs, even though the rule is written in Liga 1's file
        foreach (var other in country.Leagues.Where(l => l.Id != league.League.Id))
        {
            foreach (var m in other.Promotion.Where(m => m.In == league.League.Id && m.Group != null))
                Add(m.Places, PlaceKinds.Promotion, "Promoted", $"Promotion to {NameOf(m.To)}", m.Group, NameOf(m.To));
            foreach (var m in other.Relegation.Where(m => m.In == league.League.Id && m.Group != null))
                Add(m.Places, PlaceKinds.Relegation, "Relegated", $"Relegation to {NameOf(m.To)}", m.Group, NameOf(m.To));
            foreach (var p in other.Playoffs.Where(p => p.In == league.League.Id && p.Group != null))
                Add(p.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p), p.Group, NameOf(p.To), WayOf(p));
            // the places this league sends into another league's bracket: the Bundesliga's 16th
            // in the 2. Bundesliga's promotion play-off, written as a join in the lower file
            foreach (var p in other.Playoffs)
            foreach (var j in p.Join.Where(j => j.League == league.League.Id))
                if (j.Group != null) Add(j.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p, other.Id), j.Group, NameOf(p.To), WayOf(p));
                else AddDecided(j.Places, PlaceKinds.Playoff, "Play-off", PlayoffLabel(p, other.Id), NameOf(p.To), WayOf(p));
        }

        // what the opening phase's places are worth: which group each of them carries into. It is
        // all they decide, so it is what its table says — whether the season is written as a
        // split or as stages, both of which read as stages here.
        // A league that names the group deciding it keeps these marks all season, because its
        // opening phase's table stays worth looking at; one that does not is read as before, and
        // loses them once the groups have become the table.
        if (stages.Count > 1)
        {
            var opening = SeasonStages.PhaseOf(stages[0], stages[0].Groups[0], firstStage: true);
            // a run of places is read off the group of the stage before that it names, or off
            // the league's own table where it names none. Moldova's Liga 1 opens in two groups,
            // and each of them sends its own places on: marking both on the first of them left
            // the other looking as though its season simply stopped.
            foreach (var stage in stages.Skip(1))
            foreach (var next in stage.Groups)
            foreach (var e in next.From.Where(e => e.League == null))
                Add(e.Places, PlaceKinds.Group, next.Name, $"{next.Name} after the split", e.Group ?? opening);
            // the places this league sends into another league's group, which is how Moldova's
            // Liga 1 comes to play four clubs in the Super Liga's relegation group
            foreach (var other in country.Leagues.Where(l => l.Id != league.League.Id))
            {
                var theirs = SeasonStages.Of(other);
                foreach (var stage in theirs.Skip(1))
                foreach (var theirGroup in stage.Groups)
                foreach (var e in theirGroup.From.Where(e => e.League == league.League.Id))
                    Add(e.Places, PlaceKinds.Group, theirGroup.Name, $"{theirGroup.Name} of {other.Name}",
                        e.Group ?? opening);
            }
        }

        return list.OrderBy(m => m.Position).ToList();

        // the same, but each place marked on the table that settles it rather than all on one
        void AddDecided(List<int> places, string kind, string name, string label, string? to, string? way = null)
        {
            var from = places.Count > 0 ? places[0] : 0;
            if (from < 1) return;
            var last = Math.Min(clubs, places.Count > 1 ? places[^1] : from);
            for (var at = from; at <= last; at++)
            {
                var (on, group) = Settled(at);
                Add([on, on], kind, name, label, group, to, way);
            }
        }

        void Add(List<int> places, string kind, string name, string label, string? group = null, string? to = null,
                 string? way = null)
        {
            var from = places.Count > 0 ? places[0] : 0;
            if (from < 1) return;
            var last = Math.Min(clubs, places.Count > 1 ? places[^1] : from);
            for (var at = from; at <= last; at++)
                if (!list.Any(m => m.Position == at && m.Kind == kind && m.Group == group))
                    list.Add(new PlaceMark(at, to ?? name, name, "", label, kind, group, way));
        }

        // Which way a play-off moves this table's clubs. Every play-off between divisions is
        // written in the lower league's file as a promotion play-off, yet the clubs the higher
        // league sends into it (its 16th, through a join) play to keep their place. So the way is
        // read from where the play-off leads, compared with this league: a place in a division
        // above is promotion; a place in this division, or one below, is keeping it.
        string? WayOf(Playoff p)
        {
            if (p.For == PlayoffPurposes.Continental || p.To.Length == 0) return null;
            if (LevelOf(p.To) is { } to)
                return to < league.League.Level ? PlayoffWays.Up : PlayoffWays.Down;
            return p.For == PlayoffPurposes.Relegation ? PlayoffWays.Down : PlayoffWays.Up;
        }

        int? LevelOf(string id) =>
            country.Leagues.FirstOrDefault(l => l.Id == id)?.Level
            ?? country.Groups.FirstOrDefault(g => g.Id == id)?.Level;

        // "Promotion play-off for a place in Liga 1, against Liga 1's Relegation Group 7th"
        string PlayoffLabel(Playoff p, string? owner = null)
        {
            if (p.For == PlayoffPurposes.Continental) return "Play-off for a continental place";
            var way = WayOf(p);
            var what = way == PlayoffWays.Down ? "Relegation play-off" : "Promotion play-off";
            var label = p.To.Length == 0 ? what
                : way == PlayoffWays.Down && p.To == league.League.Id ? $"{what} to keep its place in {NameOf(p.To)}"
                : $"{what} for a place in {NameOf(p.To)}";
            if (p.Against is { } a)
                label += $", against {NameOf(a.League)}'s {(a.Group is { Length: > 0 } g ? g + " " : "")}{Ordinal(a.Place)}";
            // a bracket two leagues side by side share: the Regionalliga Nord's champion plays the
            // Bayern champion, and each table names the other side ("against Regionalliga Bayern's 1st")
            if (p.Join.Any(j => j.League is { Length: > 0 } x && x != (owner ?? league.League.Id)))
            {
                var sides = p.Join.Where(j => j.League is { Length: > 0 }).Select(j => (League: j.League!, j.Places))
                    .Prepend((League: owner ?? league.League.Id, p.Places))
                    .Where(x => x.League != league.League.Id)
                    .Select(x => $"{NameOf(x.League)}'s {Places(x.Places)}");
                label += $", against {string.Join(" and ", sides)}";
            }
            return label;
        }

        // "2nd", "3rd to 6th"
        static string Places(List<int> places) =>
            places.Count == 0 ? "" : places.Count == 1 || places[0] == places[^1] ? Ordinal(places[0]) : $"{Ordinal(places[0])} to {Ordinal(places[^1])}";

        // a movement row names a league, or the group of parallel leagues at that level
        string NameOf(string id) =>
            country.Leagues.FirstOrDefault(l => l.Id == id)?.Name
            ?? (country.Groups.Any(g => g.Id == id)
                ? string.Join(" / ", country.Groups.First(g => g.Id == id).Leagues
                    .Select(l => country.Leagues.FirstOrDefault(x => x.Id == l)?.Name ?? l))
                : id);
    }


    /// <summary>
    /// What a league's places meant in the season given. Promotion, the play-offs and relegation
    /// come from the league's own file and are the same every year, so a season already played
    /// keeps them. Where it leads in Europe, Asia or Africa does change from year to year, so a
    /// finished season shows the clubs a confederation really took rather than today's rules.
    /// </summary>
    public List<PlaceMark> TablePlaces(string leagueStructureId, int? season) =>
        PassOverReserves(leagueStructureId, RuledPlaces(leagueStructureId, season), season);

    /// <summary>The places as the league's rules write them, before any of them passes a club over.</summary>
    List<PlaceMark> RuledPlaces(string leagueStructureId, int? season)
    {
        var marks = TablePlaces(leagueStructureId);
        var c = Current;
        if (c == null || season == null || season == c.SeasonYear) return marks;
        if (WorldLeagueOf(leagueStructureId, season) is not { } league) return marks;
        // the structure's own places stand; the continental ones are replaced by what happened
        var structural = marks.Where(m => m.Kind is PlaceKinds.Promotion or PlaceKinds.Playoff
                                                 or PlaceKinds.Relegation or PlaceKinds.Group);
        // a place a confederation really took is still a place of this league, so it is settled
        // on the same table the league's own marks are: Europe at the top of the championship
        // group, not on the regular phase that only decided who went into which group
        var settles = WorldLeagues().FirstOrDefault(l => l.League.Id == leagueStructureId) is { } structure
            ? SettlesPlaces(structure.League)
            : _ => (0, null);
        var played = SeasonOutcome(league.CompetitionId, season).Rows
            .Where(r => r.Kind == OutcomeKinds.Continental && r.Position is > 0)
            .Select(r =>
            {
                var at = settles(r.Position!.Value);
                return new PlaceMark(at.At, r.Label, r.Label, r.Detail ?? "", r.Label, r.Label, at.Group);
            })
            .DistinctBy(m => (m.Position, m.Label, m.Group));
        return [.. played, .. structural];
    }

    /// <summary>
    /// The places that lead up, marked on the clubs that will really take them. A reserve side
    /// cannot go up into the league its first team plays in, so its promotion place — or its
    /// place in a promotion play-off — passes to the next club down the table, as the season's
    /// moves pass it (Places, PromotesTo). The marks follow: the club that goes up in its stead
    /// is the one coloured, and the reserve side keeps no mark at all.
    /// <para>
    /// Read on the clubs' leagues today, so it is done for the season being played; a season
    /// already played keeps the marks its rules wrote, since its clubs have moved on since.
    /// </para>
    /// </summary>
    List<PlaceMark> PassOverReserves(string leagueStructureId, List<PlaceMark> marks, int? season)
    {
        if (Parents().Count == 0 || marks.Count == 0) return marks;
        if (WorldLeagues().FirstOrDefault(l => l.League.Id == leagueStructureId) is not { } league) return marks;
        var now = WorldSeasonNow(leagueStructureId);
        if (season is { } asked && asked != now) return marks;

        var inCountry = WorldLeagues().Where(l => l.CountryCode == league.CountryCode).ToList();
        long? Into(PlaceMark m) => inCountry.FirstOrDefault(l => l.Name == m.Competition || l.League.Name == m.Competition)?.CompetitionId;
        static bool LeadsUp(PlaceMark m) =>
            m.Kind == PlaceKinds.Promotion || (m.Kind == PlaceKinds.Playoff && m.Way == PlayoffWays.Up);

        var result = marks.Where(m => !LeadsUp(m)).ToList();
        // each table the marks are read on: the league's own, or a group of it
        foreach (var onTable in marks.Where(LeadsUp).GroupBy(m => m.Group))
        {
            var table = Table(league.CompetitionId, phase: onTable.Key, season: now).Select(r => r.ClubId).ToList();
            var taken = new HashSet<long>();
            // promotion first, then the play-offs: a club that goes up straight is not in the play-off
            foreach (var run in onTable.OrderBy(m => m.Kind == PlaceKinds.Promotion ? 0 : 1)
                         .GroupBy(m => (m.Kind, m.Competition)))
            {
                var ruled = run.OrderBy(m => m.Position).ToList();
                var into = Into(ruled[0]);
                var at = ruled[0].Position;
                foreach (var m in ruled)
                {
                    at = Math.Max(at, m.Position);
                    // down the table to the first club that may go where the place leads
                    while (at <= table.Count && (taken.Contains(table[at - 1])
                                                 || (into is { } c && !MayJoin(table[at - 1], c)))) at++;
                    if (at > table.Count) { result.Add(m); continue; }
                    taken.Add(table[at - 1]);
                    result.Add(m with { Position = at });
                    at++;
                }
            }
        }
        return result.OrderBy(m => m.Position).ToList();
    }

    /// <summary>The same for your own league, whichever country you are managing in.</summary>
    public List<PlaceMark> TablePlaces()
    {
        var competition = Current?.CompetitionId;
        if (competition == null) return [];
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition);
        return league == null ? [] : TableMarks(league.League.Id, null, null);
    }

    /// <summary>
    /// The marks of the table being shown. A league played in tournaments has a table for each
    /// tournament and one for the season, and they lead to different things:
    /// <list type="bullet">
    /// <item>a tournament's table leads into its own knockout — the best eight of each zone of
    /// the Liga Profesional's Apertura — or, where the tournaments' winners meet for the title
    /// (Uruguay), its first place leads there. Nothing the season's table settles is marked on it.</item>
    /// <item>the season's table settles the continental places and relegation, but only once every
    /// tournament has been played and every title play-off won: until then nothing on it is decided,
    /// and it shows nothing.</item>
    /// </list>
    /// Any other league's table is marked as <see cref="TablePlaces(string, int?)"/> has it.
    /// </summary>
    public List<PlaceMark> TableMarks(string leagueStructureId, string? phase, int? season)
    {
        var l = WorldLeagues().FirstOrDefault(x => x.League.Id == leagueStructureId);
        if (l?.League.Phases is not { Kind: PhaseKinds.Tournaments, Tournaments.Count: > 0 } phases)
            return TablePlaces(leagueStructureId, season);
        var year = season ?? SeasonNow(l);
        if (phase == null) return SeasonDecided(l, year) ? TablePlaces(leagueStructureId, season) : [];
        var tournament = phases.Tournaments.FirstOrDefault(t => t.Name == phase);
        // a zone or a phase of another kind keeps the marks it always had
        return tournament == null ? TablePlaces(leagueStructureId, season) : TournamentMarks(l, tournament);
    }

    /// <summary>The places of a tournament's table that go on into what decides its champion, in each zone where it has them.</summary>
    static List<PlaceMark> TournamentMarks(WorldLeague l, SeasonTournament t)
    {
        var zones = TournamentZones.Of(l.League);
        var groups = zones.Count >= 2 ? zones.Select(z => (string?)z).ToList() : [null];
        if (t.Playoff is { From: ChampionEntry.Table, Places.Count: > 0 } po)
        {
            var from = po.Places[0];
            var to = po.Places.Count > 1 ? po.Places[^1] : from;
            var name = po.Name.Trim().Length > 0 ? po.Name.Trim() : $"{t.Name} knockout";
            return groups.SelectMany(g => Enumerable.Range(from, Math.Max(0, to - from + 1))
                    .Select(p => new PlaceMark(p, name, "Knockout", "", $"Into the {name}", PlaceKinds.Playoff, g)))
                .ToList();
        }
        // the tournament's winner goes into the season's final against the other's
        if (t.Playoff == null && l.League.Champion is { From: ChampionEntry.Winners } final)
        {
            var name = final.Name.Trim().Length > 0 ? final.Name.Trim() : "Championship play-off";
            return groups.Select(g => new PlaceMark(1, name, "Final", "", $"Into the {name}", PlaceKinds.Playoff, g)).ToList();
        }
        return [];
    }

    /// <summary>
    /// Whether a season played in tournaments has been decided: every match played, and every
    /// knockout that crowns a champion won.
    /// </summary>
    bool SeasonDecided(WorldLeague l, int season)
    {
        var (laid, unplayed) = _conn.Rows<(long Laid, long Unplayed)>("""
            SELECT count(*), count(*) - count(home_goals) FROM fixture WHERE season = @season AND competition_id = @id
            """, new { season, id = l.CompetitionId }).First();
        if (laid == 0 || unplayed > 0) return false;
        return TitlePlayoffs().Where(t => t.League.CompetitionId == l.CompetitionId).All(t => TitleWinner(t, season) != null);
    }
}
