using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using FootballLifeModing.Domain.Schema;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// Several countries played together for several seasons, transfers and all: the way to see
/// whether the big leagues' tables, cups and market look like football over time. Skipped unless
/// asked for:
///   FL26_TOP=204,236,210,215,208 FL26_SEASONS=3 dotnet test --filter TopLeaguesRunTests
/// FL26_WORLD names another database, FL26_REPORT where the report goes.
/// </summary>
public class TopLeaguesRunTests
{
    [Fact]
    public void The_top_leagues_play_seasons_with_transfers()
    {
        if (Environment.GetEnvironmentVariable("FL26_TOP") is not { Length: > 0 } ask) return;
        var codes = ask.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        var seasons = int.TryParse(Environment.GetEnvironmentVariable("FL26_SEASONS"), out var n) ? Math.Max(1, n) : 3;
        var world = Environment.GetEnvironmentVariable("FL26_WORLD") is { Length: > 0 } w ? w : DefaultDatabase();
        Assert.True(File.Exists(world), $"no world database at {world}");

        using var tmp = new TempDir();
        var structures = tmp.Sub("structures");
        var files = codes.Select(StructureFileOf).ToList();
        foreach (var f in files) File.Copy(f, Path.Combine(structures, Path.GetFileName(f)));
        // and the confederations, whose club competitions are what a country's best clubs play midweek
        var bodies = Path.Combine(structures, "confederations");
        Directory.CreateDirectory(bodies);
        foreach (var (folder, body) in new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll())
            BodyStore.Save(Path.Combine(bodies, Path.GetFileName(folder)), body);
        var countries = files.Select(StructureStore.Load).ToList();

        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }

        using var db = WorldDb.Open(copy);
        var game = new CareerGame(db, structures);
        var club = db.Connection.ExecuteScalar<long>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
            WHERE n.game_id = @code ORDER BY c.id LIMIT 1
            """, new { code = codes[0] });
        var start = game.Start("Top", club, seed: int.TryParse(Environment.GetEnvironmentVariable("FL26_SEED"), out var seed) ? seed : 7);
        var report = new StringBuilder($"{string.Join(", ", countries.Select(c => c.Name))}: {seasons} seasons from {start.Date} ({start.Club})\n");
        // the duel's cap, when a run is asked to play with another (MatchEngine.DuelCap)
        if (double.TryParse(Environment.GetEnvironmentVariable("FL26_DUELCAP"), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var cap)) MatchEngine.DuelCap = cap;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var champions = new List<string>();
        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } rp ? rp : "/tmp/top-leagues.txt";

        // each top league's competition, and how strong every club in it is on the day: the level
        // of its best eleven, how many seniors it has, and how old that eleven is
        var leagues = countries.Select(c => (c.Name, Id: game.WorldLeagueOf(c.Leagues.OrderBy(l => l.Level).First().Id)?.CompetitionId ?? 0))
            .Where(x => x.Id != 0).ToList();
        Dictionary<string, (string League, double Eleven, int Seniors, double Age)> Strengths()
        {
            var today = DateOnly.Parse(game.Info().Date);
            return db.Connection.Query<(string Club, long Competition, long Level, string Birth, long Youth)>("""
                    SELECT c.name, c.competition_id, p.level, p.birth_date, p.youth FROM club c JOIN player p ON p.club_id = c.id
                    LEFT JOIN player_growth g ON g.player_id = p.id
                    WHERE c.competition_id IN @ids AND coalesce(g.retired, 0) = 0
                    """, new { ids = leagues.Select(l => l.Id).ToArray() })
                .GroupBy(r => r.Club)
                .ToDictionary(g => g.Key, g =>
                {
                    var best = g.OrderByDescending(r => r.Level).Take(11).ToList();
                    return (leagues.First(l => l.Id == g.First().Competition).Name, best.Average(r => (double)r.Level),
                            g.Count(r => r.Youth == 0), best.Average(r => (today.DayNumber - DateOnly.Parse(r.Birth).DayNumber) / 365.25));
                });
        }
        var first = Strengths();
        // the talent ledger (docs/youth.md, part 0), kept in a file of its own beside the report
        var ledger = new TalentLedger(db.Connection, leagues.Select(l => l.Id), start.Date);
        var ledgerPath = Path.ChangeExtension(path, null) + "-ledger.txt";
        var ledgerText = new StringBuilder($"{string.Join(", ", countries.Select(c => c.Name))}: {seasons} seasons from {start.Date}, seed {Environment.GetEnvironmentVariable("FL26_SEED") ?? "7"}\n");
        ledgerText.Append(ledger.Read(start.Date, $"at the start, {start.Date}"));
        File.WriteAllText(ledgerPath, ledgerText.ToString());
        // the clubs to follow: the six strongest of each league as the career begins
        var followed = first.GroupBy(x => x.Value.League)
            .SelectMany(g => g.OrderByDescending(x => x.Value.Eleven).Take(6).Select(x => x.Key)).ToList();
        // the keepers the followed clubs start with, to see where they go
        var keepers = db.Connection.Query<(long Id, string Name, string Club)>("""
            SELECT p.id, p.name, c.name FROM player p JOIN club c ON c.id = p.club_id
            WHERE p.registered_position = 0 AND p.level >= 75 AND c.name IN @clubs
            """, new { clubs = followed.ToArray() }).ToList();
        void Keepers()
        {
            report.Append("\nthe followed clubs' keepers\n");
            var today = DateOnly.Parse(game.Info().Date);
            foreach (var k in keepers)
            {
                var now = db.Connection.QuerySingle<(string? Club, long Level, long Retired)>("""
                    SELECT c.name, p.level, coalesce(g.retired, 0) FROM player p LEFT JOIN club c ON c.id = p.club_id
                    LEFT JOIN player_growth g ON g.player_id = p.id WHERE p.id = @id
                    """, new { id = k.Id });
                var moves = db.Connection.Query<(string Date, string? To, long Fee)>(
                    "SELECT tr.date, c.name, tr.fee FROM transfer tr LEFT JOIN club c ON c.id = tr.to_club_id WHERE tr.player_id = @id ORDER BY tr.date",
                    new { id = k.Id }).Select(m => $"{m.Date} -> {m.To ?? "free"} {m.Fee:N0}");
                var loan = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM loan WHERE player_id = @id", new { id = k.Id }) > 0;
                var at = now.Club == null ? null : db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @id", new { id = k.Id });
                var state = at is { } clubId ? game.Squad(clubId, today).FirstOrDefault(x => x.Id == k.Id) : null;
                report.Append($"  {k.Name,-26} was {k.Club,-22} now {now.Club ?? "-",-22} {now.Level,3}{(now.Retired != 0 ? " retired" : "")}"
                            + $"{(loan ? " on loan" : "")}{(state is { Available: false } ? $" out: {state.Out}" : "")}"
                            + $"{(state != null ? $" fitness {state.Fitness:0}" : "")}  {string.Join("; ", moves)}\n");
            }
        }
        void Spread(string when, Dictionary<string, (string League, double Eleven, int Seniors, double Age)> now)
        {
            report.Append($"\nstrength, {when} (best eleven: 1st / 3rd / 6th / median / last)\n");
            foreach (var g in now.GroupBy(x => x.Value.League))
            {
                var e = g.Select(x => x.Value.Eleven).OrderByDescending(x => x).ToList();
                report.Append($"  {g.Key,-10} {e[0],5:0.0} {e[2],5:0.0} {e[5],5:0.0} {e[e.Count / 2],5:0.0} {e[^1],5:0.0}\n");
            }
            report.Append($"\n  {"club",-28}{"eleven",8}{"was",6}{"seniors",8}{"was",5}{"age",6}\n");
            foreach (var club in followed)
                report.Append(now.TryGetValue(club, out var x)
                    ? $"  {club,-28}{x.Eleven,8:0.0}{first[club].Eleven,6:0.0}{x.Seniors,8}{first[club].Seniors,5}{x.Age,6:0.0}\n"
                    : $"  {club,-28} not in a top league now\n");
        }
        Spread($"at the start, {start.Date}", first);

        for (var season = 0; season < seasons; season++)
        {
            var year = DateOnly.Parse(start.Date).Year + season;
            var from = $"{year}-07-01";
            var until = $"{year + 1}-07-01";
            // what each top-league club really fields, sampled a fortnight at a time: its best fit
            // XI in its manager's shape from the men available that day, against the eleven best by level
            var fielded = new Dictionary<long, List<(double Fielded, double Best)>>();
            // and where the difference goes: men out, the shape passing over better men, men out of
            // position, tiredness, and form and morale
            var parts = new Dictionary<long, List<(double Out, double Shape, double Position, double Tired, double Mood)>>();
            var residuals = new List<(double Residual, long Europe)>();
            var bestXi = typeof(CareerGame).GetMethod("BestXi", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var seenListed = new Dictionary<long, (long Club, long Opening, string Reason)>();
            void Sample()
            {
                foreach (var l in db.Connection.Query<(long Player, long Club, long Opening, string Reason)>(
                             "SELECT player_id, club_id, opening, reason FROM career_world_listed WHERE waiting = 0"))
                    seenListed[l.Player] = (l.Club, l.Opening, l.Reason);
                var today = DateOnly.Parse(game.Info().Date);
                var clubs = db.Connection.Query<long>("SELECT id FROM club WHERE competition_id IN @ids", new { ids = leagues.Select(l => l.Id).ToArray() });
                foreach (var id in clubs)
                {
                    var squad = game.Squad(id, today);
                    if (squad.Count < 11) continue;
                    var xi = (Lineup)bestXi.Invoke(game, [id, squad])!;
                    var best = squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
                    (fielded.TryGetValue(id, out var l) ? l : fielded[id] = []).Add((xi.Strength, best));
                    var bestAvailable = squad.Where(p => p.Available).OrderByDescending(p => p.Level).Take(11).Select(p => (double)p.Level).DefaultIfEmpty(0).Average();
                    var men = xi.Players.Select((p, i) => (p, Slot: xi.Formation.Slots[i].Position)).Where(x => x.p != null).ToList();
                    (parts.TryGetValue(id, out var q) ? q : parts[id] = []).Add((best - bestAvailable,
                        bestAvailable - men.Average(x => (double)x.p!.Level),
                        men.Average(x => (double)x.p!.Penalty(x.Slot)), men.Average(x => x.p!.Fatigue),
                        -men.Average(x => x.p!.FormBonus + x.p!.MoraleBonus)));
                }
            }
            var next = DateOnly.Parse(from).AddDays(21);
            for (var i = 0; i < 600 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
            {
                // a season ending is a stop of its own: roll on and keep playing to the day asked for
                if (game.Info().SeasonOver) { game.NextSeason(); continue; }
                var to = string.CompareOrdinal(next.ToString("yyyy-MM-dd"), until) < 0 ? next.ToString("yyyy-MM-dd") : until;
                if (string.CompareOrdinal(game.Info().Date, to) < 0) game.SimulateTo(to);
                if (SeasonCalendar.Window(DateOnly.Parse(game.Info().Date)) != null)
                    foreach (var l in db.Connection.Query<(long Player, long Club, long Opening, string Reason)>(
                                 "SELECT player_id, club_id, opening, reason FROM career_world_listed WHERE waiting = 0"))
                        seenListed[l.Player] = (l.Club, l.Opening, l.Reason);
                if (string.CompareOrdinal(game.Info().Date, next.ToString("yyyy-MM-dd")) >= 0 && next.Month is >= 8 or <= 5)
                {
                    Sample();
                    next = next.AddDays(14);
                }
                else if (string.CompareOrdinal(game.Info().Date, next.ToString("yyyy-MM-dd")) >= 0) next = next.AddDays(14);
            }
            report.Append($"\n\n=================== {year}/{(year + 1) % 100:00}, played to {game.Info().Date} ({clock.Elapsed:mm\\:ss}) ===================\n");

            foreach (var country in countries)
            {
                var top = country.Leagues.OrderBy(l => l.Level).First();
                var view = game.WorldLeagueOf(top.Id, season: year);
                if (view == null) { report.Append($"\n{top.Name}: the world has no such league\n"); continue; }
                var rows = game.Table(view.CompetitionId, season: year);
                report.Append($"\n{country.Name} — {view.Name}\n");
                report.Append($"      {"club",-30}{"P",3}{"W",3}{"D",3}{"L",3}{"GF",4}{"GA",4}{"Pts",5}\n");
                foreach (var (r, i) in rows.Select((r, i) => (r, i)))
                    if (i < 6 || i >= rows.Count - 3)
                        report.Append($"  {i + 1,3}. {r.Club,-30}{r.Played,3}{r.Won,3}{r.Drawn,3}{r.Lost,3}{r.GoalsFor,4}{r.GoalsAgainst,4}{r.Points,5}\n");
                    else if (i == 6) report.Append("       ...\n");
                string Parts(long club) => parts.TryGetValue(club, out var ps)
                    ? $"{ps.Average(x => x.Out),4:0.0} {ps.Average(x => x.Shape),5:0.0} {ps.Average(x => x.Position),3:0.0} {ps.Average(x => x.Tired),5:0.0} {ps.Average(x => x.Mood),4:0.0}"
                    : "";
                if (rows.Count > 0) champions.Add($"{year}/{(year + 1) % 100:00} {country.Name,-10} {rows[0].Club}");
                report.Append($"  goals a match: {(double)rows.Sum(r => r.GoalsFor) / Math.Max(1, rows.Sum(r => r.Played) / 2):0.00}\n");
                // the side each of the league's three strongest clubs puts out at the end of the season
                foreach (var r in rows.Where(r => fielded.ContainsKey(r.ClubId)).OrderByDescending(r => fielded[r.ClubId].Average(x => x.Fielded)).Take(3))
                {
                    var squad = game.Squad(r.ClubId, DateOnly.Parse(game.Info().Date));
                    if (squad.Count < 11) continue;
                    var xi = (Lineup)bestXi.Invoke(game, [r.ClubId, squad])!;
                    var slotNames = Schemas.Positions;
                    report.Append($"    {r.Club} ({xi.Formation.Name}, {squad.Count(p => p.Level >= 75)} men 75+): "
                                + string.Join(", ", xi.Players.Select((p, i) => p == null ? "-" : $"{slotNames[xi.Formation.Slots[i].Position]} {p.Level}"
                                                                     + (p.Position != xi.Formation.Slots[i].Position ? $"({slotNames[p.Position]})" : "")))
                                + "\n");
                }
                // how much of the table strength explains: fielded strength against points
                var seen = rows.Where(r => fielded.ContainsKey(r.ClubId))
                    .Select(r => (r, F: fielded[r.ClubId].Average(x => x.Fielded), B: fielded[r.ClubId].Average(x => x.Best))).ToList();
                if (seen.Count > 3)
                {
                    static double Corr(IReadOnlyList<double> x, IReadOnlyList<double> y)
                    {
                        double mx = x.Average(), my = y.Average();
                        var c = x.Zip(y, (a, b) => (a - mx) * (b - my)).Sum();
                        return c / Math.Sqrt(x.Sum(a => (a - mx) * (a - mx)) * y.Sum(b => (b - my) * (b - my)));
                    }
                    var byF = seen.OrderByDescending(x => x.F).Select((x, i) => (x.r.ClubId, Rank: i + 1)).ToDictionary(x => x.ClubId, x => x.Rank);
                    report.Append($"  points v fielded strength r = {Corr(seen.Select(x => x.F).ToList(), seen.Select(x => (double)x.r.Points).ToList()):0.00}, "
                                + $"v best-eleven level r = {Corr(seen.Select(x => x.B).ToList(), seen.Select(x => (double)x.r.Points).ToList()):0.00}; "
                                + $"fielded spread {seen.Max(x => x.F) - seen.Min(x => x.F):0.0}, selection loss {seen.Average(x => x.B - x.F):0.0} levels\n");
                    // what each club's matches against other countries' clubs did to it
                    var europe = db.Connection.Query<(long Club, long Matches)>("""
                        SELECT x.club, count(*) FROM (SELECT home_club_id AS club, away_club_id AS opp FROM fixture WHERE season = @year AND home_goals IS NOT NULL
                                                      UNION ALL SELECT away_club_id, home_club_id FROM fixture WHERE season = @year AND home_goals IS NOT NULL) x
                        JOIN club c1 ON c1.id = x.club JOIN competition k1 ON k1.id = c1.competition_id
                        JOIN club c2 ON c2.id = x.opp JOIN competition k2 ON k2.id = c2.competition_id
                        WHERE k1.nation_id <> k2.nation_id GROUP BY x.club
                        """, new { year }).ToDictionary(x => x.Club, x => x.Matches);
                    double mf = seen.Average(x => x.F), mp = seen.Average(x => (double)x.r.Points);
                    var slope = seen.Sum(x => (x.F - mf) * (x.r.Points - mp)) / seen.Sum(x => (x.F - mf) * (x.F - mf));
                    foreach (var x in seen) residuals.Add((x.r.Points - (mp + slope * (x.F - mf)), europe.GetValueOrDefault(x.r.ClubId)));
                    report.Append($"  a level of fielded strength is worth {slope:0.0} points\n");
                    report.Append($"    {"club",-28}{"pos",4}{"by str",7}{"pts",5}{"fielded",9}{"best11",8}{"eur",5}  loss: out shape pos tired mood\n");
                    foreach (var (x, i) in seen.Select((x, i) => (x, i)).OrderByDescending(t => Math.Abs(t.i + 1 - byF[t.x.r.ClubId])).Take(5).OrderBy(t => t.i))
                        report.Append($"    {x.r.Club,-28}{i + 1,4}{byF[x.r.ClubId],7}{x.r.Points,5}{x.F,9:0.0}{x.B,8:0.0}{europe.GetValueOrDefault(x.r.ClubId),5}  "
                                    + $"{Parts(x.r.ClubId)}\n");
                    // and the clubs that lost the most between their best eleven and the side they fielded
                    report.Append("    the most lost to selection\n");
                    foreach (var x in seen.OrderByDescending(x => x.B - x.F).Take(3))
                        report.Append($"    {x.r.Club,-28}{rows.IndexOf(x.r) + 1,4}{byF[x.r.ClubId],7}{x.r.Points,5}{x.F,9:0.0}{x.B,8:0.0}{europe.GetValueOrDefault(x.r.ClubId),5}  "
                                    + $"{Parts(x.r.ClubId)}\n");
                }
            }

            // European football and the table: points above or below what a club's strength is worth
            foreach (var (label, set) in new[] { ("no European football", residuals.Where(x => x.Europe == 0)),
                                                  ("1-7 European matches", residuals.Where(x => x.Europe is > 0 and < 8)),
                                                  ("8+ European matches", residuals.Where(x => x.Europe >= 8)) })
            {
                var l = set.ToList();
                if (l.Count > 0) report.Append($"\n{label,-22} {l.Count,3} clubs, {l.Average(x => x.Residual),5:+0.0;-0.0} points against their strength");
            }
            report.Append('\n');

            // who won every cup the year played: the last round of each
            var finals = db.Connection.Query<(string Cup, string Round, string Home, string? Away, string Score, string? Winner, string? How)>("""
                SELECT t.cup, t.round, h.name, a.name, coalesce(t.home_goals, -1) || '-' || coalesce(t.away_goals, -1), w.name, t.decided_by
                FROM career_cup_tie t JOIN club h ON h.id = t.home_club_id LEFT JOIN club a ON a.id = t.away_club_id
                LEFT JOIN club w ON w.id = t.winner_club_id
                WHERE t.season = @year AND t.round_no = (SELECT max(round_no) FROM career_cup_tie x WHERE x.season = t.season AND x.cup = t.cup)
                ORDER BY t.cup
                """, new { year }).ToList();
            report.Append("\ncups\n");
            foreach (var f in finals)
                report.Append($"  {f.Cup,-34} {f.Round,-14} {f.Home} {f.Score} {f.Away ?? "-"} -> {f.Winner ?? "not played"}"
                            + $"{(f.How is { Length: > 0 } how && how != "normal" ? $" ({how})" : "")}\n");

            // the market of the year: every move that touched one of these countries' clubs
            var moves = db.Connection.Query<(string Date, string Player, long Level, string? From, string? FromNation, string? To, string? ToNation, long Fee)>("""
                SELECT tr.date, p.name, p.level, f.name, fn.name, t.name, tn.name, tr.fee
                FROM transfer tr JOIN player p ON p.id = tr.player_id
                LEFT JOIN club f ON f.id = tr.from_club_id LEFT JOIN competition fc ON fc.id = f.competition_id LEFT JOIN nation fn ON fn.id = fc.nation_id
                LEFT JOIN club t ON t.id = tr.to_club_id LEFT JOIN competition tc ON tc.id = t.competition_id LEFT JOIN nation tn ON tn.id = tc.nation_id
                WHERE tr.date >= @from AND tr.date < @until
                ORDER BY tr.fee DESC
                """, new { from, until }).ToList();
            var paid = moves.Where(m => m.Fee > 0).ToList();
            report.Append($"\ntransfers: {moves.Count} moves, {paid.Count} for a fee, {paid.Sum(m => m.Fee):N0} spent\n");
            foreach (var g in moves.Where(m => m.ToNation != null).GroupBy(m => m.ToNation!).OrderByDescending(g => g.Sum(m => m.Fee)))
                report.Append($"  into {g.Key,-14} {g.Count(),4} signings, {g.Sum(m => m.Fee),15:N0}\n");
            report.Append($"  cross-border: {moves.Count(m => m.FromNation != null && m.ToNation != null && m.FromNation != m.ToNation)}\n");
            report.Append("\n  the biggest fees\n");
            foreach (var m in paid.Take(20))
                report.Append($"    {m.Date} {m.Player,-26} {m.Level,3}  {m.From ?? "free",-24} -> {m.To,-24} {m.Fee,13:N0}\n");
            report.Append("\n  the biggest spenders\n");
            foreach (var g in paid.Where(m => m.To != null).GroupBy(m => m.To!).OrderByDescending(g => g.Sum(m => m.Fee)).Take(10))
                report.Append($"    {g.Key,-28} {g.Count(),3} in  {g.Sum(m => m.Fee),15:N0}"
                            + $"   sold {paid.Where(m => m.From == g.Key).Sum(m => m.Fee),15:N0}\n");

            // the money: clubs in debt, what the playing countries' clubs spent against what they
            // earned in the season just kept, and what their contracts pay at the bottom
            var debt = db.Connection.Query<(long World, long Playing)>("""
                SELECT count(*), sum(n.game_id IN @codes) FROM career_club k JOIN club c ON c.id = k.club_id
                JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id WHERE k.balance < 0
                """, new { codes }).Single();
            report.Append($"\nmoney: {debt.World} clubs in the world in debt, {debt.Playing} of them in the playing countries\n");
            var spent = db.Connection.Query<(string Nation, double Income, double Wages, double Running, double Net)>("""
                SELECT n.name, sum(f.gate + f.tv + f.commercial + f.prize), sum(f.wages), sum(f.running), sum(f.transfers_out - f.transfers_in)
                FROM career_club_finance f JOIN club c ON c.id = f.club_id JOIN competition co ON co.id = c.competition_id
                JOIN nation n ON n.id = co.nation_id
                WHERE n.game_id IN @codes AND f.season = (SELECT max(season) FROM career_club_finance)
                GROUP BY n.name ORDER BY n.name
                """, new { codes }).ToList();
            foreach (var x in spent.Where(x => x.Income > 0))
                report.Append($"  {x.Nation,-14} wages {x.Wages / x.Income,4:P0} of income, with running costs {(x.Wages + x.Running) / x.Income,4:P0}, "
                            + $"net fees {x.Net / x.Income,5:P0}\n");
            foreach (var l in leagues)
            {
                var pay = db.Connection.Query<long>("""
                    SELECT k.wage FROM contract k JOIN club c ON c.id = k.club_id WHERE c.competition_id = @id ORDER BY k.wage
                    """, new { id = l.Id }).ToList();
                if (pay.Count == 0) continue;
                long Q(double q) => pay[(int)((pay.Count - 1) * q)];
                report.Append($"  {l.Name,-14} contracts {pay.Count,4}: least {Q(0),7:N0}  10% {Q(0.1),7:N0}  median {Q(0.5),8:N0}  under 100 {pay.Count(w => w < 100),3}\n");
                // and where the lowest of them came from: how each was signed, and the club's floor
                foreach (var low in db.Connection.Query<(string Club, string Player, long Level, long Wage, string Status, string Ends, long? Floor, long? Loaned, string? Moved)>("""
                        SELECT c.name, p.name, p.level, k.wage, k.status, k.ends, f.base,
                               (SELECT 1 FROM loan o WHERE o.player_id = p.id),
                               (SELECT t.date || ' ' || coalesce(fc.name, 'free') || ' fee ' || t.fee FROM transfer t LEFT JOIN club fc ON fc.id = t.from_club_id
                                WHERE t.player_id = p.id ORDER BY t.date DESC LIMIT 1)
                        FROM contract k JOIN club c ON c.id = k.club_id JOIN player p ON p.id = k.player_id
                        LEFT JOIN career_pay_floor f ON f.club_id = c.id
                        WHERE c.competition_id = @id AND k.wage < 100 ORDER BY k.wage LIMIT 8
                        """, new { id = l.Id }))
                    report.Append($"      {low.Wage,5} {low.Player,-24} {low.Level,3} {low.Status,-9} to {low.Ends} at {low.Club,-22} floor {low.Floor?.ToString() ?? "-",5}"
                                + $"{(low.Loaned == 1 ? " on loan" : "")}  {low.Moved ?? "no move"}\n");
            }

            // the lists: who was on them, who was sold off them and at what share of what was first asked,
            // and who was let go unsold
            var listedNow = db.Connection.Query<(string Reason, long Waiting, long Count)>(
                "SELECT reason, waiting, count(*) FROM career_world_listed GROUP BY reason, waiting").ToList();
            report.Append($"\nlisted at the end of the year: {string.Join(", ", listedNow.Select(l => $"{l.Count} {l.Reason}{(l.Waiting != 0 ? " (waiting for a loan)" : "")}"))}\n");
            var movesOfYear = db.Connection.Query<(long Player, long? From, long? To, long Fee, long? Level, string Date)>(
                "SELECT player_id, from_club_id, to_club_id, fee, level, date FROM transfer WHERE date >= @from AND date < @until",
                new { from, until }).ToList();
            var offList = movesOfYear.Where(m => m.To != null && seenListed.TryGetValue(m.Player, out var l) && l.Club == m.From).ToList();
            if (offList.Count > 0)
            {
                var shares = offList.Select(m => seenListed[m.Player].Opening > 0 ? (double)m.Fee / seenListed[m.Player].Opening : 0).OrderBy(x => x).ToList();
                report.Append($"sold off a list: {offList.Count} ({offList.Count(m => seenListed[m.Player].Reason == "refused")} who would not sign), "
                            + $"fee against the opening price: median {shares[shares.Count / 2]:0.00}, lowest {shares[0]:0.00}\n");
                var topIds = leagues.Select(l => l.Id).ToArray();
                var bigOnes = offList.Where(m => (m.Level ?? 0) >= 78).OrderByDescending(m => m.Fee).Take(12).ToList();
                foreach (var m in bigOnes)
                    report.Append($"    {db.Connection.ExecuteScalar<string>("SELECT name FROM player WHERE id = @id", new { id = m.Player })} {m.Level} "
                                + $"{db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @id", new { id = m.From })} -> "
                                + $"{db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @id", new { id = m.To })} "
                                + $"{m.Fee:N0} (opened {seenListed[m.Player].Opening:N0}, {seenListed[m.Player].Reason})\n");
            }
            var released = movesOfYear.Count(m => m.To == null && !m.Date.EndsWith("-06-30") && seenListed.ContainsKey(m.Player));
            report.Append($"let go unsold, the club paying off his contract: {released}\n");

            // the players who asked to leave this year, and what their clubs said
            var asks = db.Connection.Query<(string Reason, long Granted, long Count)>(
                "SELECT reason, granted, count(*) FROM career_world_request WHERE asked_on >= @from AND asked_on < @until GROUP BY reason, granted",
                new { from, until }).ToList();
            report.Append($"asked to leave: {asks.Sum(a => a.Count)} ({asks.Where(a => a.Granted == 1).Sum(a => a.Count)} let go, "
                        + $"{asks.Where(a => a.Granted == 0).Sum(a => a.Count)} refused); "
                        + string.Join(", ", asks.GroupBy(a => a.Reason).Select(g => $"{g.Key}: {g.Sum(a => a.Count)}")) + "\n");
            foreach (var a in db.Connection.Query<(string Name, long Level, string Club, long Granted, string Reason)>("""
                         SELECT p.name, p.level, c.name, r.granted, r.reason FROM career_world_request r JOIN player p ON p.id = r.player_id
                         JOIN club c ON c.id = r.club_id
                         WHERE r.asked_on >= @from AND r.asked_on < @until AND p.level >= 80 AND c.competition_id IN @ids
                         ORDER BY p.level DESC LIMIT 10
                         """, new { from, until, ids = leagues.Select(l => l.Id).ToArray() }))
                report.Append($"    {a.Name} {a.Level}, {a.Club}: {a.Reason} — {(a.Granted == 1 ? "let go" : "refused")}\n");

            // the year's contract talks, and who of any note left a top-league club on a free, and why
            var talks = db.Connection.Query<(string Answer, long Count)>(
                "SELECT answer, count(*) FROM career_renewal WHERE talked_on >= @from AND talked_on < @until GROUP BY answer",
                new { from, until }).ToList();
            report.Append($"\ncontract talks: {string.Join(", ", talks.Select(t => $"{t.Count} {t.Answer}"))}\n");
            var why = db.Connection.Query<(string Reason, long Count)>(
                "SELECT reason, count(*) FROM career_renewal WHERE talked_on >= @from AND talked_on < @until AND answer <> 'signed' GROUP BY reason ORDER BY 2 DESC",
                new { from, until }).ToList();
            report.Append($"  not signing, because he {string.Join("; ", why.Select(w => $"{w.Reason}: {w.Count}"))}\n");
            var free = db.Connection.Query<(string Player, long Level, long Age, string Club, string? Answer, string? Reason)>("""
                SELECT p.name, tr.level, CAST((julianday(tr.date) - julianday(p.birth_date)) / 365.25 AS INTEGER), c.name,
                       CASE WHEN coalesce(g.retired, 0) = 1 THEN 'retired' ELSE r.answer END, r.reason
                FROM transfer tr JOIN player p ON p.id = tr.player_id JOIN club c ON c.id = tr.from_club_id
                LEFT JOIN player_growth g ON g.player_id = tr.player_id
                LEFT JOIN career_renewal r ON r.player_id = tr.player_id AND r.club_id = tr.from_club_id
                WHERE tr.to_club_id IS NULL AND tr.date >= @from AND tr.date < @until AND tr.level >= 78
                  AND c.competition_id IN @ids
                ORDER BY tr.level DESC
                """, new { from, until, ids = leagues.Select(l => l.Id).ToArray() }).ToList();
            report.Append($"left a top-league club on a free at 78 or better: {free.Count}\n");
            foreach (var f in free)
                report.Append($"    {f.Player} {f.Level} ({f.Age}), {f.Club}: "
                            + $"{(f.Answer == null ? "not offered a new deal" : f.Answer == "retired" ? "retired" : f.Answer == "refused" ? $"refused — {f.Reason}" : $"{f.Answer} — {f.Reason}")}\n");

            // every move the followed clubs made in the year, in and out
            report.Append($"\nthe followed clubs' transfers, {year}/{(year + 1) % 100:00}\n");
            var deals = db.Connection.Query<(string Date, string Player, long? Level, string Birth, string? From, string? To, long Fee)>("""
                SELECT tr.date, p.name, tr.level, p.birth_date, f.name, t.name, tr.fee FROM transfer tr JOIN player p ON p.id = tr.player_id
                LEFT JOIN club f ON f.id = tr.from_club_id LEFT JOIN club t ON t.id = tr.to_club_id
                WHERE tr.date >= @from AND tr.date < @until AND (f.name IN @clubs OR t.name IN @clubs) ORDER BY tr.date
                """, new { from, until, clubs = followed.ToArray() }).ToList();
            foreach (var side in followed)
            {
                var ins = deals.Where(x => x.To == side).ToList();
                var outs = deals.Where(x => x.From == side).ToList();
                report.Append($"  {side}: {ins.Count} in ({ins.Sum(x => x.Fee):N0}), {outs.Count} out ({outs.Sum(x => x.Fee):N0})\n");
                int Age(string b, string on) => (DateOnly.Parse(on).DayNumber - DateOnly.Parse(b).DayNumber) / 365;
                foreach (var x in ins)
                    report.Append($"     in  {x.Date} {x.Player} ({x.Level?.ToString() ?? "?"}, {Age(x.Birth, x.Date)}) from {x.From ?? "free"} {x.Fee:N0}\n");
                foreach (var x in outs)
                    report.Append($"     out {x.Date} {x.Player} ({x.Level?.ToString() ?? "?"}, {Age(x.Birth, x.Date)}) to {x.To ?? "released"} {x.Fee:N0}\n");
            }

            Spread($"at the end of {year}/{(year + 1) % 100:00}", Strengths());
            var reading = ledger.Read(game.Info().Date, $"at the end of {year}/{(year + 1) % 100:00}, {game.Info().Date}");
            report.Append(reading);
            ledgerText.Append(reading);
            File.WriteAllText(ledgerPath, ledgerText.ToString());
            Keepers();

            // players sold on within a year of being bought, and those who went back where they came from
            var recent = db.Connection.Query<(long Player, string Name, string Date, long? From, long? To, long Fee)>("""
                SELECT tr.player_id, p.name, tr.date, tr.from_club_id, tr.to_club_id, tr.fee FROM transfer tr JOIN player p ON p.id = tr.player_id
                WHERE tr.fee > 0 AND tr.date < @until ORDER BY tr.date
                """, new { until }).GroupBy(t => t.Player).ToList();
            var resold = recent.SelectMany(g => g.Zip(g.Skip(1), (a, b) => (a, b)))
                .Where(x => string.CompareOrdinal(x.b.Date, from) >= 0
                         && DateOnly.Parse(x.b.Date).DayNumber - DateOnly.Parse(x.a.Date).DayNumber <= 365).ToList();
            var back = resold.Where(x => x.b.To == x.a.From).ToList();
            report.Append($"\nsold on within a year of being bought: {resold.Count} of {paid.Count} paid moves; straight back to the seller: {back.Count}\n");
            var names = db.Connection.Query<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
            foreach (var (a, b) in resold.OrderByDescending(x => x.b.Fee).Take(15))
                report.Append($"    {a.Name,-24} {a.Date} {names.GetValueOrDefault(a.From ?? 0, "free"),-22} -> {names.GetValueOrDefault(a.To ?? 0),-22} {a.Fee,12:N0}"
                            + $" | {b.Date} -> {names.GetValueOrDefault(b.To ?? 0),-22} {b.Fee,12:N0}{(b.To == a.From ? "  BACK" : "")}\n");
            File.WriteAllText(path, report.ToString());
        if (Environment.GetEnvironmentVariable("FL26_KEEP") is { Length: > 0 } keep)
        {
            // kept after every season, the last one written over the one before
            File.Delete(keep);
            db.Connection.Execute("VACUUM INTO @keep", new { keep });
        }

            if (season < seasons - 1 && game.Info().SeasonOver) game.NextSeason();
        }

        report.Append("\n\nchampions\n");
        foreach (var c in champions) report.Append($"  {c}\n");
        report.Append($"\ntook {clock.Elapsed:mm\\:ss}\n");

        File.WriteAllText(path, report.ToString());
        Assert.True(champions.Count > 0, $"no league finished; the report is at {path}");
    }

    static string StructureFileOf(int code)
    {
        var dir = StructureTests.RepoFile("data", "structures");
        var file = Directory.EnumerateFiles(dir, "*.json").FirstOrDefault(f => StructureStore.Load(f).Country == code);
        Assert.True(file != null, $"no structure file has country {code}");
        return file!;
    }

    static string DefaultDatabase()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var now = Path.Combine(data, "FL26Database");
        var old = Path.Combine(data, "FL26CareerMode");
        return Path.Combine(Directory.Exists(now) ? now : old, "world.fl26db");
    }
}
