using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A knockout's next round is known before it is played.
//
// The cups, the league play-offs and the title play-offs used to draw a round on the morning of
// its matches and play it there and then, so nobody — you included — knew who was in the next
// round until the day it was played. A real draw is made once the round before it is over. So a
// round is drawn the day its previous round is decided (DrawAhead), its ties are written down with
// the day they are to be played, and they are played when that day comes (PlayTiesDueOn). A tie of
// yours goes into your fixtures the moment it is drawn, and the inbox says who you have got.
//
// A round that comes round undrawn is still drawn on its day: an older save, or a round whose field
// is only known that morning (a play-off waiting on the last league match), loses nothing.
public sealed partial class CareerGame
{
    // ---- playing what was drawn ----

    Dictionary<string, CupStructure>? _knockouts;

    /// <summary>Every knockout whose ties are kept as cup ties: the cups, super cups, league and title play-offs.</summary>
    Dictionary<string, CupStructure> Knockouts()
    {
        if (_knockouts != null) return _knockouts;
        var all = new Dictionary<string, CupStructure>(StringComparer.Ordinal);
        foreach (var w in AllCups()) all.TryAdd(w.Cup.Id, w.Cup);
        foreach (var po in Playoffs()) all.TryAdd(po.Cup.Id, po.Cup);
        foreach (var t in TitlePlayoffs()) all.TryAdd(t.Cup.Id, t.Cup);
        return _knockouts = all;
    }

    sealed record DueTie(long Id, string Cup, string Round, long Home, long Away, string? SecondDate);

    /// <summary>
    /// Every tie drawn for today and not yet played — and any whose day went by unplayed, a tie of
    /// a club whose manager left it that morning — except yours, which wait for you: a one-legged
    /// tie is played to a winner, a first leg to a score (its second leg comes on its own day), and a
    /// two-legged tie with no day of its own for the second leg is played over both at once.
    /// </summary>
    internal int PlayTiesDueOn(DateOnly day)
    {
        var due = _conn.Rows<DueTie>("""
            SELECT id AS Id, cup AS Cup, round AS Round, home_club_id AS Home, away_club_id AS Away, second_date AS SecondDate
            FROM career_cup_tie
            WHERE date <= @day AND away_club_id IS NOT NULL AND home_goals IS NULL AND winner_club_id IS NULL
              AND id NOT IN (SELECT cup_tie_id FROM fixture WHERE cup_tie_id IS NOT NULL)
            """, new { day = Iso(day) });
        if (due.Count == 0) return 0;
        var cups = Knockouts();
        var squads = SquadsOf(due.SelectMany(t => new[] { t.Home, t.Away }), day);
        var seed = Require().Seed;
        var played = 0;
        using var tx = _conn.BeginTransaction();
        foreach (var t in due)
        {
            if (!cups.TryGetValue(t.Cup, out var cup) || cup.Rounds.FirstOrDefault(r => r.Id == t.Round) is not { } round) continue;
            var rng = Seeded.Rng(seed, 41, t.Id);
            played++;
            if (round.Legs == 2 && t.SecondDate != null)
            {
                // the first leg: a score, and the tie open until the second
                var first = PlayTieMatch(t.Home, t.Away, squads, rng, round.IfLevel, settles: false);
                _conn.Execute("UPDATE career_cup_tie SET home_goals = @h, away_goals = @a WHERE id = @id",
                    new { id = t.Id, h = first.Home, a = first.Away }, tx);
                continue;
            }
            if (round.Legs == 2)
            {
                // both legs at once: the second is at the other ground, with the first counted in
                var first = PlayTieMatch(t.Home, t.Away, squads, rng, round.IfLevel, settles: false);
                var second = PlayTieMatch(t.Away, t.Home, squads, rng, round.IfLevel, settles: true, carry: first.Away - first.Home);
                _conn.Execute("""
                    UPDATE career_cup_tie SET home_goals = @h, away_goals = @a, second_home_goals = @sh, second_away_goals = @sa,
                                              extra_home_goals = @eh, extra_away_goals = @ea, pens_home = @ph, pens_away = @pa,
                                              winner_club_id = @winner, decided_by = @decided
                    WHERE id = @id
                    """, new
                {
                    id = t.Id, h = first.Home, a = first.Away, sh = second.Home, sa = second.Away,
                    eh = second.ExtraAway, ea = second.ExtraHome, ph = second.PensAway, pa = second.PensHome,
                    winner = second.HomeWent == true ? t.Away : t.Home, decided = second.Decided,
                }, tx);
                played++;
                continue;
            }
            var m = PlayTieMatch(t.Home, t.Away, squads, rng, round.IfLevel, settles: true, neutral: round.Venue == "neutral");
            _conn.Execute("""
                UPDATE career_cup_tie SET home_goals = @h, away_goals = @a, extra_home_goals = @eh, extra_away_goals = @ea,
                                          pens_home = @ph, pens_away = @pa, winner_club_id = @winner, decided_by = @decided
                WHERE id = @id
                """, new
            {
                id = t.Id, h = m.Home, a = m.Away, eh = m.ExtraHome, ea = m.ExtraAway, ph = m.PensHome, pa = m.PensAway,
                winner = m.HomeWent == true ? t.Home : t.Away, decided = m.Decided,
            }, tx);
        }
        tx.Commit();
        return played;
    }

    // ---- drawing ahead ----

    /// <summary>
    /// Every knockout whose last round has just been decided draws its next one now, for the day
    /// that round is played: the domestic cups, the league play-offs and the title play-offs. Run
    /// at the end of each day, once the day's ties are played.
    /// </summary>
    internal void DrawAhead(DateOnly day)
    {
        _drawingOn = day;
        try
        {
            DrawCupsAhead(day);
            DrawPlayoffsAhead(day);
            DrawTitlesAhead(day);
        }
        finally { _drawingOn = null; }
    }

    /// <summary>The day being played while a draw is made: the career's own date is only written every few days.</summary>
    DateOnly? _drawingOn;

    void DrawCupsAhead(DateOnly day)
    {
        var cups = WorldCups();
        if (cups.Count == 0) return;
        var c = Require();
        var laid = CountrySeasons(c.SeasonYear);
        foreach (var (country, cup) in cups.Select(w => (w.Country, w.Cup)))
        foreach (var season in CupSeasons(country, c, laid))
        {
            // where the cup stands: the rounds drawn, and whether any of their ties is still open
            var rounds = _conn.Rows<(string Round, long Open)>("""
                SELECT round, sum(winner_club_id IS NULL) FROM career_cup_tie WHERE season = @season AND cup = @cup GROUP BY round
                """, new { season, cup = cup.Id }).ToDictionary(r => r.Round, r => r.Open, StringComparer.Ordinal);
            // a round still being played has no winners to draw from yet
            if (rounds.Values.Any(open => open > 0)) continue;
            // nobody has entered it this season: it is not being played
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_entry WHERE season = @season AND cup = @cup",
                    new { season, cup = cup.Id }) == 0) continue;
            var shift = ShiftFor(country, season);
            for (var k = 0; k < cup.Rounds.Count; k++)
            {
                var round = cup.Rounds[k];
                if (rounds.ContainsKey(round.Id)) continue;
                // a round whose day has come or gone undrawn is the day's business (PlayCupDay), or
                // was one nobody could be paired up for
                if (RoundDay(country, round.Date, shift, season) is not { } first || first <= day) continue;
                DrawRound(cup, k, first, season, RoundDay(country, round.SecondDate, shift, season));
                // drawn (or won outright by the one club left): the next waits for it. A round
                // nobody could be paired up for draws nothing, and the one after is drawn instead
                if (Drawn(season, cup.Id, round.Id)) break;
            }
        }
    }

    void DrawPlayoffsAhead(DateOnly day)
    {
        var playoffs = Playoffs();
        if (playoffs.Count == 0) return;
        var c = Require();
        foreach (var po in playoffs)
        foreach (var season in new[] { c.SeasonYear, c.SeasonYear - 1 })
        {
            var shift = ShiftFor(po.League.Country, season);
            var weeks = Weeks(po, season, shift);
            // only once its league has played its last: the field is where the clubs finished
            if (Span(po, shift, weeks) is not { } span || day >= span.To) continue;
            if (!Settled(po.League.CompetitionId, season)) continue;
            // a season the career never played (taken as it really ended) has no play-off to draw
            if (!Playing(po.League.CompetitionId, season)) continue;
            for (var k = 0; k < po.Cup.Rounds.Count; k++)
            {
                var round = po.Cup.Rounds[k];
                if (Drawn(season, po.Cup.Id, round.Id))
                {
                    if (Open(season, po.Cup.Id, k)) break;
                    continue;
                }
                if (RoundDate(round.Date, shift)?.AddDays(7 * weeks) is not { } first || first <= day) break;
                var second = RoundDate(round.SecondDate, shift)?.AddDays(7 * weeks);
                // it draws nothing while the rounds or tables it is drawn from are still open
                DrawPlayoffRound(po, k, first, season, second);
                break;
            }
        }
    }

    void DrawTitlesAhead(DateOnly day)
    {
        var titles = TitlePlayoffs();
        if (titles.Count == 0) return;
        var c = Require();
        var year = c.SeasonYear;
        foreach (var title in titles)
        foreach (var season in new[] { year - 1, year, year + 1 })
        {
            var shift = ShiftFor(title.League.Country, season);
            var own = shift + MovedYears(title, shift, season);
            var dates = title.Cup.Rounds.Select(r => RoundDate(r.Date, own)).Where(d => d != null).Select(d => d!.Value).ToList();
            if (dates.Count == 0 || day >= dates.Max()) continue;
            if (!Settled(title.League.CompetitionId, season, title.Tournament)) continue;
            if (!Playing(title.League.CompetitionId, season)) continue;
            for (var k = 0; k < title.Cup.Rounds.Count; k++)
            {
                var round = title.Cup.Rounds[k];
                if (Drawn(season, title.Cup.Id, round.Id))
                {
                    if (Open(season, title.Cup.Id, k)) break;
                    continue;
                }
                if (RoundDate(round.Date, own) is not { } first || first <= day) break;
                if (TitleField(title, k, season) is { } field)
                    DrawSeededRound(title.Cup, k, field, first, season, RoundDate(round.SecondDate, own));
                break;
            }
        }
    }

    // ---- a job changing hands between the draw and the day ----

    /// <summary>
    /// The ties a club has been drawn into and not played are no longer yours when you leave it:
    /// they come out of your fixtures and the world plays them on their day. Left in, nobody would
    /// play them — the world leaves your ties to you, and you are gone.
    /// </summary>
    void ReleaseDrawnTies(long club) => _conn.Execute("""
        DELETE FROM fixture
        WHERE cup_tie_id IS NOT NULL AND home_goals IS NULL AND (home_club_id = @club OR away_club_id = @club)
          AND cup_tie_id IN (SELECT id FROM career_cup_tie WHERE winner_club_id IS NULL AND home_goals IS NULL)
        """, new { club });

    /// <summary>
    /// The ties a club was drawn into before you took it over are yours to play: they go into your
    /// fixtures, as they would have had you been there on the day of the draw.
    /// </summary>
    void ClaimDrawnTies(long club, DateOnly today)
    {
        var ties = _conn.Rows<(long Id, long Season, string Cup, string Round, long RoundNo, string Date, string? SecondDate,
                               long Home, long Away, long? Hg)>("""
            SELECT id, season, cup, round, round_no, date, second_date, home_club_id, away_club_id, home_goals FROM career_cup_tie
            WHERE winner_club_id IS NULL AND away_club_id IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
              AND id NOT IN (SELECT cup_tie_id FROM fixture WHERE cup_tie_id IS NOT NULL)
            """, new { club });
        var day = Iso(today);
        foreach (var t in ties)
        {
            void Leg(string date, long home, long away, int leg) => _conn.Execute("""
                INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup, cup_round, cup_tie_id, leg)
                VALUES (@season, NULL, @round, @date, @home, @away, @cup, @cupRound, @tie, @leg)
                """, new { season = t.Season, round = t.RoundNo + 1, date, home, away, cup = t.Cup, cupRound = t.Round, tie = t.Id, leg });
            if (t.Hg == null && string.CompareOrdinal(t.Date, day) >= 0) Leg(t.Date, t.Home, t.Away, 1);
            if (t.SecondDate is { } back && string.CompareOrdinal(back, day) >= 0) Leg(back, t.Away, t.Home, 2);
        }
    }

    /// <summary>Whether a round of a knockout still has a tie without a winner.</summary>
    bool Open(int season, string cup, int round) => _conn.ExecuteScalar<long>("""
        SELECT count(*) FROM career_cup_tie WHERE season = @season AND cup = @cup AND round_no = @round AND winner_club_id IS NULL
        """, new { season, cup, round }) > 0;

    /// <summary>The inbox hears who you have been drawn against, and when.</summary>
    void TellTheDraw(CupStructure cup, CupRound round, DateOnly day, long home, long away)
    {
        var c = Require();
        var yours = home == MyClub(c);
        var them = ClubName(yours ? away : home);
        var when = day.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
        Send(_drawingOn ?? (day < c.Date ? day : c.Date), "news", $"{cup.Name}: {round.Name} against {them}",
            $"The draw has been made. {(yours ? $"You are at home to {them}" : $"You go to {them}")} in the {round.Name.ToLowerInvariant()} "
            + $"of the {cup.Name} on {when}.",
            data: new { card = "draw", cupId = cup.Id, cup = cup.Name, round = round.Name, legs = round.Legs, date = Iso(day),
                        home = CardClubOf(home), away = CardClubOf(away), yoursAtHome = yours });
    }
}
