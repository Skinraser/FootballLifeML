using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The season of the league you manage, which is not always the career's.
//
// The career's year runs July to June, and it is what turns the world: the European seasons, the
// money planned on 30 June, contracts, growth. A league played over the calendar year — Argentina,
// Georgia, Brazil, Norway — does not fit inside it. It used to be bent to fit: its season was
// numbered by the career's year and laid out on 1 July, so the second season of a career in
// Argentina was laid out in July with its first three months already in the past and nobody to
// play them, and the six months before that had no league football at all.
//
// So your league keeps its country's year, exactly as every other league of the world does. It is
// laid out when its country settles the season before (CareerGame.Seasons), numbered by the year it
// is played in, and everything that reads "your season" — the table, your fixtures, what the board
// asks and judges, the season's write-up — reads that season. The career's year still turns on
// 30 June, for the world; it just isn't the end of your season (docs/league-structures.md, "Your own league in a calendar-year country").
public sealed partial class CareerGame
{
    /// <summary>
    /// Whether the league you are in plays its country's calendar year rather than the career's
    /// July to June. It follows the league, not the job: a career between jobs still follows the
    /// league it was last in.
    /// </summary>
    internal bool OnCountryYear(Row c) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == c.CompetitionId) is { } league
        && WorldCalendar.CalendarYear(league.Country);

    /// <summary>
    /// The season of your league being played today. A July-to-June league's is the career's. A
    /// calendar-year league's is the year it is in: from 1 January it is that year's season, even
    /// in the weeks before its first match, because that is the season you are preparing for —
    /// and in December, with its season settled, it is still the one just played.
    /// </summary>
    internal int YourSeason(Row c, DateOnly? on = null)
    {
        if (!OnCountryYear(c)) return c.SeasonYear;
        var year = (on ?? c.Date).Year;
        return (int?)_conn.ExecuteScalar<long?>("""
            SELECT max(season) FROM career_competition_season WHERE competition_id = @id AND season <= @year
            """, new { id = c.CompetitionId, year }) ?? year;
    }

    /// <summary>
    /// The seasons whose matches can be yours in the career's year. July to June holds the end of
    /// one calendar-year season and the start of the next, and the next is laid out in December,
    /// so a match of yours in February is found from November on rather than missed.
    /// </summary>
    internal int[] MySeasons(Row c) => OnCountryYear(c) ? [c.SeasonYear, c.SeasonYear + 1] : [c.SeasonYear];

    /// <summary>The first day of a season of your league: 1 July, or 1 January for a calendar-year league.</summary>
    internal DateOnly YourSeasonOpens(Row c, int season) =>
        OnCountryYear(c) ? new DateOnly(season, 1, 1) : SeasonCalendar.Start(season);

    /// <summary>What a season of your league is called: "2026/27", or "2027" for a calendar-year league.</summary>
    internal string YourSeasonLabel(Row c, int season) =>
        OnCountryYear(c) ? season.ToString(System.Globalization.CultureInfo.InvariantCulture) : SeasonCalendar.Label(season);

    /// <summary>What a league calls one of its seasons: "2027" in a calendar-year country, "2026/27" elsewhere.</summary>
    internal string LeagueSeasonLabel(long competitionId, int season) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId) is { } league
            ? WorldCalendar.SeasonLabel(league.Country, season)
            : SeasonCalendar.Label(season);

    /// <summary>
    /// Your country, where its football goes by the career's year. A calendar-year country's
    /// leagues and cups go by their own year whether or not you manage there, so they are the
    /// world's like anybody else's and nothing is special-cased for them.
    /// </summary>
    int? YourCareerYearCountry(Row c) => OnCountryYear(c) ? null : YourCountry(c);

    // ---- the turn of the career's year, for a career whose league does not end with it ----

    const string YearClosedKey = "career.year_closed";

    /// <summary>
    /// The career's year has been written up (FinishSeason) and the next can begin. A career in a
    /// July-to-June league knows this from its own season's row; a calendar-year league is half
    /// way through its season on 30 June, so the year is marked closed on its own.
    /// </summary>
    bool YearClosed(Row c) => db.GetMeta(YearClosedKey) == c.SeasonYear.ToString(System.Globalization.CultureInfo.InvariantCulture);

    void CloseYear(Row c) => db.SetMeta(YearClosedKey, c.SeasonYear.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// A new season of your calendar-year league, on 1 January: the board says what it wants of
    /// it, as a July-to-June board does on 1 July. A season you walked into part-way is not opened
    /// again here — the day you were appointed did that.
    /// </summary>
    void OpenYourCountrySeason(DateOnly day)
    {
        var c = Require();
        if (!Managing(c) || !OnCountryYear(c)) return;
        var season = YourSeason(c, day);
        if (season != day.Year) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_objective WHERE season = @season AND club_id = @club",
                new { season, club = c.ClubId }) > 0) return;
        AnnounceYourSeason(c, day, season);
    }

    /// <summary>The board's expectations for a season of yours, put to you on its first day.</summary>
    void AnnounceYourSeason(Row c, DateOnly day, int season)
    {
        EnsureObjectives(Require(), day);
        var asked = Objectives(season).Where(o => o.Outcome == null).ToList();
        var wanted = asked.Count > 0
            ? string.Join("\n\n", asked.Select(o => $"{o.Name} — {o.Text}. {o.Detail}"))
            : "Nothing has been put to you yet; the board will say what it wants once the season is drawn.";
        var label = YourSeasonLabel(c, season);
        Send(day, "board", $"Board expectations for {label}",
            $"This is what the board is asking of you in {label}, and it is what you will be "
            + $"judged on when the season is written up.\n\n{wanted}\n\n"
            + $"Your transfer budget is €{Money(Finance(c.ClubId).TransferBudget)}.", importance: Importance.Stop,
            data: ObjectivesCard("season", label, asked, Finance(c.ClubId).TransferBudget));
    }

    // ---- a career that begins with the new year ----

    const string ArrivesKey = "career.arrives";

    string? _arrives;
    bool _arrivesRead;

    /// <summary>
    /// The day your first job begins, while the career is waiting for it: a career at a club of
    /// a calendar-year league is begun in July and taken over on 1 January. Kept in the save, so
    /// the months in between can be played a day at a time like any other.
    /// </summary>
    internal DateOnly? Arrives()
    {
        if (!_arrivesRead) (_arrives, _arrivesRead) = (db.GetMeta(ArrivesKey), true);
        return ParseDate(_arrives);
    }

    void SetArrives(DateOnly? day)
    {
        _arrives = day is { } d ? Iso(d) : null;
        _arrivesRead = true;
        db.SetMeta(ArrivesKey, _arrives);
    }

    /// <summary>What the career keeps outside its tables, forgotten when it ends.</summary>
    void ForgetYourSeasonMarks()
    {
        SetArrives(null);
        db.SetMeta(YearClosedKey, null);
        db.SetMeta(WorldBeganKey, null);
        // a new career has reported nothing yet; an older save with no mark at all is caught up
        // without reporting its old seasons again (SeasonToReport)
        db.SetMeta(ReportedKey, "0");
    }

    // ---- the calendar has no end: the year turns, your season ends ----

    /// <summary>
    /// The world's year turning, on 1 July: the year just gone written up, the next laid out. It
    /// used to be two stops of the calendar — "the season is over", then "the season begins" —
    /// which in a calendar-year league fell in the middle of your season and stopped it twice for
    /// nothing. It is a day of the calendar now (Days), and your own season ends when your league
    /// does (<see cref="SeasonToReport"/>).
    /// </summary>
    void TurnTheYear()
    {
        if (!YearClosed(Require())) FinishSeason();
        BeginNextYear();
    }

    /// <summary>
    /// Your season has ended — your league has played its last and the season is written up —
    /// and your next has not begun: May and June in England, December in Argentina.
    /// </summary>
    internal bool YourSeasonOver(Row c) =>
        Managing(c) && _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_season WHERE season = @s AND club_id = @club AND left_on IS NULL",
            new { s = YourSeason(c), club = c.ClubId }) > 0;

    /// <summary>
    /// Straight on to the first day of your next season, the world playing everything in between
    /// — the end of its own seasons, and the turn of its year on 1 July — with nothing stopping it.
    /// It is the season's "skip to the next one": a match of yours still to come before then (a
    /// cup final in late May) has to be played first, and between jobs it goes to the next 1 July.
    /// </summary>
    public CareerInfo NextSeason()
    {
        var c = Require();
        if (YearOver(c))
        {
            BeginNextYear();
            return Info();
        }
        if (Managing(c) && !YourSeasonOver(c)) throw new InvalidOperationException("the season isn't over yet");
        var target = Managing(c) ? YourSeasonOpens(c, YourSeason(c) + 1) : SeasonCalendar.Start(c.SeasonYear + 1);
        for (var guard = 0; guard < 1000 && Require().Date < target; guard++)
        {
            var (day, _, _) = Days(Require().Date, target);
            var now = Require();
            if (Due(now, day) || InternationalDue(now, day))
                throw new InvalidOperationException($"you still have a match to play on {Iso(day)}");
        }
        // what it went past is not a stop to make afterwards
        SeasonToReport();
        _idleYearEnded = null;
        return Info();
    }

    const string ReportedKey = "career.season_reported";

    /// <summary>
    /// The write-up of a season of yours that has ended and not been shown yet: the stop the
    /// calendar makes for the end of a season is the end of YOUR season — the day your league
    /// settles, in May for England, in December for Argentina — not a date the world shares.
    /// </summary>
    string? SeasonToReport()
    {
        var latest = _conn.QueryFirstOrDefault<(long Season, string Summary)?>(
            "SELECT season, summary FROM career_season WHERE left_on IS NULL ORDER BY season DESC LIMIT 1");
        if (latest is not { } row) return null;
        var mark = row.Season.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var reported = db.GetMeta(ReportedKey);
        if (reported == mark) return null;
        db.SetMeta(ReportedKey, mark);
        // a save from before the mark existed has shown its seasons already
        return reported == null ? null : row.Summary;
    }

    /// <summary>The world's year ended while you were between jobs: the one season-end you have then.</summary>
    string? _idleYearEnded;

    /// <summary>A day's result, made the end of your season when your season has just ended.</summary>
    ContinueResult WithSeasonEnd(ContinueResult r)
    {
        if (r.Stopped is not ("day" or "news")) return r;
        if (_idleYearEnded is { } idle)
        {
            _idleYearEnded = null;
            return r with { Stopped = "season-end", Text = idle, More = false };
        }
        return SeasonToReport() is { } summary ? r with { Stopped = "season-end", Text = summary, More = false } : r;
    }

    /// <summary>
    /// What the career's info calls "season over": your season has ended and the calendar has
    /// reached the last day before your next one — 30 June, or 31 December in a calendar-year
    /// league — which is where <see cref="NextSeason"/> has nothing left to play. Between jobs it
    /// is the world's year that has to have ended.
    /// </summary>
    internal bool SeasonOverForNow(Row c) =>
        Managing(c)
            ? YourSeasonOver(c) && c.Date >= YourSeasonOpens(c, YourSeason(c) + 1).AddDays(-1)
            : c.Date >= SeasonCalendar.End(c.SeasonYear) && YearClosed(c);

    const string WorldBeganKey = "career.world_began";

    /// <summary>The world's first day: what a competition already under way then is measured against. Not the day you took over.</summary>
    public DateOnly? WorldBegan() =>
        db.GetMeta(WorldBeganKey) is { } s && DateOnly.TryParse(s, out var d) ? d
        : Current is { } c && DateOnly.TryParse(c.StartedAt, out var started) ? started : null;

    void SetWorldBegan(DateOnly day) => db.SetMeta(WorldBeganKey, Iso(day));

    /// <summary>Whether a league of the database is one a structure file has playing the calendar year.</summary>
    bool CalendarYearLeague(long competitionId) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId) is { } league
        && WorldCalendar.CalendarYear(league.Country);

    /// <summary>
    /// Continue while your first job is still to come: the world's days, played a few seconds at
    /// a time so the calendar shows them go by. Nothing of them is yours, so nothing stops it —
    /// a day's news is passed over — and on the day you arrive you are appointed.
    /// </summary>
    ContinueResult ToArrival(Row c, DateOnly arrive, TimeSpan? budget, DateOnly? until)
    {
        var to = until is { } cap && cap < arrive ? cap : arrive;
        var limit = budget ?? TimeSpan.FromSeconds(4);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var played = 0;
        var day = c.Date;
        _beforeYouArrived = true;
        try
        {
            while (day < to && clock.Elapsed <= limit)
            {
                var r = Days(day, to, limit - clock.Elapsed);
                played += r.Played;
                day = r.Day;
            }
        }
        finally { _beforeYouArrived = false; }
        var club = ClubName(c.ClubId);
        if (day < arrive)
            return new ContinueResult(Iso(day), "day", played,
                $"{played} matches played; you take over at {club} on {Iso(arrive)}") { More = true };
        Arrive(arrive);
        return new ContinueResult(Iso(arrive), "news", played, $"You are the manager of {club}");
    }

    /// <summary>
    /// The day you take over: the inbox begins, the job is written down, and the club's sponsors,
    /// staff and side are put in front of you, with the board asking for the whole season ahead.
    /// </summary>
    void Arrive(DateOnly day)
    {
        SetArrives(null);
        var c = Require();
        // the inbox is yours from the day you arrive: half a year of a club you were not at is
        // nothing to answer, and the job offers a manager without a job collects are not yours
        _conn.Execute("DELETE FROM message WHERE date < @day", new { day = Iso(day) });
        _conn.Execute("DELETE FROM career_job_offer");
        // your club may have changed division when its country settled in December; the career
        // went with it then (SettleCountryIfDone), and the league it is in now is the one to run
        var league = Squads(c.CompetitionId, day);
        if (!league.ContainsKey(c.ClubId)) throw new InvalidOperationException("your club has no squad to manage");
        EnsurePeople(league, c.SeasonYear, day);
        EnsureFinances(league, day);
        BeginFirstJob(c, day);
        // whatever the club was drawn into before you came is yours to play (CareerGame.Draws)
        ClaimDrawnTies(c.ClubId, day);
        _conn.Execute("UPDATE career SET started_at = @day, board_confidence = @confidence WHERE id = 1",
            new { day = Iso(day), confidence = Board.StartConfidence });
        // your contract starts the day you arrive (CareerGame.Contract)
        EnsureContract(Require(), day, ReadContractLength(Require(), Require().ClubId, day, first: true).Seasons);
        BoardStarts(day, "Your first day");

        _conn.Execute("DELETE FROM career_sponsor WHERE club_id = @club", new { club = c.ClubId });
        OpenSponsorTalks(day, c.SeasonYear, newManager: true);
        RefreshCommercial(c.ClubId);
        EnsureStaffAt(c.ClubId, day);
        FillStaffMarket(day);
        AutoPick();

        var now = Require();
        var season = YourSeason(now, day);
        var club = ClubName(now.ClubId);
        Send(day, "board", $"Welcome to {club}",
            $"The board welcomes {now.ManagerName} as the new manager of {club}. "
            + $"Your first league match is on {FirstLeagueMatchLeft(now, season)}.", importance: Importance.Stop,
            data: JobCard("appointed", now.ClubId));
        AnnounceYourSeason(now, day, season);
    }
}
