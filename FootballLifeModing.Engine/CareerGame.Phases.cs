using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// Leagues played in stages (docs/league-structures.md). A stage is played in one or more groups;
// when every match of it is played, the next stage begins, its groups filled from where the clubs
// finished in the one before, and each club carries in its record, its points halved, or nothing.
// Scotland is two stages — everyone, then a championship and a relegation group. Moldova's Liga 1
// is three: two groups of six, then two groups filled from both of them and from the division
// above, then the play-offs.
//
// A group can take clubs from another league, which is how Moldova's promotion/relegation group
// holds the top flight's bottom two against four clubs of Liga 1. A club taken into another
// league's group plays no later stage of its own.

public sealed partial class CareerGame
{
    /// <summary>The leagues of the world whose season is played in more than one stage.</summary>
    internal List<WorldLeague> StagedLeagues() =>
        WorldLeagues().Where(l => SeasonStages.Of(l.League).Count > 1).ToList();

    /// <summary>
    /// Begins every stage whose turn has come. Called as the days go by, so a league moves on the
    /// day its stage's last match is played, whichever league that is.
    /// </summary>
    /// <param name="on">
    /// The day being played, when the world is going through its days: the career's own date is
    /// only written every few days, so a stage begun on this day must be laid out after it, not
    /// after whatever date the career row last recorded.
    /// </param>
    internal void StagesDue(int year, DateOnly? on = null)
    {
        var staged = StagedLeagues();
        if (staged.Count == 0) return;
        // a league of the world goes by its own seasons, not the career's: a calendar-year league
        // can be in its next season months before the career turns its year, and a stage due then
        // would otherwise wait for July
        var open = _conn.Rows<(long Competition, long Season)>("""
                SELECT competition_id, season FROM career_competition_season
                WHERE season BETWEEN @from AND @to AND state <> @settled AND competition_id IN @ids
                """, new { from = year - 1, to = year + 1, settled = SeasonSettled, ids = staged.Select(l => l.CompetitionId) })
            .ToLookup(r => r.Competition, r => (int)r.Season);
        foreach (var league in staged)
        foreach (var season in InCareerYear(league) || !open.Contains(league.CompetitionId)
                     ? [year] : open[league.CompetitionId].Order().ToList())
        {
            var stages = SeasonStages.Of(league.League);
            var next = StagesBegun(league, stages, season);
            // the first stage is laid out with the season; nothing to do before it exists, or
            // once the last one has begun
            if (next < 1 || next >= stages.Count) continue;
            if (!StagePlayed(league, stages, next - 1, season)) continue;
            // a group that takes clubs from another league waits for that league too, or it would
            // pick its places off a table still being played
            if (!SourcesPlayed(league, stages[next], season)) continue;
            BeginStage(league, stages, next, season, on);
        }
    }

    /// <summary>How many of a league's stages have had their fixtures laid out.</summary>
    int StagesBegun(WorldLeague league, List<SeasonStage> stages, int season)
    {
        var phases = _conn.Rows<string?>("""
            SELECT DISTINCT phase FROM fixture WHERE season = @season AND competition_id = @id
            """, new { season, id = league.CompetitionId }).ToHashSet();
        var begun = 0;
        for (var i = 0; i < stages.Count; i++)
        {
            if (!StagePhases(stages[i], i).Any(phases.Contains)) break;
            begun = i + 1;
        }
        return begun;
    }

    /// <summary>The names a stage's matches are kept under; null is the first stage played as one table.</summary>
    static List<string?> StagePhases(SeasonStage stage, int index) =>
        stage.Groups.Select(g => SeasonStages.PhaseOf(stage, g, index == 0)).Distinct().ToList();

    /// <summary>Whether every match of a stage has been played.</summary>
    bool StagePlayed(WorldLeague league, List<SeasonStage> stages, int index, int season) =>
        Unplayed(league.CompetitionId, StagePhases(stages[index], index), season) == 0
        && Laid(league.CompetitionId, StagePhases(stages[index], index), season) > 0;

    long Unplayed(long competitionId, List<string?> phases, int season) => Count(competitionId, phases, season, " AND home_goals IS NULL");

    long Laid(long competitionId, List<string?> phases, int season) => Count(competitionId, phases, season, "");

    long Count(long competitionId, List<string?> phases, int season, string more)
    {
        var named = phases.OfType<string>().ToList();
        var anyNull = phases.Any(p => p == null);
        var where = (named.Count, anyNull) switch
        {
            (0, true) => "phase IS NULL",
            (_, true) => "(phase IS NULL OR phase IN @named)",
            (0, false) => "0",
            _ => "phase IN @named",
        };
        return _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @id AND {where}{more}
            """, new { season, id = competitionId, named });
    }

    /// <summary>Whether every league a stage's groups borrow clubs from has played the stage they come off.</summary>
    bool SourcesPlayed(WorldLeague league, SeasonStage stage, int season)
    {
        foreach (var entry in stage.Groups.SelectMany(g => g.From).Where(e => e.League != null))
        {
            if (LeagueIn(league, entry.League!) is not { } other) continue;
            var theirStages = SeasonStages.Of(other.League);
            if (theirStages.Count == 0) continue;
            var at = SourceStage(theirStages, entry.Group);
            if (at < 0 || !StagePlayed(other, theirStages, at, season)) return false;
        }
        return true;
    }

    /// <summary>
    /// The stage of a league a run of places is read off: the one holding the group named, and
    /// otherwise its first, which is the table another league's group borrows from.
    /// </summary>
    static int SourceStage(List<SeasonStage> stages, string? group)
    {
        if (group == null) return 0;
        for (var i = 0; i < stages.Count; i++)
            if (stages[i].Groups.Any(g => g.Name == group)) return i;
        return -1;
    }

    /// <summary>The clubs of a group of a stage, best first, with the record each of them made in it.</summary>
    (List<long> Order, Dictionary<long, PhaseRecord> Records) StageTable(WorldLeague league, List<SeasonStage> stages, int index,
                                                                        string? group, int season)
    {
        var phase = StagePhase(stages, index, group);
        var order = (phase == null
                ? Table(league.CompetitionId, regularOnly: true)
                : Table(league.CompetitionId, phase: phase))
            .Select(r => r.ClubId).ToList();
        return (order, StageRecords(league.CompetitionId, season, phase));
    }

    /// <summary>The phase a stage's matches are kept under: one of its groups, or its single table.</summary>
    static string? StagePhase(List<SeasonStage> stages, int index, string? group)
    {
        var stage = stages[index];
        return group != null
            ? SeasonStages.PhaseOf(stage, stage.Groups.First(g => g.Name == group), index == 0)
            : StagePhases(stage, index).FirstOrDefault();
    }

    void BeginStage(WorldLeague league, List<SeasonStage> stages, int index, int season, DateOnly? on = null)
    {
        var stage = stages[index];
        // clubs already taken by another league's group this season don't play one of their own
        var elsewhere = ClubsInAnotherGroup(season, league.CompetitionId);
        var carry = new List<object>();
        var fixtures = new List<object>();
        var dates = StageDates(league, stages, index, on);
        var ordinal = 0;

        foreach (var group in stage.Groups)
        {
            var clubs = new List<long>();
            var records = new Dictionary<long, PhaseRecord>();
            // a group whose places lead somewhere is closed to a club that could not go there:
            // Moldova's Phase II Group 1 promotes its winner to the Super Liga, so a reserve side
            // whose first team plays there has no business in it and goes to the other group
            var sources = new List<(long Competition, string? Phase)>();
            var leadsTo = GroupLeadsTo(league, SeasonStages.PhaseOf(stage, group, index == 0) ?? stage.Name);
            foreach (var entry in group.From)
            {
                var from = entry.League == null ? league : LeagueIn(league, entry.League);
                if (from == null) continue;
                var theirStages = entry.League == null ? stages : SeasonStages.Of(from.League);
                var at = entry.League == null ? index - 1 : SourceStage(theirStages, entry.Group);
                if (at < 0 || at >= theirStages.Count) continue;
                var (order, made) = StageTable(from, theirStages, at, entry.Group, season);
                sources.Add((from.CompetitionId, StagePhase(theirStages, at, entry.Group)));
                var a = entry.Places.Count > 0 ? entry.Places[0] : 1;
                var b = entry.Places.Count > 1 ? entry.Places[^1] : a;
                var want = Math.Max(0, b - a + 1);
                for (var p = a; p <= order.Count && want > 0; p++)
                {
                    var club = order[p - 1];
                    // a club already taken into another league's group is gone, and its place
                    // with it; a club that may not join where this group leads simply stands
                    // down, and the next club in the table takes the place instead
                    if (entry.League == null && elsewhere.Contains(club)) { want--; continue; }
                    if (leadsTo.Any(into => !MayJoin(club, into))) continue;
                    clubs.Add(club);
                    want--;
                }
                foreach (var r in made) records.TryAdd(r.Key, r.Value);
            }
            clubs = clubs.Distinct().ToList();
            if (clubs.Count < 2) continue;
            // a group that counts only the matches among its own clubs reads those records again
            // with the others struck out: what a club took off a club in another group is gone
            if (group.Among)
            {
                var among = clubs.ToHashSet();
                records = new Dictionary<long, PhaseRecord>();
                foreach (var (competition, ph) in sources.Distinct())
                foreach (var r in StageRecords(competition, season, ph, among))
                    records.TryAdd(r.Key, r.Value);
            }
            ordinal++;
            var name = SeasonStages.PhaseOf(stage, group, index == 0) ?? stage.Name;

            foreach (var (club, at) in clubs.Select((c, i) => (c, i)))
            {
                var r = records.GetValueOrDefault(club) ?? new PhaseRecord(0, 0, 0, 0, 0, 0, 0);
                // a group may hand its clubs points for where they finished rather than carry what
                // they scored: Liga 3's relegation phase starts the fifth of a série on six and the
                // tenth on one, whatever either of them actually took off anybody
                if (group.Bonus.Count > 0) r = r with { Points = at < group.Bonus.Count ? group.Bonus[at] : 0 };
                // a group may carry something other than what the stage says: Moldova's
                // relegation group starts level while its championship group carries half
                var rule = group.Carry ?? stage.Carry;
                // and only the points come over. A club arrives with what the stage before was
                // worth to it and an otherwise clean sheet: the matches, wins and goals of that
                // stage belong to its table, not to this one, so the group's table counts the
                // group's own matches and ranks on the points the club brought plus what it wins here.
                carry.Add(new
                {
                    season, competitionId = league.CompetitionId, clubId = club, phase = name, ordinal,
                    points = group.Bonus.Count > 0 ? r.Points : Carried(r.Points, rule),
                    played = 0, won = 0, drawn = 0, lost = 0, goalsFor = 0, goalsAgainst = 0,
                });
            }

            var rng = Seeded.Rng(Require().Seed, 61, league.CompetitionId * 1000 + index * 100 + ordinal);
            var meetings = Math.Max(1, group.Rounds);
            var rounds = (clubs.Count % 2 == 0 ? clubs.Count - 1 : clubs.Count) * meetings;
            var groupDates = FixtureGenerator.Spread(dates[0], dates[^1], rounds, ClosedDays());
            foreach (var f in RoundRobin(clubs, meetings, rng, groupDates))
                fixtures.Add(new
                {
                    season, competitionId = league.CompetitionId, f.Round, date = Iso(f.Date), home = f.Home, away = f.Away,
                    phase = name,
                });
        }
        if (carry.Count == 0) return;

        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT OR REPLACE INTO career_phase_carry (season, competition_id, club_id, phase, ordinal, points, played, won, drawn, lost,
                                                       goals_for, goals_against)
            VALUES (@season, @competitionId, @clubId, @phase, @ordinal, @points, @played, @won, @drawn, @lost, @goalsFor, @goalsAgainst)
            """, carry, tx);
        _conn.Execute("""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, phase)
            VALUES (@season, @competitionId, @Round, @date, @home, @away, @phase)
            """, fixtures, tx);
        tx.Commit();
    }

    /// <summary>What a club takes into its group: everything, its points halved (rounded down), or nothing.</summary>
    static int Carried(int points, string carry) => carry switch
    {
        PhaseCarry.None => 0,
        PhaseCarry.Halved => points / 2,
        _ => points,
    };

    /// <summary>Clubs that a group of another league has already taken this season.</summary>
    HashSet<long> ClubsInAnotherGroup(int season, long competitionId) =>
        _conn.Rows<long>("""
            SELECT club_id FROM career_phase_carry WHERE season = @season AND competition_id <> @id
            """, new { season, id = competitionId }).ToHashSet();

    internal sealed record PhaseRecord(int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst, int Points);

    /// <summary>Each club's record in one stage's matches, which is what it may carry into the next.</summary>
    /// <param name="among">When given, only the matches both clubs of which are in it count.</param>
    Dictionary<long, PhaseRecord> StageRecords(long competitionId, int season, string? phase, IReadOnlySet<long>? among = null)
    {
        var rows = new Dictionary<long, PhaseRecord>();
        foreach (var f in _conn.Rows<(long Home, long Away, long? Hg, long? Ag)>($"""
                     SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture
                     WHERE season = @season AND competition_id = @id AND {(phase == null ? "phase IS NULL" : "phase = @phase")}
                     """, new { season, id = competitionId, phase }))
        {
            if (among != null && !(among.Contains(f.Home) && among.Contains(f.Away))) continue;
            rows.TryAdd(f.Home, new PhaseRecord(0, 0, 0, 0, 0, 0, 0));
            rows.TryAdd(f.Away, new PhaseRecord(0, 0, 0, 0, 0, 0, 0));
            if (f.Hg is not { } hg || f.Ag is not { } ag) continue;
            rows[f.Home] = Add(rows[f.Home], (int)hg, (int)ag);
            rows[f.Away] = Add(rows[f.Away], (int)ag, (int)hg);
        }
        return rows;

        static PhaseRecord Add(PhaseRecord r, int scored, int conceded) => r with
        {
            Played = r.Played + 1,
            Won = r.Won + (scored > conceded ? 1 : 0),
            Drawn = r.Drawn + (scored == conceded ? 1 : 0),
            Lost = r.Lost + (scored < conceded ? 1 : 0),
            GoalsFor = r.GoalsFor + scored,
            GoalsAgainst = r.GoalsAgainst + conceded,
            Points = r.Points + (scored > conceded ? 3 : scored == conceded ? 1 : 0),
        };
    }

    /// <summary>
    /// The days a stage is played over: what the file gives it, or its share of what is left of
    /// the league's own dates once the stages before it have been played.
    /// </summary>
    static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    List<DateOnly> StageDates(WorldLeague league, List<SeasonStage> stages, int index, DateOnly? on = null)
    {
        var season = Require().SeasonYear;
        var shift = ShiftFor(league.Country, season);
        var stage = stages[index];
        if (ParseDate(stage.Dates.First) is { } first)
        {
            var last = ParseDate(stage.Dates.Last) ?? first.AddDays(70);
            return [WorldCalendar.AddYears(first, shift), WorldCalendar.AddYears(last, shift)];
        }
        var played = _conn.ExecuteScalar<string?>("""
            SELECT max(date) FROM fixture WHERE competition_id = @id AND season = @season
            """, new { id = league.CompetitionId, season });
        var today = on ?? Require().Date;
        var from = (ParseDate(played) ?? today).AddDays(7);
        // the day's football is played before a stage is seen to be over, so a stage laid out
        // today would have its first matchday skipped: it starts tomorrow at the earliest
        if (from <= today) from = today.AddDays(1);
        var to = ParseDate(league.League.Dates.Last) is { } l ? WorldCalendar.AddYears(l, shift) : from.AddDays(70);
        var mine = StageRounds(stage, league.League.Clubs);
        // a stage belongs to its league's season and cannot be played after it. Where the football
        // before it has used the season up, the stage takes the weeks it needs from the end rather
        // than running past it: a league that splits still finishes inside its own year.
        var end = SeasonWindow(league, season)?.Ends ?? to;
        if (to > end) to = end;
        if (to <= from)
        {
            to = end;
            // taking the weeks back from the end must not reach into days already gone, or the
            // matches put there are never played at all
            if (to <= from) from = Max(to.AddDays(-7 * Math.Max(1, mine)), today.AddDays(1));
        }
        // the stages still to come share what is left, this one taking its own rounds' worth
        var rest = stages.Skip(index + 1).Sum(st => StageRounds(st, league.League.Clubs));
        if (rest > 0 && mine > 0)
            to = from.AddDays((int)((to.DayNumber - from.DayNumber) * (mine / (double)(mine + rest))));
        return [from, to];
    }

    /// <summary>
    /// The leagues a group's places lead to, read from the rules that name it: a promotion row or
    /// a play-off of this country whose places are taken off that group. A group nothing promotes
    /// out of leads nowhere and is open to everyone.
    /// </summary>
    List<long> GroupLeadsTo(WorldLeague league, string group)
    {
        var ids = new List<string>();
        foreach (var other in WorldLeagues().Where(l => l.CountryCode == league.CountryCode))
        {
            ids.AddRange(other.League.Promotion.Where(m => m.Group == group).Select(m => m.To));
            ids.AddRange(other.League.Playoffs.Where(po => po.Group == group && po.To != null).Select(po => po.To!));
            // a group that only feeds a play-off is not itself a way up — Moldova's Phase II
            // Group 2 is where the clubs that cannot be promoted actually play — so a club barred
            // from the prize stands down from the play-off, not from the group (see Run)
        }
        return ids.Distinct().Select(id => LeagueIn(league, id)?.CompetitionId).OfType<long>().ToList();
    }

    /// <summary>The match days a stage needs: its longest group's.</summary>
    internal static int StageRounds(SeasonStage stage, int clubs) =>
        stage.Groups.Count == 0 ? 0 : stage.Groups.Max(g => GroupRounds(g, clubs, stage.Groups.Count));

    static int GroupRounds(StageGroup group, int clubs, int groups)
    {
        var size = group.From.Count > 0
            ? group.From.Sum(e =>
            {
                var a = e.Places.Count > 0 ? e.Places[0] : 1;
                var b = e.Places.Count > 1 ? e.Places[^1] : a;
                return Math.Max(0, b - a + 1);
            })
            : Math.Max(2, clubs / Math.Max(1, groups));
        return size < 2 ? 0 : (size % 2 == 0 ? size - 1 : size) * Math.Max(1, group.Rounds);
    }

    // ---- reading a league played in stages ----

    /// <summary>The groups a league is in now, with what each club carried into its own.</summary>
    internal Dictionary<long, (string Phase, int Ordinal, PhaseRecord Carried)> CarryOf(long competitionId, int season) =>
        _conn.Rows<(long Club, string Phase, long Ordinal, long Points, long Played, long Won, long Drawn, long Lost, long GoalsFor, long GoalsAgainst)>("""
            SELECT club_id, phase, ordinal, points, played, won, drawn, lost, goals_for, goals_against
            FROM career_phase_carry WHERE season = @season AND competition_id = @id
            """, new { season, id = competitionId })
            .ToDictionary(r => r.Club, r => (r.Phase, (int)r.Ordinal,
                new PhaseRecord((int)r.Played, (int)r.Won, (int)r.Drawn, (int)r.Lost, (int)r.GoalsFor, (int)r.GoalsAgainst, (int)r.Points)));
}
