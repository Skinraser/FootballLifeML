using System.Text;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Tests;

/// <summary>
/// One country's season, played out of the real game data and nothing else. A career started
/// with only that country's structure file in front of it has only that country's leagues in its
/// world, so a season takes seconds rather than the minutes every league of every country does:
/// it is the way to see whether a file you have just written actually plays.
///
/// It is skipped unless you ask for a country, since it needs the database the apps use:
///   FL26_COUNTRY=223 dotnet test --filter OneCountryTests
/// FL26_WORLD names another database, FL26_REPORT where to write the report (the default is
/// one-country.txt beside the database). FL26_SEASONS plays more than one season, which is how
/// promotion and relegation are seen: a league that comes back the wrong size says so.
/// </summary>
public class OneCountryTests
{
    [Fact]
    public void A_country_plays_its_season()
    {
        if (Environment.GetEnvironmentVariable("FL26_COUNTRY") is not { Length: > 0 } ask) return;
        var code = int.Parse(ask);
        var world = Environment.GetEnvironmentVariable("FL26_WORLD") is { Length: > 0 } w ? w : DefaultDatabase();
        Assert.True(File.Exists(world), $"no world database at {world}");
        var seasons = int.TryParse(Environment.GetEnvironmentVariable("FL26_SEASONS"), out var n) ? Math.Max(1, n) : 1;

        using var tmp = new TempDir();
        var file = StructureFileOf(code);
        var structure = StructureStore.Load(file);
        var structures = tmp.Sub("structures");
        File.Copy(file, Path.Combine(structures, Path.GetFileName(file)));

        // the database as it stands, WAL and all, without touching the one the apps are using
        var copy = Path.Combine(tmp.Path, "world.fl26db");
        using (var src = new SqliteConnection($"Data Source={world};Mode=ReadOnly"))
        {
            src.Open();
            src.Execute("VACUUM INTO @copy", new { copy });
        }

        using var db = WorldDb.Open(copy);
        var report = new StringBuilder($"{structure.Name} ({code}) from {world}\n");
        var sizes = Sizes(db, code);
        foreach (var (name, clubs) in sizes) report.Append($"  {name}: {clubs} clubs\n");

        var problems = new List<string>();
        var game = new CareerGame(db, structures);
        var club = db.Connection.ExecuteScalar<long?>("""
            SELECT c.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
            WHERE n.game_id = @code ORDER BY c.id LIMIT 1
            """, new { code });
        Assert.True(club != null, $"the data has no clubs in {structure.Name}");
        var start = game.Start("Check", club!.Value, seed: 7);
        report.Append($"\nstarted {start.Date} with {start.Club}\n");

        for (var season = 0; season < seasons; season++)
        {
            var before = Where(db);
            var year = DateOnly.Parse(structure.Season.Starts).Year + season;
            // a season of this country, and a month past its end so its play-offs and its
            // promotions are settled before anything is read
            var ends = Later(structure.Season.Ends, season, months: 0);
            var until = Later(structure.Season.Ends, season, months: 1);
            for (var i = 0; i < 400 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
            {
                // the career's own season runs July to June, which is not every country's: an
                // Argentine season runs January to December, so the career's year is over while
                // the league it is here to watch is halfway through. Rolling into the next one
                // and carrying on is what lets that league finish and settle before it is read.
                if (game.Info().SeasonOver)
                {
                    // the career's year is over. For a country whose own season ends with it that
                    // is the end of the story; for one that runs January to December it is the
                    // middle of the league we came to watch, so roll on and keep playing.
                    if (string.CompareOrdinal(game.Info().Date, ends) >= 0) break;
                    game.NextSeason();
                    continue;
                }
                game.SimulateTo(until);
            }
            report.Append($"\n=== season {season + 1}, played to {game.Info().Date} ===\n");

            foreach (var league in structure.Leagues.OrderBy(l => l.Level))
            {
                var view = game.WorldLeagueOf(league.Id);
                if (view == null) { report.Append($"\n{league.Name}: the world has no such league\n"); continue; }
                report.Append($"\n{league.Name} ({view.Name})\n");
                var phases = Phases(league);
                // a league played in groups has no table of its own: the clubs in it never all
                // met, and two divisions can share a group, so one table over the lot would put
                // clubs side by side who played different numbers of different opponents. Only
                // a league that is one round-robin from start to finish gets the whole-league table.
                if (phases.Count == 0) Table("the league, every match it played", game.Table(view.CompetitionId));
                // a season that splits opens with one table of its own clubs, and that table is
                // what the split itself is read from, so it is a phase like any other
                else if (SeasonStages.Of(league).FirstOrDefault() is { } first && first.OneTable())
                    Table(first.Name.Trim().Length > 0 ? first.Name : "Regular phase",
                          game.Table(view.CompetitionId, regularOnly: true));
                // each group of each stage on its own, which is the table the file's own
                // rules read: promotion, relegation and who enters a play-off all come off these
                foreach (var phase in phases)
                {
                    var rows = game.Table(view.CompetitionId, phase: phase);
                    if (rows.Count == 0) { report.Append($"\n  {phase}: nobody played it\n"); continue; }
                    Table(phase, rows);
                }
            }

            void Table(string name, List<StandingRow> rows)
            {
                report.Append($"\n  {name}\n");
                report.Append($"      {"club",-30}{"P",3}{"W",3}{"D",3}{"L",3}{"GF",4}{"GA",4}{"GD",4}{"Pts",5}\n");
                foreach (var (r, i) in rows.Select((r, i) => (r, i)))
                    report.Append($"  {i + 1,3}. {r.Club,-30}{r.Played,3}{r.Won,3}{r.Drawn,3}{r.Lost,3}"
                                + $"{r.GoalsFor,4}{r.GoalsAgainst,4}{r.GoalDifference,4}{r.Points,5}\n");
            }

            // every knockout the country played, round by round: a bracket is where its clubs
            // are really decided, and a club that should have gone down and didn't lost one of
            // these. The dates are the days they were actually played on.
            var ties = db.Connection.Query<(string Cup, string Round, int No, string Date, string Home, string? Away, string Score, string? Winner, string? How)>(
                "SELECT t.cup, t.round, t.round_no, t.date, h.name, a.name, " +
                "coalesce(t.home_goals, -1) || '-' || coalesce(t.away_goals, -1), w.name, t.decided_by " +
                "FROM career_cup_tie t JOIN club h ON h.id = t.home_club_id " +
                "LEFT JOIN club a ON a.id = t.away_club_id LEFT JOIN club w ON w.id = t.winner_club_id " +
                "WHERE t.season = @year ORDER BY t.cup, t.round_no, t.slot", new { year }).ToList();
            foreach (var cup in ties.GroupBy(t => t.Cup))
            {
                report.Append($"\n  {cup.Key}\n");
                foreach (var round in cup.GroupBy(t => (t.No, t.Round)).OrderBy(g => g.Key.No))
                {
                    report.Append($"    {round.Key.Round} ({round.First().Date}), {round.Count()} "
                                + $"{(round.Count() == 1 ? "tie" : "ties")}\n");
                    foreach (var t in round)
                        report.Append(t.Away == null
                            ? $"      {t.Home,-30} goes through without playing\n"
                            : $"      {t.Home,-30} {t.Score,-7} {t.Away,-30} {t.Winner ?? "nobody"}"
                              + $"{(t.How is { Length: > 0 } how && how != "normal" ? $" ({how})" : "")}\n");
                }
            }

            // every club sees its own matches on its calendar. A club playing a group another
            // league owns — Moldova's Liga 1 clubs in the Super Liga's relegation group — had
            // nothing to look at for half a season while the matches were played for it.
            var blind = db.Connection.Query<(string Club, long Plays)>("""
                SELECT c.name, count(*) FROM fixture f JOIN club c ON c.id IN (f.home_club_id, f.away_club_id)
                JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
                WHERE n.game_id = @code AND f.season = @year AND f.competition_id IS NOT NULL
                  AND f.competition_id <> c.competition_id
                GROUP BY c.id
                """, new { code, year })
                .Where(x => game.Fixtures(db.Connection.ExecuteScalar<long>(
                    "SELECT id FROM club WHERE name = @name", new { name = x.Club }), season: year)
                    .Count(f => f.Competition != null) < x.Plays)
                .Select(x => $"{x.Club} cannot see {x.Plays} of its matches")
                .ToList();
            report.Append(blind.Count == 0
                ? "\nevery club can see its own matches\n"
                : $"\nBLIND: {string.Join("; ", blind)}\n");
            problems.AddRange(blind.Select(b => $"after season {season + 1}, {b}"));

            // what each league's table says a place leads to, and on which table it says it
            foreach (var l in structure.Leagues.OrderBy(x => x.Level))
            {
                var marks = game.TablePlaces(l.Id);
                if (marks.Count == 0) continue;
                report.Append($"\n{l.Name}: what the places lead to\n");
                foreach (var g in marks.GroupBy(m => m.Group))
                {
                    report.Append($"    on {(g.Key ?? "the league's own table")}\n");
                    foreach (var m in g.OrderBy(x => x.Position))
                        report.Append($"      {m.Position,3}. {m.Kind,-12} {m.Label}\n");
                }
            }

            // what each league's own outcome screen says happened to it
            foreach (var l in structure.Leagues.OrderBy(x => x.Level))
            {
                if (game.WorldLeagueOf(l.Id) is not { } view) continue;
                var outcome = game.SeasonOutcome(view.CompetitionId, year);
                report.Append($"\n{l.Name}: outcome ({(outcome.Finished ? "settled" : "not settled")})\n");
                foreach (var said in outcome.Rows)
                    report.Append($"    {said.Position?.ToString() ?? "-",3}. {said.Club,-30} {said.Kind,-12} {said.Label}"
                                + $"{(said.Detail is { Length: > 0 } why ? $" — {why}" : "")}\n");
            }

            report.Append("\nwho moved, and what moved them\n");
            foreach (var m in game.Moves(year, code))
                report.Append($"  {m.Club}: {m.From} -> {m.To} ({m.Why})\n");
            // and what the database says happened, which is the thing that counts
            foreach (var (club2, name, from, to) in Changed(db, before))
                report.Append($"  [db] {name}: {from} -> {to}\n");

            // what the run is really for: every league comes back the size its file says, and it
            // says so after each season rather than only at the end, so a league that drifts is
            // caught in the season it drifted in
            // a league of a level split by region is allowed to drift: its clubs come to it
            // because of where they are from, and its champion goes up whatever that does to its
            // size, so its size is told rather than asserted
            foreach (var l in structure.Leagues.Where(l => l.Region is { Length: > 0 }))
                report.Append($"\n{l.Name}: {Sizes(db, code).Where(x => x.Name == (game.WorldLeagueOf(l.Id)?.Name ?? l.Name)).Sum(x => x.Clubs)}"
                            + $" clubs, the file says {l.Clubs}\n");
            var wrong = structure.Leagues
                .Where(l => l.Region is not { Length: > 0 })
                .Select(l => (l.Name, Want: l.Clubs, Have: (int)Sizes(db, code)
                    .Where(x => x.Name == (game.WorldLeagueOf(l.Id)?.Name ?? l.Name)).Sum(x => x.Clubs)))
                .Where(x => x.Have != x.Want && x.Have > 0)
                .Select(x => $"{x.Name}: {x.Have} clubs, the file says {x.Want}")
                .ToList();
            report.Append(wrong.Count == 0 ? "\nevery league is the size its file says\n"
                                           : $"\nWRONG: {string.Join("; ", wrong)}\n");
            problems.AddRange(wrong.Select(w => $"after season {season + 1}, {w}"));

            // and it is only rolled on here if it has not been rolled already above
            if (season < seasons - 1 && game.Info().SeasonOver) game.NextSeason();
        }

        var path = Environment.GetEnvironmentVariable("FL26_REPORT") is { Length: > 0 } r
            ? r : Path.Combine(Path.GetDirectoryName(world)!, "one-country.txt");
        File.WriteAllText(path, report.ToString());

        Assert.True(problems.Count == 0, $"{string.Join("; ", problems)}\nthe report is at {path}");
    }

    /// <summary>Every group a league's season is written out in, so the report shows who played it.</summary>
    static List<string> Phases(LeagueStructure l) =>
        SeasonStages.Of(l).SelectMany(st => st.Groups).Select(g => g.Name)
            .Concat((l.Phases?.Groups ?? []).Select(g => g.Name))
            .Where(x => x.Trim().Length > 0).Distinct().ToList();

    static List<(string Name, long Clubs)> Sizes(WorldDb db, int code) =>
        db.Connection.Query<(string Name, long Clubs)>("""
            SELECT co.name, count(c.id) FROM competition co JOIN nation n ON n.id = co.nation_id
            LEFT JOIN club c ON c.competition_id = co.id
            WHERE n.game_id = @code GROUP BY co.id HAVING count(c.id) > 0 ORDER BY co.name
            """, new { code }).ToList();

    static Dictionary<long, (string Name, string League)> Where(WorldDb db) =>
        db.Connection.Query<(long Id, string Name, string League)>("""
            SELECT c.id, c.name, coalesce(co.name, '-') FROM club c LEFT JOIN competition co ON co.id = c.competition_id
            """).ToDictionary(x => x.Id, x => (x.Name, x.League));

    static List<(long Club, string Name, string From, string To)> Changed(WorldDb db, Dictionary<long, (string Name, string League)> before) =>
        Where(db).Where(x => before.TryGetValue(x.Key, out var was) && was.League != x.Value.League)
            .Select(x => (x.Key, x.Value.Name, before[x.Key].League, x.Value.League))
            .OrderBy(x => x.Item3).ThenBy(x => x.Name).ToList();

    /// <summary>The country's season end, carried on a year at a time.</summary>
    static string Later(string date, int years, int months) =>
        DateOnly.Parse(date).AddYears(years).AddMonths(months).ToString("yyyy-MM-dd");

    static string StructureFileOf(int code)
    {
        var dir = StructureTests.RepoFile("data", "structures");
        var file = Directory.EnumerateFiles(dir, "*.json")
            .FirstOrDefault(f => StructureStore.Load(f).Country == code);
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
