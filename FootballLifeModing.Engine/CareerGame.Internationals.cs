using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The countries playing each other, and the ranking that comes of it (docs/national-teams.md).
//
// An international window is the only time a country plays. When one opens, every team that has
// nothing else on is given friendlies — two of them, or four where the window is the long
// September-October one — against teams of its own confederation, and they are played on the days
// of the window by the same engine as everything else, with the squad picked for that window.
//
// Every match moves the ranking. The formula is FIFA's own SUM: a team's points change by the
// importance of the match times how much better or worse it did than its rating said it would,
// which is the Elo expectation. So beating a better side is worth more than beating a worse one,
// and a friendly moves a rating a fifth as far as a World Cup match would.

public sealed partial class CareerGame
{
    /// <summary>How much a match of each kind moves a rating: FIFA's own importance numbers.</summary>
    public static class MatchImportance
    {
        public const double Friendly = 10;          // played inside an international window
        public const double FriendlyOutside = 5;
        public const double NationsLeague = 15;
        public const double Qualifier = 25;
        public const double ConfederationFinals = 40;
        public const double WorldCup = 55;
    }

    internal const string Friendly = "friendly";

    // ---- the ranking ----

    /// <summary>
    /// FIFA's published table the ranking starts from: the 20 July 2026 edition, the first after
    /// the World Cup and the last before a 2026/27 career begins. It sits beside the country files
    /// as a plain list — rank, FIFA code, name, points — so a newer one can be dropped in over it.
    /// </summary>
    internal const string FifaRankingFile = "fifa-ranking.csv";

    /// <summary>Where FIFA's code for a country is not the one the game's nation table carries.</summary>
    static readonly Dictionary<string, string> FifaCodeAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["KOS"] = "KVX", ["SGP"] = "SIN",
    };

    /// <summary>The published rank and points by the game's nation code; empty when the file is not there.</summary>
    internal Dictionary<string, (int Rank, double Points)> PublishedRanking()
    {
        var file = _structuresDir == null ? null : Path.Combine(_structuresDir, FifaRankingFile);
        var points = new Dictionary<string, (int Rank, double Points)>(StringComparer.OrdinalIgnoreCase);
        if (file == null || !File.Exists(file)) return points;
        foreach (var line in File.ReadLines(file).Skip(1))
        {
            // rank,code,"name",points — a name may hold a comma ("Macau, China"), so the code is
            // the second field and the points the last
            var parts = line.Split(',');
            if (parts.Length < 4) continue;
            var code = parts[1].Trim();
            if (!int.TryParse(parts[0], out var rank)) continue;
            if (!double.TryParse(parts[^1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value)) continue;
            points[FifaCodeAliases.GetValueOrDefault(code, code)] = (rank, value);
        }
        return points;
    }

    /// <summary>
    /// Seeds every country's rating, once. A country FIFA ranks starts on its points in the
    /// published table (<see cref="FifaRankingFile"/>). One it does not rank — or every country,
    /// where the file is missing — starts on what its own players say it is worth: the strength of
    /// the side it would put out, spread over the range FIFA's points really occupy (about 750 to
    /// 2000). From the first window on the ranking moves by results alone.
    /// </summary>
    internal void SeedRatings()
    {
        var teams = _conn.Rows<(long Id, string? Code)>("""
            SELECT c.id, n.code FROM club c LEFT JOIN nation n ON n.id = c.nation_id
            WHERE c.kind = @kind AND NOT EXISTS (SELECT 1 FROM career_nation_rating r WHERE r.club_id = c.id)
            """, new { kind = Schemas.ClubKindNation });
        if (teams.Count == 0) return;

        var published = PublishedRanking();
        var real = teams.Where(t => t.Code != null && published.ContainsKey(t.Code)).ToList();
        _conn.Execute("INSERT OR IGNORE INTO career_nation_rating (club_id, points, played) VALUES (@team, @points, 0)",
            real.Select(t => new { team = t.Id, points = published[t.Code!].Points }));
        var rest = teams.Except(real).Select(t => t.Id).ToList();
        if (rest.Count == 0) return;

        // the eleven best of each country, which is what a national side is
        var strength = _conn.Rows<(long Team, double Level)>("""
            SELECT team, avg(level) FROM (
                SELECT c.id AS team, p.level, row_number() OVER (PARTITION BY c.id ORDER BY p.level DESC) AS rn
                FROM club c JOIN player p ON p.nation_id = c.nation_id
                LEFT JOIN player_growth g ON g.player_id = p.id
                WHERE c.kind = @kind AND coalesce(g.retired, 0) = 0
            ) WHERE rn <= 11 GROUP BY team
            """, new { kind = Schemas.ClubKindNation })
            .ToDictionary(x => x.Team, x => x.Level);
        if (strength.Count == 0) return;

        // beside a published table, a country it leaves out is worth what the ranked country
        // nearest it in strength is worth — never more than the table's own best, whatever its
        // players are like
        var anchors = real.Where(t => strength.ContainsKey(t.Id))
            .Select(t => (Level: strength[t.Id], published[t.Code!].Points)).ToList();
        if (anchors.Count > 0)
        {
            _conn.Execute("INSERT OR IGNORE INTO career_nation_rating (club_id, points, played) VALUES (@team, @points, 0)",
                rest.Select(t => new
                {
                    team = t,
                    points = strength.TryGetValue(t, out var level)
                        ? anchors.MinBy(a => Math.Abs(a.Level - level)).Points
                        : anchors.Min(a => a.Points),
                }));
            return;
        }

        var low = strength.Values.Min();
        var high = strength.Values.Max();
        var span = high - low < 1 ? 1 : high - low;

        _conn.Execute("INSERT OR IGNORE INTO career_nation_rating (club_id, points, played) VALUES (@team, @points, 0)",
            rest.Select(t => new { team = t, points = Math.Round(750 + (strength.GetValueOrDefault(t, low) - low) / span * 1250, 2) }));
    }

    /// <summary>
    /// One country in the ranking. <c>Moved</c> is the places gained since the season before: the table
    /// kept as it ended, or for the first season the published table the career started from
    /// (negative when it has fallen, 0 for a country that table does not rank).
    /// </summary>
    public sealed record RankingRowView(int Rank, long Id, string Team, string Confederation, double Points, int Played,
        string Code = "", long NationId = 0, int Moved = 0, bool Yours = false);

    /// <summary>A season the FIFA ranking can be looked at as it stood after: 0 for the ranking today.</summary>
    public sealed record RankingSeasonView(int Season, string Label);

    /// <summary>The seasons the FIFA ranking was kept at the end of, newest first, after today's.</summary>
    public List<RankingSeasonView> FifaSeasons()
    {
        var kept = _conn.Rows<long>("SELECT DISTINCT season FROM career_nation_rating_season ORDER BY season DESC");
        return [new RankingSeasonView(0, "Today"), .. kept.Select(s => new RankingSeasonView((int)s, $"{s}/{(s + 1) % 100:00}"))];
    }

    /// <summary>The ranking as it stands: every country, best first.</summary>
    /// <param name="season">A season it was kept at the end of (<see cref="FifaSeasons"/>); null for today's.</param>
    public List<RankingRowView> FifaRanking(string? confederation = null, int limit = 250, int? season = null)
    {
        EnsureNationalTeamsOnce();
        SeedRatings();
        var table = season is > 0 ? "(SELECT club_id, points, played FROM career_nation_rating_season WHERE season = @season)" : "career_nation_rating";
        var rows = _conn.Rows<(long Id, string Name, long NationId, string? Code, long Confederation, double Points, long Played)>($"""
            SELECT c.id, c.name, n.id, n.code, n.confederation, r.points, r.played
            FROM {table} r JOIN club c ON c.id = r.club_id JOIN nation n ON n.id = c.nation_id
            ORDER BY r.points DESC, c.name
            """, new { season });
        // the places moved since the season before: the table kept as the season before this one
        // ended (before today's, the latest kept), else the published one the career started from
        var last = _conn.ExecuteScalar<long?>(
            "SELECT max(season) FROM career_nation_rating_season WHERE @season IS NULL OR @season <= 0 OR season < @season", new { season });
        var earlier = last is { } kept
            ? _conn.Rows<long>("""
                  SELECT r.club_id FROM career_nation_rating_season r JOIN club c ON c.id = r.club_id
                  WHERE r.season = @kept ORDER BY r.points DESC, c.name
                  """, new { kept }).Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i + 1)
            : null;
        var published = earlier == null ? PublishedRanking() : [];
        var yours = _conn.ExecuteScalar<long?>("SELECT nation_club_id FROM career LIMIT 1");
        return rows
            .Select((r, i) => new RankingRowView(i + 1, r.Id, r.Name, ConfederationName(r.Confederation),
                Math.Round(r.Points, 2), (int)r.Played, r.Code ?? "", r.NationId,
                earlier != null ? (earlier.TryGetValue(r.Id, out var was) ? was - (i + 1) : 0)
                : r.Code != null && published.TryGetValue(r.Code, out var start) ? start.Rank - (i + 1) : 0,
                r.Id == yours))
            .Where(r => confederation == null || string.Equals(r.Confederation, confederation, StringComparison.OrdinalIgnoreCase))
            .Take(limit)
            .ToList();
    }

    internal double RatingOf(long team) =>
        _conn.ExecuteScalar<double?>("SELECT points FROM career_nation_rating WHERE club_id = @team", new { team }) ?? 1000;

    /// <summary>
    /// What the ranking says a team will take from a match: Elo's own expectation, from the gap
    /// between the two ratings. Home advantage does not count — FIFA's formula ignores it.
    /// </summary>
    public static double Expected(double points, double against) => 1 / (Math.Pow(10, (against - points) / 600) + 1);

    /// <summary>
    /// Moves both ratings by a result. A team's points change by the match's importance times how
    /// far the result was from what the ratings expected, so an upset moves them a long way and a
    /// win everyone saw coming moves them hardly at all.
    /// </summary>
    public void RateResult(long home, long away, int homeGoals, int awayGoals, double importance)
    {
        var (ph, pa) = (RatingOf(home), RatingOf(away));
        var scored = homeGoals > awayGoals ? 1.0 : homeGoals == awayGoals ? 0.5 : 0.0;
        Store(home, ph + importance * (scored - Expected(ph, pa)));
        Store(away, pa + importance * (1 - scored - Expected(pa, ph)));

        void Store(long team, double points) => _conn.Execute("""
            INSERT INTO career_nation_rating (club_id, points, played) VALUES (@team, @points, 1)
            ON CONFLICT(club_id) DO UPDATE SET points = @points, played = played + 1
            """, new { team, points = Math.Max(0, Math.Round(points, 2)) });
    }

    // ---- arranging the friendlies ----

    /// <summary>
    /// Fills one of a window's match days with friendlies. A country is left out if a real match
    /// of its own falls within three days either side — a tournament or a qualifier is why the
    /// window exists, and nobody plays a friendly around one. Done a day at a time rather than a
    /// window at a time, because a tournament's draw may not have been made when the window opened.
    /// </summary>
    internal int ArrangeFriendliesOn(MatchWindow window, DateOnly day)
    {
        var iso = Iso(day);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_international WHERE date = @iso", new { iso }) > 0) return 0;
        var teams = _conn.Rows<(long Id, long Confederation)>("""
            SELECT c.id, n.confederation FROM club c JOIN nation n ON n.id = c.nation_id
            WHERE c.kind = @kind AND NOT EXISTS (
                SELECT 1 FROM career_cont_match m WHERE (m.home_club_id = c.id OR m.away_club_id = c.id)
                  AND m.date BETWEEN @from AND @to)
            """, new
            {
                kind = Schemas.ClubKindNation,
                from = Iso(day.AddDays(-FriendlyRest)), to = Iso(day.AddDays(FriendlyRest)),
            });
        if (teams.Count < 2) return 0;

        var rng = Seeded.Rng(Require().Seed, 77, HashOf(window.Id) * 100 + day.DayNumber % 100);
        var rows = new List<object>();
        foreach (var group in teams.GroupBy(t => t.Confederation))
        {
            // an odd confederation leaves one country out, and the shuffle means it is a
            // different one on the window's other day
            var pool = group.Select(t => t.Id).OrderBy(_ => rng.Next()).ToList();
            for (var i = 0; i + 1 < pool.Count; i += 2)
                rows.Add(new { window = window.Id, date = iso, kind = Friendly, home = pool[i], away = pool[i + 1] });
        }
        if (rows.Count == 0) return 0;
        _conn.Execute("""
            INSERT INTO career_international (window, date, kind, home_club_id, away_club_id, neutral)
            VALUES (@window, @date, @kind, @home, @away, 0)
            """, rows);
        return rows.Count;
    }

    /// <summary>Days either side of a real match that a country will not play a friendly in.</summary>
    const int FriendlyRest = 3;

    /// <summary>How far ahead of a window its friendlies are fixed, as associations announce them.</summary>
    const int FriendlyNotice = 28;

    /// <summary>
    /// Fixes the friendlies of every window that opens within the next four weeks, so they are on
    /// the calendar and on Home before the window rather than on the morning they are played. A
    /// draw made after that which puts a real match beside one calls the friendly off
    /// (<see cref="CallOffFriendliesBeside"/>). Each day of a window is arranged once.
    /// </summary>
    internal void ArrangeFriendliesAhead(DateOnly day)
    {
        var until = Iso(day.AddDays(FriendlyNotice));
        var windows = Calendar().Windows.Where(w =>
            string.CompareOrdinal(w.To, Iso(day)) >= 0 && string.CompareOrdinal(w.From, until) <= 0).ToList();
        if (windows.Count == 0) return;
        EnsureNationalTeamsOnce();
        var arranged = 0;
        foreach (var window in windows)
            foreach (var on in FriendlyDays(window).Where(d => d > day))
                arranged += ArrangeFriendliesOn(window, on);
        if (arranged > 0) SyncCountryFriendlies();
    }

    /// <summary>
    /// A draw that has just put a country's real match within three days of a friendly it had
    /// arranged: the friendly is called off, as it would be. A friendly of the country you manage
    /// comes off your fixture list too, and you are told.
    /// </summary>
    internal void CallOffFriendliesBeside(IEnumerable<(long Team, DateOnly Date)> matches)
    {
        var mine = Current?.NationClubId;
        var list = matches.ToList();
        // a club's draw has no friendlies to call off: only countries' are read
        var countries = NationsAmong(list.Select(m => m.Team).Distinct().ToList()).ToHashSet();
        foreach (var (team, date) in list.Where(m => countries.Contains(m.Team)))
        {
            var off = _conn.Rows<(long Id, string Date, long Home, long Away)>("""
                SELECT id, date, home_club_id, away_club_id FROM career_international
                WHERE home_goals IS NULL AND (home_club_id = @team OR away_club_id = @team) AND date BETWEEN @from AND @to
                """, new { team, from = Iso(date.AddDays(-FriendlyRest)), to = Iso(date.AddDays(FriendlyRest)) });
            foreach (var f in off)
            {
                _conn.Execute("DELETE FROM fixture WHERE international_id = @id AND home_goals IS NULL", new { id = f.Id });
                _conn.Execute("DELETE FROM career_international WHERE id = @id", new { id = f.Id });
                if (mine is { } yours && (f.Home == yours || f.Away == yours))
                    Send(Require().Date, "match", $"Friendly called off: {ClubName(f.Home)} v {ClubName(f.Away)}",
                         $"The friendly on {f.Date} is off: {ClubName(yours)} have a competitive match within {FriendlyRest} days of it.");
            }
        }
    }

    /// <summary>
    /// The days of a window that matches are played on: as many as the window allows, spread over
    /// it with three days between, the first of them a few days in so the players have travelled.
    /// </summary>
    internal static List<DateOnly> FriendlyDays(MatchWindow window)
    {
        if (!DateOnly.TryParse(window.From, out var from) || !DateOnly.TryParse(window.To, out var to) || to < from) return [];
        var matches = Math.Clamp(window.Matches, 1, 4);
        var days = new List<DateOnly>();
        for (var i = 0; i < matches; i++)
        {
            var day = from.AddDays(3 + i * 4);
            if (day > to) day = to;
            if (days.Count == 0 || day > days[^1]) days.Add(day);
        }
        return days;
    }

    // ---- playing them ----

    /// <summary>
    /// The day's internationals. A window is filled the first day of it that comes round, and then
    /// each of its match days is played as it arrives.
    /// </summary>
    internal int PlayInternationalDay(DateOnly day)
    {
        if (WindowOn(day) is not { } window) return 0;
        EnsureNationalTeamsOnce();
        SeedRatings();
        if (FriendlyDays(window).Contains(day) && ArrangeFriendliesOn(window, day) > 0) SyncCountryFriendlies();
        TellTheManagerAboutCallUps(window.Id, WindowLabel(window.Id), day);

        var c = Require();
        // a match of the country you manage is yours to play, the way your club's are: the world
        // leaves it alone and the career stops on it
        var due = _conn.Rows<(long Id, long Home, long Away, long Neutral)>("""
            SELECT id, home_club_id, away_club_id, neutral FROM career_international
            WHERE date = @day AND home_goals IS NULL
              AND home_club_id IS NOT @mine AND away_club_id IS NOT @mine
            """, new { day = Iso(day), mine = c.NationClubId });
        if (due.Count == 0) return 0;

        var squads = due.SelectMany(m => new[] { m.Home, m.Away }).Distinct()
            .ToDictionary(t => t, t => NationalSquad(t, window.Id, day));
        var games = due.Select(m => new WorldGame(m.Home, m.Away, Seeded.Rng(c.Seed, 91, m.Id), Neutral: m.Neutral != 0)).ToList();
        var results = PlayWorld(games, squads, c.ClubId);

        using (var tx = _conn.BeginTransaction())
        {
            for (var i = 0; i < due.Count; i++)
                _conn.Execute("UPDATE career_international SET home_goals = @h, away_goals = @a WHERE id = @id",
                    new { id = due[i].Id, h = results[i].HomeGoals, a = results[i].AwayGoals }, tx);
            tx.Commit();
        }
        foreach (var (m, r) in due.Zip(results))
            RateResult(m.Home, m.Away, r.HomeGoals, r.AwayGoals, MatchImportance.Friendly);
        // the players keep what the match cost them, and carry it back to their clubs
        SaveInternationals(due.Zip(results).Select(x => new PlayedInternational(x.First.Home, x.First.Away, x.Second, Friendly, null)).ToList(),
            squads, day, c.Seed);
        return due.Count;
    }

    // ---- reading them ----

    public sealed record InternationalView(long Id, string Date, string Window, string Kind, long HomeId, string Home,
                                           long AwayId, string Away, int? HomeGoals, int? AwayGoals);

    /// <summary>A country's internationals, newest first; or the whole world's for a day.</summary>
    public List<InternationalView> Internationals(long? teamId = null, string? date = null, int limit = 100)
    {
        var rows = _conn.Rows<(long Id, string Date, string Window, string Kind, long HomeId, string Home, long AwayId, string Away,
                               long? HomeGoals, long? AwayGoals)>("""
            SELECT m.id, m.date, m.window, m.kind, m.home_club_id, h.name, m.away_club_id, a.name, m.home_goals, m.away_goals
            FROM career_international m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
            WHERE (@teamId IS NULL OR m.home_club_id = @teamId OR m.away_club_id = @teamId)
              AND (@date IS NULL OR m.date = @date)
            ORDER BY m.date DESC, m.id
            LIMIT @limit
            """, new { teamId, date, limit });
        return rows
            .Select(r => new InternationalView(r.Id, r.Date, r.Window, r.Kind, r.HomeId, r.Home, r.AwayId, r.Away,
                (int?)r.HomeGoals, (int?)r.AwayGoals))
            .ToList();
    }
}
