using System.Text;
using Dapper;
using FootballLifeModing.Domain.Schema;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// The talent ledger (docs/youth.md, part 0): where the world's ability is, how old it is, and what
/// flows in and out of the top of it from one season to the next. The season harness says the
/// leagues get weaker; this says why — too few coming in, too many going out, or the wrong ones.
/// <para>
/// Every player in the database is read once per snapshot, so the whole world is counted, not only
/// the leagues being played: a star born in Portugal and sold to England is part of the story.
/// </para>
/// </summary>
sealed class TalentLedger
{
    /// <summary>The ages at the start whose men are followed season by season.</summary>
    static readonly int[] Cohorts = [20, 24, 28, 31, 34];

    record Man(long Id, long? Club, long? Competition, int Level, double? Age, bool Youth, bool Generated,
               int Confederation, string? Nation, int? Potential, bool Retired);

    readonly SqliteConnection _conn;
    readonly long[] _leagues;
    readonly Dictionary<long, Man> _start;
    readonly Dictionary<int, List<long>> _cohorts;
    Dictionary<long, Man> _last;

    public TalentLedger(SqliteConnection conn, IEnumerable<long> leagues, string date)
    {
        _conn = conn;
        _leagues = leagues.ToArray();
        _start = _last = Snapshot(date);
        _cohorts = Cohorts.ToDictionary(a => a, a => _start.Values
            .Where(m => m.Club != null && !m.Retired && m.Age is { } age && (int)age == a).Select(m => m.Id).ToList());
    }

    Dictionary<long, Man> Snapshot(string date)
    {
        var on = DateOnly.Parse(date);
        return _conn.Query<(long Id, long? Club, long? Competition, long Level, string? Birth, long Youth, long Generated,
                            long? Confederation, string? Nation, long? Potential, long? Retired)>("""
                SELECT p.id, p.club_id, c.competition_id, p.level, p.birth_date, p.youth, p.generated,
                       n.confederation, n.name, g.potential, g.retired
                FROM player p LEFT JOIN club c ON c.id = p.club_id LEFT JOIN nation n ON n.id = p.nation_id
                LEFT JOIN player_growth g ON g.player_id = p.id
                """)
            .Select(r => new Man(r.Id, r.Club, r.Competition, (int)r.Level,
                DateOnly.TryParse(r.Birth, out var b) ? (on.DayNumber - b.DayNumber) / 365.25 : null,
                r.Youth != 0, r.Generated != 0, (int)(r.Confederation ?? 0), r.Nation,
                r.Potential is { } pot ? (int)pot : null, (r.Retired ?? 0) != 0))
            .ToDictionary(m => m.Id);
    }

    /// <summary>The ledger as it stands on this day, against the start and against the last time it was read.</summary>
    public string Read(string date, string when)
    {
        var now = Snapshot(date);
        var s = new StringBuilder($"\ntalent ledger, {when}\n");
        static bool Playing(Man m) => m.Club != null && !m.Retired;
        var atClubs = now.Values.Where(Playing).ToList();
        var startClubs = _start.Values.Where(Playing).ToList();

        // the world by level band, and the five leagues on their own
        string Bands(IReadOnlyCollection<Man> men)
        {
            var ages = men.Where(m => m.Age != null).Select(m => m.Age!.Value).DefaultIfEmpty(0);
            return $"{men.Count,8}{men.Count(m => m.Level >= 85),6}{men.Count(m => m.Level is >= 80 and < 85),7}"
                 + $"{men.Count(m => m.Level is >= 75 and < 80),7}{men.Count(m => m.Level is >= 70 and < 75),7}"
                 + $"{men.Count(m => m.Level < 70),8}{ages.Average(),7:0.0}";
        }
        s.Append($"  {"club players",-22}{"all",8}{"85+",6}{"80-84",7}{"75-79",7}{"70-74",7}{"<70",8}{"age",7}\n");
        s.Append($"  {"world, now",-22}{Bands(atClubs)}\n");
        s.Append($"  {"world, at the start",-22}{Bands(startClubs)}\n");
        var five = atClubs.Where(m => m.Competition is { } c && _leagues.Contains(c)).ToList();
        var fiveStart = startClubs.Where(m => m.Competition is { } c && _leagues.Contains(c)).ToList();
        s.Append($"  {"top leagues, now",-22}{Bands(five)}\n");
        s.Append($"  {"top leagues, start",-22}{Bands(fiveStart)}\n");

        // the age pyramid, now against the start
        s.Append($"\n  age pyramid (club players): {"age",3} {"now",7} {"start",7} {"level",6} {"start",6} {"75+",5} {"start",6} {"80+",4} {"start",6}\n");
        for (var age = 15; age <= 40; age++)
        {
            var a = atClubs.Where(m => m.Age is { } x && (int)x == age).ToList();
            var b = startClubs.Where(m => m.Age is { } x && (int)x == age).ToList();
            s.Append($"  {"",27}{age,3} {a.Count,7} {b.Count,7} {(a.Count > 0 ? a.Average(m => m.Level) : 0),6:0.0} "
                   + $"{(b.Count > 0 ? b.Average(m => m.Level) : 0),6:0.0} {a.Count(m => m.Level >= 75),5} {b.Count(m => m.Level >= 75),6} "
                   + $"{a.Count(m => m.Level >= 80),4} {b.Count(m => m.Level >= 80),6}\n");
        }

        // flows across 80 and 75 since the last reading
        foreach (var bar in new[] { 80, 75 })
        {
            int grew = 0, arrived = 0, declined = 0, retired = 0, unsigned = 0;
            foreach (var m in now.Values)
            {
                var was = _last.GetValueOrDefault(m.Id);
                var wasIn = was != null && Playing(was) && was.Level >= bar;
                var isIn = Playing(m) && m.Level >= bar;
                if (!wasIn && isIn)
                {
                    // past the bar by getting better, or already past it and new to the world or back at a club
                    if (was != null && was.Level < bar) grew++;
                    else arrived++;
                }
                else if (wasIn && !isIn)
                {
                    if (m.Retired) retired++;
                    else if (m.Club == null) unsigned++;
                    else declined++;
                }
            }
            s.Append($"\n  {bar}+ since the last reading: in {grew + arrived} (grew {grew}, new or back at a club {arrived}), "
                   + $"out {declined + retired + unsigned} (declined {declined}, retired {retired}, left clubs unsigned {unsigned})");
        }
        s.Append('\n');

        // who retired, by age
        var gone = now.Values.Where(m => m.Retired && _last.TryGetValue(m.Id, out var was) && !was.Retired).ToList();
        s.Append($"\n  retired since the last reading: {gone.Count}, by age: "
               + string.Join(" ", gone.Where(m => m.Age != null).GroupBy(m => Math.Min(40, (int)m.Age!.Value)).OrderBy(g => g.Key)
                   .Select(g => $"{g.Key}{(g.Key == 40 ? "+" : "")}:{g.Count()}"))
               + $"; at 80+: {gone.Count(m => _last[m.Id].Level >= 80)}, at 75+: {gone.Count(m => _last[m.Id].Level >= 75)}\n");

        // ceilings lost by the young since the last reading
        var lost = now.Values.Where(m => Playing(m) && m.Age is <= 23.99 && m.Potential is { } p
                                         && _last.TryGetValue(m.Id, out var was) && was.Potential is { } q && p < q)
            .Select(m => (m, Points: _last[m.Id].Potential!.Value - m.Potential!.Value)).ToList();
        var academy = lost.Where(x => x.m.Youth).ToList();
        var young = lost.Where(x => !x.m.Youth).ToList();
        var future = atClubs.Where(m => m.Age is <= 21.99 && m.Potential >= 80).ToList();
        var fellBelow = now.Values.Count(m => m.Potential < 80 && _last.TryGetValue(m.Id, out var was) && was.Potential >= 80);
        s.Append($"  ceilings lost (23 or under): academy {academy.Sum(x => x.Points)} points over {academy.Count} boys, "
               + $"squad players {young.Sum(x => x.Points)} points over {young.Count}; "
               + $"21 or under who could reach 80: {future.Count}, of whom 85+: {future.Count(m => m.Potential >= 85)}; "
               + $"ceilings fallen below 80: {fellBelow}\n");

        // where the 80+ men are from, and where they play
        var stars = atClubs.Where(m => m.Level >= 80).ToList();
        var starsStart = startClubs.Where(m => m.Level >= 80).ToList();
        string Conf(IEnumerable<Man> men) => string.Join(" ", men.GroupBy(m => m.Confederation).OrderByDescending(g => g.Count())
            .Select(g => $"{(g.Key > 0 && g.Key < Schemas.Confederations.Length ? Schemas.Confederations[g.Key] : "?")} {g.Count()}"));
        s.Append($"  80+ by confederation: now {Conf(stars)} | start {Conf(starsStart)}\n");
        s.Append($"  80+ by nation, now: {string.Join(", ", stars.GroupBy(m => m.Nation ?? "?").OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key} {g.Count()}"))}\n");
        s.Append($"  80+ in the top leagues: {stars.Count(m => m.Competition is { } c && _leagues.Contains(c))} of {stars.Count} "
               + $"(start {starsStart.Count(m => m.Competition is { } c && _leagues.Contains(c))} of {starsStart.Count}); "
               + $"80+ aged 23 or under: {stars.Count(m => m.Age < 24)} (start {starsStart.Count(m => m.Age < 24)})\n");

        // the made-up players: how many there are and whether any of them became anybody
        var made = atClubs.Where(m => m.Generated).ToList();
        s.Append($"  made-up players at clubs: {made.Count} (made since the last reading: {now.Values.Count(m => m.Generated && !_last.ContainsKey(m.Id))}), "
               + $"75+: {made.Count(m => m.Level >= 75)}, 80+: {made.Count(m => m.Level >= 80)}\n");

        // squad sizes, over the clubs with a league place
        var clubs = atClubs.Where(m => m.Competition != null).GroupBy(m => m.Club!.Value).ToList();
        var clubsStart = startClubs.Where(m => m.Competition != null).GroupBy(m => m.Club!.Value).ToList();
        string Sizes(List<IGrouping<long, Man>> g) => g.Count == 0 ? "-"
            : $"{g.Count} clubs, {g.Average(x => x.Count()):0.0} names, {g.Average(x => x.Count(m => !m.Youth)):0.0} seniors, "
            + $"{g.Average(x => x.Count(m => m.Youth)):0.0} in the academy";
        static int Free(Dictionary<long, Man> w) => w.Values.Count(m => m.Club == null && !m.Retired && m.Age is < 41);
        s.Append($"  squads: now {Sizes(clubs)}, {Free(now)} free agents | start {Sizes(clubsStart)}, {Free(_start)} free agents\n");

        // the men followed from the start
        s.Append($"\n  followed from the start: {"age then",8} {"men",6} {"at clubs",9} {"retired",8} {"no club",8} {"level then",11} {"level now",10}\n");
        foreach (var (age, ids) in _cohorts)
        {
            var then = ids.Select(id => _start[id]).ToList();
            var later = ids.Select(id => now.GetValueOrDefault(id)).Where(m => m != null).Select(m => m!).ToList();
            var playing = later.Where(Playing).ToList();
            s.Append($"  {"",24}{age,8} {ids.Count,6} {playing.Count,9} {later.Count(m => m.Retired),8} "
                   + $"{later.Count(m => !m.Retired && m.Club == null),8} {then.Average(m => m.Level),11:0.0} "
                   + $"{(playing.Count > 0 ? playing.Average(m => m.Level) : 0),10:0.0}\n");
        }

        _last = now;
        return s.ToString();
    }
}
