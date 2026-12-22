using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The paper (docs/news-and-stories.md): one edition a week, on Monday, and a midweek one when a cup
// night gave it something. It invents nothing. It is the week's real results, news, awards and
// what you said, ranked and laid out, plus the stories that need the week rather than the day: the
// game of the week, the rumours, the storylines. Every item is written when the edition is, and
// kept written, because the facts it came from move on.
public sealed partial class CareerGame
{
    /// <summary>One edition as the popup reads it.</summary>
    public sealed record EditionView(long Id, string Date, string Kind, string Covers, string Lead, JsonElement? Items,
                                     int Number, int Of, long? Older, long? Newer);

    /// <summary>An edition in the archive's list.</summary>
    public sealed record EditionLine(long Id, string Date, string Kind, string Lead);

    static readonly JsonSerializerOptions PaperJson = new(JsonSerializerDefaults.Web);

    // ---- what goes into it ----

    /// <summary>
    /// A story the paper may print, written on the day it happened. <paramref name="yours"/> is
    /// your country; the paper ranks your club first, your country next, the world after.
    /// </summary>
    internal void NewsItem(DateOnly d, string kind, string section, int weight, string headline, string? text = null,
                           long? club = null, long? other = null, long? player = null, long? fixture = null,
                           bool yours = false, bool breaking = false)
    {
        if (Current == null) return;
        _conn.Execute("""
            INSERT INTO career_news_item (date, kind, section, weight, headline, text, club_id, other_club_id, player_id, fixture_id, yours, breaking)
            VALUES (@day, @kind, @section, @weight, @headline, @text, @club, @other, @player, @fixture, @yours, @breaking)
            """, new { day = Iso(d), kind, section, weight, headline, text, club, other, player, fixture,
                       yours = yours ? 1 : 0, breaking = breaking ? 1 : 0 });
    }

    /// <summary>
    /// A big story: a record fee, a big club sacking its manager, a title settled, the Ballon d'Or.
    /// It carries a Breaking chip in the paper and on Home's news card, and its card goes in the
    /// inbox already read. It stops the day only when <paramref name="stops"/> says it is about you
    /// (your man wins the Ballon d'Or): the world's news is read on Home, gathered from the day you
    /// last pressed Continue (Feed), and a run of days no longer halts for each of them.
    /// </summary>
    internal void Breaking(DateOnly d, string kind, string headline, string text, long? club = null, long? player = null,
                           bool yours = true, int weight = 80, IEnumerable<(string Label, string Value)>? facts = null,
                           bool stops = false)
    {
        NewsItem(d, kind, "world", weight, headline, text, club, player: player, yours: yours, breaking: true);
        Send(d, "news", headline, text, player is { } p ? "player" : club is { } cl ? "club" : null, player ?? club,
            importance: stops ? Importance.Stop : Importance.Normal, read: !stops,
            data: new
            {
                card = "breaking", kind, headline, text,
                club = club is { } k ? CardClubOf(k) : null,
                facts = (facts ?? []).Select(f => new { label = f.Label, value = f.Value }).ToList(),
            });
    }

    /// <summary>Whether a club is in the country you manage in.</summary>
    bool InYourCountry(long club)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return false;
        return _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM club a JOIN club b ON b.nation_id = a.nation_id WHERE a.id = @mine AND b.id = @club
            """, new { mine, club }) > 0;
    }

    int StandingOf(long club) =>
        _conn.ExecuteScalar<double?>("SELECT strength FROM career_strength WHERE club_id = @club", new { club }) is { } s ? Standing(s) : 0;

    // ---- the transfers, the managers, the tables: news the day it happens ----

    /// <summary>
    /// A fee the paper notices: the most a club of the country has paid since the career began
    /// (and a real sum), or the most anybody has. Your own man sold for a lot stops the day too.
    /// </summary>
    internal void TransferNews(long playerId, long? from, long to, long fee, DateOnly d)
    {
        var c = Current;
        if (c == null || fee <= 0) return;
        var name = PlayerName(playerId);
        var buyer = ClubName(to);
        // a record needs a past to beat: in the first year of a career every fee would be one
        var first = _conn.ExecuteScalar<string?>("SELECT min(date) FROM transfer");
        var recordsKept = first != null && DateOnly.Parse(first).AddYears(1) <= d;
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @to", new { to });
        var country = nation is { } n ? _conn.ExecuteScalar<string?>("SELECT name FROM nation WHERE id = @n", new { n }) : null;
        // the transfer has been written by now: the record is what was paid before it
        var countryBest = _conn.ExecuteScalar<long?>("""
            SELECT max(t.fee) FROM transfer t JOIN club cl ON cl.id = t.to_club_id
            WHERE cl.nation_id = @nation AND NOT (t.player_id = @playerId AND t.date = @day AND t.to_club_id = @to)
            """, new { nation, playerId, day = Iso(d), to }) ?? 0;
        var worldBest = _conn.ExecuteScalar<long?>("""
            SELECT max(fee) FROM transfer WHERE NOT (player_id = @playerId AND date = @day AND to_club_id = @to)
            """, new { playerId, day = Iso(d), to }) ?? 0;
        var yourCountry = InYourCountry(to);
        var seller = from is { } f ? ClubName(f) : null;
        if (recordsKept && Paper.RecordFee(fee, worldBest, 20_000_000))
            Breaking(d, "record", $"A world record: {buyer} pay €{Money(fee)} for {name}",
                $"Nobody has paid more for a player since you started out{(seller != null ? $". {seller} sell" : "")}.",
                to, playerId, yours: yourCountry, weight: 95,
                facts: [("Fee", $"€{Money(fee)}"), ("Before", $"€{Money(worldBest)}")]);
        else if (recordsKept && Paper.RecordFee(fee, countryBest, yourCountry ? 500_000 : 10_000_000) && country != null)
        {
            var text = $"The most a club in {country} has paid since you started out{(seller != null ? $"; {seller} sell" : "")}.";
            if (yourCountry)
                Breaking(d, "record", $"Record fee in {country}: {buyer} pay €{Money(fee)} for {name}", text, to, playerId,
                    facts: [("Fee", $"€{Money(fee)}"), ("The old record", $"€{Money(countryBest)}")]);
            else NewsItem(d, "record", "world", 55, $"{buyer} pay €{Money(fee)} for {name}", text, to, from, playerId);
        }
        // one of your own sold: the paper leads on it when he mattered. You sold him, so it is news
        // to the readers and not to you: it never stops the day
        if (MyClub(c) is { } mine && from == mine)
        {
            var squad = Squad(mine, d);
            var level = _conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @playerId", new { playerId });
            var better = squad.Count(p => p.Id != playerId && p.Level > level);
            NewsItem(d, "sold", "club", better <= 4 ? 90 : 50, $"{name} {(better <= 4 ? "leaves for" : "joins")} {buyer}",
                better <= 4 ? $"Sold for €{Money(fee)}. He was one of your best five." : $"€{Money(fee)}.", to, mine, playerId, yours: true);
        }
        // a veteran going back to the club he started at (Wishes.Homecoming)
        if (Homecoming(playerId, to) == Wishes.HisClub && (StandingOf(to) >= WorldNews.Famous || yourCountry))
            NewsItem(d, "homecoming", from == MyClub(c) ? "club" : "world", 45, $"{name} goes home to {buyer}",
                "Back where it started for him.", to, from, playerId, yours: yourCountry);
    }

    /// <summary>A manager sacked at a club anybody has heard of stops the day; elsewhere it is a line in the paper.</summary>
    internal void SackingNews(long club, string manager, DateOnly d)
    {
        var standing = StandingOf(club);
        var yourCountry = InYourCountry(club);
        var place = TablePlaceOf(club);
        var text = place is { } p ? $"{ClubName(club)} are {Ordinal(p)}." : "";
        if (standing >= WorldNews.Famous)
            Breaking(d, "sacked", $"{ClubName(club)} sack {manager}", text, club, yours: yourCountry, weight: 78,
                facts: place is { } at ? [("Place", Ordinal(at))] : null);
        else if (yourCountry)
            NewsItem(d, "sacked", "world", 50, $"{ClubName(club)} sack {manager}", text, club, yours: true);
    }

    /// <summary>A club's place in its own league table today, if it plays in one.</summary>
    int? TablePlaceOf(long club)
    {
        var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club });
        if (competition is not { } comp) return null;
        return Table(comp).FirstOrDefault(r => r.ClubId == club)?.Position;
    }

    /// <summary>
    /// A league's season settled: its champions, and a club anybody has heard of going down. Your
    /// own league's is Breaking news on Home; the leagues you would have heard of make the paper.
    /// </summary>
    internal void TablesSettledNews(long competition, int season, DateOnly d)
    {
        var c = Current;
        if (c == null) return;
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition);
        if (league == null || league.League.Level != 1) return;
        var yours = competition == c.CompetitionId;
        var heard = yours || AwardLeagues().Any(l => l.CompetitionId == competition);
        if (!heard) return;
        var rows = _conn.Rows<(long Club, long Position)>(
            "SELECT club_id, position FROM career_league_final WHERE season = @season AND competition_id = @competition ORDER BY position",
            new { season, competition });
        if (rows.Count == 0) return;
        var champion = rows[0].Club;
        var name = league.Name;
        var homeCountry = InYourCountry(champion);
        if (yours && champion != MyClub(c))
            Breaking(d, "title", $"{ClubName(champion)} are champions of the {name}", "The title is settled.", champion, weight: 82);
        else if (!yours)
            NewsItem(d, "title", "world", homeCountry ? 70 : 60, $"{ClubName(champion)} win the {name}", null, champion, yours: homeCountry);
        var marks = TablePlaces(league.League.Id, season);
        foreach (var r in rows.Where(r => marks.Any(m => m.Position == r.Position && m.Kind == PlaceKinds.Relegation)))
            if (StandingOf(r.Club) >= WorldNews.Famous || yours)
                NewsItem(d, "relegated", "world", yours ? 66 : 58, $"{ClubName(r.Club)} go down", $"{Ordinal((int)r.Position)} in the {name}.",
                    r.Club, yours: InYourCountry(r.Club));
    }

    // ---- the game of the week ----

    /// <summary>
    /// On Monday, each match of the week in your country is weighed by what is at stake, and the
    /// heaviest is the game of the week. When nothing at home qualifies, the leagues you would have
    /// heard of fill in.
    /// </summary>
    internal void PickGameOfWeek(DateOnly monday)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        var week = Iso(monday);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_game_week WHERE week = @week", new { week }) > 0) return;
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @mine", new { mine });
        var home = Weighed(monday, "h.nation_id = @nation AND a.nation_id = @nation", new { nation });
        var pick = home.FirstOrDefault();
        var beat = home.Skip(1).Take(2).ToList();
        if (pick == null || pick.Weight == 0)
        {
            var leagues = AwardLeagues().Select(l => l.CompetitionId).ToList();
            if (leagues.Count == 0) return;
            var world = Weighed(monday, "f.competition_id IN (SELECT value FROM json_each(@ids))",
                new { ids = JsonSerializer.Serialize(leagues) });
            pick = world.FirstOrDefault();
            beat = home.Take(2).ToList();
            if (pick == null || pick.Weight == 0) return;
        }
        var yours = pick.Home == mine || pick.Away == mine;
        _conn.Execute("""
            INSERT INTO career_game_week (week, fixture_id, weight, stakes, beat, yours) VALUES (@week, @fixture, @weight, @stakes, @beat, @yours)
            """, new
        {
            week, fixture = pick.Fixture, weight = pick.Weight, stakes = JsonSerializer.Serialize(pick.Words, PaperJson),
            beat = JsonSerializer.Serialize(beat.Select(b => new { home = ClubName(b.Home), away = ClubName(b.Away), why = string.Join(", ", b.Words) }), PaperJson),
            yours = yours ? 1 : 0,
        });
    }

    sealed record WeekMatch(long Fixture, long Home, long Away, int Weight, List<string> Words);

    /// <summary>The week's competitive matches under a condition, heaviest first, with what each has riding on it.</summary>
    List<WeekMatch> Weighed(DateOnly monday, string where, object args)
    {
        var p = new DynamicParameters(args);
        p.Add("from", Iso(monday));
        p.Add("to", Iso(monday.AddDays(6)));
        var fixtures = _conn.Query<(long Id, long Home, long Away, long? Competition, string? Cup, string? CupRound, long? Cont)>($"""
            SELECT f.id, f.home_club_id, f.away_club_id, f.competition_id, f.cup, f.cup_round, f.cont_match_id
            FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE f.date >= @from AND f.date <= @to AND f.home_goals IS NULL AND {NotFriendly("f")}
              AND f.international_id IS NULL AND h.parent_club_id IS NULL AND a.parent_club_id IS NULL AND ({where})
            """, p).ToList();
        var tables = new Dictionary<long, (Dictionary<long, StandingRow> Rows, int Total, int? Euro, int? Drop)>();
        var list = new List<WeekMatch>();
        foreach (var f in fixtures)
        {
            var derby = RivalOf(f.Home) == f.Away;
            bool race = false, top = false, europe = false, drop = false, lateCup = false, giant = false;
            if (f.Cup != null || f.Cont != null)
            {
                var round = f.CupRound ?? "";
                lateCup = round.Contains("Quarter", StringComparison.OrdinalIgnoreCase) || round.Contains("Semi", StringComparison.OrdinalIgnoreCase)
                          || round.Contains("Final", StringComparison.OrdinalIgnoreCase);
                var (a, b) = (StandingOf(f.Home), StandingOf(f.Away));
                giant = f.Cup != null && Math.Max(a, b) >= 50 && Math.Abs(a - b) >= 30;
            }
            else if (f.Competition is { } comp)
            {
                if (!tables.TryGetValue(comp, out var t))
                {
                    var rows = Table(comp);
                    var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == comp);
                    var marks = league == null ? [] : TablePlaces(league.League.Id);
                    var euro = marks.Where(m => m.Kind is not (PlaceKinds.Promotion or PlaceKinds.Playoff or PlaceKinds.Relegation or PlaceKinds.Group))
                        .Select(m => (int?)m.Position).Max();
                    var dropAt = marks.Where(m => m.Kind == PlaceKinds.Relegation).Select(m => (int?)m.Position).Min();
                    t = (rows.ToDictionary(r => r.ClubId), Math.Max(1, (rows.Count - 1) * 2), euro, dropAt);
                    tables[comp] = t;
                }
                if (t.Rows.TryGetValue(f.Home, out var h) && t.Rows.TryGetValue(f.Away, out var a))
                {
                    var late = Paper.Late(Math.Min(h.Played, a.Played), t.Total);
                    race = late && Paper.Race(h.Position, a.Position, h.Points, a.Points);
                    top = Math.Min(h.Position, a.Position) == 1 && Math.Max(h.Position, a.Position) == 2 && h.Played >= 5;
                    if (late && t.Euro is { } e && t.Rows.Values.FirstOrDefault(r => r.Position == e) is { } line)
                        europe = Paper.NearLine(h.Points, a.Points, line.Points, 2) && Math.Max(h.Position, a.Position) > 1;
                    if (late && t.Drop is { } dp && t.Rows.Values.FirstOrDefault(r => r.Position == dp - 1) is { } safe)
                        drop = Paper.NearLine(h.Points, a.Points, safe.Points, 3);
                }
            }
            var stakes = new Paper.Stakes(derby, race, europe, drop, lateCup, giant, top);
            if (!stakes.Any) continue;
            // the same stakes between bigger clubs are the bigger story
            var weight = Paper.Weight(stakes) + (StandingOf(f.Home) + StandingOf(f.Away)) / 20;
            list.Add(new WeekMatch(f.Id, f.Home, f.Away, weight, Paper.Words(stakes)));
        }
        return list.OrderByDescending(m => m.Weight).ToList();
    }

    /// <summary>This week's game of the week, if one was picked: the fixture and what it has riding on it.</summary>
    public GameOfWeekView? GameOfWeek(DateOnly? on = null)
    {
        var c = Current;
        if (c == null) return null;
        var day = on ?? c.Date;
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var row = _conn.Rows<(string Week, long Fixture, long Weight, string Stakes, string? Beat, long Yours)>(
            "SELECT week, fixture_id, weight, stakes, beat, yours FROM career_game_week WHERE week = @week", new { week = Iso(monday) }).FirstOrDefault();
        if (row.Week == null) return null;
        var f = _conn.Rows<(long Home, long Away, string Date)>("SELECT home_club_id, away_club_id, date FROM fixture WHERE id = @id",
            new { id = row.Fixture }).FirstOrDefault();
        if (f.Date == null) return null;
        return new GameOfWeekView(row.Fixture, f.Date, CardClubOf(f.Home), CardClubOf(f.Away),
            JsonSerializer.Deserialize<List<string>>(row.Stakes, PaperJson) ?? [], CardOf(row.Beat), row.Yours == 1,
            PaperTableLine(f.Home), PaperTableLine(f.Away));
    }

    /// <param name="Beat">The matches it was weighed against: home, away and why.</param>
    public sealed record GameOfWeekView(long FixtureId, string Date, object Home, object Away, List<string> Stakes,
                                        JsonElement? Beat, bool Yours, string? HomeLine, string? AwayLine);

    /// <summary>Every game of the week picked so far, for the fixture lists to tag.</summary>
    public List<long> GamesOfWeek() => _conn.Rows<long>("SELECT fixture_id FROM career_game_week").ToList();

    /// <summary>"1st · 50 pts", for a card.</summary>
    string? PaperTableLine(long club)
    {
        var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club });
        if (competition is not { } comp) return null;
        return Table(comp).FirstOrDefault(r => r.ClubId == club) is { } r ? $"{Ordinal(r.Position)} · {r.Points} pts" : null;
    }

    // ---- the edition ----

    /// <summary>Monday's edition: the seven days before it.</summary>
    internal void WeeklyEdition(DateOnly monday) => Edition(monday, "weekly", monday.AddDays(-7), monday.AddDays(-1));

    /// <summary>
    /// Thursday's, only when the week's cup or European nights in your country gave the paper
    /// something: a tie of yours, or a result in your country worth printing.
    /// </summary>
    internal void MidweekEdition(DateOnly thursday)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        var from = thursday.AddDays(-2);
        var nights = _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE f.date >= @from AND f.date <= @to AND f.home_goals IS NOT NULL AND (f.cup IS NOT NULL OR f.cont_match_id IS NOT NULL)
              AND {NotFriendly("f")} AND (f.home_club_id = @mine OR f.away_club_id = @mine
                   OR h.nation_id = (SELECT nation_id FROM club WHERE id = @mine) AND f.id IN (SELECT fixture_id FROM career_news_item WHERE date >= @from))
            """, new { from = Iso(from), to = Iso(thursday), mine });
        if (nights == 0) return;
        Edition(thursday, "midweek", from, thursday);
    }

    void Edition(DateOnly d, string kind, DateOnly from, DateOnly to)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_edition WHERE date = @day AND kind = @kind", new { day = Iso(d), kind }) > 0) return;
        var range = new { from = Iso(from), to = Iso(to) };
        var items = new List<object>();

        // the lead: a match of yours, the heaviest; or the week's biggest story, your country's first
        var lead = YourLead(c, mine, from, to);
        var news = _conn.Rows<(long Id, string Kind, long Weight, string Headline, string? Text, long? Club, long? Other, long? Fixture, long Yours, long Breaking)>("""
            SELECT id, kind, weight, headline, text, club_id, other_club_id, fixture_id, yours, breaking FROM career_news_item
            WHERE date >= @from AND date <= @to ORDER BY yours DESC, weight DESC, id
            """, range);
        long? usedNews = null;
        if (lead == null && news.FirstOrDefault() is { Id: > 0 } top)
        {
            usedNews = top.Id;
            lead = new { section = "lead", kicker = KickerOf(top.Kind), headline = top.Headline, text = top.Text,
                         club = top.Club is { } k ? CardClubOf(k) : null, notes = Array.Empty<object>() };
        }
        if (lead == null) return;
        items.Add(lead);

        // the world, as far as it reached the paper: breaking first, then by weight, and a follow-up
        var world = news.Where(n => n.Id != usedNews && n.Kind != "sold" || n.Breaking == 1 && n.Id != usedNews)
            .OrderByDescending(n => n.Breaking).ThenByDescending(n => n.Yours).ThenByDescending(n => n.Weight)
            .Take(Paper.World)
            .Select(n => (object)new { tag = n.Breaking == 1 ? "Breaking" : KickerOf(n.Kind), breaking = n.Breaking == 1, headline = n.Headline, text = n.Text })
            .ToList();
        if (kind == "weekly" && FollowUp(from, to) is { } follow && world.Count < Paper.World) world.Add(follow);
        if (world.Count > 0) items.Add(new { section = "world", items = world });

        if (kind == "weekly")
        {
            if (GameOfWeek(d) is { } gw)
                items.Add(new { section = "gotw", fixtureId = gw.FixtureId, date = gw.Date, home = gw.Home, away = gw.Away,
                                homeLine = gw.HomeLine, awayLine = gw.AwayLine, stakes = gw.Stakes, yours = gw.Yours });
            var rumours = RumoursForPaper(from, to);
            if (rumours.Count > 0) items.Add(new { section = "rumours", items = rumours });
            var stories = StoriesForPaper(d);
            if (stories.Count > 0) items.Add(new { section = "stories", items = stories });
            if (SaidForPaper(c, mine, from, to, d) is { } said) items.Add(said);
            var awards = AwardsForPaper(from, to);
            if (awards.Count > 0) items.Add(new { section = "awards", items = awards });
        }
        else
        {
            var stories = StoriesForPaper(d);
            if (stories.Count > 0) items.Add(new { section = "stories", items = stories.Take(2).ToList() });
        }

        var leadHeadline = JsonSerializer.SerializeToElement(lead, PaperJson).GetProperty("headline").GetString() ?? "";
        // "13–19 September", or "29 September–5 October" across a month's end
        var span = (from.Month == to.Month ? from.Day.ToString(CultureInfo.InvariantCulture) : from.ToString("d MMMM", CultureInfo.InvariantCulture))
                   + "–" + to.ToString("d MMMM", CultureInfo.InvariantCulture);
        var covers = kind == "weekly" ? $"The week of {span}" : $"After the nights of {span}";
        var id = _conn.ExecuteScalar<long>("""
            INSERT INTO career_edition (date, club_id, kind, covers, lead, items) VALUES (@day, @mine, @kind, @covers, @lead, @items) RETURNING id
            """, new { day = Iso(d), mine, kind, covers, lead = leadHeadline, items = JsonSerializer.Serialize(items, PaperJson) });
        var when = d.ToString(kind == "weekly" ? "dddd d MMMM" : "dddd d MMMM", CultureInfo.InvariantCulture);
        Send(d, "news", $"The paper · {when}", leadHeadline, "edition", id,
            data: new { card = "edition", editionId = id, kind, lead = leadHeadline, covers });
    }

    static string KickerOf(string kind) => kind switch
    {
        "record" => "Record",
        "sacked" => "Sacked",
        "title" => "Champions",
        "relegated" => "Down",
        "homecoming" => "Homecoming",
        "sold" => "Transfer",
        "result" => "Result",
        "haul" => "One man's day",
        "retiring" => "Retiring",
        "jeered" => "The return",
        "story" => "Storyline",
        _ => "News",
    };

    /// <summary>
    /// The lead when the week had a match of yours: the game of the week if it was yours, else the
    /// one with most to say about it, with the notes it left.
    /// </summary>
    object? YourLead(Row c, long mine, DateOnly from, DateOnly to)
    {
        var games = _conn.Rows<(long Id, long Home, long Away, long Hg, long Ag, string Date, long? Competition, string? Cup, string? CupRound, long Round)>($"""
            SELECT id, home_club_id, away_club_id, home_goals, away_goals, date, competition_id, cup, cup_round, round FROM fixture f
            WHERE (home_club_id = @mine OR away_club_id = @mine) AND home_goals IS NOT NULL AND date >= @from AND date <= @to AND {NotFriendly("f")}
            """, new { mine, from = Iso(from), to = Iso(to) });
        if (games.Count == 0) return null;
        var gotw = GamesOfWeek().ToHashSet();
        var best = games.Select(g =>
        {
            var notes = _conn.Rows<(string Kind, string Text, long Good, long News)>(
                "SELECT kind, text, good, news FROM match_note WHERE fixture_id = @f AND club_id = @mine ORDER BY n", new { f = g.Id, mine });
            var home = g.Home == mine;
            var (gf, ga) = home ? ((int)g.Hg, (int)g.Ag) : ((int)g.Ag, (int)g.Hg);
            return (g, notes, gf, ga, Weight: Paper.YourMatch(gf, ga, notes.Count(n => n.News == 1), gotw.Contains(g.Id)));
        }).OrderByDescending(x => x.Weight).First();
        var (game, matchNotes, goalsFor, goalsAgainst, _) = best;
        var us = ClubName(mine);
        var opp = game.Home == mine ? game.Away : game.Home;
        var them = ClubName(opp);
        var hat = _conn.Rows<(string Name, long Goals)>("""
            SELECT p.name, m.goals FROM player_match m JOIN player p ON p.id = m.player_id
            WHERE m.fixture_id = @f AND m.club_id = @mine AND m.goals >= 3 ORDER BY m.goals DESC LIMIT 1
            """, new { f = game.Id, mine }).FirstOrDefault();
        var table = game.Competition is { } comp && game.Cup == null ? Table(comp) : [];
        var row = table.FirstOrDefault(r => r.ClubId == mine);
        string headline;
        if (goalsFor > goalsAgainst)
            headline = hat.Name != null ? $"{hat.Name}'s hat-trick sinks {them}"
                : row is { Position: 1 } && table.Count > 1 && row.Points - table[1].Points is > 0 and var gap
                    ? $"{us} beat {them} and go {PointsWords(gap)} clear" : $"{us} beat {them} {goalsFor}–{goalsAgainst}";
        else if (goalsFor == goalsAgainst) headline = $"{us} held by {them}";
        else headline = $"{them} beat {us} {goalsAgainst}–{goalsFor}";
        var text = row != null
            ? $"{us} are {Ordinal(row.Position)} with {row.Points} points after {row.Played}."
            : game.CupRound != null ? $"{game.CupRound}." : "";
        var next = NextFixtureOf(mine, to);
        if (next != null) text += $" Next: {next}.";
        var kicker = game.Cup != null ? $"{CompetitionLabel(game.Competition, game.Cup)} · {game.CupRound}" :
            $"{CompetitionLabel(game.Competition, null)} · round {game.Round}";
        return new
        {
            section = "lead", kicker, headline, text = text.Trim(), fixtureId = game.Id,
            score = new { home = CardClubOf(game.Home), away = CardClubOf(game.Away), homeGoals = game.Hg, awayGoals = game.Ag },
            notes = matchNotes.Take(3).Select(n => new { kind = n.Kind, text = n.Text, good = n.Good == 1, news = n.News == 1 }).ToList(),
        };
    }

    static string PointsWords(int n) => n switch { 1 => "one point", 2 => "two points", 3 => "three points", 4 => "four points", 5 => "five points", 6 => "six points", _ => $"{n} points" };

    string CompetitionLabel(long? competition, string? cup)
    {
        if (competition is { } id && _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @id", new { id }) is { } name) return name;
        return cup ?? "League";
    }

    string? NextFixtureOf(long club, DateOnly after)
    {
        var f = _conn.Rows<(long Home, long Away, string Date)>($"""
            SELECT home_club_id, away_club_id, date FROM fixture f WHERE home_goals IS NULL AND date > @after
              AND (home_club_id = @club OR away_club_id = @club) AND {NotFriendly("f")} ORDER BY date LIMIT 1
            """, new { club, after = Iso(after) }).FirstOrDefault();
        if (f.Date == null) return null;
        var day = DateOnly.Parse(f.Date).ToString("ddd d MMM", CultureInfo.InvariantCulture);
        return f.Home == club ? $"{ClubName(f.Away)} at home, {day}" : $"away at {ClubName(f.Home)}, {day}";
    }

    /// <summary>
    /// A big club beaten in the fortnight before, and what it did this week: "A week after losing
    /// at Auxerre, PSG won 4–0 at Lens."
    /// </summary>
    object? FollowUp(DateOnly from, DateOnly to)
    {
        var shocks = _conn.Rows<(long Fixture, string Date)>("""
            SELECT fixture_id, date FROM career_news_item WHERE kind = 'result' AND fixture_id IS NOT NULL AND date >= @since AND date < @from
            ORDER BY weight DESC LIMIT 5
            """, new { since = Iso(from.AddDays(-7)), from = Iso(from) });
        foreach (var s in shocks)
        {
            var f = _conn.Rows<(long Home, long Away, long Hg, long Ag)>(
                "SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture WHERE id = @id", new { id = s.Fixture }).FirstOrDefault();
            if (f.Home == 0 || f.Hg == f.Ag) continue;
            var (loser, winner) = f.Hg > f.Ag ? (f.Away, f.Home) : (f.Home, f.Away);
            if (StandingOf(loser) < WorldNews.Famous) continue;
            var next = _conn.Rows<(long Home, long Away, long Hg, long Ag)>($"""
                SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture f
                WHERE (home_club_id = @loser OR away_club_id = @loser) AND home_goals IS NOT NULL AND date >= @from AND date <= @to
                  AND {NotFriendly("f")} ORDER BY date LIMIT 1
                """, new { loser, from = Iso(from), to = Iso(to) }).FirstOrDefault();
            if (next.Home == 0) continue;
            var home = next.Home == loser;
            var (gf, ga) = home ? (next.Hg, next.Ag) : (next.Ag, next.Hg);
            var other = ClubName(home ? next.Away : next.Home);
            var verdict = gf > ga ? $"won {gf}–{ga}" : gf == ga ? $"drew {gf}–{ga}" : $"lost again, {ga}–{gf}";
            return new
            {
                tag = "Follow-up", breaking = false,
                headline = $"A week after losing to {ClubName(winner)}, {ClubName(loser)} {verdict} {(home ? "against" : "at")} {other}",
                text = (string?)null,
            };
        }
        return null;
    }

    List<object> AwardsForPaper(DateOnly from, DateOnly to)
    {
        var list = new List<object>();
        foreach (var m in _conn.Rows<(string Subject, string? Data)>("""
                     SELECT subject, data FROM message WHERE kind = 'award' AND date >= @from AND date <= @to ORDER BY date, id
                     """, new { from = Iso(from), to = Iso(to) }))
        {
            var data = CardOf(m.Data);
            if (m.Subject.StartsWith("Team of the week", StringComparison.Ordinal))
            {
                var yours = data is { } j && j.TryGetProperty("yours", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32() : 0;
                list.Add(new { label = m.Subject.Replace("Team of the week: ", "Team of the week · "), value = yours == 0 ? "none of yours" : $"{yours} of yours" });
            }
            else if (m.Subject.StartsWith("Player of the month", StringComparison.Ordinal))
                list.Add(new { label = "Player of the month", value = m.Subject.Replace("Player of the month: ", "") });
            else if (m.Subject.StartsWith("The month's awards", StringComparison.Ordinal))
                list.Add(new { label = "The month's awards", value = "abroad" });
        }
        return list.Take(3).ToList();
    }

    // ---- reading it ----

    /// <summary>One edition, with where it stands in the archive.</summary>
    public EditionView? Edition(long id)
    {
        var all = _conn.Rows<long>("SELECT id FROM career_edition ORDER BY date, id").ToList();
        var at = all.IndexOf(id);
        if (at < 0) return null;
        var e = _conn.Rows<(long Id, string Date, string Kind, string Covers, string Lead, string Items)>(
            "SELECT id, date, kind, covers, lead, items FROM career_edition WHERE id = @id", new { id }).First();
        return new EditionView(e.Id, e.Date, e.Kind, e.Covers, e.Lead, CardOf(e.Items), at + 1, all.Count,
            at > 0 ? all[at - 1] : null, at < all.Count - 1 ? all[at + 1] : null);
    }

    /// <summary>The latest edition, for the ticker and for opening the paper with nothing chosen.</summary>
    public EditionView? LatestEdition() =>
        _conn.ExecuteScalar<long?>("SELECT id FROM career_edition ORDER BY date DESC, id DESC LIMIT 1") is { } id ? Edition(id) : null;

    /// <summary>The headlines of the latest edition, for the ticker: the lead, then the world's.</summary>
    public TickerView? Ticker()
    {
        if (LatestEdition() is not { } e) return null;
        var heads = new List<string> { e.Lead };
        if (e.Items is { } items)
            foreach (var part in items.EnumerateArray())
                if (part.TryGetProperty("section", out var s) && s.GetString() == "world" && part.TryGetProperty("items", out var w))
                    heads.AddRange(w.EnumerateArray().Select(x => x.GetProperty("headline").GetString() ?? "").Where(h => h.Length > 0));
        return new TickerView(e.Id, e.Date, e.Kind, heads.Take(5).ToList());
    }

    public sealed record TickerView(long EditionId, string Date, string Kind, List<string> Headlines);

    /// <summary>The edition out on or just before a day: the paper that week, from the season review.</summary>
    public long? EditionOn(string date) =>
        _conn.ExecuteScalar<long?>("SELECT id FROM career_edition WHERE date >= @date ORDER BY date LIMIT 1", new { date })
        ?? _conn.ExecuteScalar<long?>("SELECT id FROM career_edition WHERE date <= @date ORDER BY date DESC LIMIT 1", new { date });

    // ---- the news since you last pressed Continue (Home's news card) ----

    /// <summary>Where the last run began: the last story written before it, and the day it was.</summary>
    const string FeedFromKey = "career_news_seen_id", FeedFromDayKey = "career_news_seen_day";

    /// <summary>A story on Home's news card.</summary>
    public sealed record NewsFeedItem(long Id, string Date, string Kind, int Weight, string Headline, string? Text,
                                  long? ClubId, string? Club, long? PlayerId, bool Yours, bool Breaking);

    /// <summary>The stories of a run of days, biggest first, and the days they cover.</summary>
    public sealed record NewsFeed(string From, string To, int Count, List<NewsFeedItem> Items);

    /// <summary>
    /// A run of days starts: everything written so far has had its turn on Home, and the card will
    /// show only what the run writes. Called when you press Continue or run on to a day, not for
    /// each day of the run, so a run of three weeks is one list and a run of one day is another.
    /// </summary>
    public void MarkFeed()
    {
        var c = Require();
        db.SetMeta(FeedFromKey, (_conn.ExecuteScalar<long?>("SELECT max(id) FROM career_news_item") ?? 0)
            .ToString(CultureInfo.InvariantCulture));
        db.SetMeta(FeedFromDayKey, c.GameDate);
    }

    /// <summary>
    /// What the world did from the day you last pressed Continue to today: every story written since,
    /// nothing older and nothing missed, so a long run is read in one place rather than stopped for.
    /// A career that has never marked a run shows its last week. The biggest come first; a run
    /// that wrote more than the card can hold keeps the rest for the card to scroll to.
    /// </summary>
    public NewsFeed Feed()
    {
        var c = Require();
        var mark = db.GetMeta(FeedFromKey) is { } m && long.TryParse(m, CultureInfo.InvariantCulture, out var id) ? id : (long?)null;
        var from = mark != null ? db.GetMeta(FeedFromDayKey) ?? c.GameDate : Iso(c.Date.AddDays(-7));
        var rows = _conn.Rows<(long Id, string Date, string Kind, long Weight, string Headline, string? Text, long? Club,
                               string? ClubName, long? Player, long Yours, long Breaking)>("""
            SELECT n.id, n.date, n.kind, n.weight, n.headline, n.text, n.club_id, cl.name, n.player_id, n.yours, n.breaking
            FROM career_news_item n LEFT JOIN club cl ON cl.id = n.club_id
            WHERE (@mark IS NULL AND n.date >= @from OR n.id > @mark) AND n.date <= @today
            ORDER BY n.breaking DESC, n.weight DESC, n.date DESC, n.id DESC
            """, new { mark, from, today = c.GameDate });
        var items = rows.Take(60).Select(r => new NewsFeedItem(r.Id, r.Date, r.Kind, (int)r.Weight, r.Headline, r.Text, r.Club,
            r.ClubName, r.Player, r.Yours != 0, r.Breaking != 0)).ToList();
        return new NewsFeed(from, c.GameDate, rows.Count, items);
    }
}
