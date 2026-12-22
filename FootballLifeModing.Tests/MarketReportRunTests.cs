using System.Globalization;
using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// The world's transfer market, measured (docs/world-market-plan.md, item 0): a career on the real
/// world played through its windows, and what the clubs did in each — signings by kind, the share
/// from home, how many each club made and who made the most, squad sizes, and when in the window
/// the deals came. Re-run after every change to the market; a change that moves the home share out
/// of 60–70% is not done. Skipped unless asked for:
///   FL26_MARKET=/tmp/market.txt dotnet test --filter MarketReportRunTests
/// FL26_MARKET_UNTIL is the last day to play (2027-09-02), FL26_WORLD another database,
/// FL26_COUNTRIES the structure files to play.
/// </summary>
public class MarketReportRunTests
{
    static readonly string[] Countries =
        ["england", "spain", "germany", "italy", "france", "portugal", "netherlands", "ukraine", "poland", "brazil", "argentina", "japan"];

    [Fact]
    public void The_world_market_through_its_windows()
    {
        if (Environment.GetEnvironmentVariable("FL26_MARKET") is not { Length: > 0 } reportPath) return;
        var world = Environment.GetEnvironmentVariable("FL26_WORLD") is { Length: > 0 } w ? w : DefaultDatabase();
        var until = DateOnly.Parse(Environment.GetEnvironmentVariable("FL26_MARKET_UNTIL") is { Length: > 0 } u ? u : "2027-09-02",
            CultureInfo.InvariantCulture);
        var names = (Environment.GetEnvironmentVariable("FL26_COUNTRIES") is { Length: > 0 } list
                ? list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Countries)
            .Where(n => File.Exists(StructureTests.RepoFile("data", "structures", n + ".json"))).ToArray();

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        foreach (var n in names) File.Copy(StructureTests.RepoFile("data", "structures", n + ".json"), Path.Combine(structures, n + ".json"));
        File.Copy(StructureTests.RepoFile("data", "structures", "calendar.json"), Path.Combine(structures, "calendar.json"));
        var bodies = Path.Combine(structures, "confederations");
        Directory.CreateDirectory(bodies);
        foreach (var (folder, body) in new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll())
            BodyStore.Save(Path.Combine(bodies, Path.GetFileName(folder)), body);
        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }
        using var db = WorldDb.Open(copy);
        var c = db.Connection;
        var game = new CareerGame(db, structures);
        var top = StructureStore.Load(Path.Combine(structures, names[0] + ".json")).Leagues.OrderBy(l => l.Level).First();
        var club = c.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id
            WHERE co.source_name IN @sources AND c.kind = 0 AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = c.id)
            ORDER BY c.id LIMIT 1
            """, new { sources = top.Source });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var info = game.Start("Market", club, seed: 7);
        // the squads as the career begins, its youth brought up, for how far the clubs' mixes have moved by the end
        var startMix = Mix(c);
        // and the biggest squads, what they are made of, on the first day and every September beside it
        File.WriteAllText(reportPath + ".squads", SquadSizeRunTests.Describe(db, game, DateOnly.Parse(info.Date, CultureInfo.InvariantCulture)));
        var yearly = new List<(DateOnly On, List<MixRow> Rows)>();
        var nextMix = new DateOnly(DateOnly.Parse(info.Date, CultureInfo.InvariantCulture).Year, 9, 2);
        var begun = DateOnly.Parse(info.Date, CultureInfo.InvariantCulture);
        for (var i = 0; i < 5000; i++)
        {
            var step = game.Continue();
            if (step.Stopped == "match" && game.NextToPlay(club) is { } f) game.Simulate(f);
            var today = DateOnly.Parse(step.Date, CultureInfo.InvariantCulture);
            // the squads once a year, the summer window shut, so a slow drift shows season by season
            if (today >= nextMix)
            {
                yearly.Add((today, Mix(c)));
                File.AppendAllText(reportPath + ".squads", SquadSizeRunTests.Describe(db, game, today));
                nextMix = nextMix.AddYears(1);
            }
            if (today >= until) break;
        }

        var r = new StringBuilder($"== market report: {string.Join(",", names)}; {begun}..{until}; took {clock.Elapsed.TotalMinutes:0} min\n");
        // the clubs measured: those of the countries played, in their leagues
        var nations = c.Query<long>("""
            SELECT DISTINCT cl.nation_id FROM club cl JOIN competition co ON co.id = cl.competition_id
            WHERE co.source_name IN @sources
            """, new { sources = names.SelectMany(n => StructureStore.Load(Path.Combine(structures, n + ".json")).Leagues.SelectMany(l => l.Source)).ToList() }).ToList();
        var measured = c.Query<(long Id, string Name, long Nation, long Competition)>("""
            SELECT cl.id, cl.name, cl.nation_id, cl.competition_id FROM club cl WHERE cl.kind = 0 AND cl.nation_id IN @nations
              AND cl.competition_id IS NOT NULL
            """, new { nations }).ToDictionary(x => x.Id);

        foreach (var (from, to, label) in Windows(begun, until))
        {
            // every signing of the window by a measured club: paid, free, loan
            var moves = c.Query<(string Date, long Player, long? From, long To, long Fee, string Kind)>("""
                SELECT date, player_id, from_club_id, to_club_id, fee, CASE WHEN from_club_id IS NULL THEN 'free' ELSE 'paid' END
                FROM transfer WHERE to_club_id IS NOT NULL AND date BETWEEN @from AND @to
                UNION ALL SELECT started, player_id, owner_club_id, club_id, 0, 'loan' FROM loan WHERE started BETWEEN @from AND @to
                UNION ALL SELECT started, player_id, owner_club_id, club_id, 0, 'loan' FROM loan_past WHERE started BETWEEN @from AND @to
                """, new { from = Iso(from), to = Iso(to) }).Where(m => measured.ContainsKey(m.To)).ToList();
            var nationOf = c.Query<(long Id, long? Nation)>("SELECT id, nation_id FROM club").ToDictionary(x => x.Id, x => x.Nation);
            var withClub = moves.Where(m => m.From is { } f && nationOf.ContainsKey(f)).ToList();
            var home = withClub.Count(m => nationOf[m.From!.Value] == measured[m.To].Nation);
            var clubs = measured.Count;
            r.Append($"\n-- {label} ({from}..{to}): {moves.Count} signings by {clubs} clubs, {moves.Count / (double)clubs:0.0} each — "
                   + $"{moves.Count(m => m.Kind == "paid")} paid, {moves.Count(m => m.Kind == "free")} free, {moves.Count(m => m.Kind == "loan")} loans; "
                   + $"from home {Pct(home, withClub.Count)} of {withClub.Count} with a club behind them; "
                   + $"bought only (loans apart) {Pct(withClub.Count(m => m.Kind != "loan" && nationOf[m.From!.Value] == measured[m.To].Nation), withClub.Count(m => m.Kind != "loan"))}\n");
            var perClub = measured.Keys.ToDictionary(id => id, id => moves.Where(m => m.To == id).ToList());
            var counts = perClub.Values.Select(v => v.Count).OrderBy(x => x).ToList();
            r.Append($"   per club: none {counts.Count(x => x == 0)}, median {counts[counts.Count / 2]}, 90th {counts[(int)(counts.Count * 0.9)]}, most {counts.Last()}\n");
            foreach (var (id, m) in perClub.OrderByDescending(p => p.Value.Count).Take(8))
            {
                var abroad = m.Count(x => x.From is { } f && nationOf.ContainsKey(f) && nationOf[f] != measured[id].Nation);
                r.Append($"   {measured[id].Name,-28} {m.Count,3} in ({m.Count(x => x.Kind == "paid")} paid, {m.Count(x => x.Kind == "free")} free, "
                       + $"{m.Count(x => x.Kind == "loan")} loans), {abroad} from abroad\n");
            }
            // the clubs taking most from abroad, by share, with at least five in
            foreach (var (id, m) in perClub.Where(p => p.Value.Count >= 5)
                         .Select(p => (p.Key, p.Value, Abroad: p.Value.Count(x => x.From is { } f && nationOf.ContainsKey(f) && nationOf[f] != measured[p.Key].Nation)))
                         .OrderByDescending(x => x.Abroad / (double)x.Value.Count).Take(5).Select(x => (x.Key, x.Value)))
            {
                // its way, and where its men came from, so a club buying everything abroad can be traced
                var way = c.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'career_club_way'") > 0
                    ? c.ExecuteScalar<string?>("SELECT purpose || ', was ' || round(share * 100) || '% foreign' FROM career_club_way WHERE club_id = @id", new { id }) : null;
                var natName = c.Query<(long Id, string Name)>("SELECT id, name FROM nation").ToDictionary(x => x.Id, x => x.Name);
                var cameFrom = string.Join(" ", m.Where(x => x.From is { } f && nationOf.ContainsKey(f) && nationOf[f] != measured[id].Nation)
                    .GroupBy(x => nationOf[x.From!.Value]).OrderByDescending(g => g.Count())
                    .Select(g => $"{(g.Key is { } k ? natName.GetValueOrDefault(k) : "?")} {g.Count()}"));
                r.Append($"   abroad: {measured[id].Name,-28} {m.Count(x => x.From is { } f && nationOf.ContainsKey(f) && nationOf[f] != measured[id].Nation)} of {m.Count} ({way}; from {cameFrom})\n");
            }
            // each country's bought signings from home (loans apart), and how many of its clubs bought
            // most of theirs abroad, so a country where that is the rule stands out
            var nationName = c.Query<(long Id, string Name)>("SELECT id, name FROM nation").ToDictionary(x => x.Id, x => x.Name);
            bool Abroad((string Date, long Player, long? From, long To, long Fee, string Kind) x) =>
                x.From is { } f && nationOf.ContainsKey(f) && nationOf[f] != measured[x.To].Nation;
            bool Bought((string Date, long Player, long? From, long To, long Fee, string Kind) x) =>
                x.Kind != "loan" && x.From is { } f && nationOf.ContainsKey(f);
            r.Append("   by country (bought, loans apart): " + string.Join("; ", measured.Values.GroupBy(m => m.Nation).OrderBy(g => nationName.GetValueOrDefault(g.Key)).Select(g =>
            {
                var bought = g.SelectMany(m => perClub[m.Id]).Where(Bought).ToList();
                var mostlyAbroad = g.Count(m => perClub[m.Id].Count(Bought) >= 3 && perClub[m.Id].Where(Bought).Count(Abroad) * 2 > perClub[m.Id].Count(Bought));
                return $"{nationName.GetValueOrDefault(g.Key)} {Pct(bought.Count(x => !Abroad(x)), bought.Count)} home of {bought.Count}, {mostlyAbroad} clubs mostly abroad";
            })) + "\n");
            // and every Ukrainian club, league by league: what it signed and where from
            var competitionName = c.Query<(long Id, string Name)>("SELECT id, name FROM competition").ToDictionary(x => x.Id, x => x.Name);
            foreach (var g in measured.Values.Where(m => nationName.GetValueOrDefault(m.Nation) == "Ukraine").GroupBy(m => m.Competition)
                         .OrderBy(g => competitionName.GetValueOrDefault(g.Key)))
            {
                r.Append($"   Ukraine, {competitionName.GetValueOrDefault(g.Key)}:\n");
                foreach (var m in g.OrderByDescending(x => perClub[x.Id].Count).ThenBy(x => x.Name))
                {
                    var ms = perClub[m.Id];
                    var bought = ms.Where(Bought).ToList();
                    var ukLoans = ms.Where(x => x.Kind == "loan").ToList();
                    r.Append($"     {m.Name,-28} {ms.Count,3} in: bought {bought.Count} ({bought.Count(Abroad)} abroad), free {ms.Count(x => x.Kind == "free")}, "
                           + $"loans {ukLoans.Count} ({ukLoans.Count(Abroad)} abroad)\n");
                }
            }
            // when: by weekday, and by week of the window
            r.Append("   by weekday: " + string.Join(" ", moves.GroupBy(m => DateOnly.Parse(m.Date, CultureInfo.InvariantCulture).DayOfWeek)
                .OrderBy(g => g.Key).Select(g => $"{g.Key.ToString()[..3]} {g.Count()}")) + "\n");
            r.Append("   by week: " + string.Join(" ", moves.GroupBy(m => (DateOnly.Parse(m.Date, CultureInfo.InvariantCulture).DayNumber - from.DayNumber) / 7)
                .OrderBy(g => g.Key).Select(g => $"{g.Key + 1}:{g.Count()}")) + "\n");
            // the reasons deals fell through, where the market keeps them (item 6)
            if (c.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'career_world_collapse'") > 0)
                r.Append("   fell through: " + string.Join(", ", c.Query<(string Why, long N)>(
                    "SELECT stage || ': ' || reason, count(*) FROM career_world_collapse WHERE date BETWEEN @from AND @to GROUP BY stage, reason ORDER BY 2 DESC LIMIT 8",
                    new { from = Iso(from), to = Iso(to) }).Select(x => $"{x.Why} {x.N}")) + "\n");
            // the loans of the window, every club of the countries played (item 3): abroad, ages, fees, options
            var loans = c.Query<(long Player, long Owner, long Club, string Started, string Born, long Fee, long? Option, long Obligation)>("""
                SELECT l.player_id, l.owner_club_id, l.club_id, l.started, p.birth_date, coalesce(l.fee, 0), l.option_fee, l.obligation
                FROM (SELECT player_id, owner_club_id, club_id, started, fee, option_fee, obligation FROM loan
                      UNION ALL SELECT player_id, owner_club_id, club_id, started, fee, option_fee, obligation FROM loan_past) l
                JOIN player p ON p.id = l.player_id WHERE l.started BETWEEN @from AND @to
                """, new { from = Iso(from), to = Iso(to) }).Where(l => measured.ContainsKey(l.Club)).ToList();
            if (loans.Count > 0)
            {
                int AgeAt(string born, string day) => (int)((DateOnly.Parse(day, CultureInfo.InvariantCulture).DayNumber
                                                             - DateOnly.Parse(born, CultureInfo.InvariantCulture).DayNumber) / 365.25);
                var ages = loans.Select(l => AgeAt(l.Born, l.Started)).ToList();
                var loanAbroad = loans.Count(l => nationOf.GetValueOrDefault(l.Owner) != measured[l.Club].Nation);
                var perBorrower = loans.GroupBy(l => l.Club).Select(g => g.Count()).OrderBy(x => x).ToList();
                r.Append($"   loans: {loans.Count} to {perBorrower.Count} clubs (most {perBorrower.Last()}), abroad {Pct(loanAbroad, loans.Count)}; "
                       + $"under 24 {Pct(ages.Count(a => a <= 23), ages.Count)}, 24-29 {ages.Count(a => a is > 23 and < 30)}, 30+ {ages.Count(a => a >= 30)}; "
                       + $"with a fee {loans.Count(l => l.Fee > 0)} (€{loans.Sum(l => l.Fee) / 1_000_000.0:0.0}m), "
                       + $"options {loans.Count(l => l.Option != null && l.Obligation == 0)}, obligations {loans.Count(l => l.Obligation != 0)}\n");
            }
        }

        // loanees play: a loan is for minutes. Of the summer's loans to measured clubs, how many
        // started half the matches their borrower's busiest man started that season (item 3)
        var summer = begun.Month >= 6 ? begun.Year : begun.Year - 1;
        var lent = c.Query<(long Player, long Club, string Outcome)>("""
            SELECT player_id, club_id, '' FROM loan WHERE started BETWEEN @from AND @to
            UNION ALL SELECT player_id, club_id, outcome FROM loan_past WHERE started BETWEEN @from AND @to
            """, new { from = $"{summer}-06-01", to = $"{summer}-09-01" }).Where(l => measured.ContainsKey(l.Club)).ToList();
        if (lent.Count > 0)
        {
            var played = lent.Count(l =>
            {
                var mine = c.ExecuteScalar<long>("SELECT coalesce(sum(starts), 0) FROM player_season WHERE player_id = @p AND club_id = @k AND season = @summer",
                    new { p = l.Player, k = l.Club, summer });
                var most = c.ExecuteScalar<long>("SELECT coalesce(max(starts), 0) FROM player_season WHERE club_id = @k AND season = @summer",
                    new { k = l.Club, summer });
                return most > 0 && mine * 2 >= most;
            });
            r.Append($"\n-- summer {summer} loanees who started half their borrower's matches: {Pct(played, lent.Count)} of {lent.Count}; "
                   + "ended: " + string.Join(", ", lent.Where(l => l.Outcome != "").GroupBy(l => l.Outcome).Select(g => $"{g.Key} {g.Count()}")) + "\n");
        }

        // each club's mix of home men and foreigners, at the start and now (docs/home-and-abroad-plan.md):
        // by country, by the level of the man, and for the clubs whose way of buying the plan names
        var endMix = Mix(c);
        var nationNames = c.Query<(long Id, string Name)>("SELECT id, name FROM nation").ToDictionary(x => x.Id, x => x.Name);
        string Share(IEnumerable<MixRow> rows) { var l = rows.ToList(); return Pct(l.Count(x => x.Foreign), l.Count); }
        var startIn = startMix.Where(m => measured.ContainsKey(m.Club)).ToList();
        var endIn = endMix.Where(m => measured.ContainsKey(m.Club)).ToList();
        r.Append($"\n-- foreigners in senior squads, start → {until}: all {Share(startIn)} → {Share(endIn)}\n");
        r.Append("   by country: " + string.Join("; ", measured.Values.Select(m => m.Nation).Distinct().OrderBy(n => nationNames.GetValueOrDefault(n))
            .Select(n => $"{nationNames.GetValueOrDefault(n)} {Share(startIn.Where(x => measured[x.Club].Nation == n))} → {Share(endIn.Where(x => measured[x.Club].Nation == n))}")) + "\n");
        r.Append($"   year by year: start {Share(startIn)}, " + string.Join(", ", yearly.Select(y =>
            $"{y.On} {Share(y.Rows.Where(x => measured.ContainsKey(x.Club)))} of {y.Rows.Count(x => measured.ContainsKey(x.Club))}")) + "\n");
        foreach (var n in measured.Values.Select(m => m.Nation).Distinct().OrderBy(n => nationNames.GetValueOrDefault(n)))
            r.Append($"     {nationNames.GetValueOrDefault(n)}: {Share(startIn.Where(x => measured[x.Club].Nation == n))}, " + string.Join(", ", yearly.Select(y =>
                Share(y.Rows.Where(x => measured.TryGetValue(x.Club, out var m) && m.Nation == n)))) + "\n");
        r.Append("   by level: " + string.Join("; ", Enumerable.Range(18, 10).Select(b =>
            $"{b * 3}-{b * 3 + 2} {Share(startIn.Where(x => x.Level / 3 == b))} → {Share(endIn.Where(x => x.Level / 3 == b))}")) + "\n");
        var named = new[] { "Chelsea", "Real Madrid", "Manchester City", "Benfica", "FC Porto", "Barcelona", "Shakhtar Donetsk",
            "Polissia Zhytomyr", "Athletic Club", "Dynamo Kyiv", "Inhulets Petrove", "Ajax", "PSV" };
        var idOf = c.Query<(long Id, string Name)>("SELECT id, name FROM club WHERE name IN @named AND kind = 0", new { named })
            .GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().Id);
        r.Append("   clubs: " + string.Join("; ", named.Where(idOf.ContainsKey).Select(n =>
            $"{n} {Share(startMix.Where(x => x.Club == idOf[n]))} of {startMix.Count(x => x.Club == idOf[n])} → {Share(endMix.Where(x => x.Club == idOf[n]))} of {endMix.Count(x => x.Club == idOf[n])}")) + "\n");
        // and how each named club's mix moved: who came and who went, men of its own country and foreigners
        var mixNation = c.Query<(long Id, long? Nation)>("SELECT cl.id, co.nation_id FROM club cl JOIN competition co ON co.id = cl.competition_id")
            .ToDictionary(x => x.Id, x => x.Nation);
        foreach (var n in named.Where(idOf.ContainsKey))
        {
            var id = idOf[n];
            var flows = c.Query<(string Kind, long? Nation, long In)>("""
                SELECT 'bought', p.nation_id, 1 FROM transfer t JOIN player p ON p.id = t.player_id WHERE t.to_club_id = @id AND t.from_club_id IS NOT NULL AND t.date >= @from
                UNION ALL SELECT 'free', p.nation_id, 1 FROM transfer t JOIN player p ON p.id = t.player_id WHERE t.to_club_id = @id AND t.from_club_id IS NULL AND t.date >= @from
                UNION ALL SELECT 'sold', p.nation_id, 0 FROM transfer t JOIN player p ON p.id = t.player_id WHERE t.from_club_id = @id AND t.to_club_id IS NOT NULL AND t.date >= @from
                UNION ALL SELECT 'released', p.nation_id, 0 FROM transfer t JOIN player p ON p.id = t.player_id WHERE t.from_club_id = @id AND t.to_club_id IS NULL AND t.date >= @from
                UNION ALL SELECT 'borrowed', p.nation_id, 1 FROM (SELECT player_id, club_id, started FROM loan UNION ALL SELECT player_id, club_id, started FROM loan_past) l
                    JOIN player p ON p.id = l.player_id WHERE l.club_id = @id AND l.started >= @from
                UNION ALL SELECT 'promoted/other', NULL, 0 WHERE 0
                """, new { id, from = Iso(begun) }).ToList();
            var home = mixNation.GetValueOrDefault(id);
            r.Append($"   {n}: " + string.Join(", ", flows.GroupBy(f => f.Kind).Select(g =>
                $"{g.Key} {g.Count(f => f.Nation == home)} home/{g.Count(f => f.Nation != home)} foreign")) + "\n");
        }
        // every club's way of buying, where the career keeps one (docs/home-and-abroad-plan.md, A and C)
        if (c.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'career_club_way'") > 0)
        {
            r.Append("   ways: " + string.Join(", ", c.Query<(string Purpose, long N)>(
                "SELECT purpose, count(*) FROM career_club_way GROUP BY purpose ORDER BY 2 DESC").Select(x => $"{x.Purpose} {x.N}")) + "\n");
            r.Append("   named clubs' ways: " + string.Join("; ", named.Where(idOf.ContainsKey).Select(n =>
                $"{n} {c.ExecuteScalar<string?>("SELECT purpose || ', ' || (SELECT count(*) FROM career_club_scouting s WHERE s.club_id = w.club_id) || ' countries' FROM career_club_way w WHERE club_id = @id", new { id = idOf[n] })}")) + "\n");
        }

        // squads now
        var sizes = measured.Keys.Select(id => c.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @id AND youth = 0", new { id }))
            .OrderBy(x => x).ToList();
        r.Append($"\n-- squads on {until}: seniors fewest {sizes.First()}, median {sizes[sizes.Count / 2]}, most {sizes.Last()}; "
               + $"under 20: {sizes.Count(x => x < 20)}, over 35: {sizes.Count(x => x > 35)}\n");
        File.AppendAllText(reportPath, r.ToString() + "\n");
    }

    record MixRow(long Club, int Level, bool Foreign);

    /// <summary>
    /// Every senior a club holds, out on loan or not: his club, his level, and whether he is from
    /// another country than his club's league. A man lent out is still his club's: counted where he
    /// plays, a club that lends its young men of its own country looks more foreign than it is.
    /// </summary>
    /// And a reserve side's men are its first team's (CareerGame.Family): its young men move between
    /// the sides with no transfer, so a family is counted as one, at its first team.
    static List<MixRow> Mix(SqliteConnection c)
    {
        var parent = c.Query<(long Club, long Parent)>("SELECT id, parent_club_id FROM club WHERE parent_club_id IS NOT NULL")
            .ToDictionary(x => x.Club, x => x.Parent);
        long Root(long club) { for (var i = 0; i < 5 && parent.TryGetValue(club, out var up); i++) club = up; return club; }
        var nationOf = c.Query<(long Club, long? Nation)>("SELECT cl.id, co.nation_id FROM club cl JOIN competition co ON co.id = cl.competition_id")
            .ToDictionary(x => x.Club, x => x.Nation);
        return c.Query<(long Club, long Level, long? Nation)>("""
            SELECT coalesce(l.owner_club_id, p.club_id), p.level, p.nation_id FROM player p
            LEFT JOIN loan l ON l.player_id = p.id WHERE p.youth = 0 AND p.club_id IS NOT NULL
            """).Select(x => (Club: Root(x.Club), x.Level, x.Nation)).Where(x => nationOf.ContainsKey(x.Club))
            .Select(x => new MixRow(x.Club, (int)x.Level, x.Nation is not { } n || n != nationOf[x.Club])).ToList();
    }

    static string Pct(int part, int all) => all == 0 ? "-" : $"{100.0 * part / all:0}%";
    static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The windows between two days: summer (1 Jun – 1 Sep) and winter (January).</summary>
    static IEnumerable<(DateOnly From, DateOnly To, string Label)> Windows(DateOnly from, DateOnly to)
    {
        for (var y = from.Year - 1; y <= to.Year; y++)
        {
            var summer = (new DateOnly(y, 6, 1), new DateOnly(y, 9, 1), $"summer {y}");
            var winter = (new DateOnly(y, 1, 1), new DateOnly(y, 1, 31), $"winter {y}");
            foreach (var x in new[] { winter, summer })
                if (x.Item2 >= from && x.Item1 <= to) yield return (x.Item1 < from ? from : x.Item1, x.Item2 > to ? to : x.Item2, x.Item3);
        }
    }

    static string DefaultDatabase()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var now = Path.Combine(data, "FL26Database");
        var old = Path.Combine(data, "FL26CareerMode");
        return Path.Combine(Directory.Exists(now) ? now : old, "world.fl26db");
    }
}
