using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

/// <summary>
/// The board's confidence as a ledger: every move it makes is written down with what made it,
/// so the Board screen can draw its line through the season and say, result by result, why it
/// went where it did (career_confidence).
/// </summary>
public sealed partial class CareerGame
{
    /// <summary>Sets the board's confidence and writes the move down, when it moved.</summary>
    internal void BoardTo(DateOnly day, int to, string what, string? why = null)
    {
        var c = Require();
        var before = (int)c.BoardConfidence;
        to = Math.Clamp(to, 0, 100);
        _conn.Execute("UPDATE career SET board_confidence = @to WHERE id = 1", new { to });
        if (to != before) NoteBoard(c, day, to, to - before, what, why);
    }

    /// <summary>Moves the board's confidence by an amount and writes the move down.</summary>
    internal void BoardBy(DateOnly day, int by, string what, string? why = null) =>
        BoardTo(day, (int)Require().BoardConfidence + by, what, why);

    /// <summary>Where the line starts: the day a job begins, at the confidence a board starts from.</summary>
    internal void BoardStarts(DateOnly day, string what)
    {
        var c = Require();
        NoteBoard(c, day, (int)c.BoardConfidence, 0, what, null);
    }

    void NoteBoard(Row c, DateOnly day, int value, int delta, string what, string? why)
    {
        if (MyClub(c) is not { } club) return;
        _conn.Execute("""
            INSERT INTO career_confidence (date, club_id, season, value, delta, what, why)
            VALUES (@date, @club, @season, @value, @delta, @what, @why)
            """, new { date = Iso(day), club, season = YourSeason(c, day), value, delta, what, why });
    }

    /// <summary>A season's moves at your club, oldest first: the Board screen's line and its list.</summary>
    internal List<ConfidenceMove> BoardMoves(long club, int season) => _conn.Rows<ConfidenceMove>("""
        SELECT date AS Date, value AS Value, delta AS Delta, what AS What, why AS Why FROM career_confidence
        WHERE club_id = @club AND season = @season ORDER BY date, id
        """, new { club, season }).ToList();

    /// <summary>The seasons the board has asked you for something at your club, newest first.</summary>
    internal List<int> BoardSeasons(long club) => _conn.Rows<long>(
        "SELECT DISTINCT season FROM career_objective WHERE club_id = @club ORDER BY season DESC", new { club })
        .Select(s => (int)s).ToList();
}

/// <summary>One move of the board's confidence: the day, where it went, by how much, and why.</summary>
public sealed record ConfidenceMove(string Date, long Value, long Delta, string What, string? Why);
