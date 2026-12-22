using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A sense of history (docs/history.md): runs, firsts and records, read back from what the save
// already keeps. Every result of the world is in fixture, every goal in fixture_goal, every
// player's season at every club in player_season, every crowd of yours in career_attendance.
//
// Nothing before the career is known, so a record here is always "since the career began": the
// club's real all-time top scorer is in no file this app reads. The same goes for debuts — a man
// who was at the club when the career began may have played for it a hundred times, so a first
// appearance is only called one for a man who cannot have: a signing of the career's, a made-up
// boy, or a real one too young to have played before it.
//
// What a match of yours meant is written down the evening it is played (match_note), because the
// totals it is worked out from move on with every match after it. The report shows those lines;
// the few worth more than a line make the news.
public sealed partial class CareerGame
{
    /// <summary>One thing a match meant beyond its score.</summary>
    /// <param name="Kind">"run", "ended", "scoring", "debut", "start", "goal", "record".</param>
    /// <param name="Good">Good news for the side it is about.</param>
    /// <param name="News">Big enough to be news, not only a line under the report.</param>
    public sealed record HistoryNote(string Kind, string Text, bool Good, bool News = false, long? PlayerId = null);

    /// <summary>One competitive result of a club, from its own side.</summary>
    internal readonly record struct ClubResult(long Fixture, string Date, int For, int Against, long Opponent, bool Home);

    /// <summary>The first day anything was played in this save: the day the career's world began.</summary>
    internal string CareerBegan() =>
        _conn.ExecuteScalar<string?>("SELECT min(date) FROM fixture WHERE home_goals IS NOT NULL") ?? Iso(Require().Date);

    /// <summary>
    /// A club's competitive results in the save, oldest first, up to and including a day. Friendlies
    /// count for nothing, and nor does a country's match. Read season by season through the
    /// fixture's own (season, club) indexes rather than over every fixture of the world.
    /// </summary>
    internal List<ClubResult> ClubResults(long club, string? until = null, string? from = null)
    {
        var seasons = _conn.Rows<long>("SELECT DISTINCT season FROM fixture").ToList();
        return _conn.Rows<(long Fixture, string Date, long For, long Against, long Opponent, long Home)>($"""
            SELECT id, date, home_goals, away_goals, away_club_id, 1
            FROM fixture f WHERE season IN @seasons AND home_club_id = @club AND home_goals IS NOT NULL
              AND {NotFriendly("f")} AND international_id IS NULL AND date <= @until AND date >= @from
            UNION ALL
            SELECT id, date, away_goals, home_goals, home_club_id, 0
            FROM fixture f WHERE season IN @seasons AND away_club_id = @club AND home_goals IS NOT NULL
              AND {NotFriendly("f")} AND international_id IS NULL AND date <= @until AND date >= @from
            ORDER BY 2, 1
            """, new { seasons, club, until = until ?? "9999", from = from ?? "" })
            .Select(r => new ClubResult(r.Fixture, r.Date, (int)r.For, (int)r.Against, r.Opponent, r.Home != 0)).ToList();
    }

    static List<(int For, int Against)> Scores(IEnumerable<ClubResult> results) => results.Select(r => (r.For, r.Against)).ToList();

    /// <summary>
    /// Whether a man's first appearance for a club in the save really is his first for it: he came
    /// during the career, by transfer or loan, or nobody can have seen him play before it began.
    /// </summary>
    bool NewToClub(long player, long club, string began)
    {
        var p = _conn.Rows<(string Birth, long Generated)>(
            "SELECT birth_date, coalesce(generated, 0) FROM player WHERE id = @player", new { player }).FirstOrDefault();
        if (p.Birth == null) return false;
        if (p.Generated != 0 || PlayerItem.AgeAt(p.Birth, DateOnly.Parse(began)) <= History.UnplayedBefore) return true;
        return _conn.ExecuteScalar<long>("""
            SELECT EXISTS (SELECT 1 FROM transfer WHERE player_id = @player AND to_club_id = @club AND date >= @began)
                OR EXISTS (SELECT 1 FROM loan WHERE player_id = @player AND club_id = @club)
                OR EXISTS (SELECT 1 FROM loan_past WHERE player_id = @player AND club_id = @club AND started >= @began)
            """, new { player, club, began }) != 0;
    }

    // ---- a match of yours ----

    /// <summary>
    /// What a match of yours meant, worked out and written down: for your side everything worth a
    /// line, for theirs only a run of theirs you ended. Run again over an FL26 result kept over the
    /// sim's, so the lines follow the match as it stands.
    /// </summary>
    internal List<HistoryNote> KeepMatchNotes(long fixtureId, long club)
    {
        var notes = MatchNotes(fixtureId, club);
        _conn.Execute("DELETE FROM match_note WHERE fixture_id = @fixtureId AND club_id = @club", new { fixtureId, club });
        _conn.Execute("""
            INSERT INTO match_note (fixture_id, club_id, n, kind, text, good, news, player_id)
            VALUES (@fixtureId, @club, @n, @Kind, @Text, @Good, @News, @PlayerId)
            """, notes.Select((x, n) => new { fixtureId, club, n, x.Kind, x.Text, x.Good, x.News, x.PlayerId }));
        return notes;
    }

    /// <summary>The lines kept for a match of a club's, in the order they were written.</summary>
    public List<HistoryNote> NotesOf(long fixtureId, long club) => _conn.Rows<(string Kind, string Text, long Good, long News, long? Player)>(
            "SELECT kind, text, good, news, player_id FROM match_note WHERE fixture_id = @fixtureId AND club_id = @club ORDER BY n",
            new { fixtureId, club })
        .Select(r => new HistoryNote(r.Kind, r.Text, r.Good != 0, r.News != 0, r.Player)).ToList();

    List<HistoryNote> MatchNotes(long fixtureId, long club)
    {
        var f = _conn.Rows<(string Date, long Home, long Away, long? Hg, long? Ag)>(
            "SELECT date, home_club_id, away_club_id, home_goals, away_goals FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
        if (f.Date == null || f.Hg == null) return [];
        var opponent = f.Home == club ? f.Away : f.Home;
        var notes = new List<HistoryNote>();
        var results = ClubResults(club, f.Date);
        if (results.Count == 0 || results[^1].Fixture != fixtureId) return [];

        notes.AddRange(RunNotes(results, ClubName(club), ClubName(opponent), yours: true));
        // and a long run of theirs you put an end to, said from your side
        var theirs = ClubResults(opponent, f.Date);
        if (theirs.Count > 0 && theirs[^1].Fixture == fixtureId)
            notes.AddRange(RunNotes(theirs, ClubName(opponent), ClubName(club), yours: false));

        var began = CareerBegan();
        var day = DateOnly.Parse(f.Date);
        var played = _conn.Rows<(long Player, string Name, string Birth, long Started, long Goals)>("""
            SELECT m.player_id, p.name, p.birth_date, m.started, m.goals
            FROM player_match m JOIN player p ON p.id = m.player_id
            WHERE m.fixture_id = @fixtureId AND m.club_id = @club
            ORDER BY m.goals DESC, m.started DESC
            """, new { fixtureId, club }).ToList();
        foreach (var p in played)
        {
            var age = PlayerItem.AgeAt(p.Birth, day);
            // his totals for the club in the save, this match included (player_season counts no friendly)
            var at = _conn.Rows<(long Apps, long Starts, long Goals)>("""
                SELECT coalesce(sum(apps), 0), coalesce(sum(starts), 0), coalesce(sum(goals), 0)
                FROM player_season WHERE player_id = @player AND club_id = @club
                """, new { player = p.Player, club }).First();
            var fresh = (at.Apps == 1 || (at.Goals == p.Goals && p.Goals > 0) || (at.Starts == 1 && p.Started != 0))
                        && NewToClub(p.Player, club, began);
            if (fresh && at.Apps == 1)
            {
                var youngster = age <= History.Youngster;
                notes.Add(new HistoryNote("debut", p.Goals > 0
                        ? $"{p.Name} scored on his debut{(youngster ? $", aged {age}" : "")}"
                        : $"Debut: {p.Name}{(youngster ? $", aged {age}" : "")}",
                    true, News: youngster || p.Goals > 0, p.Player));
                continue;
            }
            if (fresh && at.Goals == p.Goals && p.Goals > 0)
            {
                // a first goal anywhere, for a boy, is a bigger thing than a first for this club
                var anywhere = _conn.ExecuteScalar<long>(
                    "SELECT coalesce(sum(goals), 0) FROM player_season WHERE player_id = @player", new { player = p.Player });
                notes.Add(new HistoryNote("goal", anywhere == p.Goals
                        ? $"{p.Name}'s first senior goal{(age <= History.Youngster ? $", aged {age}" : "")}"
                        : $"{p.Name}'s first goal for the club",
                    true, News: age <= History.Youngster, p.Player));
            }
            if (fresh && at.Starts == 1 && p.Started != 0 && age <= History.Youngster)
                notes.Add(new HistoryNote("start", $"First start: {p.Name}, aged {age}", true, false, p.Player));
        }

        // a man scoring in game after game
        foreach (var p in played.Where(p => p.Goals > 0))
        {
            var games = _conn.Rows<long>($"""
                SELECT m.goals FROM player_match m JOIN fixture f ON f.id = m.fixture_id
                WHERE m.player_id = @player AND m.club_id = @club AND f.date <= @date AND {NotFriendly("f")} AND f.international_id IS NULL
                ORDER BY f.date DESC LIMIT 40
                """, new { player = p.Player, club, date = f.Date }).Select(g => (int)g).Reverse().ToList();
            var run = History.ScoringRun(games);
            if (run >= History.ScoringFrom)
                notes.Add(new HistoryNote("scoring", $"{p.Name} has scored in {run} games in a row", true,
                    History.ScoringMilestone(run), p.Player));
        }

        notes.AddRange(RecordsBroken(club, fixtureId, results));
        return notes;
    }

    /// <summary>
    /// A side's runs after its latest result: those long enough to mention, and those that ended
    /// today. Said for your side (yours) or, for the other side, only a long run you ended.
    /// </summary>
    static IEnumerable<HistoryNote> RunNotes(List<ClubResult> results, string club, string other, bool yours)
    {
        var now = History.Runs(Scores(results));
        var before = History.Runs(Scores(results.Take(results.Count - 1)));
        foreach (var kind in History.Kinds)
            if (now[kind] == 0 && History.EndIsNews(kind, before[kind]))
                // a bad run of theirs ending against you is no news of yours; a good one is
                if (yours || History.Good(kind))
                    yield return new HistoryNote("ended", History.Ended(kind, club, before[kind], other),
                        yours ? !History.Good(kind) : true, News: true);
        if (!yours) yield break;
        foreach (var kind in History.Kinds)
        {
            var n = now[kind];
            if (n < History.ReportFrom(kind)) continue;
            // a winning run is an unbeaten one too, and a losing run a winless one: say the longer
            if (kind == RunKind.Unbeaten && now[RunKind.Winning] >= n) continue;
            if (kind == RunKind.Winless && now[RunKind.Losing] >= n) continue;
            yield return new HistoryNote("run", History.Line(kind, n), History.Good(kind), History.Milestone(kind, n));
        }
    }

    /// <summary>
    /// The club's records since the career began that this match broke: the records as they stood
    /// without it, against the records with it. Nothing is news before most of a season has been played,
    /// or the first weeks of a career would break every record there is.
    /// </summary>
    IEnumerable<HistoryNote> RecordsBroken(long club, long fixtureId, List<ClubResult> results)
    {
        if (results.Count < 2 || DateOnly.Parse(results[^1].Date).DayNumber - DateOnly.Parse(results[0].Date).DayNumber < History.RecordsAfterDays)
            yield break;
        var before = Records(club, results.Take(results.Count - 1).ToList(), fixtureId);
        var after = Records(club, results, null);
        foreach (var a in after)
        {
            var b = before.FirstOrDefault(x => x.Key == a.Key);
            if (b == null || a.Score <= b.Score) continue;
            if (a.Key == "season" && a.PlayerId == b.PlayerId && a.Date == b.Date) continue;
            if (a.Key == "season")
            {
                yield return new HistoryNote("record", $"{a.Holder} has the most goals in a season since the career began: {a.Value}", true, true, a.PlayerId);
                continue;
            }
            if (a.Key is "scorer" or "apps")
            {
                // passing the leader is news; adding to your own lead is not
                if (a.PlayerId == b.PlayerId || b.Score < (a.Key == "scorer" ? History.TopScorerAtLeast : History.MostAppsAtLeast)) continue;
                yield return new HistoryNote("record", a.Key == "scorer"
                    ? $"{a.Holder} is now the club's top scorer since the career began, with {a.Value}"
                    : $"{a.Holder} now has the most appearances for the club since the career began: {a.Value}", true, true, a.PlayerId);
                continue;
            }
            // only this match can have broken a match record
            if (a.FixtureId != fixtureId && a.Key is "win" or "defeat" or "crowd") continue;
            // a run that already was the record only goes on being it: news the day it passed the old one
            if (a.Key is "unbeaten" or "winning" && b.Live) continue;
            yield return new HistoryNote("record", $"{a.Title}: {a.Value}", a.Key != "defeat", true, a.PlayerId);
        }
    }

    // ---- records ----

    /// <summary>One of a club's records since the career began.</summary>
    /// <param name="Key">"win", "defeat", "unbeaten", "winning", "crowd", "scorer", "apps", "season".</param>
    /// <param name="Value">As the record says it: "6–0 v Rivals", "14 matches", "31,402".</param>
    /// <param name="Holder">Who holds it, for a player's record; the opponent for a match's.</param>
    /// <param name="Date">The day it was set, or the last day of the run.</param>
    /// <param name="Score">What it is ranked on, for telling whether one beat another.</param>
    /// <param name="Live">A run still going.</param>
    public sealed record ClubRecordView(string Key, string Title, string Value, string? Holder, string? Date,
                                        long? PlayerId = null, long? FixtureId = null, double Score = 0, bool Live = false);

    /// <param name="Since">The day the career's world began, which every record here is counted from.</param>
    public sealed record ClubRecordsView(long ClubId, string Club, string Since, int Matches, IReadOnlyList<ClubRecordView> Records);

    /// <summary>A club's records since the career began, for the screen.</summary>
    public ClubRecordsView ClubRecords(long? club = null)
    {
        var c = Require();
        var id = club ?? MyClub(c) ?? c.ClubId;
        var results = ClubResults(id);
        return new ClubRecordsView(id, ClubName(id), CareerBegan(), results.Count, Records(id, results, null));
    }

    /// <summary>
    /// A club's records, over these results. <paramref name="without"/> leaves one match out of the
    /// crowd and the players' totals too, which is how a record broken by it is told from one it
    /// only stood beside.
    /// </summary>
    List<ClubRecordView> Records(long club, List<ClubResult> results, long? without)
    {
        var list = new List<ClubRecordView>();
        string Opp(long id) => ClubName(id);

        if (results.Where(r => r.For > r.Against).OrderByDescending(r => r.For - r.Against).ThenByDescending(r => r.For)
                .ThenBy(r => r.Date).FirstOrDefault() is { Fixture: > 0 } win)
            list.Add(new ClubRecordView("win", "Record win", $"{win.For}–{win.Against} v {Opp(win.Opponent)}", Opp(win.Opponent), win.Date,
                FixtureId: win.Fixture, Score: (win.For - win.Against) * 100 + win.For));
        if (results.Where(r => r.For < r.Against).OrderByDescending(r => r.Against - r.For).ThenByDescending(r => r.Against)
                .ThenBy(r => r.Date).FirstOrDefault() is { Fixture: > 0 } loss)
            list.Add(new ClubRecordView("defeat", "Record defeat", $"{loss.For}–{loss.Against} v {Opp(loss.Opponent)}", Opp(loss.Opponent), loss.Date,
                FixtureId: loss.Fixture, Score: (loss.Against - loss.For) * 100 + loss.Against));

        var scores = Scores(results);
        foreach (var (kind, key, title) in new[] { (RunKind.Unbeaten, "unbeaten", "Longest unbeaten run"), (RunKind.Winning, "winning", "Most wins in a row") })
        {
            var (n, last) = History.Longest(scores, kind);
            if (n > 0)
                list.Add(new ClubRecordView(key, title, $"{n} matches", null, results[last].Date, Score: n, Live: last == results.Count - 1));
        }

        if (_conn.Rows<(long Fixture, long Crowd, string Date, long Away)>("""
                SELECT a.fixture_id, a.crowd, f.date, f.away_club_id FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
                WHERE f.home_club_id = @club AND a.fixture_id <> @without ORDER BY a.crowd DESC, f.date LIMIT 1
                """, new { club, without = without ?? 0 }).FirstOrDefault() is { Fixture: > 0 } crowd)
            list.Add(new ClubRecordView("crowd", "Record crowd", crowd.Crowd.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                $"v {Opp(crowd.Away)}", crowd.Date, FixtureId: crowd.Fixture, Score: crowd.Crowd));

        // a player's totals, with this match's part of them taken back out when it is left out
        var taken = without is { } w
            ? _conn.Rows<(long Player, long Goals)>("SELECT player_id, goals FROM player_match WHERE fixture_id = @w AND club_id = @club", new { w, club })
                .ToDictionary(x => x.Player, x => x.Goals)
            : [];
        var totals = _conn.Rows<(long Player, string Name, long Apps, long Goals)>("""
            SELECT s.player_id, p.name, sum(s.apps), sum(s.goals) FROM player_season s JOIN player p ON p.id = s.player_id
            WHERE s.club_id = @club GROUP BY s.player_id
            """, new { club })
            .Select(t => (t.Player, t.Name, Apps: t.Apps - (taken.ContainsKey(t.Player) ? 1 : 0), Goals: t.Goals - taken.GetValueOrDefault(t.Player)))
            .ToList();
        if (totals.Where(t => t.Goals > 0).OrderByDescending(t => t.Goals).ThenBy(t => t.Apps).FirstOrDefault() is { Player: > 0 } top)
            list.Add(new ClubRecordView("scorer", "Top scorer", $"{top.Goals} goals", top.Name, null, top.Player, Score: top.Goals));
        if (totals.Where(t => t.Apps > 0).OrderByDescending(t => t.Apps).ThenBy(t => t.Name).FirstOrDefault() is { Player: > 0 } most)
            list.Add(new ClubRecordView("apps", "Most appearances", $"{most.Apps}", most.Name, null, most.Player, Score: most.Apps));
        var fixtureSeason = without is { } wf ? _conn.ExecuteScalar<long?>("SELECT season FROM fixture WHERE id = @wf", new { wf }) : null;
        if (_conn.Rows<(long Player, string Name, long Season, long Goals)>("""
                SELECT s.player_id, p.name, s.season, s.goals FROM player_season s JOIN player p ON p.id = s.player_id
                WHERE s.club_id = @club AND s.goals > 0
                """, new { club })
                .Select(r => r with { Goals = r.Goals - (r.Season == fixtureSeason ? taken.GetValueOrDefault(r.Player) : 0) })
                .Where(r => r.Goals > 0).OrderByDescending(r => r.Goals).ThenBy(r => r.Season).FirstOrDefault() is { Player: > 0 } best)
            list.Add(new ClubRecordView("season", "Most goals in a season", $"{best.Goals}", best.Name, SeasonCalendar.Label((int)best.Season),
                best.Player, Score: best.Goals));
        return list;
    }

    // ---- the news ----

    /// <summary>
    /// The evening of a match of yours: what it meant is written down, and the part of it worth
    /// more than a line under the report goes out as news.
    /// </summary>
    internal List<HistoryNote> HistoryAfter(Row c, long fixtureId)
    {
        var notes = KeepMatchNotes(fixtureId, c.ClubId);
        var news = notes.Where(n => n.News).ToList();
        if (news.Count > 0)
            Send(c.Date, "news", news.Count == 1 ? Subject(news[0]) : "A night to remember",
                string.Join("\n", news.Select(n => n.Text.EndsWith('.') ? n.Text : n.Text + ".")),
                data: new { card = "history", fixtureId, club = CardClubOf(c.ClubId),
                            items = news.Select(n => new { kind = n.Kind, text = n.Text, good = n.Good, playerId = n.PlayerId }).ToList() });
        return notes;
    }

    static string Subject(HistoryNote n) => n.Kind switch
    {
        "record" => "A club record",
        "debut" => "A debut to remember",
        "goal" => "A first goal",
        "scoring" => "On a scoring run",
        "ended" => n.Good ? "A run ended" : "The run is over",
        _ => n.Good ? "On a run" : "A bad run",
    };
}
