using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The rest of the world's season. Every league is played the way your own is, match by match and
// player by player through the match engine; only the days differ. The fixtures come from the
// country structure files: each league's clubs meet as often as its file says, on matchdays
// spread over its own first and last match date.

public sealed partial class CareerGame
{
    /// <summary>A league of the database matched to the league of a country's structure file.</summary>
    internal sealed record WorldLeague(long CompetitionId, string Name, long NationId, int CountryCode, LeagueStructure League, CountryStructure Country);

    List<WorldLeague>? _worldLeagues;

    /// <summary>
    /// Every league of the database that a structure file describes, so the career knows how it is
    /// played. Without the structure files (a career run from tests, say) there are none and only
    /// your own league is played.
    /// </summary>
    internal List<WorldLeague> WorldLeagues()
    {
        if (_worldLeagues != null) return _worldLeagues;
        if (_structuresDir == null || !Directory.Exists(_structuresDir)) return _worldLeagues = [];
        var countries = new StructureStore(_structuresDir).LoadAllShared().Select(f => f.Structure).ToList();
        var bySource = new Dictionary<(int Country, string Source), (LeagueStructure League, CountryStructure Country)>();
        foreach (var c in countries)
        foreach (var l in c.Leagues)
        foreach (var src in l.Source)
            bySource[(c.Country, src)] = (l, c);
        // the name in the data is what a structure file points at; the name a competition carries
        // is the one it is shown under, which the database app may have changed
        _worldLeagues = _conn.Rows<(long Id, string Name, string? Source, long NationId, long GameId)>("""
            SELECT c.id, c.name, c.source_name, c.nation_id, n.game_id FROM competition c JOIN nation n ON n.id = c.nation_id
            """)
            .Select(c => bySource.TryGetValue(((int)c.GameId, c.Source ?? c.Name), out var m)
                ? new WorldLeague(c.Id, c.Name, c.NationId, (int)c.GameId, m.League, m.Country)
                : null)
            .OfType<WorldLeague>()
            // a league the data keeps as several competitions is one league here, played in one
            // competition: Moldova's Liga 1 is twelve clubs whose first phase is two groups, and
            // the file has those groups as competitions of their own (MergeSourceLeagues)
            .GroupBy(l => (l.CountryCode, l.League.Id))
            .Select(g => g.OrderBy(l => l.League.Source.IndexOf(SourceOf(l)) is var at && at < 0 ? int.MaxValue : at).First())
            .ToList();
        return _worldLeagues;
    }

    /// <summary>The name a competition has in the source data, which is what a structure file names.</summary>
    string SourceOf(WorldLeague league) =>
        _conn.ExecuteScalar<string?>("SELECT coalesce(source_name, name) FROM competition WHERE id = @id",
                                     new { id = league.CompetitionId }) ?? league.Name;

    /// <summary>
    /// Brings a league the data keeps as several competitions together into one. Moldova's Liga 1
    /// is one league of twelve whose first phase is two groups of six, and the game file has those
    /// groups as two competitions; its clubs all play in the first of them, which takes the
    /// league's own name. Done once, as a career begins, so everything after it sees one league.
    /// </summary>
    internal void MergeSourceLeagues()
    {
        if (_structuresDir == null || !Directory.Exists(_structuresDir)) return;
        foreach (var country in new StructureStore(_structuresDir).LoadAllShared().Select(f => f.Structure))
        foreach (var league in country.Leagues.Where(l => l.Source.Count > 1))
        {
            var ids = league.Source
                .Select(src => _conn.ExecuteScalar<long?>("""
                    SELECT c.id FROM competition c JOIN nation n ON n.id = c.nation_id
                    WHERE n.game_id = @game AND coalesce(c.source_name, c.name) = @src
                    """, new { game = country.Country, src }))
                .OfType<long>()
                .ToList();
            if (ids.Count < 2) continue;
            var into = ids[0];
            var rest = ids.Skip(1).ToList();
            using var tx = _conn.BeginTransaction();
            _conn.Execute("UPDATE club SET competition_id = @into WHERE competition_id IN @rest", new { into, rest }, tx);
            _conn.Execute("UPDATE competition SET name = @name WHERE id = @into", new { name = league.Name, into }, tx);
            tx.Commit();
        }
        _worldLeagues = null;
    }

    /// <summary>
    /// A league named by another of the same country: a movement row's target, a play-off's
    /// opponent, a group's joining clubs. Ids are unique across the world, but a reference only
    /// ever means a league of its own country, which is where it is looked for.
    /// </summary>
    internal WorldLeague? LeagueIn(WorldLeague of, string? id) =>
        id == null ? null : WorldLeagues().FirstOrDefault(l => l.CountryCode == of.CountryCode && l.League.Id == id);

    /// <summary>The structure season the files were written for, so a later career shifts their dates by whole years.</summary>
    /// <summary>
    /// The whole years between the season a country's file describes and the season being played.
    /// It is read per country, because the files do not all describe the same year: England's
    /// season starts in July 2026 and Norway's in January 2027, and both describe the football of
    /// the same moment. A career beginning on 1 July 2026 is already four months into Norway's
    /// 2026, so Norway's first season is that one — laid out from March 2026, with the matches
    /// behind the career's first day played on the way in — and not the 2027 one, which used to
    /// leave Norway, Sweden and Brazil idle until the following spring with an empty table.
    /// </summary>
    int ShiftFor(CountryStructure country, int season) =>
        WorldCalendar.BaseSeason(country) is { } file ? season - file : 0;

    // ---- the season's fixtures ----

    /// <summary>
    /// Lays out every league of the world but your own, which <see cref="BeginSeason"/> has
    /// already done. A league with fewer than two clubs that have players is left out.
    /// </summary>
    void BeginWorldSeason(int season, SqliteTransaction tx)
    {
        var leagues = WorldLeagues();
        if (leagues.Count == 0) return;
        var c = Require();
        var clubs = _conn.Rows<(long Club, long Competition)>("""
            SELECT id, competition_id FROM club WHERE competition_id IS NOT NULL AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = club.id)
            """)
            .GroupBy(x => x.Competition).ToDictionary(g => g.Key, g => g.Select(x => x.Club).ToList());

        // a league that settled on its own date has already been given its next season
        // a cup tie's fixture belongs to no competition, and reading its null as a league id
        // throws rather than saying so (CareerGame.Seasons does the same)
        var laid = _conn.Rows<long>(
                "SELECT DISTINCT competition_id FROM fixture WHERE season = @season AND competition_id IS NOT NULL", new { season })
            .ToHashSet();
        // a league still playing last season gets this one when its country has settled that one
        // and its clubs have moved (SettleCountryIfDone): laid out now, it would be laid out with
        // last season's clubs
        var stillPlaying = LeaguesStillPlaying(season - 1, c.Date);
        var rows = new List<object>();
        foreach (var league in leagues.Where(l => l.CompetitionId != c.CompetitionId && !laid.Contains(l.CompetitionId)
                                                  && !stillPlaying.Contains(l.CompetitionId)))
        {
            var members = clubs.GetValueOrDefault(league.CompetitionId) ?? [];
            if (members.Count < 2) continue;
            var rng = Seeded.Rng(c.Seed, 31, league.CompetitionId * 100 + season);
            OpenCompetitionSeason(league, season, tx);
            foreach (var (phase, f) in LeagueSeason(league, members, ShiftFor(league.Country, season), rng, season))
                rows.Add(new
                {
                    season, competitionId = league.CompetitionId, f.Round, date = Iso(f.Date), home = f.Home, away = f.Away, phase,
                });
        }
        _conn.Execute("""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, phase)
            VALUES (@season, @competitionId, @Round, @date, @home, @away, @phase)
            """, rows, tx);
    }

    /// <summary>
    /// Your own league's season, by the rules of its structure file: its clubs meeting as often as
    /// the file says, on its own match days. Null when no file describes it, which leaves the
    /// career to lay it out itself.
    /// </summary>
    internal List<(string? Phase, PlannedFixture Fixture)>? YourLeagueFixtures(int season, List<long> clubs, Random rng)
    {
        var c = Require();
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == c.CompetitionId);
        if (league == null || clubs.Count < 2) return null;
        var season_ = LeagueSeason(league, clubs, ShiftFor(league.Country, season), rng, season);
        return season_.Count == 0 ? null : season_;
    }

    /// <summary>
    /// A league's season as its file has it. Usually one round robin over the whole year; a league
    /// played in tournaments (an Apertura and a Clausura over the same clubs) gets one round robin
    /// for each, over its own dates, and each is named on its matches so it can be read apart.
    /// </summary>
    internal List<(string? Phase, PlannedFixture Fixture)> LeagueSeason(WorldLeague league, List<long> clubs, int shift, Random rng, int season)
    {
        var list = new List<(string?, PlannedFixture)>();
        if (league.League.Phases is { Kind: PhaseKinds.Tournaments, Tournaments.Count: > 0 } phases)
        {
            // the zones are drawn once and kept for the whole season, as the Liga Profesional's are
            if (TournamentZones.Of(league.League) is { Count: >= 2 } zoneNames)
                return ZonedTournaments(league, phases, zoneNames, clubs, shift, rng, season);
            foreach (var t in phases.Tournaments)
            {
                var first = ParseDate(t.Dates.First);
                var last = ParseDate(t.Dates.Last);
                if (first == null) continue;
                var meetings = Math.Max(1, t.Rounds);
                var rounds = (clubs.Count % 2 == 0 ? clubs.Count - 1 : clubs.Count) * meetings;
                var (from, to) = TournamentDates(league, first.Value, last ?? first.Value, shift, season);
                var dates = FixtureGenerator.Spread(from, to, rounds, ClosedDays());
                if (dates.Count == 0) continue;
                var name = t.Name.Trim().Length == 0 ? $"Tournament {list.Count + 1}" : t.Name;
                list.AddRange(RoundRobin(clubs, meetings, rng, dates).Select(f => ((string?)name, f)));
            }
            return list;
        }
        var plain = MatchdayDates(league, clubs.Count, shift, ClosedDays());
        if (plain.Count == 0) return [];
        var stages = SeasonStages.Of(league.League);
        var opening = stages.Count > 0 ? stages[0] : null;
        if (opening != null && !opening.OneTable())
        {
            // a season whose first stage is already groups deals its clubs into them, strongest
            // first and one apiece round the groups, so they come out evenly matched — unless the
            // groups say where their clubs come from, and then it is that
            var dealt = DealByRegion(league, opening.Groups, clubs);
            foreach (var (group, i) in opening.Groups.Select((g, i) => (g, i)))
            {
                var mine = dealt?[i] ?? clubs.Where((_, at) => at % opening.Groups.Count == i).ToList();
                if (mine.Count < 2) continue;
                var meetings = Math.Max(1, group.Rounds);
                var rounds = (mine.Count % 2 == 0 ? mine.Count - 1 : mine.Count) * meetings;
                var dates = FixtureGenerator.Spread(plain[0], plain[^1], rounds, ClosedDays());
                if (dates.Count == 0) continue;
                var name = SeasonStages.PhaseOf(opening, group, firstStage: true) ?? group.Name;
                list.AddRange(RoundRobin(mine, meetings, rng, dates).Select(f => ((string?)name, f)));
            }
            return list;
        }
        return RoundRobin(clubs, Math.Max(1, opening?.Groups.FirstOrDefault()?.Rounds ?? league.League.Rounds), rng, plain)
            .Select(f => ((string?)null, f)).ToList();
    }

    /// <summary>
    /// A season of tournaments played in zones (<see cref="TournamentZones"/>): the clubs drawn into
    /// the zones once, then every tournament a round robin inside each zone, the free club of each
    /// round of an odd-sized zone meeting the free club of another, and the interzonal rounds on
    /// top. Matches inside a zone carry the zone's phase, matches between zones the tournament's.
    /// </summary>
    List<(string? Phase, PlannedFixture Fixture)> ZonedTournaments(WorldLeague league, SeasonPhases phases, List<string> zoneNames,
        List<long> clubs, int shift, Random rng, int season)
    {
        var list = new List<(string?, PlannedFixture)>();
        var drawn = clubs.OrderBy(_ => rng.Next()).ToList();
        var sizes = TournamentZones.Sizes(drawn.Count, zoneNames.Count);
        var zones = new List<List<long>>();
        var at = 0;
        foreach (var n in sizes) { zones.Add(drawn.Skip(at).Take(n).ToList()); at += n; }

        foreach (var t in phases.Tournaments)
        {
            var first = ParseDate(t.Dates.First);
            var last = ParseDate(t.Dates.Last);
            if (first == null) continue;
            var meetings = Math.Max(1, t.Rounds);
            var zoneRounds = zones.Max(z => (z.Count % 2 == 0 ? z.Count - 1 : z.Count) * meetings);
            var interzonal = Math.Max(0, phases.Interzonal);
            var (from, to) = TournamentDates(league, first.Value, last ?? first.Value, shift, season);
            var dates = FixtureGenerator.Spread(from, to, zoneRounds + interzonal, ClosedDays());
            if (dates.Count == 0) continue;
            var name = t.Name.Trim().Length == 0 ? $"Tournament {list.Count + 1}" : t.Name;
            // the interzonal rounds come in the middle of the tournament, where the derby round is
            var middle = zoneRounds / 2;
            var zoneDays = Enumerable.Range(0, dates.Count).Where(i => i < middle || i >= middle + interzonal).ToList();
            var crossDays = Enumerable.Range(middle, interzonal).Where(i => i < dates.Count).ToList();

            var met = new HashSet<(long, long)>();
            var free = new Dictionary<int, List<(long Club, int Zone)>>();
            foreach (var (zone, z) in zones.Select((zone, z) => (zone, z)))
            {
                var phase = TournamentZones.Phase(name, zoneNames[z]);
                var days = zoneDays.Where(i => i < dates.Count).Select(i => dates[i]).ToList();
                var played = RoundRobin(zone, meetings, rng, days).ToList();
                foreach (var f in played)
                {
                    var round = zoneDays[f.Round - 1];
                    list.Add((phase, f with { Round = round + 1 }));
                }
                // who sits each round out, to be paired across the zones
                foreach (var g in played.GroupBy(f => f.Round))
                {
                    var busy = g.SelectMany(f => new[] { f.Home, f.Away }).ToHashSet();
                    foreach (var club in zone.Where(c => !busy.Contains(c)))
                        (free.TryGetValue(g.Key, out var l) ? l : free[g.Key] = []).Add((club, z));
                }
            }
            foreach (var (round, idle) in free)
            {
                var day = zoneDays[round - 1];
                foreach (var (home, away) in AcrossZones(idle, rng, met))
                    list.Add((name, new PlannedFixture(day + 1, dates[day], home, away)));
            }
            foreach (var day in crossDays)
                foreach (var (home, away) in AcrossZones(zones.SelectMany((zone, z) => zone.Select(c => (c, z))).ToList(), rng, met))
                    list.Add((name, new PlannedFixture(day + 1, dates[day], home, away)));
        }
        return list;
    }

    /// <summary>
    /// Pairs clubs of different zones, each once, avoiding a pair that has already met in the
    /// tournament where a few more tries can: what is left over, of a zone with nobody else to
    /// meet, sits the round out.
    /// </summary>
    static List<(long Home, long Away)> AcrossZones(List<(long Club, int Zone)> clubs, Random rng, HashSet<(long, long)> met)
    {
        List<(long, long)> best = [];
        var bestRepeats = int.MaxValue;
        for (var attempt = 0; attempt < 40 && bestRepeats > 0; attempt++)
        {
            var left = clubs.OrderBy(_ => rng.Next()).ToList();
            var pairs = new List<(long, long)>();
            var repeats = 0;
            while (left.Count > 1)
            {
                var a = left[0];
                left.RemoveAt(0);
                var pick = left.FindIndex(b => b.Zone != a.Zone && !met.Contains(Key(a.Club, b.Club)));
                if (pick < 0) { pick = left.FindIndex(b => b.Zone != a.Zone); if (pick >= 0) repeats++; }
                if (pick < 0) continue;
                var b = left[pick];
                left.RemoveAt(pick);
                pairs.Add(rng.Next(2) == 0 ? (a.Club, b.Club) : (b.Club, a.Club));
            }
            if (pairs.Count > best.Count || (pairs.Count == best.Count && repeats < bestRepeats))
            {
                best = pairs;
                bestRepeats = repeats;
            }
        }
        foreach (var (h, a) in best) met.Add(Key(h, a));
        return best;

        static (long, long) Key(long x, long y) => x < y ? (x, y) : (y, x);
    }

    /// <summary>
    /// The clubs of each group of a first stage whose groups name regions, by where the clubs are
    /// from; null where they name none, which leaves them to be dealt evenly by strength. A club
    /// the country's regions do not name joins whichever group is smallest, so a file that names
    /// the clubs it knows of still plays, and the groups stay as even as the names allow.
    /// </summary>
    List<List<long>>? DealByRegion(WorldLeague league, List<StageGroup> groups, List<long> clubs)
    {
        if (!groups.All(g => g.Region is { Length: > 0 })) return null;
        var wanted = groups.Select(g => g.Region!).ToList();
        var regions = league.Country.Regions.Where(r => wanted.Contains(r.Id)).ToList();
        if (regions.Count != groups.Count) return null;
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
        var of = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (r, i) in regions.Select((r, i) => (r, i)))
            foreach (var club in r.Clubs)
                of[club] = wanted.IndexOf(r.Id);

        var dealt = groups.Select(_ => new List<long>()).ToList();
        var strays = new List<long>();
        foreach (var club in clubs)
            if (of.TryGetValue(names.GetValueOrDefault(club, ""), out var at)) dealt[at].Add(club);
            else strays.Add(club);
        foreach (var club in strays)
            dealt[dealt.Select((g, i) => (g.Count, i)).OrderBy(x => x.Count).First().i].Add(club);
        return dealt;
    }

    /// <summary>
    /// Where a tournament of a league is played: on its file's dates moved to the season being
    /// played. Only your own league is then moved again into the career's July-to-June year
    /// (<see cref="InSeason"/>), because your season is the career's. A league of the world plays
    /// its country's own season — Argentina's runs January to December — so its Apertura is the one
    /// of January to May, played on the way in when the career begins in July. Moved a year on, it
    /// fell after the country's season ended and was crammed into the autumn on top of the Clausura.
    /// </summary>
    (DateOnly From, DateOnly To) TournamentDates(WorldLeague league, DateOnly first, DateOnly last, int shift, int season)
    {
        var from = WorldCalendar.AddYears(first, shift);
        var to = WorldCalendar.AddYears(last, shift);
        return InCareerYear(league) ? InSeason(from, to, season) : (from, to);
    }

    /// <summary>
    /// Whether a league is played over the career's own year: yours is, unless its country plays the
    /// calendar year — then it keeps that year like every other league of the world (CareerGame.YourSeason).
    /// </summary>
    internal bool InCareerYear(WorldLeague league) =>
        Current?.CompetitionId == league.CompetitionId && !WorldCalendar.CalendarYear(league.Country);

    /// <summary>
    /// A tournament moved into the career's own year. A league played over the calendar year has
    /// one of its tournaments falling outside July-to-June, and the career's year holds the end of
    /// one calendar season and the start of the next — which is what really is played over those
    /// months — so the tournament is shifted by whole years until it lands inside.
    /// </summary>
    static (DateOnly From, DateOnly To) InSeason(DateOnly from, DateOnly to, int season)
    {
        var start = SeasonCalendar.Start(season);
        var end = SeasonCalendar.End(season);
        for (var guard = 0; from > end && guard < 4; guard++)
        {
            from = WorldCalendar.AddYears(from, -1);
            to = WorldCalendar.AddYears(to, -1);
        }
        for (var guard = 0; to < start && guard < 4; guard++)
        {
            from = WorldCalendar.AddYears(from, 1);
            to = WorldCalendar.AddYears(to, 1);
        }
        return (from, to);
    }

    /// <summary>
    /// A league's matchdays: Saturdays between its own first and last match date, and Tuesdays as
    /// well when it has more rounds than there are Saturdays. Football is played at the weekend
    /// and the cups have midweek, which is what leaves two rest days between a club's matches.
    /// </summary>
    static List<DateOnly> MatchdayDates(WorldLeague league, int clubs, int shift, IReadOnlySet<string>? closed = null)
    {
        var stages = SeasonStages.Of(league.League);
        var opening = stages.Count > 0 ? stages[0] : null;
        // a first stage played in groups is shorter than the whole league playing itself: it is
        // as long as its biggest group, which is what leaves the rest of the season to the stages
        // after it
        var rounds = opening != null && !opening.OneTable()
            ? StageRounds(opening, clubs)
            : (clubs % 2 == 0 ? clubs - 1 : clubs) * Math.Max(1, league.League.Rounds);
        if (rounds < 1) return [];
        // a stage that names its own dates is played on them, the league's first and last being
        // the season as a whole
        var first = ParseDate(opening?.Dates.First) ?? ParseDate(league.League.Dates.First);
        var last = ParseDate(opening?.Dates.Last) ?? ParseDate(league.League.Dates.Last);
        if (first == null) return [];
        var from = WorldCalendar.AddYears(first.Value, shift);
        var to = WorldCalendar.AddYears(last ?? first.Value, shift);
        // dates of its own already say where it ends, so it keeps no room for what follows
        if (ParseDate(opening?.Dates.Last) != null) return FixtureGenerator.Spread(from, to, rounds, closed);
        // a league that splits keeps only its share of the season for the first phase, so there is
        // room afterwards for the groups it splits into (CareerGame.Phases)
        var after = LaterStageRounds(league, clubs);
        if (after > 0 && to > from)
            to = from.AddDays((int)((to.DayNumber - from.DayNumber) * (rounds / (double)(rounds + after))));
        return FixtureGenerator.Spread(from, to, rounds, closed);
    }

    /// <summary>The match days the second phase will need: the biggest of the groups the league splits into.</summary>
    /// <summary>
    /// The match days a league's later stages need, which its first one leaves them: its own
    /// stages, and a group of another league that takes its clubs — Moldova's Liga 1 Group B
    /// plays no later stage of its own, but its clubs carry into Group A's.
    /// </summary>
    static int LaterStageRounds(WorldLeague league, int clubs)
    {
        var stages = SeasonStages.Of(league.League);
        var own = stages.Skip(1).Sum(s => StageRounds(s, league.League.Clubs));
        var joined = league.Country.Leagues
            .Where(l => l.Id != league.League.Id)
            .SelectMany(l => SeasonStages.Of(l).Skip(1).Select(s => (Stage: s, l.Clubs)))
            .Where(s => s.Stage.Groups.Any(g => g.From.Any(e => e.League == league.League.Id)))
            .Select(s => StageRounds(s.Stage, s.Clubs))
            .DefaultIfEmpty(0)
            .Max();
        return Math.Max(own, joined);
    }


    /// <summary>How many clubs a group of a split takes: its own places, and any the league below sends in.</summary>
    internal static int GroupSize(PhaseGroup group, int clubs)
    {
        var from = group.Places.Count > 0 ? group.Places[0] : 1;
        var to = group.Places.Count > 1 ? group.Places[^1] : from;
        return Math.Max(0, Math.Min(clubs, to) - from + 1) + group.Join.Sum(j =>
        {
            var a = j.Places.Count > 0 ? j.Places[0] : 1;
            var b = j.Places.Count > 1 ? j.Places[^1] : a;
            return Math.Max(0, b - a + 1);
        });
    }

    /// <summary>
    /// Every club meets every other <paramref name="meetings"/> times, on the dates given; each pass
    /// through the clubs drawn in its own order (FixtureGenerator.Rounds).
    /// </summary>
    static IEnumerable<PlannedFixture> RoundRobin(IReadOnlyList<long> clubs, int meetings, Random rng, IReadOnlyList<DateOnly> dates)
    {
        var all = FixtureGenerator.Rounds(clubs, meetings, rng);
        for (var i = 0; i < all.Count && i < dates.Count; i++)
            foreach (var p in all[i])
                yield return new PlannedFixture(i + 1, dates[i], p.Home, p.Away);
    }

    // ---- how good every club is ----

    /// <summary>
    /// Each club's strength for the season: the average level of its eleven best players. It is
    /// the squad as it stands when the season starts, so transfers show up in the next one.
    /// </summary>
    void StoreStrengths(int season, SqliteTransaction tx)
    {
        if (WorldLeagues().Count == 0) return;
        _conn.Execute("DELETE FROM career_strength", transaction: tx);
        _conn.Execute("""
            INSERT INTO career_strength (club_id, season, strength)
            SELECT club_id, @season, avg(level) FROM (
                SELECT club_id, level, row_number() OVER (PARTITION BY club_id ORDER BY level DESC) AS rn
                FROM player WHERE club_id IS NOT NULL
            ) WHERE rn <= 11 GROUP BY club_id
            """, new { season }, tx);
        // how big a job each club is was read from these, and they have just changed
        ForgetClubReputations();
    }

    /// <summary>
    /// Where each club of a league was expected to finish: its rank by the strengths the season
    /// stored, the same reading ClubRuns makes of the season under way. Kept with the final table,
    /// so a manager's seasons can be read against it long after (docs/manager-standing.md).
    /// </summary>
    Dictionary<long, int> ExpectedPlaces(IEnumerable<long> clubs)
    {
        var ids = clubs.ToList();
        var strengths = Strengths(ids);
        return ids.OrderByDescending(id => strengths.GetValueOrDefault(id)).Select((id, i) => (id, rank: i + 1))
            .ToDictionary(x => x.id, x => x.rank);
    }

    Dictionary<long, double> Strengths(IEnumerable<long> clubs)
    {
        var ids = clubs.Distinct().ToList();
        if (ids.Count == 0) return [];
        var strengths = _conn.Rows<(long Club, double Strength)>(
                "SELECT club_id, strength FROM career_strength WHERE club_id IN @ids", new { ids })
            .ToDictionary(r => r.Club, r => r.Strength);
        // a national team keeps no squad to be strong with, so a draw seeds it by its ranking
        // points instead, laid over the range a club's strength occupies
        foreach (var r in _conn.Rows<(long Club, double Points)>(
                     "SELECT club_id, points FROM career_nation_rating WHERE club_id IN @ids", new { ids }))
            strengths.TryAdd(r.Club, 40 + Math.Clamp((r.Points - 750) / 1250, 0, 1) * 50);
        return strengths;
    }

    // ---- playing the world ----

    /// <summary>
    /// Every league match of the day outside your own league, played by the match engine with the
    /// clubs' own players, and kept like any match of your league: scorers, cards, injuries, the
    /// players' lines and the stats. The matches are played side by side and written in one go.
    /// </summary>
    internal int PlayWorldDay(DateOnly day)
    {
        if (WorldLeagues().Count == 0) return 0;
        var c = Require();
        // the world plays everything but yours. Leaving out your league is not enough: a club can
        // be playing a group another league owns — Moldova's Liga 1 clubs play the Super Liga's
        // relegation group — and such a match is still yours to pick a side for, not one to find
        // already played. A career between jobs has no sides, and the world plays on.
        var fixtures = _conn.Rows<(long Id, long Home, long Away)>("""
            SELECT id, home_club_id, away_club_id FROM fixture
            WHERE date = @day AND home_goals IS NULL AND (competition_id <> @mine OR @arriving)
              AND home_club_id NOT IN @sides AND away_club_id NOT IN @sides
            """, new { day = Iso(day), mine = c.CompetitionId, sides = MySides(c), arriving = _beforeYouArrived });
        if (fixtures.Count == 0) return 0;
        var squads = SquadsOf(fixtures.SelectMany(f => new[] { f.Home, f.Away }), day);
        var games = fixtures.Select(f => new WorldGame(f.Home, f.Away, Seeded.Rng(c.Seed, 32, f.Id))).ToList();
        var results = PlayWorld(games, squads, c.ClubId);
        Save(fixtures.Select((f, i) => new Played(f.Id, f.Home, f.Away, WithoutStandIns(results[i]), "world")).ToList(), squads, day, c.Seed);
        return results.Count;
    }


    /// <summary>
    /// One league's next season, laid out the moment its country has settled the one before:
    /// the clubs have changed division by then, so the new season has the right field. It is what
    /// keeps the calendar going — no league waits for a date the rest of the world agrees on.
    /// </summary>
    internal int BeginLeagueSeason(WorldLeague league, int season)
    {
        var c = Current;
        if (c == null) return 0;
        if (_conn.ExecuteScalar<long>(
                "SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @id",
                new { season, id = league.CompetitionId }) > 0) return 0;
        var members = _conn.Rows<long>("""
            SELECT id FROM club WHERE competition_id = @id AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = club.id)
            """, new { id = league.CompetitionId });
        if (members.Count < 2) return 0;
        var rng = Seeded.Rng(c.Seed, 31, league.CompetitionId * 100 + season);
        var fixtures = LeagueSeason(league, members, ShiftFor(league.Country, season), rng, season);
        if (fixtures.Count == 0) return 0;
        using var tx = _conn.BeginTransaction();
        OpenCompetitionSeason(league, season, tx);
        _conn.Execute("""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, phase)
            VALUES (@season, @competitionId, @Round, @date, @home, @away, @phase)
            """, fixtures.Select(x => new
            {
                season, competitionId = league.CompetitionId, x.Fixture.Round, date = Iso(x.Fixture.Date),
                home = x.Fixture.Home, away = x.Fixture.Away, phase = x.Phase,
            }), tx);
        tx.Commit();
        return fixtures.Count;
    }

    /// <summary>The level of a stand-in side, for a club the database has no players for.</summary>
    const double DefaultStrength = 60;

    /// <summary>
    /// The squads of these clubs as they are on the day, in one read. A club with no players in
    /// the database (a foreign side the files name but nobody imported) fields a stand-in squad of
    /// typical players of the stand-in level, so its matches are still played, not handed over.
    /// </summary>
    Dictionary<long, List<SquadPlayer>> SquadsOf(IEnumerable<long> clubs, DateOnly at)
    {
        var ids = clubs.Distinct().ToList();
        var squads = ids.ToDictionary(id => id, _ => new List<SquadPlayer>());
        foreach (var chunk in ids.Chunk(5000))
            foreach (var p in Players("p.club_id IN @ids", new { ids = chunk }, at))
                squads[p.ClubId].Add(p);
        // a national team owns nobody; it fields the squad picked for the window it is playing in
        foreach (var id in NationsAmong(ids)) squads[id] = NationalSquadOn(id, at);
        // a club and its reserve sides share their men under one rule (CareerGame.Family)
        WithFamilies(squads, at);
        foreach (var id in ids.Where(id => squads[id].Count(p => p.Available) < 11 || !squads[id].Any(p => p.Available && p.Position == Positions.GK)))
            squads[id] = StandIns(id, squads[id]);
        return squads;
    }

    static readonly int[] StandInPositions =
        [Positions.GK, Positions.GK, Positions.CB, Positions.CB, Positions.CB, Positions.LB, Positions.RB, Positions.DMF, Positions.CMF,
         Positions.CMF, Positions.LMF, Positions.RMF, Positions.AMF, Positions.LWF, Positions.RWF, Positions.SS, Positions.CF, Positions.CF];

    /// <summary>
    /// A short squad made up to a full one with typical players of its own level (or the stand-in
    /// level), and a squad with no keeper fit to play given one: an outfield man in goal would let
    /// in everything.
    /// </summary>
    static List<SquadPlayer> StandIns(long club, List<SquadPlayer> have)
    {
        var level = have.Count > 0 ? (int)Math.Round(have.Average(p => p.Level)) : (int)DefaultStrength;
        var ratings = Enumerable.Repeat(1, Schemas.Positions.Length).ToArray();
        var list = have.ToList();
        var available = have.Count(p => p.Available);
        var wanted = StandInPositions.Skip(Math.Min(available, StandInPositions.Length)).ToList();
        if (!have.Any(p => p.Available && p.Position == Positions.GK) && !wanted.Contains(Positions.GK)) wanted.Insert(0, Positions.GK);
        // the ids are negative, so a stand-in can never be taken for a real player when the match is kept
        foreach (var (position, i) in wanted.Select((p, i) => (p, i)))
            list.Add(new SquadPlayer(-(club * 100 + i + 1), "", club, position, level, 26, level, ratings,
                Abilities: PlayerAbilities.Typical(position, level)));
        return list;
    }

    /// <summary>A match as it is kept: the stand-ins (negative ids) played in it, but have no lines of their own.</summary>
    static SimResult WithoutStandIns(SimResult r) => r with
    {
        Players = r.Players.Where(p => p.PlayerId > 0).ToList(),
        Goals = r.Goals.Select(g => g with { Scorer = g.Scorer > 0 ? g.Scorer : null, Assist = g.Assist > 0 ? g.Assist : null }).ToList(),
        Events = r.Events.Where(e => e.PlayerId > 0).Select(e => e.OtherId < 0 ? e with { OtherId = null } : e).ToList(),
    };

    /// <summary>A match of the world's to be played: who, where, the dice, and what a level score does.</summary>
    sealed record WorldGame(long Home, long Away, Random Rng, TieRules? Rules = null, bool Neutral = false);

    /// <summary>
    /// The world's matches through the engine. The sides are picked first, one by one (that reads
    /// the career); the matches themselves read nothing but the sides, so they are played in parallel.
    /// </summary>
    List<SimResult> PlayWorld(IReadOnlyList<WorldGame> games, Dictionary<long, List<SquadPlayer>> squads, long yourClub)
    {
        var sides = games.Select(g => (Home: WorldSide(g.Home, squads, yourClub), Away: WorldSide(g.Away, squads, yourClub))).ToList();
        var results = new SimResult[games.Count];
        Parallel.For(0, games.Count, i =>
            results[i] = MatchSim.Play(sides[i].Home, sides[i].Away, games[i].Rng, rules: games[i].Rules, neutral: games[i].Neutral));
        return results.ToList();
    }

    SimResult PlayWorld(WorldGame game, Dictionary<long, List<SquadPlayer>> squads) =>
        PlayWorld([game], squads, Require().ClubId)[0];

    /// <summary>A club's side in a match it plays without you: your own club, should it come to that, as you set it up.</summary>
    Side WorldSide(long club, Dictionary<long, List<SquadPlayer>> squads, long yourClub)
    {
        var squad = squads.GetValueOrDefault(club) ?? StandIns(club, []);
        return club == yourClub ? SideOf(club, squad) : AiSide(club, squad);
    }

    /// <summary>A side picked by the computer: its best fit XI, a keeper and the best of the rest on the bench.</summary>
    Side AiSide(long club, IReadOnlyList<SquadPlayer> squad)
    {
        var xi = BestXi(club, squad);
        var inXi = xi.Filled.Select(x => x.Player.Id).ToHashSet();
        var rest = squad.Where(p => p.Available && !inXi.Contains(p.Id)).OrderByDescending(p => p.Level - p.Fatigue).ToList();
        var bench = rest.Where(p => p.Position == Positions.GK).Take(1).Concat(rest.Where(p => p.Position != Positions.GK).Take(BenchSize - 1)).ToList();
        return Prepared(new Side(xi, bench, StyleOf(club).Plan), club);
    }

    /// <summary>
    /// A career that began before the world played its own season gets one the first time it is
    /// looked at: the fixtures are laid out and the days gone by are played through, so the
    /// tables stand where they would have if the world had been playing all along.
    /// </summary>
    public void EnsureWorldSeason()
    {
        var c = Current;
        if (c == null || WorldLeagues().Count == 0) return;
        var have = _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE season = @s AND competition_id <> @mine",
            new { s = c.Season, mine = c.CompetitionId });
        if (have > 0)
        {
            EnsureCompetitionSeasons(c.SeasonYear);
            FinishCatchUpOnce(c);
            return;
        }

        using (var tx = _conn.BeginTransaction())
        {
            StoreStrengths(c.SeasonYear, tx);
            BeginWorldSeason(c.SeasonYear, tx);
            BeginCupSeason(c.SeasonYear, tx);
            tx.Commit();
        }
        // The world catches up with the football already played when the career begins. It starts
        // at the first match of the season, not at the day the career's own year turns: a country
        // that plays over the calendar year opens months earlier — an Argentine third tier kicks
        // off in March while the career begins in July — and those matches belong to the season
        // being played. Left out, its league is for ever a couple of matches short of finished,
        // which for a league written out in stages means the stage after the first never begins.
        var opened = _conn.ExecuteScalar<string?>(
            "SELECT min(date) FROM fixture WHERE season = @season AND home_goals IS NULL", new { season = c.SeasonYear });
        var from = opened is { Length: > 0 } first && DateOnly.Parse(first) < SeasonCalendar.Start(c.SeasonYear)
            ? DateOnly.Parse(first)
            : SeasonCalendar.Start(c.SeasonYear);
        // a cup can open before any league match of its country: a cup round in February and a
        // league from late March would have the cup's first round fall before the catch-up began
        if (EarliestCupDay(c.SeasonYear) is { } cupDay && cupDay < from) from = cupDay;
        CatchUp(from, c.Date, c.SeasonYear);
    }

    /// <summary>The world's days from one to another, played as they would have been one by one.</summary>
    void CatchUp(DateOnly from, DateOnly to, int season)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            PlayWorldDay(d);
            StagesDue(season, d);
            PlayCupDay(d);
            PlayPlayoffDay(d);
            PlayTiesDueOn(d);
            DrawAhead(d);
            PlayContinentalDay(d);
            PayCupMoney();
            RefreshWon(d);
            // and a competition not started takes an edit made to the general folder since yesterday
            RefreshUpcoming(d);
        }
    }

    bool _catchUpChecked;

    /// <summary>
    /// Once per career loaded: the catch-up with the football already played when the career
    /// began, finished where it was cut short. It runs only while the world has no matches yet,
    /// so if it stopped part of the way — the app closed during the minutes it takes, say — the
    /// days after that point were never played, and no later day goes back for them: every
    /// calendar-year league was left with its May and June matches unplayed in the past, and its
    /// cups waiting on rounds nobody would draw. Picked up from the first such match.
    /// </summary>
    void FinishCatchUpOnce(Row c)
    {
        if (_catchUpChecked) return;
        _catchUpChecked = true;
        var stranded = _conn.ExecuteScalar<string?>("""
            SELECT min(date) FROM fixture
            WHERE date < @today AND home_goals IS NULL AND competition_id IS NOT NULL AND competition_id <> @mine
              AND home_club_id NOT IN @sides AND away_club_id NOT IN @sides
            """, new { today = c.GameDate, mine = c.CompetitionId, sides = MySides(c) });
        if (ParseDate(stranded) is not { } from) return;
        CatchUp(from, c.Date.AddDays(-1), c.SeasonYear);
    }

    // ---- what a season ended in ----

    /// <summary>
    /// Every league's final table and every cup's winner, kept for the season that has just
    /// ended. It is what the continental competitions draw their fields from a season later.
    /// </summary>
    /// <summary>
    /// A league that has just played its last match of the season has its final table written
    /// there and then. The end of a career's season is then a reading of what is already known,
    /// rather than a recount of every league in the world in one go — leagues finish on their own
    /// dates, months apart, so there is no reason to do them together.
    /// </summary>
    internal void RecordLeaguesFinishedOn(DateOnly day, int _ = 0)
    {
        // the season comes from the matches played that day, not from the career's own year: a
        // league whose season runs over the calendar year is playing a season of its own number
        var today = _conn.Rows<(long Competition, long Season)>("""
            SELECT DISTINCT competition_id, season FROM fixture
            WHERE date = @day AND competition_id IS NOT NULL
            """, new { day = Iso(day) });
        // a round of your league that ended today has its team of the week (CareerGame.LeagueAwards)
        if (Current is { } now && today.Any(t => t.Competition == now.CompetitionId)) TeamsOfTheWeek(day);
        foreach (var (competition, seasonOf) in today) Finish(competition, (int)seasonOf);

        // A league can run out of matches long before its season is over: Moldova's Liga 1 Group B
        // plays no second phase of its own, because its clubs are taken into the other division's
        // groups. On the day its last match was played it was not finished, and no later day has a
        // match of its own to bring it back here — so whenever a league does finish, the ones of
        // its country that are waiting on nothing else are looked at again.
        foreach (var country in today.Select(t => WorldLeagues().FirstOrDefault(l => l.CompetitionId == t.Competition))
                     .OfType<WorldLeague>().Select(l => l.CountryCode).Distinct().ToList())
        foreach (var waiting in WorldLeagues().Where(l => l.CountryCode == country).ToList())
            if (Unsettled(waiting.CompetitionId) is { } season)
                Finish(waiting.CompetitionId, season);
        return;

        // the season a league is still shown as playing, if it is; null once it has settled
        // the OLDEST season still open: a league can have next season laid out already, and
        // finishing that one instead would leave the one before it open for ever
        int? Unsettled(long competition) => (int?)_conn.ExecuteScalar<long?>("""
            SELECT season FROM career_competition_season
            WHERE competition_id = @competition AND state <> @settled ORDER BY season LIMIT 1
            """, new { competition, settled = SeasonSettled });

        void Finish(long competition, int season)
        {
            if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM fixture
                WHERE season = @season AND competition_id = @competition AND home_goals IS NULL
                """, new { season, competition }) > 0) return;
            if (_conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_league_final WHERE season = @season AND competition_id = @competition",
                new { season, competition }) > 0) return;
            // a league played in stages runs out of fixtures between them: it has not finished
            // its season until the last of its stages has been laid out and played
            if (MoreStagesToCome(competition, season)) return;
            var table = Table(competition, season: season).Where(r => r.Played > 0).ToList();
            var expected = ExpectedPlaces(table.Select(r => r.ClubId));
            var rows = table.Select(r => new { season, competitionId = competition, clubId = r.ClubId, r.Position,
                                               expected = expected.GetValueOrDefault(r.ClubId) }).ToList();
            if (rows.Count == 0) return;
            _conn.Execute("""
                INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position, expected)
                VALUES (@season, @competitionId, @clubId, @Position, @expected)
                """, rows);
            PayLeaguePrize(competition, season, rows.Select(r => (r.clubId, (int)r.Position)).ToList());
            // a league re-checked here finished on the day of its own last match, which may be
            // months before today: its season ended then, and that is the date it keeps
            var ended = ParseDate(_conn.ExecuteScalar<string?>("""
                SELECT max(date) FROM fixture
                WHERE season = @season AND competition_id = @competition AND home_goals IS NOT NULL
                """, new { season, competition })) ?? day;
            if (ended > day) ended = day;
            SettleCompetitionSeason(competition, season, ended);
            // the league's manager of the season, from the table just written, before your own
            // season's awards are told (CareerGame.LeagueAwards)
            JudgeSeasonManagers(competition, season);
            // the paper: champions and the clubs going down, and the stories the season ended on
            TablesSettledNews(competition, season, ended);
            SeasonEndStories(competition, season, ended);
            // your own league ending is the end of your season: where you finished, what the
            // board makes of it, and the season's awards, on the day it actually happened
            if (Current is { } career && competition == career.CompetitionId && MySeasons(career).Contains(season))
                SettleYourSeason(ended, of: season);
            // the last league of a country to finish settles the country: its clubs change
            // division now, on its own date, not on one the rest of the world shares
            if (WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition) is { } league)
                SettleCountryIfDone(league.CountryCode, season, day);   // the moves are made today
        }
    }

    internal void RecordSeasonResults(int season)
    {
        var leagues = WorldLeagues();
        if (leagues.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        // the leagues that finished on their own day wrote their tables then (RecordLeaguesFinishedOn);
        // what is left here is the ones still playing when the career's season ran out
        var already = _conn.Rows<long>("SELECT DISTINCT competition_id FROM career_league_final WHERE season = @season",
            new { season }).ToHashSet();
        var rows = new List<object>();
        foreach (var league in leagues.Where(l => !already.Contains(l.CompetitionId)))
        {
            // a league still playing keeps its table open; only one that is done is written down
            if (_conn.ExecuteScalar<long>(
                    "SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @id AND home_goals IS NULL",
                    new { season, id = league.CompetitionId }, tx) > 0) continue;
            if (MoreStagesToCome(league.CompetitionId, season)) continue;
            var table = Table(league.CompetitionId, season: season).Where(r => r.Played > 0).ToList();
            var expected = ExpectedPlaces(table.Select(r => r.ClubId));
            rows.AddRange(table.Select(r => new { season, competitionId = league.CompetitionId, clubId = r.ClubId, r.Position,
                                                  expected = expected.GetValueOrDefault(r.ClubId) }));
        }
        _conn.Execute("""
            INSERT OR REPLACE INTO career_league_final (season, competition_id, club_id, position, expected)
            VALUES (@season, @competitionId, @clubId, @Position, @expected)
            """, rows, tx);
        _conn.Execute("""
            INSERT OR REPLACE INTO career_cup_won (season, cup, club_id)
            SELECT season, cup, winner_club_id FROM career_cup_tie t
            WHERE season = @season AND winner_club_id IS NOT NULL
              AND round_no = (SELECT max(round_no) FROM career_cup_tie o WHERE o.season = t.season AND o.cup = t.cup)
            """, new { season }, tx);
        // a league still playing when the career's year ran out is NOT settled here: a season that
        // runs over the calendar year is half played at the end of June, and saying it is over
        // would be a lie. It keeps playing, and settles on its own last match day, next year.
        tx.Commit();
        // the sponsors who bet on the season rather than taking the safe money are paid out on
        // what the tables say happened (docs/sponsorship.md)
        PaySponsorBonuses(season, Current?.Date ?? SeasonCalendar.End(season));
    }

    /// <summary>
    /// A league's final places last season. Before there is a last season, the squads stand in for
    /// it: the strongest club is taken to have been champion, as a new career has to start somewhere.
    /// </summary>
    internal List<long> FinalOrder(long competitionId, int season)
    {
        var last = _conn.Rows<long>("""
            SELECT club_id FROM career_league_final WHERE season = @season AND competition_id = @competitionId ORDER BY position
            """, new { season = season - 1, competitionId });
        if (last.Count > 0) return last;
        return _conn.Rows<long>("""
            SELECT c.id FROM club c LEFT JOIN career_strength s ON s.club_id = c.id
            WHERE c.competition_id = @competitionId AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = c.id)
            ORDER BY coalesce(s.strength, 0) DESC, c.id
            """, new { competitionId });
    }

    /// <summary>Who won a cup last season, if anyone has yet.</summary>
    internal long? CupWinner(string cup, int season) =>
        _conn.ExecuteScalar<long?>("SELECT club_id FROM career_cup_won WHERE season = @season AND cup = @cup",
            new { season = season - 1, cup });

    // ---- reading a world league ----

    /// <summary>The league of a structure file (eng-1) as the database has it, if the database has it at all.</summary>
    /// <param name="season">The season to read, or the one being played when none is given.</param>
    public WorldLeagueView? WorldLeagueOf(string structureId, int? season = null)
    {
        EnsureWorldSeason();
        var l = WorldLeagues().FirstOrDefault(l => l.League.Id == structureId);
        if (l == null) return null;
        var c = Current;
        var year = season ?? SeasonNow(l);
        var played = c == null ? 0 : (int)_conn.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE season = @s AND competition_id = @id AND home_goals IS NOT NULL",
            new { s = year, id = l.CompetitionId });
        var total = c == null ? 0 : (int)_conn.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE season = @s AND competition_id = @id", new { s = year, id = l.CompetitionId });
        var rounds = c == null ? 0 : (int)_conn.ExecuteScalar<long?>(
            "SELECT max(round) FROM fixture WHERE season = @s AND competition_id = @id", new { s = year, id = l.CompetitionId }).GetValueOrDefault();
        var tournaments = l.League.Phases is { Kind: PhaseKinds.Tournaments, Tournaments.Count: > 0 } ph
            ? ph.Tournaments.Select(t => t.Name).Where(n => n.Trim().Length > 0).ToList()
            : [];
        return new WorldLeagueView(structureId, l.CompetitionId, l.Name, l.Country.Name, l.League.Level, rounds, played, total,
            c != null && l.CompetitionId == c.CompetitionId, tournaments, ChampionsOf(structureId, year));
    }

    /// <summary>A world league's table, from the matches it played in the season given.</summary>
    public List<StandingRow> WorldTable(string structureId, string? phase = null, int? season = null, bool regularOnly = false) =>
        WorldLeagueOf(structureId, season) is { } l
            ? Table(l.CompetitionId, regularOnly, phase, season ?? WorldSeasonNow(structureId))
            : [];

    /// <summary>
    /// Which competition of the database each structure league is, so a screen that lists the
    /// world's competitions can draw their logos, which are kept by the database's ids.
    /// </summary>
    public Dictionary<string, long> WorldLeagueCompetitions() =>
        WorldLeagues().GroupBy(l => l.League.Id).ToDictionary(g => g.Key, g => g.First().CompetitionId);

    /// <summary>
    /// A tournament played in zones, as it is shown: each zone's own table, one under the other
    /// and named for its zone. The Liga Profesional's Apertura is two tables of fifteen, which is
    /// what decides who goes into its knockout; one table of all thirty is nobody's. Null when the
    /// phase is not such a tournament, which leaves the table as it is.
    /// </summary>
    public List<StandingRow>? WorldZoneTables(string structureId, string phase, int? season = null)
    {
        var l = WorldLeagues().FirstOrDefault(x => x.League.Id == structureId);
        if (l == null) return null;
        var zones = TournamentZones.Of(l.League);
        if (zones.Count < 2 || TournamentZones.Read(l.League, phase) is not { Zone: null } read) return null;
        var year = season ?? SeasonNow(l);
        return zones
            .SelectMany(z => Table(l.CompetitionId, false, TournamentZones.Phase(read.Tournament, z), year)
                .Select(r => r with { Group = z }))
            .ToList();
    }

    /// <summary>A world league's fixtures, all of them or one round, in the season given.</summary>
    public List<FixtureView> WorldFixtures(string structureId, int? round = null, int? season = null) =>
        WorldLeagueOf(structureId, season) is { } l ? Fixtures(null, round, l.CompetitionId, season ?? WorldSeasonNow(structureId)) : [];

    /// <summary>
    /// The season a league of the world is in today: the latest of its own that has begun. It is
    /// not the career's: in February 2027 the career is still in its 2026/27, while Argentina has
    /// opened its 2027 and finished its 2026 — and its screens open on the one being played.
    /// Your own league goes by the career's year, as everything about it does.
    /// </summary>
    internal int SeasonNow(WorldLeague league)
    {
        var c = Current;
        if (c == null) return 0;
        if (InCareerYear(league)) return c.SeasonYear;
        return (int?)_conn.ExecuteScalar<long?>("""
            SELECT max(season) FROM career_competition_season WHERE competition_id = @id AND starts <= @today
            """, new { id = league.CompetitionId, today = c.GameDate }) ?? c.SeasonYear;
    }

    /// <summary>The season a league of the structure files (arg-1) is in today, as <see cref="SeasonNow(WorldLeague)"/>.</summary>
    public int WorldSeasonNow(string structureId) =>
        WorldLeagues().FirstOrDefault(l => l.League.Id == structureId) is { } l ? SeasonNow(l) : Current?.SeasonYear ?? 0;

    /// <summary>
    /// The season a country is in today: its leagues' (they share a calendar). Your own country
    /// goes by the career's year, as its cups do (CareerGame.Cups, CupSeasons).
    /// </summary>
    internal int CountrySeasonNow(int country)
    {
        var c = Current;
        if (c == null) return 0;
        if (country == YourCareerYearCountry(c)) return c.SeasonYear;
        var leagues = WorldLeagues().Where(l => l.CountryCode == country).ToList();
        return leagues.Count == 0 ? c.SeasonYear : leagues.Max(SeasonNow);
    }

    /// <summary>
    /// The seasons a country's leagues can be looked at in, newest first: the ones they have
    /// played in, and the one they are in now. Every country has its own — a world-wide list
    /// offered England a 2027/28 in which nobody had played, because Argentina had begun its 2027.
    /// </summary>
    internal List<int> CountrySeasons(int country, int now)
    {
        var ids = WorldLeagues().Where(l => l.CountryCode == country).Select(l => l.CompetitionId).ToList();
        var seasons = ids.Count == 0 ? [] : _conn.Rows<long>("""
            SELECT DISTINCT season FROM fixture
            WHERE competition_id IN @ids AND (season <= @now OR home_goals IS NOT NULL)
            """, new { ids, now }).Select(x => (int)x).ToList();
        if (!seasons.Contains(now)) seasons.Add(now);
        return seasons.OrderDescending().ToList();
    }

    /// <summary>
    /// The seasons the career has, newest first: what a screen offers when you want to look back.
    /// A season is there once its fixtures are laid out, so the one being played is in the list.
    /// </summary>
    public List<int> Seasons()
    {
        // a season is laid out before it begins: when a country settles, its leagues are given
        // their next one straight away. One nobody has kicked a ball in yet is not a season to
        // look at — it has no table worth the name — so it waits until it is played or reached.
        var now = (int?)Current?.Season ?? 0;
        // read in one pass: a fixture puts its season in the list when the season has been
        // reached or when that fixture has been played. Asking per row whether its season holds
        // a played match says the same and takes minutes on a world of a hundred thousand.
        return _conn.Rows<long>(
            """
            SELECT DISTINCT season FROM fixture
            WHERE season <= @now OR home_goals IS NOT NULL
            ORDER BY season DESC
            """, new { now }).Select(x => (int)x).ToList();
    }

    static DateOnly? ParseDate(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}

/// <summary>A league of the structure files as the career plays it.</summary>
/// <param name="Tournaments">
/// The tournaments a league played in tournaments is made of (Apertura, Clausura); empty for a
/// league that is one season-long table.
/// </param>
/// <param name="Champions">Who the league's champion play-offs have crowned so far this season.</param>
public sealed record WorldLeagueView(string Id, long CompetitionId, string Name, string Country, int Level, int Rounds,
                                     int Played, int Matches, bool Yours, IReadOnlyList<string> Tournaments,
                                     IReadOnlyList<LeagueChampion> Champions);
