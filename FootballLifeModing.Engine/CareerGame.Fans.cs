using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The people who pay to be there (docs/fans.md).
//
// A club's gate was a season's takings divided by nineteen, paid out on the day whatever had
// happened: the same cheque for a derby in a title race as for a dead rubber in February with four
// straight defeats behind it. Nobody came or stayed away, because there was nobody to come or stay
// away — the crowd was a line in a spreadsheet.
//
// It is kept for YOUR club only, like morale and like the rest of a player's match. The world's
// clubs keep the flat seasonal gate they always had, and the one ground somebody actually looks at
// has people in it, who turn up or do not depending on how it is going, who is visiting, what you
// are charging, and whether it is the one match of the season they would not miss.
public sealed partial class CareerGame
{
    /// <param name="Confidence">0–100, 60 being the settled point the economy always assumed.</param>
    /// <param name="Rival">The club this one's supporters care about beating, invented by the seed.</param>
    /// <param name="Going">What a ticket is reckoned to be worth here, against what you are charging.</param>
    /// <param name="City">Where you play, where the club's own name says so (Domain.Places).</param>
    public sealed record FansView(double Confidence, string Mood, long Ticket, long Going, int Capacity,
                                  string? City, string? Rival, long? RivalId, int Average, int Last, long Taken,
                                  IReadOnlyList<GateView> Gates, IReadOnlyList<WantView> Wants);

    /// <param name="Done">Whether it has happened yet; null while it is still open.</param>
    public sealed record WantView(string Text, string Detail, bool? Done);

    /// <param name="Fill">How full the ground was, 0–100.</param>
    public sealed record GateView(long FixtureId, string Date, string Opponent, int Crowd, int Fill,
                                  long Ticket, long Gate, bool Derby);

    // ---- what they make of you ----

    double? _confidence;

    /// <param name="tx">
    /// The transaction a match day runs in. A command given without it inside one sees nothing,
    /// so everything a gate is worked out from has to be asked for on the same transaction — the
    /// same trap WarmStaff exists for.
    /// </param>
    internal double Confidence(long club, SqliteTransaction? tx = null)
    {
        if (_confidence is { } had) return had;
        var row = _conn.ExecuteScalar<double?>("SELECT confidence FROM career_fans WHERE club_id = @club",
            new { club }, tx);
        if (row == null)
        {
            _conn.Execute("INSERT OR IGNORE INTO career_fans (club_id, confidence) VALUES (@club, @settled)",
                new { club, settled = Fans.Settled }, tx);
            row = Fans.Settled;
        }
        return (_confidence = row.Value).Value;
    }

    /// <summary>
    /// What they make of you, without making a row for them if there is not one yet.
    /// <para>
    /// <see cref="Confidence"/> writes the settled point the first time anybody asks, which is
    /// right for the game and wrong for a reckoning: the board works its money objective out
    /// inside the transaction that starts a career, and an extra insert in the middle of that
    /// moved the club's budgets. A number nobody is going to act on should not leave a mark.
    /// </para>
    /// </summary>
    internal double Reckoned(long club) =>
        _confidence
        ?? _conn.ExecuteScalar<double?>("SELECT confidence FROM career_fans WHERE club_id = @club", new { club })
        ?? Fans.Settled;

    void SetConfidence(long club, double to, SqliteTransaction? tx = null)
    {
        _confidence = Fans.Clamp(to);
        _conn.Execute("""
            INSERT INTO career_fans (club_id, confidence) VALUES (@club, @to)
            ON CONFLICT(club_id) DO UPDATE SET confidence = excluded.confidence
            """, new { club, to = _confidence }, tx);
    }

    /// <summary>The supporters are no longer who they were: a new job means a new crowd.</summary>
    internal void ForgetFans() { _confidence = null; _rival = null; }

    /// <summary>
    /// What one of your results does to them. A win over somebody better is worth more than a win
    /// over somebody worse, and a derby is worth double either way — that is what a derby is.
    /// </summary>
    internal void FansAfterMatch(long club, long opponent, int points, bool atHome, SqliteTransaction? tx = null)
    {
        var yours = StandingOf(club, tx);
        var theirs = StandingOf(opponent, tx);
        var after = Fans.After(Confidence(club, tx), points, yours, theirs, IsDerby(club, opponent, tx));
        // and a defeat they were not expecting costs more than the result alone
        if (points == 0) after = Fans.AfterShock(after, yours, theirs, atHome);
        SetConfidence(club, after, tx);
    }

    /// <summary>And what the table does to them, read on a Monday like everything else weekly.</summary>
    internal void FansAfterWeek(long club)
    {
        if (TablePlace(club) is not { } place) return;
        var expected = _conn.ExecuteScalar<long?>(
            "SELECT target FROM career_objective WHERE kind = 'league' ORDER BY season DESC LIMIT 1");
        SetConfidence(club, Fans.AfterWeek(Confidence(club), place, (int)(expected ?? place)));
    }

    int? TablePlace(long club)
    {
        var c = Current;
        if (c == null) return null;
        var row = Table(c.CompetitionId).FirstOrDefault(r => r.ClubId == club);
        return row?.Position;
    }

    int StandingOf(long club, SqliteTransaction? tx = null) =>
        Standing(_conn.ExecuteScalar<double?>("SELECT strength FROM career_strength WHERE club_id = @club",
            new { club }, tx) ?? 0);

    // ---- the one match of the season ----

    long? _rival;
    bool _rivalRead;

    /// <summary>
    /// Who your supporters care about beating: the biggest other club in your city, or nobody.
    /// Never invented — a made-up derby is a lie the whole screen then tells (Domain.Places).
    /// </summary>
    internal long? RivalOf(long club, SqliteTransaction? tx = null)
    {
        if (_rivalRead) return _rival;
        var c = Current;
        if (c == null) return null;

        // A club in the same city is a derby and nothing else comes close, so where the city is
        // known that settles it. Of the ones that share yours, the biggest: a city with three
        // clubs in it has one match that matters more than the others (docs/fans.md).
        var mine = _conn.Rows<(long? Competition, string? City, long? Nation)>(
            "SELECT competition_id, city, nation_id FROM club WHERE id = @club", new { club }, tx).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(mine.City))
        {
            var neighbour = _conn.Rows<long>("""
                SELECT c.id FROM club c LEFT JOIN career_strength s ON s.club_id = c.id
                WHERE c.id <> @club AND c.kind = 0 AND c.parent_club_id IS NULL
                  AND c.nation_id IS @nation AND lower(trim(c.city)) = lower(trim(@city))
                ORDER BY coalesce(s.strength, 0) DESC LIMIT 1
                """, new { club, nation = mine.Nation, city = mine.City }, tx);
            if (neighbour.Count > 0)
            {
                _rivalRead = true;
                return _rival = neighbour[0];
            }
        }

        // Nobody in your city, or no city known: then you have no derby. There used to be an
        // invented one here — the division shuffled by the career's seed and paired off — and it
        // was wrong in the way that matters: it told you a fixture was the one match of the season
        // when it was nothing of the kind, and the supporters' mood swung double on it. A club
        // with no neighbour simply has no derby, which is true of most clubs (docs/fans.md).
        _rivalRead = true;
        return _rival = null;
    }

    internal bool IsDerby(long club, long opponent, SqliteTransaction? tx = null) => RivalOf(club, tx) == opponent;

    // ---- who came ----

    /// <summary>What a ticket costs here: what you have set, or what the gate says it is worth.</summary>
    internal long TicketPrice(long club, SqliteTransaction? tx = null)
    {
        var set = _conn.ExecuteScalar<long?>("SELECT ticket_price FROM career_fans WHERE club_id = @club",
            new { club }, tx);
        return set ?? GoingRate(club, tx);
    }

    /// <summary>What a ticket is reckoned to be worth, which is what the economy was built on.</summary>
    internal long GoingRate(long club, SqliteTransaction? tx = null)
    {
        var f = _conn.Rows<(long Gate, long Stadium)>(
            "SELECT gate_match * @matches, stadium FROM career_club WHERE club_id = @club",
            new { club, matches = ClubFinance.HomeMatches }, tx).FirstOrDefault();
        return ClubFinance.Ticket(f.Gate, (int)f.Stadium);
    }

    /// <summary>Sets what you charge. They notice being gouged far more than being given a discount.</summary>
    public string SetTicketPrice(long price)
    {
        var c = Require();
        var club = AtWork(c);
        if (price < 1) throw new ArgumentException("a ticket has to cost something");
        var going = GoingRate(club);
        _conn.Execute("""
            INSERT INTO career_fans (club_id, confidence, ticket_price) VALUES (@club, @settled, @price)
            ON CONFLICT(club_id) DO UPDATE SET ticket_price = excluded.ticket_price
            """, new { club, settled = Fans.Settled, price });
        SetConfidence(club, Fans.AfterPrice(Confidence(club), price, going));
        return price > going
            ? $"Tickets are €{Money(price)}, against a going rate of €{Money(going)}. They will notice."
            : $"Tickets are €{Money(price)}. The going rate here is €{Money(going)}.";
    }

    /// <summary>
    /// The crowd at one of your home matches, and what it took. Called instead of the flat gate
    /// for your own ground; every other club in the world is paid as it always was.
    /// </summary>
    internal long GateFor(long fixtureId, long club, long opponent, DateOnly d, SqliteTransaction? tx = null)
    {
        var capacity = (int)(_conn.ExecuteScalar<long?>("SELECT stadium FROM career_club WHERE club_id = @club",
            new { club }, tx) ?? 0);
        var ticket = TicketPrice(club, tx);
        var going = GoingRate(club, tx);
        var derby = IsDerby(club, opponent, tx);
        var fill = Fans.Fill(Confidence(club, tx), StandingOf(club, tx), StandingOf(opponent, tx), ticket, going, derby);
        var crowd = Fans.Crowd(capacity, fill);
        // The gate is the flat one SCALED by the crowd that came, not the crowd times a rounded
        // ticket price. A ticket is whole money and in a small league it rounds to one or two
        // euros — multiplying by it lost most of the gate, and with it the wage budget, which is
        // how this was found. Scaling keeps the settled point exactly where the economy put it.
        var flat = _conn.ExecuteScalar<long?>("SELECT gate_match FROM career_club WHERE club_id = @club",
            new { club }, tx) ?? 0;
        var gate = Economy.Round(flat * (fill / Fans.Ordinary) * (going <= 0 ? 1 : ticket / (double)going));
        _conn.Execute("""
            INSERT INTO career_attendance (fixture_id, crowd, capacity, ticket, gate, derby)
            VALUES (@fixtureId, @crowd, @capacity, @ticket, @gate, @derby)
            ON CONFLICT(fixture_id) DO UPDATE SET crowd = excluded.crowd, capacity = excluded.capacity,
                ticket = excluded.ticket, gate = excluded.gate, derby = excluded.derby
            """, new { fixtureId, crowd, capacity, ticket, gate, derby = derby ? 1 : 0 }, tx);
        return gate;
    }

    // ---- the screen ----

    /// <summary>What the supporters make of you, what they are paying, and who has come.</summary>
    public FansView? Support()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return null;
        var capacity = (int)(_conn.ExecuteScalar<long?>("SELECT stadium FROM career_club WHERE club_id = @club",
            new { club }) ?? 0);
        // only this club's own gates: the clubs you managed before keep theirs, and are not counted here
        var gates = _conn.Rows<(long Id, string Date, long Home, long Away, long Crowd, long Cap, long Ticket,
                                long Gate, long Derby)>("""
                SELECT f.id, f.date, f.home_club_id, f.away_club_id, a.crowd, a.capacity, a.ticket, a.gate, a.derby
                FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
                WHERE f.home_club_id = @club AND f.season = @season ORDER BY f.date DESC LIMIT 30
                """, new { club, season = YourSeason(c) })
            .Select(g => new GateView(g.Id, g.Date, ClubName(g.Home == club ? g.Away : g.Home), (int)g.Crowd,
                g.Cap == 0 ? 0 : (int)Math.Round(g.Crowd * 100.0 / g.Cap), g.Ticket, g.Gate, g.Derby != 0))
            .ToList();
        var rival = RivalOf(club);
        var city = _conn.ExecuteScalar<string?>("SELECT city FROM club WHERE id = @club", new { club });
        return new FansView(Confidence(club), Fans.Word(Confidence(club)), TicketPrice(club), GoingRate(club),
            capacity, city, rival is { } r ? ClubName(r) : null, rival,
            gates.Count == 0 ? 0 : (int)gates.Average(g => g.Crowd), gates.Count == 0 ? 0 : gates[0].Crowd,
            gates.Sum(g => g.Gate), gates, Wants(club));
    }

    /// <summary>
    /// What a season's gate is really likely to come to, now that it is a crowd rather than a
    /// nineteenth of a figure (docs/fans.md).
    ///
    /// <para>
    /// The board sets its money objective against what the club is reckoned to earn, and that
    /// reckoning was built on a flat gate. A side whose supporters have had enough takes a third
    /// less at the turnstiles than one whose have not, and asking both of them to break even is
    /// asking two different things — so the board reckons on the crowd it is actually going to
    /// get, and on what you have decided to charge them.
    /// </para>
    /// </summary>
    internal long ExpectedGate(long club, long flatSeasonGate)
    {
        if (flatSeasonGate <= 0) return flatSeasonGate;
        var ticket = TicketPrice(club);
        var going = GoingRate(club);
        // read-only on purpose: see Reckoned below
        // the mood and the price, which are the two of the four that hold all season; who is
        // visiting and whether it is a derby average out over nineteen home matches
        var factor = Fans.Mood(Reckoned(club)) * Fans.Price(ticket, going) * (going <= 0 ? 1 : ticket / (double)going);
        return Economy.Round(flatSeasonGate * factor);
    }

    // ---- what the supporters want ----

    /// <summary>
    /// What they are asking for, which is not what the board is asking for (docs/fans.md).
    ///
    /// <para>
    /// The board wants a league position and a set of books. Supporters want three things, and
    /// they are the things people actually shout about: beat the ones you are supposed to beat,
    /// win the derby, and finish a bit higher than the men in the boardroom will settle for.
    /// None of it is written down — it is read off the season as it stands, like everything else
    /// that can be.
    /// </para>
    /// </summary>
    internal List<WantView> Wants(long club)
    {
        var c = Require();
        var wants = new List<WantView>();

        // 1. the ones you are supposed to beat
        var slipped = _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture f
            JOIN career_strength me ON me.club_id = @club
            JOIN career_strength them ON them.club_id = CASE WHEN f.home_club_id = @club THEN f.away_club_id ELSE f.home_club_id END
            WHERE f.season = @season AND f.home_goals IS NOT NULL
              AND (f.home_club_id = @club OR f.away_club_id = @club)
              AND them.strength < me.strength - 2
              AND ((f.home_club_id = @club AND f.home_goals < f.away_goals)
                OR (f.away_club_id = @club AND f.away_goals < f.home_goals))
            """, new { club, season = YourSeason(c) });
        wants.Add(new WantView(
            slipped == 0 ? "Beat the ones you are supposed to beat" : $"Stop losing to sides below you ({slipped} so far)",
            "Nobody minds losing at the champions. Losing to the ones below you is what empties a ground.",
            slipped <= SlipsForgiven ? null : false));

        // 2. the derby
        if (RivalOf(club) is { } rival)
        {
            var met = _conn.Rows<(long Home, long Hg, long Ag)>("""
                SELECT f.home_club_id, f.home_goals, f.away_goals FROM fixture f
                WHERE f.season = @season AND f.home_goals IS NOT NULL
                  AND ((f.home_club_id = @club AND f.away_club_id = @rival)
                    OR (f.home_club_id = @rival AND f.away_club_id = @club))
                """, new { club, rival, season = YourSeason(c) });
            var won = met.Any(m => m.Home == club ? m.Hg > m.Ag : m.Ag > m.Hg);
            var lost = met.Any(m => m.Home == club ? m.Hg < m.Ag : m.Ag < m.Hg);
            wants.Add(new WantView($"Beat {ClubName(rival)}",
                met.Count == 0 ? "You have not played them yet." : won ? "Done." : lost ? "Not this time." : "Drawn.",
                met.Count == 0 ? null : won ? true : lost ? false : null));
        }

        // 3. a bit higher than the board will settle for
        var board = _conn.ExecuteScalar<long?>(
            "SELECT target FROM career_objective WHERE kind = 'league' AND season = @season ORDER BY id DESC LIMIT 1",
            new { season = YourSeason(c) });
        if (board is { } asked && TablePlace(club) is { } place)
        {
            var want = (int)Math.Max(1, asked - WantHigherBy);
            wants.Add(new WantView($"Finish {Ordinal(want)} or better",
                $"The board will settle for {Ordinal((int)asked)}. They want more than the board does; they always do. "
                + $"You are {Ordinal(place)}.",
                place <= want));
        }
        return wants;
    }

    /// <summary>How many defeats to lesser sides they will put down to a bad day.</summary>
    const int SlipsForgiven = 2;

    /// <summary>How much higher than the board's ask the supporters set theirs.</summary>
    const int WantHigherBy = 3;
}
