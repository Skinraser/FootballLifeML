using System.Globalization;
using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// The manager's diary (docs/news-and-stories.md): on the 1st, the month just gone, written from
// what the career kept of it — the results, who came and went, the supporters, the board, what you
// said and what the paper made of the month. Kept per month and club, across jobs, because the
// inbox is cleared when you change one.
public sealed partial class CareerGame
{
    public sealed record DiaryView(string Month, string Label, long ClubId, string Club, JsonElement? Data, string? Older, string? Newer);

    public sealed record DiaryMonth(string Month, string Label, string Club, string? Line);

    internal void WriteDiary(DateOnly first)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var from = first.AddMonths(-1);
        var to = first.AddDays(-1);
        var month = from.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_diary WHERE month = @month AND club_id = @club", new { month, club }) > 0) return;
        var range = new { club, from = Iso(from), to = Iso(to) };

        // the results
        var games = _conn.Rows<(long Home, long Away, long Hg, long Ag, string Date, string? Cup)>($"""
            SELECT home_club_id, away_club_id, home_goals, away_goals, date, cup FROM fixture f
            WHERE (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL AND date >= @from AND date <= @to AND {NotFriendly("f")}
            ORDER BY date
            """, range);
        var results = games.Select(g =>
        {
            var home = g.Home == club;
            var (gf, ga) = home ? (g.Hg, g.Ag) : (g.Ag, g.Hg);
            return new { date = g.Date, opponent = ClubName(home ? g.Away : g.Home), home, gf, ga,
                         result = gf > ga ? "W" : gf == ga ? "D" : "L", cup = g.Cup };
        }).ToList();
        var won = results.Count(r => r.result == "W");
        var drawn = results.Count(r => r.result == "D");
        var lost = results.Count(r => r.result == "L");
        var place = TablePlace(club);

        // who came and went
        var moves = _conn.Rows<(long Player, string Name, long? From, long? To, long Fee)>("""
            SELECT t.player_id, p.name, t.from_club_id, t.to_club_id, t.fee FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE (t.from_club_id = @club OR t.to_club_id = @club) AND t.date >= @from AND t.date <= @to ORDER BY t.date
            """, range).Select(m => new
            {
                playerId = m.Player, name = m.Name, way = m.To == club ? "in" : "out",
                other = m.To == club ? (m.From is { } f ? ClubName(f) : "free agent") : (m.To is { } t ? ClubName(t) : "retired or released"),
                fee = m.Fee,
            }).ToList();

        // the supporters and the board: where the month started and where it ended
        var fansBefore = _conn.ExecuteScalar<double?>("SELECT confidence FROM career_fans_log WHERE club_id = @club AND date < @from ORDER BY date DESC, id DESC LIMIT 1", range);
        var fansAfter = _conn.ExecuteScalar<double?>("SELECT confidence FROM career_fans_log WHERE club_id = @club AND date <= @to ORDER BY date DESC, id DESC LIMIT 1", range);
        var fansWhy = _conn.Rows<string>("""
            SELECT detail FROM career_fans_log WHERE club_id = @club AND date >= @from AND date <= @to AND detail IS NOT NULL
              AND cause NOT IN ('week', 'match') ORDER BY id DESC LIMIT 2
            """, range).ToList();
        var boardBefore = _conn.ExecuteScalar<long?>("SELECT value FROM career_confidence WHERE club_id = @club AND date < @from ORDER BY date DESC, id DESC LIMIT 1", range);
        var boardAfter = _conn.ExecuteScalar<long?>("SELECT value FROM career_confidence WHERE club_id = @club AND date <= @to ORDER BY date DESC, id DESC LIMIT 1", range);
        var boardWhy = _conn.Rows<string>("""
            SELECT what FROM career_confidence WHERE club_id = @club AND date >= @from AND date <= @to AND abs(delta) >= 3 ORDER BY abs(delta) DESC LIMIT 2
            """, range).ToList();

        // what you said
        var said = _conn.Rows<(string Who, string Printed)>("""
            SELECT who, printed FROM career_conversation WHERE club_id = @club AND answer IS NOT NULL AND answered >= @from AND answered <= @to
            ORDER BY answered
            """, range).Select(s => new { who = s.Who, printed = s.Printed }).ToList();
        var judged = _conn.Rows<(string Detail, string Status)>("""
            SELECT detail, status FROM career_pledge WHERE club_id = @club AND judged >= @from AND judged <= @to AND status IN ('kept', 'broken')
            """, range).Select(p => new { detail = p.Detail, kept = p.Status == "kept" }).ToList();

        // the awards and the stories
        var awards = _conn.Rows<string>("""
            SELECT subject FROM message WHERE kind = 'award' AND date >= @from AND date <= @to ORDER BY date
            """, range).Take(4).ToList();
        var stories = _conn.Rows<(string Headline, string? Ending)>("""
            SELECT headline, ending FROM career_story WHERE yours = 1 AND ((opened >= @from AND opened <= @to) OR (closed >= @from AND closed <= @to))
            ORDER BY id
            """, range).Select(s => new { headline = s.Headline, ending = s.Ending }).Take(4).ToList();

        var line = results.Count == 0 ? (moves.Count > 0 ? $"{moves.Count} move{(moves.Count == 1 ? "" : "s")}" : null)
            : $"W{won} D{drawn} L{lost}" + (place is { } p ? $" · {Ordinal(p)}" : "");
        var data = new
        {
            line,
            results = new { items = results, won, drawn, lost, goalsFor = results.Sum(r => r.gf), goalsAgainst = results.Sum(r => r.ga), place },
            moves,
            supporters = new { before = fansBefore is { } fb ? Math.Round(fb) : (double?)null, after = fansAfter is { } fa ? Math.Round(fa) : (double?)null,
                               word = FansWord(fansBefore, fansAfter), why = fansWhy },
            board = new { before = boardBefore, after = boardAfter, word = BoardWord(boardBefore, boardAfter), why = boardWhy },
            said, judged, awards, stories,
        };
        _conn.Execute("INSERT INTO career_diary (month, club_id, data) VALUES (@month, @club, @data)",
            new { month, club, data = JsonSerializer.Serialize(data, PaperJson) });
        var label = from.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        Send(first, "news", $"Your diary · {label}", line ?? "A quiet month.", read: true,
            data: new { card = "diary", month, label, line });
    }

    static string FansWord(double? before, double? after) =>
        before is not { } b || after is not { } a ? "Hard to read" : (a - b) switch
        {
            >= 6 => "Lifted",
            >= 2 => "A little happier",
            > -2 => "Much the same",
            > -6 => "Cooling",
            _ => "Turning on you",
        };

    static string BoardWord(long? before, long? after) =>
        before is not { } b || after is not { } a ? "Quiet" : (a - b) switch
        {
            >= 8 => "Very pleased",
            >= 3 => "Pleased",
            > -3 => "Unchanged",
            > -8 => "Concerned",
            _ => "Worried",
        };

    /// <summary>One month of the diary, with the months either side of it.</summary>
    public DiaryView? Diary(string? month = null)
    {
        var all = _conn.Rows<(string Month, long Club)>("SELECT month, club_id FROM career_diary ORDER BY month").ToList();
        if (all.Count == 0) return null;
        var at = month == null ? all.Count - 1 : all.FindLastIndex(x => x.Month == month);
        if (at < 0) return null;
        var (m, club) = all[at];
        var data = _conn.ExecuteScalar<string>("SELECT data FROM career_diary WHERE month = @m AND club_id = @club", new { m, club });
        return new DiaryView(m, LabelOf(m), club, ClubName(club), CardOf(data),
            at > 0 ? all[at - 1].Month : null, at < all.Count - 1 ? all[at + 1].Month : null);
    }

    /// <summary>Every month of the diary, newest first, with its one line.</summary>
    public List<DiaryMonth> DiaryMonths() =>
        _conn.Rows<(string Month, long Club, string Data)>("SELECT month, club_id, data FROM career_diary ORDER BY month DESC")
            .Select(r => new DiaryMonth(r.Month, LabelOf(r.Month), ClubName(r.Club),
                CardOf(r.Data) is { } j && j.TryGetProperty("line", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null))
            .ToList();

    static string LabelOf(string month) =>
        DateOnly.ParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MMMM yyyy", CultureInfo.InvariantCulture);
}
