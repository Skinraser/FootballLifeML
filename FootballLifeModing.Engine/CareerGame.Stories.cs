using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Storylines (docs/news-and-stories.md): the threads the paper follows across weeks — a title
// race, a boy breaking through, a manager on the brink, a return to a former club, a chance of
// revenge — and the stories a season ends on: the title settled on the last day, the great
// escape, the veterans who said in the spring that it would be their last. Each is opened from
// what the tables and the matches show, retold at most once a fortnight, and closed with how it
// ended, which is what the season review keeps.
public sealed partial class CareerGame
{
    public static class StoryKinds
    {
        public const string Race = "race", Wonderkid = "wonderkid", HotSeat = "hotseat", Return = "return", Revenge = "revenge",
                            FinalDay = "finalday", Escape = "escape", Retiring = "retiring";
    }

    /// <summary>A storyline, open or ended, for the paper and the season review.</summary>
    public sealed record StoryView(long Id, string Kind, string Headline, string? Text, string? Ending, bool Good, bool Yours,
                                   string Opened, string? Closed, long? PlayerId, long? ClubId);

    /// <summary>Monday: everything the paper needs from the week, in order, then the edition.</summary>
    internal void PaperWeek(DateOnly d)
    {
        RumoursWeek(d);
        StoriesWeek(d);
        PickGameOfWeek(d);
        WeeklyEdition(d);
    }

    long OpenStory(string kind, int season, string headline, string? text, DateOnly d, long? competition = null, long? club = null,
                   long? player = null, long? other = null, long? fixture = null, bool yours = false, bool good = true) =>
        _conn.ExecuteScalar<long>("""
            INSERT INTO career_story (kind, season, competition_id, club_id, player_id, other_club_id, fixture_id, opened, headline, text, good, yours)
            VALUES (@kind, @season, @competition, @club, @player, @other, @fixture, @day, @headline, @text, @good, @yours) RETURNING id
            """, new { kind, season, competition, club, player, other, fixture, day = Iso(d), headline, text, good = good ? 1 : 0, yours = yours ? 1 : 0 });

    void CloseStory(long id, DateOnly d, string ending, bool? good = null) =>
        _conn.Execute("UPDATE career_story SET closed = @day, ending = @ending, good = coalesce(@good, good), last_told = NULL WHERE id = @id",
            new { id, day = Iso(d), ending, good = good is { } g ? (g ? 1 : 0) : (int?)null });

    bool StoryOpen(string kind, long? club = null, long? player = null, int? season = null) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_story WHERE kind = @kind AND closed IS NULL
              AND (@club IS NULL OR club_id = @club) AND (@player IS NULL OR player_id = @player) AND (@season IS NULL OR season = @season)
            """, new { kind, club, player, season }) > 0;

    bool StoryEver(string kind, long? club = null, long? player = null, int? season = null, long? fixture = null) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_story WHERE kind = @kind
              AND (@club IS NULL OR club_id = @club) AND (@player IS NULL OR player_id = @player)
              AND (@season IS NULL OR season = @season) AND (@fixture IS NULL OR fixture_id = @fixture)
            """, new { kind, club, player, season, fixture }) > 0;

    /// <summary>The week's storylines: opened from what the week shows, closed once they are over.</summary>
    internal void StoriesWeek(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        var season = YourSeason(c);
        var table = Table(c.CompetitionId);
        var total = Math.Max(1, (table.Count - 1) * 2);

        // the title race: the top two three points or less apart with a third of the season left
        if (table.Count >= 4 && !StoryOpen(StoryKinds.Race, season: season) && !StoryEver(StoryKinds.Race, season: season))
        {
            var (a, b) = (table[0], table[1]);
            if (Paper.Late(a.Played, total) && a.Points - b.Points <= 3)
            {
                var yours = a.ClubId == mine || b.ClubId == mine;
                OpenStory(StoryKinds.Race, season, $"{a.Club} and {b.Club}: a title race",
                    $"{a.Points - b.Points} point{(a.Points - b.Points == 1 ? "" : "s")} between them with {total - a.Played} to play.",
                    d, c.CompetitionId, a.ClubId, other: b.ClubId, yours: yours);
            }
        }

        // a boy breaking through: nineteen or under, a regular, and standing out in your league
        var kids = _conn.Rows<(long Player, string Name, long Club, string Birth, long Apps, double Sum, long Rated)>("""
            SELECT s.player_id, p.name, s.club_id, p.birth_date, s.apps, s.rating_sum, s.rated FROM player_season s
            JOIN player p ON p.id = s.player_id JOIN club cl ON cl.id = s.club_id
            WHERE s.season = @season AND cl.competition_id = @competition AND s.apps >= 8 AND s.rated >= 6
            """, new { season, competition = c.CompetitionId });
        foreach (var k in kids.Where(k => Domain.Model.PlayerItem.AgeAt(k.Birth, d) <= 19 && k.Sum / k.Rated >= 7.0)
                     .OrderByDescending(k => k.Sum / k.Rated).Take(2))
            if (!StoryEver(StoryKinds.Wonderkid, player: k.Player, season: season))
                OpenStory(StoryKinds.Wonderkid, season, $"{k.Name}, {Domain.Model.PlayerItem.AgeAt(k.Birth, d)}, the name on everyone's lips",
                    $"{k.Apps} games for {ClubName(k.Club)}, averaging {(k.Sum / k.Rated).ToString("0.0", CultureInfo.InvariantCulture)}.",
                    d, c.CompetitionId, k.Club, k.Player, yours: k.Club == mine);
        // a kid's story ends with the season
        foreach (var id in _conn.Rows<long>("SELECT id FROM career_story WHERE kind = @k AND closed IS NULL AND season < @season",
                     new { k = StoryKinds.Wonderkid, season }))
            CloseStory(id, d, "The season he arrived.");

        // you on the brink: the board's confidence below its warning line
        var hot = _conn.Rows<long>("SELECT id FROM career_story WHERE kind = @k AND closed IS NULL AND yours = 1", new { k = StoryKinds.HotSeat })
            .FirstOrDefault();
        if (c.BoardConfidence < Board.WarningBelow && hot == 0)
            OpenStory(StoryKinds.HotSeat, season, $"{c.ManagerName} on the brink at {ClubName(mine)}",
                "The board's patience is running out.", d, c.CompetitionId, mine, yours: true, good: false);
        else if (hot != 0 && c.BoardConfidence >= Board.WarningBelow + 10)
            CloseStory(hot, d, "He came through it: the board is behind him again.", good: true);
        // and a club you would have heard of at the wrong end of its table, its manager's job the talk
        foreach (var league in AwardLeagues().Take(8))
        {
            var rows = Table(league.CompetitionId);
            if (rows.Count < 8) continue;
            // in your own country a big club will do; abroad it takes a giant to make your paper
            foreach (var r in rows.Where(r => r.Played >= 10 && r.Position > rows.Count * 2 / 3
                                              && StandingOf(r.ClubId) >= (InYourCountry(r.ClubId) ? WorldNews.Famous + 8 : WorldNews.Famous + 18)))
                if (!StoryOpen(StoryKinds.HotSeat, club: r.ClubId) && ManagerAt(r.ClubId) is { } m)
                    OpenStory(StoryKinds.HotSeat, YourSeason(c), $"{m.Name} under pressure at {r.Club}",
                        $"{Ordinal(r.Position)} in the {league.Name} after {r.Played}.", d, league.CompetitionId, r.ClubId, yours: InYourCountry(r.ClubId), good: false);
        }
        foreach (var s in _conn.Rows<(long Id, long Club, long? Competition, string Opened)>(
                     "SELECT id, club_id, competition_id, opened FROM career_story WHERE kind = @k AND closed IS NULL AND yours = 0",
                     new { k = StoryKinds.HotSeat }))
        {
            var sacked = _conn.ExecuteScalar<string?>("""
                SELECT m.name FROM career_manager_spell sp JOIN career_manager m ON m.id = sp.manager_id
                WHERE sp.club_id = @club AND sp.how = 'sacked' AND sp.ended >= @opened ORDER BY sp.ended DESC LIMIT 1
                """, new { club = s.Club, opened = s.Opened });
            if (sacked != null) CloseStory(s.Id, d, $"{sacked} was sacked.");
            else if (TablePlaceOf(s.Club) is { } at && s.Competition is { } comp && at <= Table(comp).Count / 2)
                CloseStory(s.Id, d, "They climbed clear and the talk died down.", good: true);
        }

        // this week's matches of yours that carry a story: a return, a chance of revenge
        var week = _conn.Rows<(long Id, long Home, long Away, string Date)>($"""
            SELECT id, home_club_id, away_club_id, date FROM fixture f
            WHERE (home_club_id = @mine OR away_club_id = @mine) AND home_goals IS NULL AND date >= @from AND date <= @to AND {NotFriendly("f")}
            """, new { mine, from = Iso(d), to = Iso(d.AddDays(6)) });
        foreach (var f in week)
        {
            var them = f.Home == mine ? f.Away : f.Home;
            if (StoryEver(StoryKinds.Return, fixture: f.Id) || StoryEver(StoryKinds.Revenge, fixture: f.Id)) continue;
            // you, back at a club you managed
            var managed = _conn.ExecuteScalar<string?>("SELECT ended FROM career_job WHERE club_id = @them AND ended IS NOT NULL ORDER BY ended DESC LIMIT 1",
                new { them });
            if (managed != null)
            {
                OpenStory(StoryKinds.Return, season, $"{c.ManagerName} faces his old club {ClubName(them)}",
                    $"His first meeting with them since he left in {DateOnly.Parse(managed).ToString("MMMM yyyy", CultureInfo.InvariantCulture)}.",
                    d, c.CompetitionId, mine, other: them, fixture: f.Id, yours: true);
                continue;
            }
            // a man of yours against the club he made his name at
            var old = _conn.Rows<(long Player, string Name)>("""
                SELECT p.id, p.name FROM player p WHERE p.club_id = @mine AND
                  (SELECT count(DISTINCT season) FROM player_season s WHERE s.player_id = p.id AND s.club_id = @them AND s.apps > 0) >= 2
                ORDER BY p.level DESC LIMIT 1
                """, new { mine, them }).FirstOrDefault();
            if (old.Player != 0)
            {
                OpenStory(StoryKinds.Return, season, $"{old.Name} against his old club",
                    $"{ClubName(them)} again, for the first time in your colours.", d, c.CompetitionId, mine, old.Player, them, f.Id, yours: true);
                continue;
            }
            // they knocked you out of a cup, or beat you by four or more, inside the last year
            var hurt = _conn.Rows<(long Id, long Home, long Hg, long Ag, string? Cup, string? Round, string Date)>($"""
                SELECT id, home_club_id, home_goals, away_goals, cup, cup_round, date FROM fixture f
                WHERE home_goals IS NOT NULL AND date >= @since AND {NotFriendly("f")}
                  AND ((home_club_id = @mine AND away_club_id = @them) OR (home_club_id = @them AND away_club_id = @mine))
                ORDER BY date DESC
                """, new { mine, them, since = Iso(d.AddYears(-1)) })
                .FirstOrDefault(g =>
                {
                    var (gf, ga) = g.Home == mine ? (g.Hg, g.Ag) : (g.Ag, g.Hg);
                    return ga - gf >= 4 || g.Cup != null && ga > gf;
                });
            if (hurt.Id != 0)
            {
                var (gf, ga) = hurt.Home == mine ? (hurt.Hg, hurt.Ag) : (hurt.Ag, hurt.Hg);
                var what = hurt.Cup != null ? $"put you out of the {hurt.Cup}" : $"beat you {ga}–{gf}";
                OpenStory(StoryKinds.Revenge, season, $"A chance to settle a score with {ClubName(them)}",
                    $"In {DateOnly.Parse(hurt.Date).ToString("MMMM", CultureInfo.InvariantCulture)} they {what}.",
                    d, c.CompetitionId, mine, other: them, fixture: f.Id, yours: true);
            }
        }
        // a match-day story is over once the match is
        foreach (var s in _conn.Rows<(long Id, long Fixture, long Club)>("""
                     SELECT id, fixture_id, club_id FROM career_story WHERE kind IN (@a, @b) AND closed IS NULL AND fixture_id IS NOT NULL
                     """, new { a = StoryKinds.Return, b = StoryKinds.Revenge }))
        {
            var f = _conn.Rows<(long Home, long? Hg, long? Ag)>("SELECT home_club_id, home_goals, away_goals FROM fixture WHERE id = @id",
                new { id = s.Fixture }).FirstOrDefault();
            if (f.Hg is not { } hg || f.Ag is not { } ag) continue;
            var (gf, ga) = f.Home == s.Club ? (hg, ag) : (ag, hg);
            CloseStory(s.Id, d, gf > ga ? $"Won {gf}–{ga}." : gf == ga ? $"Drawn {gf}–{ga}." : $"Lost {gf}–{ga}.", gf >= ga);
        }
    }

    /// <summary>
    /// The storylines for this edition: new ones first, then the ones not told for a fortnight,
    /// then the ones that ended since the last edition. Marks each as told.
    /// </summary>
    List<object> StoriesForPaper(DateOnly d)
    {
        var rows = _conn.Rows<(long Id, string Kind, string Headline, string? Text, string? Ending, string? Closed, string? Told, long Yours)>("""
            SELECT id, kind, headline, text, ending, closed, last_told, yours FROM career_story
            WHERE (closed IS NULL AND (last_told IS NULL OR last_told <= @stale)) OR (closed IS NOT NULL AND closed >= @recent AND last_told IS NULL)
            ORDER BY yours DESC, closed IS NOT NULL DESC, last_told IS NULL DESC, id DESC
            """, new { stale = Iso(d.AddDays(-Paper.RetellDays)), recent = Iso(d.AddDays(-7)) })
            .Take(Paper.Stories).ToList();
        foreach (var r in rows)
            _conn.Execute("UPDATE career_story SET last_told = @day WHERE id = @id", new { id = r.Id, day = Iso(d) });
        return rows.Select(r => (object)new
        {
            kind = r.Kind, headline = r.Headline, text = r.Closed != null ? r.Ending : r.Text, over = r.Closed != null,
            tag = r.Closed != null ? "How it ended" : r.Told == null ? "New" : "Still going",
        }).ToList();
    }

    /// <summary>A season's stories, for its review: yours and your league's, ended or not.</summary>
    public List<StoryView> SeasonStories(int season) =>
        _conn.Rows<(long Id, string Kind, string Headline, string? Text, string? Ending, long Good, long Yours, string Opened, string? Closed,
                    long? Player, long? Club)>("""
            SELECT id, kind, headline, text, ending, good, yours, opened, closed, player_id, club_id FROM career_story
            WHERE season = @season ORDER BY yours DESC, kind IN ('finalday', 'escape', 'race') DESC, id
            """, new { season })
            .Select(r => new StoryView(r.Id, r.Kind, r.Headline, r.Text, r.Ending, r.Good == 1, r.Yours == 1, r.Opened, r.Closed, r.Player, r.Club))
            .ToList();

    // ---- the end of a season ----

    /// <summary>
    /// The stories a league's season ended on: a title decided on the last day, a club that
    /// stayed up from a long way down, and the race, closed with who won it. Your league, and the
    /// leagues you would have heard of.
    /// </summary>
    internal void SeasonEndStories(long competition, int season, DateOnly d)
    {
        var c = Current;
        if (c == null) return;
        var yours = competition == c.CompetitionId;
        if (!yours && AwardLeagues().All(l => l.CompetitionId != competition)) return;
        var final = _conn.Rows<(long Club, long Position)>(
            "SELECT club_id, position FROM career_league_final WHERE season = @season AND competition_id = @competition ORDER BY position",
            new { season, competition });
        if (final.Count < 4) return;
        var mine = MyClub(c);
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition);
        var name = league?.Name ?? "league";
        var games = _conn.Rows<(long Home, long Away, long Hg, long Ag, string Date)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals, date FROM fixture
            WHERE season = @season AND competition_id = @competition AND home_goals IS NOT NULL AND cup IS NULL ORDER BY date
            """, new { season, competition });
        if (games.Count == 0) return;
        var champion = final[0].Club;
        var champYours = champion == mine;

        // the race, if one was being told: who won it
        foreach (var id in _conn.Rows<long>("SELECT id FROM career_story WHERE kind = @k AND closed IS NULL AND competition_id = @competition",
                     new { k = StoryKinds.Race, competition }))
            CloseStory(id, d, $"{ClubName(champion)} won it.", good: !yours || champYours || mine == null);

        // the last day: who was top the night before
        var lastDay = games.Max(g => g.Date);
        var before = StandingsAt(games.Where(g => string.CompareOrdinal(g.Date, lastDay) < 0));
        if (before.Count > 0 && before[0] != champion && !StoryEver(StoryKinds.FinalDay, club: champion, season: season))
            CloseStory(OpenStory(StoryKinds.FinalDay, season, $"{ClubName(champion)} win the {name} on the final day",
                    $"{ClubName(before[0])} went into the last day top.", d, competition, champion, other: before[0],
                    yours: yours && (champYours || before[0] == mine), good: !yours || champYours || before[0] != mine),
                d, $"{ClubName(champion)} are champions.");

        // the great escape: in the drop with a sixth of the season left and four points or more
        // from safety, and still up at the end
        if (league != null)
        {
            var marks = TablePlaces(league.League.Id, season);
            var dropAt = marks.Where(m => m.Kind == PlaceKinds.Relegation).Select(m => (int?)m.Position).Min();
            // a drop that starts at the top (a staged league's lower group) has no safe place above it to escape to
            if (dropAt is { } drop && drop >= 2)
            {
                var dates = games.Select(g => g.Date).Distinct().OrderBy(x => x).ToList();
                var cut = dates[Math.Max(0, dates.Count - Math.Max(2, dates.Count / 6) - 1)];
                var then = StandingsWithPoints(games.Where(g => string.CompareOrdinal(g.Date, cut) <= 0));
                if (then.Count >= drop)
                {
                    var safePoints = then[drop - 2].Points;
                    foreach (var (club, points) in then.Skip(drop - 1))
                    {
                        if (safePoints - points < 4) continue;
                        var end = final.FirstOrDefault(f => f.Club == club);
                        if (end.Club == 0 || end.Position >= drop) continue;
                        if (StoryEver(StoryKinds.Escape, club: club, season: season)) continue;
                        CloseStory(OpenStory(StoryKinds.Escape, season, $"The great escape: {ClubName(club)} stay up",
                                $"{safePoints - points} points from safety with {dates.Count - dates.IndexOf(cut) - 1} match days left.",
                                d, competition, club, yours: yours && (club == mine), good: true),
                            d, $"They finished {Ordinal((int)end.Position)}.");
                    }
                }
            }
        }
    }

    /// <summary>The order of a table from a set of results, by points, goal difference and goals.</summary>
    static List<long> StandingsAt(IEnumerable<(long Home, long Away, long Hg, long Ag, string Date)> games) =>
        StandingsWithPoints(games).Select(x => x.Club).ToList();

    static List<(long Club, int Points)> StandingsWithPoints(IEnumerable<(long Home, long Away, long Hg, long Ag, string Date)> games)
    {
        var t = new Dictionary<long, (int P, int Gd, int Gf)>();
        foreach (var g in games)
        {
            var h = t.GetValueOrDefault(g.Home);
            var a = t.GetValueOrDefault(g.Away);
            var hp = g.Hg > g.Ag ? 3 : g.Hg == g.Ag ? 1 : 0;
            var ap = g.Ag > g.Hg ? 3 : g.Hg == g.Ag ? 1 : 0;
            t[g.Home] = (h.P + hp, h.Gd + (int)(g.Hg - g.Ag), h.Gf + (int)g.Hg);
            t[g.Away] = (a.P + ap, a.Gd + (int)(g.Ag - g.Hg), a.Gf + (int)g.Ag);
        }
        return t.OrderByDescending(x => x.Value.P).ThenByDescending(x => x.Value.Gd).ThenByDescending(x => x.Value.Gf)
            .Select(x => (x.Key, x.Value.P)).ToList();
    }

    // ---- the veterans' last season ----

    /// <summary>
    /// 1 April: a man who will stop this summer whatever happens says so now, so he gets a
    /// send-off. Whether he will is the same reading of age, drive, form and injury that decides it
    /// in the summer (Ageing.Retires), read today; a man it does not reach yet still decides in the
    /// summer as before. An announced man goes in the summer, and is nobody's to renew or sell.
    /// </summary>
    internal void AnnounceRetirements(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        var season = YourSeason(c);
        var squads = Squads(c.CompetitionId, d);
        var statuses = _conn.Rows<(long Id, string Status)>("SELECT player_id, status FROM contract").ToDictionary(x => x.Id, x => x.Status);
        var played = PlayingTime(d);
        var men = squads.SelectMany(s => s.Value).Where(p => p.Age >= Ageing.ThinksFrom).ToList();
        if (men.Count == 0) return;
        var ids = SqlExtensions.IdList(men.Select(p => p.Id));
        var peaks = _conn.Rows<(long Id, long Peak)>(
                "SELECT player_id, peak FROM player_peak WHERE player_id IN (SELECT value FROM json_each(@ids))", new { ids })
            .ToDictionary(x => x.Id, x => (int)x.Peak);
        var announced = new List<(SquadPlayer Man, string Why, long Apps)>();
        foreach (var p in men)
        {
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_retiring WHERE player_id = @id", new { id = p.Id }) > 0) continue;
            var who = Personality.Of(c.Seed, p.Id);
            var drive = (who.DeterminationShare + who.AmbitionShare) / 2;
            // a year older by the summer, which is when it is decided
            var (retires, why) = Ageing.Retires(p.Age + 1, p.Level, Math.Max(p.Level, peaks.GetValueOrDefault(p.Id, p.Level)),
                played(p, statuses.GetValueOrDefault(p.Id, SquadStatus.Rotation)), drive, 0, p.Position == Positions.GK);
            if (!retires) continue;
            var apps = _conn.ExecuteScalar<long>("SELECT coalesce(sum(apps), 0) FROM player_season WHERE player_id = @id", new { id = p.Id });
            announced.Add((p, why, apps));
        }
        foreach (var a in announced)
        {
            _conn.Execute("INSERT OR IGNORE INTO career_retiring (player_id, club_id, announced, season) VALUES (@id, @club, @day, @season)",
                new { id = a.Man.Id, club = a.Man.ClubId, day = Iso(d), season });
            // nobody signs a man who has said he is stopping, and nobody sells him
            _conn.Execute("UPDATE transfer_offer SET status = 'gone' WHERE player_id = @id AND status = 'pending'", new { id = a.Man.Id });
        }
        var ours = announced.Where(a => a.Man.ClubId == mine).ToList();
        var notable = announced.Where(a => a.Man.ClubId != mine && (a.Apps >= 200 || a.Man.Level >= 75)).OrderByDescending(a => a.Man.Level).Take(5).ToList();
        foreach (var a in ours.Concat(notable))
            OpenStory(StoryKinds.Retiring, season, $"{a.Man.Name} will retire this summer",
                a.Apps > 0 ? $"{a.Apps} games behind him, {a.Man.Age} years old." : $"{a.Man.Age} years old.",
                d, c.CompetitionId, a.Man.ClubId, a.Man.Id, yours: a.Man.ClubId == mine);
        if (ours.Count > 0)
            Send(d, "development", ours.Count == 1 ? $"{ours[0].Man.Name} will retire this summer" : "Retiring this summer",
                string.Join(" ", ours.Select(a => $"{a.Man.Name} has told you this season will be his last ({a.Why}).")) +
                " His last home match will be a send-off.", "player", ours[0].Man.Id, Importance.Stop);
    }

    /// <summary>Whether a man has said this season is his last, so nobody renews or sells him.</summary>
    internal bool Retiring(long player) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM career_retiring WHERE player_id = @player", new { player }) > 0;

    /// <summary>
    /// After a home match of yours: an announced man of yours whose last home match it was gets his
    /// send-off. A line under the report, a lift in his mood, and the paper's story.
    /// </summary>
    internal void SendOffs(Row c, long fixtureId)
    {
        var club = c.ClubId;
        var men = _conn.Rows<(long Player, string Name)>("""
            SELECT r.player_id, p.name FROM career_retiring r JOIN player p ON p.id = r.player_id
            WHERE p.club_id = @club AND r.send_off = 0
            """, new { club });
        if (men.Count == 0) return;
        var more = _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture f WHERE home_club_id = @club AND home_goals IS NULL AND season = (SELECT season FROM fixture WHERE id = @fixtureId)
              AND {NotFriendly("f")}
            """, new { club, fixtureId });
        if (more > 0) return;
        var n = _conn.ExecuteScalar<long>("SELECT coalesce(max(n), 0) FROM match_note WHERE fixture_id = @fixtureId AND club_id = @club", new { fixtureId, club });
        foreach (var m in men)
        {
            var played = _conn.ExecuteScalar<long>("SELECT count(*) FROM player_match WHERE fixture_id = @fixtureId AND player_id = @p",
                new { fixtureId, p = m.Player }) > 0;
            var text = played ? $"{m.Name}'s last home match: the ground stood for him when he came off"
                              : $"{m.Name}'s last home match: the ground sang his name before kick-off";
            _conn.Execute("""
                INSERT OR IGNORE INTO match_note (fixture_id, club_id, n, kind, text, good, news, player_id)
                VALUES (@fixtureId, @club, @n, 'sendoff', @text, 1, 1, @p)
                """, new { fixtureId, club, n = ++n, text, p = m.Player });
            _conn.Execute("UPDATE career_retiring SET send_off = 1 WHERE player_id = @p", new { p = m.Player });
            MoraleWord(m.Player, 6);
            NewsItem(c.Date, "retiring", "club", 62, $"A send-off for {m.Name}", text + ".", club, player: m.Player, fixture: fixtureId, yours: true);
        }
    }

    /// <summary>
    /// A favourite you sold to the derby rival, back at your ground in their shirt: the crowd jeers
    /// him (docs/news-and-stories.md, a favourite sold to a rival). Only the men the supporters were
    /// angry to lose to them, by the day's log; it costs his morale and makes the news.
    /// </summary>
    internal void JeeredOnReturn(Row c, long fixtureId, long away)
    {
        var club = c.ClubId;
        if (RivalOf(club) != away) return;
        var rival = ClubName(away);
        var men = _conn.Rows<(long Player, string Name)>("""
            SELECT DISTINCT pm.player_id, p.name FROM player_match pm JOIN player p ON p.id = pm.player_id
            WHERE pm.fixture_id = @fixtureId AND pm.club_id = @away
              AND EXISTS (SELECT 1 FROM transfer t WHERE t.player_id = pm.player_id AND t.from_club_id = @club AND t.to_club_id = @away)
              AND EXISTS (SELECT 1 FROM career_fans_log l WHERE l.club_id = @club AND l.cause = 'departure' AND l.detail = 'Sold ' || p.name || ' to ' || @rival)
            """, new { fixtureId, away, club, rival });
        if (men.Count == 0) return;
        var n = _conn.ExecuteScalar<long>("SELECT coalesce(max(n), 0) FROM match_note WHERE fixture_id = @fixtureId AND club_id = @club", new { fixtureId, club });
        foreach (var m in men)
        {
            var text = $"{m.Name} back in {rival}'s colours: the ground jeered him every time he touched the ball";
            _conn.Execute("""
                INSERT OR IGNORE INTO match_note (fixture_id, club_id, n, kind, text, good, news, player_id)
                VALUES (@fixtureId, @club, @n, 'jeered', @text, 0, 1, @p)
                """, new { fixtureId, club, n = ++n, text, p = m.Player });
            MoraleWord(m.Player, Fans.JeeredOnReturn);
            NewsItem(c.Date, "jeered", "club", 55, $"{m.Name} jeered on his return", text + ".", club, other: away, player: m.Player,
                fixture: fixtureId, yours: true);
        }
    }
}
