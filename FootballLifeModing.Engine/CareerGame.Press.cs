using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Facing the media (docs/press.md).
//
// The dressing room has team talks and the board has objectives; between them there was nobody
// asking you anything in public. A press conference is not a quiz: every question has an obvious
// answer and a costly one, and which is which depends on who is listening. The supporters, the
// dressing room and the board want different things out of the same sentence, and there is no
// line that pleases all three — that tension is the whole thing, because without it there would
// be a right answer and the screen would be a formality.
public sealed partial class CareerGame
{
    /// <param name="Line">What you said, or null while it is still waiting.</param>
    public sealed record PressView(long Id, string Date, string Ask, string Question, string? About,
                                   IReadOnlyList<PressLineView> Lines, string? Line, string? Printed);

    /// <param name="Fans">What it would do to the supporters, in words rather than numbers.</param>
    public sealed record PressLineView(string Line, string Title, string Fans, string Squad, string Board);

    /// <summary>How often they want you in front of a microphone: once a week at the outside.</summary>
    const int PressDays = 6;

    /// <summary>How long before they will put the same question about the same man to you again.</summary>
    const int AskAgainAfter = 28;

    // ---- being asked ----

    /// <summary>
    /// A reporter finds something to ask about, if the week has given him one. Run on a Monday
    /// with everything else weekly.
    /// </summary>
    internal void PressFor(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        if (_conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_press WHERE date > @since", new { since = Iso(d.AddDays(-PressDays)) }) > 0)
            return;
        // one you never answered is one they have stopped waiting for, and asking the next one on
        // top of it makes a pile nobody will ever work through
        _conn.Execute("UPDATE career_press SET line = 'ignored', answered = @day WHERE line IS NULL",
            new { day = Iso(d) });

        var last = _conn.Rows<(long Home, long Away, long Hg, long Ag)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture
            WHERE home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            ORDER BY date DESC LIMIT 1
            """, new { club }).FirstOrDefault();
        var lost = last.Home != 0 &&
                   (last.Home == club ? last.Hg < last.Ag : last.Ag < last.Hg);

        var rival = RivalOf(club);
        var derby = rival is { } r && _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_goals IS NULL AND date <= @soon
              AND ((home_club_id = @club AND away_club_id = @r) OR (home_club_id = @r AND away_club_id = @club))
            """, new { club, r, soon = Iso(d.AddDays(7)) }) > 0;

        var asked = _conn.ExecuteScalar<long?>(
            "SELECT target FROM career_objective WHERE kind = 'league' AND season = @s ORDER BY id DESC LIMIT 1",
            new { s = YourSeason(c) });
        var below = asked is { } t && TablePlace(club) is { } place && place > t;

        var sulking = _conn.Rows<(long Id, string Name)>("""
            SELECT p.id, p.name FROM player p JOIN player_state s ON s.player_id = p.id
            WHERE p.club_id = @club AND s.morale < 35 ORDER BY s.morale LIMIT 1
            """, new { club }).FirstOrDefault();

        var ask = Press.Question(lost, derby, below, sulking.Name != null,
            Confidence(club) < Sim.Fans.Restless);
        if (ask is not { } q) return;

        // and they do not ask you the same thing three weeks running about the same man
        var about = q == Ask.Player ? sulking.Id : q == Ask.Derby ? rival : null;
        if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_press
                WHERE ask = @ask AND date > @since
                  AND coalesce(about_player_id, about_club_id, 0) IS coalesce(@about, 0)
                """, new { ask = q.ToString(), since = Iso(d.AddDays(-AskAgainAfter)), about }) > 0)
            return;

        var question = Press.Asked(q, rival is { } rc ? ClubName(rc) : null, sulking.Name);
        _conn.Execute("""
            INSERT INTO career_press (date, ask, about_club_id, about_player_id, question)
            VALUES (@day, @ask, @club, @player, @question)
            """, new { day = Iso(d), ask = q.ToString(), club = q == Ask.Derby ? rival : null,
                       player = q == Ask.Player ? sulking.Id : (long?)null, question });
        Send(d, "news", "The press want a word", question, importance: Importance.Stop,
            data: new { card = "press", pressId = _conn.ExecuteScalar<long>("SELECT max(id) FROM career_press"), question,
                        about = q == Ask.Player ? sulking.Name : q == Ask.Derby && rival is { } rv ? ClubName(rv) : null,
                        answered = (string?)null, fans = (string?)null, squad = (string?)null, board = (string?)null });
    }

    // ---- answering ----

    /// <summary>What you have been asked and what you can say to it.</summary>
    public PressView? Media()
    {
        var c = Current;
        if (c == null || MyClub(c) is null) return null;
        var row = _conn.Rows<(long Id, string Date, string Ask, long? Club, long? Player, string Question,
                              string? Line)>("""
                SELECT id, date, ask, about_club_id, about_player_id, question, line
                FROM career_press ORDER BY id DESC LIMIT 1
                """).FirstOrDefault();
        if (row.Question == null) return null;
        var ask = Enum.Parse<Ask>(row.Ask);
        var lines = Sim.Lines.All.Select(l =>
        {
            var r = Sim.Press.Answer(ask, l);
            return new PressLineView(l, Sim.Lines.Title(l), Reads(r.Fans), Reads(r.Squad), Reads(r.Board));
        }).ToList();
        return new PressView(row.Id, row.Date, row.Ask, row.Question,
            row.Player is { } p ? PlayerName(p) : row.Club is { } cl ? ClubName(cl) : null,
            lines, row.Line,
            row.Line is null or "ignored" ? null : Sim.Press.Printed(ask, row.Line, c.ManagerName));
    }

    /// <summary>What a reaction looks like before you have had it: a direction, never a number.</summary>
    static string Reads(double move) => move switch
    {
        >= 4 => "++", >= 1 => "+", <= -4 => "− −", <= -1 => "−", _ => "·",
    };

    /// <summary>Says it. The three rooms that were listening hear different things.</summary>
    public PressView Say(long id, string line)
    {
        var c = Require();
        var club = AtWork(c);
        if (!Sim.Lines.All.Contains(line)) throw new ArgumentException($"'{line}' is not something to say");
        var row = _conn.Rows<(long Id, string Ask, string? Line)>(
            "SELECT id, ask, line FROM career_press WHERE id = @id", new { id }).FirstOrDefault();
        if (row.Ask == null) throw new InvalidOperationException("nobody has asked you anything");
        if (row.Line == "ignored") throw new InvalidOperationException("that one has gone; they stopped waiting");
        if (row.Line != null) throw new InvalidOperationException("you have already answered that one");

        var ask = Enum.Parse<Ask>(row.Ask);
        var r = Sim.Press.Answer(ask, line);
        _conn.Execute("UPDATE career_press SET line = @line, answered = @day WHERE id = @id",
            new { id, line, day = Iso(c.Date) });

        SetConfidence(club, Sim.Fans.Clamp(Confidence(club) + r.Fans));
        if (r.Squad != 0) MoveMorale(club, r.Squad);
        if (r.Board != 0)
            _conn.Execute("UPDATE career SET board_confidence = max(0, min(100, board_confidence + @by)) WHERE id = 1",
                new { by = (int)Math.Round(r.Board) });

        var printed = Sim.Press.Printed(ask, line, c.ManagerName);
        Send(c.Date, "news", printed,
            $"You were asked: “{row.Ask}”. {Sim.Lines.Title(line)}. It is in the papers now.",
            data: new { card = "press", pressId = id, question = _conn.ExecuteScalar<string?>("SELECT question FROM career_press WHERE id = @id", new { id }),
                        about = (string?)null, answered = (string?)Sim.Lines.Title(line), fans = (string?)Reads(r.Fans), squad = (string?)Reads(r.Squad),
                        board = (string?)Reads(r.Board), printed });
        return Media()!;
    }

    /// <summary>Moves every one of your players a little, which is what a public word does.</summary>
    void MoveMorale(long club, double by)
    {
        var now = MoraleAt(club);
        WriteMorale(now.ToDictionary(m => m.Key, m => Morale.Clamp(m.Value + by)));
    }
}
