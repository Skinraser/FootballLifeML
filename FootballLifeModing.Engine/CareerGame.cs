using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

/// <summary>
/// The career on the one database: starting it, the day loop, matches, the squad, transfers and
/// the club. Every call works on the database as it is now, so an edit made in the database shows
/// up at once. Not thread-safe; the API runs it one call at a time (World.Run).
/// </summary>
/// <remarks>
/// For now the career plays one league: the club's own, with no cups, promotion or AI transfers.
/// Those come with the season engine (career-mode-plan.md, phases 2 and 7).
/// </remarks>
/// <param name="structuresDir">
/// The country structure files (data/structures). With them the career plays the whole world:
/// every league they describe has its season too (CareerGame.WorldSeason). Without them only
/// your own league is played.
/// </param>
public sealed partial class CareerGame(WorldDb db, string? structuresDir = null)
{
    readonly SqliteConnection _conn = db.Connection;
    readonly string? _structuresDir = structuresDir;

    MatchCalendar? _calendar;
    HashSet<string>? _closedDays;

    /// <summary>The FIFA International Match Calendar: when the world's players are with their countries.</summary>
    internal MatchCalendar Calendar() => _calendar ??= MatchCalendar.In(_structuresDir);

    /// <summary>
    /// The days no club football is played on, because the players are away in an international
    /// window. Every scheduler — the leagues, the cups, the European nights — lays its match days
    /// out around these (docs/national-teams.md).
    /// </summary>
    internal HashSet<string> ClosedDays() => _closedDays ??= Calendar().ClosedDays();

    /// <param name="UnemployedSince">
    /// The day you left your last job, while you are between jobs; null while you are in one.
    /// <see cref="ClubId"/> goes on naming the club you were last at even then, so every screen
    /// still has something to show (CareerGame.Jobs).
    /// </param>
    internal sealed record Row(long Id, string ManagerName, long ClubId, long CompetitionId, long Season, string GameDate, long Seed,
                               long BoardConfidence, long Reputation, string Formation, string StartedAt,
                               string? UnemployedSince = null,
                               // the country you manage, if any: held beside a club job, not instead of one
                               long? NationClubId = null)
    {
        public DateOnly Date => DateOnly.ParseExact(GameDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        public int SeasonYear => (int)Season;
    }

    internal Row? Current => _conn.Rows<Row>("""
        SELECT id AS Id, manager_name AS ManagerName, club_id AS ClubId, competition_id AS CompetitionId, season AS Season,
               game_date AS GameDate, seed AS Seed, board_confidence AS BoardConfidence, reputation AS Reputation,
               formation AS Formation, started_at AS StartedAt, unemployed_since AS UnemployedSince,
               nation_club_id AS NationClubId
        FROM career WHERE id = 1
        """).FirstOrDefault();

    internal Row Require() => Current ?? throw new InvalidOperationException("there's no career yet; start one first");

    static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // ---- starting ----

    /// <summary>Leagues that can be played: enough clubs with enough players (LeagueCheck).</summary>
    public List<LeagueChoice> Leagues(long? nationId = null)
    {
        var codes = NationCodes();
        return db.Competitions(nationId)
            .Where(c => c.Problems.Count == 0)
            .Select(c => new LeagueChoice(c.Id, c.Name, c.Nation, c.Clubs, c.NationId, codes.GetValueOrDefault(c.NationId)))
            .OrderByDescending(c => c.Clubs).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The countries that have a playable league, as the first step of choosing a club.</summary>
    public List<NationChoice> PlayableNations()
    {
        var codes = NationCodes();
        return db.Competitions().Where(c => c.Problems.Count == 0)
            .GroupBy(c => (c.NationId, c.Nation))
            .Select(g => new NationChoice(g.Key.NationId, g.Key.Nation, codes.GetValueOrDefault(g.Key.NationId), g.Count(), g.Sum(c => c.Clubs)))
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    Dictionary<long, string?> NationCodes() =>
        _conn.Rows<(long Id, string? Code)>("SELECT id, code FROM nation").ToDictionary(n => n.Id, n => n.Code);

    public List<ClubChoice> Clubs(long competitionId)
    {
        // read as the career would read them on its first day, so what the board is said to
        // expect here is what it does expect once you start (Start, SetLeagueObjective)
        var today = DateTime.Today;
        var squads = Squads(competitionId, SeasonCalendar.Start(today.Month >= 7 ? today.Year : today.Year - 1));
        var ranks = StrengthRanks(squads);
        var n = squads.Count;
        return _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club WHERE competition_id = @competitionId", new { competitionId })
            .Select(c =>
            {
                var squad = squads.GetValueOrDefault(c.Id) ?? [];
                var rank = ranks.GetValueOrDefault(c.Id, n);
                return new ClubChoice(c.Id, c.Name, squad.Count, (int)Math.Round(SquadStrength(squad)),
                    squad.Sum(p => Economy.Value(p.Level, p.Age)), LeagueTarget(competitionId, rank, n).Text);
            })
            .OrderByDescending(c => c.Strength).ToList();
    }

    /// <summary>
    /// Starts the career at a club, on 1 July of the season under way — or, at a club whose league
    /// plays the calendar year, on 1 January after it, at the start of that league's own season
    /// rather than half way through it. The world plays July to December without you.
    /// </summary>
    public CareerInfo Start(string managerName, long clubId, int? season = null, int? seed = null)
    {
        if (Current != null) throw new InvalidOperationException("a career is already running; end it first");
        if (string.IsNullOrWhiteSpace(managerName)) throw new ArgumentException("give your manager a name");
        // nothing a career before this one left outside its tables carries over (CareerGame.YourSeason)
        ForgetYourSeasonMarks();
        // the other clubs' managers are drawn from this career's seed, so the last career's are
        // nobody now (CareerGame.Managers)
        ForgetManagers();
        ForgetFacilities();
        // a league the data keeps as several competitions becomes one before anything reads it,
        // the club you chose moving with its clubs
        MergeSourceLeagues();
        // more than half the world's clubs come with too few players to field a side, so they
        // bring their own youth through before a ball is kicked: the boys in their own academy
        // first (CareerGame.Academy), and only then anybody made up (CareerGame.Youth)
        PromoteToFillSquads(SeasonCalendar.Start(season ?? (DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1)));
        FillThinSquads(SeasonCalendar.Start(season ?? (DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1)));
        // how the season before really ended, and who really won what: the first season's places
        // are handed out from it (CareerGame.RealPast), and the clubs it relegated are paid their
        // parachutes from the first season's money
        RecordRealPast(season ?? (DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1));
        // and every club of the world gets the money it earns and the bills it pays (docs/economy.md)
        PlanFinances(SeasonCalendar.Start(season ?? (DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1)));
        var competitionId = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @clubId", new { clubId })
                            ?? throw new ArgumentException("that club plays in no league; choose a club in a league");
        var today = DateTime.Today;
        var year = season ?? (today.Month >= 7 ? today.Year : today.Year - 1);
        // The world begins on 1 January (docs/real-past.md). The calendar-year countries (Brazil,
        // Norway) start their season then, with the real one before it behind them; the July-to-June
        // world has finished its season — how it really ended is taken as it is — and plays nothing
        // until its next one in the summer. A career at a calendar-year club begins that day; one at
        // any other club on 1 July, with the world's January to June played on the way in, every
        // competition of it left where it stands that day (BeginSeason). The world's year is
        // 2026/27 either way: January to June are the start of it.
        var worldBegins = new DateOnly(year, 1, 1);
        var start = CalendarYearLeague(competitionId) ? worldBegins : SeasonCalendar.Start(year);
        var s = seed ?? Random.Shared.Next();

        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO career (id, manager_name, club_id, competition_id, season, game_date, seed, board_confidence, reputation, formation, started_at)
            VALUES (1, @name, @clubId, @competitionId, @year, @date, @s, @confidence, 40, @formation, @date)
            """, new { name = managerName.Trim(), clubId, competitionId, year, date = Iso(start), s, confidence = Board.StartConfidence, formation = Formations.Default }, tx);
        tx.Commit();
        SetWorldBegan(worldBegins);
        // the boys of 15 and 16 the world file leaves out of every academy (docs/youth.md)
        StartingAcademies(start);
        // every other club gets the manager its squad suits, and plays his shape until it stops
        // working (docs/managers.md)
        _conn.Execute("DELETE FROM career_shape");
        AssignStyles(start);

        // every country with players enough gets a side of its own, before a day is played
        EnsureNationalTeams();
        // and what each of them is to keep: its size today (CareerGame.NationIntake)
        RecordNationSizes();
        var squads = Squads(competitionId, start);
        if (squads.Count < 2)
        {
            _conn.Execute("DELETE FROM career");
            throw new InvalidOperationException("that league has fewer than two clubs with players");
        }
        BeginFirstJob(Require(), start);
        BeginSeason(year, squads, first: true, opens: start);
        // and the contract you start on, read by the board you have just met (CareerGame.Contract)
        EnsureContract(Require(), start, ReadContractLength(Require(), Require().ClubId, start, first: true).Seasons);
        // and every other club and country a man in its dugout, with the style it was given
        // (CareerGame.ManagerPeople)
        CreateManagers(start);
        // the club's sponsors are the new manager's to choose: what it had signed before you came
        // is torn up and three companies put a proposal for each slot on your desk
        _conn.Execute("DELETE FROM career_sponsor WHERE club_id = @clubId", new { clubId });
        OpenSponsorTalks(start, year, newManager: true);
        RefreshCommercial(clubId);
        // the coaching team your club has always had, and the men out of work you can hire
        EnsureStaffAt(clubId, start);
        FillStaffMarket(start);
        // and the side begins in the shape the club played, the one its players know (CareerGame.MatchDay)
        AutoPick(ShapeOf(clubId));
        // and every club's facilities, from where it stands now that the strengths are known (CareerGame.Facilities)
        _conn.Execute("DELETE FROM club_facility");
        ForgetFacilities();
        WarmFacilities();
        // and every club's way in the market, from its real squad (CareerGame.ClubWays)
        FillClubWays(start);
        return Info();
    }

    /// <summary>Ends the career: its fixtures, messages, contracts and history go; the world (with its transfers and growth) stays.</summary>
    public void End()
    {
        ForgetManagers();
        ForgetYourSeasonMarks();
        using var tx = _conn.BeginTransaction();
        foreach (var table in new[] { "fixture_goal", "player_match", "match_event", "career_award", "player_state", "game_link_player", "fixture", "career_lineup", "career_match_lineup", "message", "shortlist", "transfer", "transfer_offer", "career_bid_was", "career_bid_round", "career_leak", "career_deal_terms", "career_deal_clause", "career_circled", "career_clause_paid", "contract",
                                       "player_growth", "career_season", "career_club", "career_strength", "career_cup_entry", "career_cup_tie", "career_league_final", "career_cup_won",
                                       "career_cont_entry", "career_cont_match", "career_cont_drawn", "career_cont_won", "career_cont_place", "career_cont_prize",
                                       "career_phase_carry", "career_national_squad", "career_national_cap", "career_nation_rating", "career_nation_rating_season", "career_competition_season",
                                       "career_vacancy", "career_job_offer", "career_job", "career_manager_contract",
                                       "career_international", "career_shape", "career_style", "career_manager", "career_manager_spell", "career_nation_size",
                                       "career_friendlies", "career_friendly_offer", "career_set_pieces", "career_drill",
                                       "club_facility", "player_learning", "career_facility", "career_ground", "career" })
            _conn.Execute($"DELETE FROM {table}", transaction: tx);
        // the countries themselves are rows of the club table the career made; they go with it
        _conn.Execute("DELETE FROM club WHERE kind = @kind", new { kind = Schemas.ClubKindNation }, tx);
        tx.Commit();
    }

    /// <summary>The season's fixtures, club money and the board's targets, and the messages that go with them.</summary>
    /// <param name="opens">
    /// The career's first day, when it is not the season's 1 July: 1 January for a career at a
    /// calendar-year club, whose league starts its season then.
    /// </param>
    void BeginSeason(int season, Dictionary<long, List<SquadPlayer>> squads, bool first, DateOnly? opens = null)
    {
        var c = Require();
        var rng = Seeded.Rng(c.Seed, 2, season);
        // your league's season may already be laid out: when its country settled, every league of
        // that country was given its next one. Laying it out again would double every fixture.
        // A calendar-year league of yours is not laid out by the career's year at all after the
        // first: its country lays out its next season the day it settles the last one, as every
        // other country does (CareerGame.YourSeason). Laid out here in July, it was a season whose
        // first three months were already behind it, with nobody to play them.
        var already = (!first && OnCountryYear(c)) || _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @id",
            new { season, id = c.CompetitionId }) > 0;
        // your own league is laid out the way its structure file says, like every other league of
        // the world; only a league no file describes falls back to a plain double round robin
        var fixtures = YourLeagueFixtures(season, squads.Keys.ToList(), rng)
                       ?? FixtureGenerator.DoubleRoundRobin(squads.Keys.ToList(), season, rng, ClosedDays())
                           .Select(f => ((string?)null, f)).ToList();
        var date = opens ?? SeasonCalendar.Start(season);
        EnsurePeople(squads, season, SeasonCalendar.Start(season));
        var bills = squads.ToDictionary(s => s.Key, s => WageBill(s.Key, s.Value));
        using var tx = _conn.BeginTransaction();
        // the FIFA ranking as the season just gone ended, before the new one moves it
        if (!first)
            _conn.Execute("""
                INSERT OR IGNORE INTO career_nation_rating_season (season, club_id, points, played)
                SELECT @last, club_id, points, played FROM career_nation_rating
                """, new { last = season - 1 }, tx);
        if (!already)
            _conn.Execute("""
                INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, phase)
                VALUES (@season, @competitionId, @Round, @date, @Home, @Away, @phase)
                """, fixtures.Select(x => new
                {
                    season, competitionId = c.CompetitionId, x.Fixture.Round, date = Iso(x.Fixture.Date),
                    x.Fixture.Home, x.Fixture.Away, phase = x.Phase,
                }), tx);
        // your own league keeps a season of its own too, like every other league of the world
        if (WorldLeagues().FirstOrDefault(l => l.CompetitionId == c.CompetitionId) is { } mine)
            OpenCompetitionSeason(mine, season, tx);
        // the budgets are not set here: every club of the world has already been given next
        // season's, on 30 June, out of what it earned over the season just gone (PlanFinances).
        // A club with nothing on its row at all is one the career has only now reached, so it is
        // given a season's money of its own rather than left with none.
        foreach (var (club, squad) in squads)
        {
            var value = squad.Sum(p => Economy.Value(p.Level, p.Age));
            _conn.Execute("""
                INSERT INTO career_club (club_id, balance, transfer_budget, wage_budget, wage_bill, running_cost)
                VALUES (@club, @balance, @transfer, @wage, @bill, @running) ON CONFLICT(club_id) DO NOTHING
                """, new
                {
                    club, balance = Economy.Round(bills[club] * (double)OpeningWeeksOfWages), transfer = Economy.Round(value * 0.15),
                    wage = Economy.Round(bills[club] * 1.15), bill = bills[club], running = Sim.ClubFinance.Running(bills[club]),
                }, tx);
        }
        _conn.Execute("UPDATE career SET season = @season, game_date = @date WHERE id = 1", new { season, date = Iso(date) }, tx);
        // yellow cards start again each season; bans carry over
        // (a calendar-year country's clubs are half way through theirs: theirs go on 1 January)
        _turningCalendarYear = false;
        try { _conn.Execute($"UPDATE player_state SET yellows = 0 WHERE player_id IN (SELECT id FROM player WHERE {TurningSql("club_id")})", transaction: tx); }
        finally { _turningCalendarYear = null; }
        StoreStrengths(season, tx);
        BeginWorldSeason(season, tx);
        BeginCupSeason(season, tx);
        tx.Commit();
        // the season's first day is the career's date now, and the days that follow are played
        // from the day after it: the world's matches of that first day are played here, or a
        // league with a round on 1 July (Brazil's, mid-way through its year) would never finish.
        //
        // And the world may have been playing for months already. A country that runs its season
        // over the calendar year opens long before the career's own year turns — an Argentine
        // third tier kicks off in March — so the days from its first match up to this one are
        // played through too. Left out, such a league is for ever a matchday short of finished,
        // and a league written out in stages never reaches the stage after its first.
        var opened = _conn.ExecuteScalar<string?>(
            "SELECT min(date) FROM fixture WHERE season = @season AND home_goals IS NULL", new { season });
        // a cup can open before the first league match of its country, and is caught up from there
        var from = opened is { Length: > 0 } ? DateOnly.Parse(opened) : date;
        if (EarliestCupDay(season) is { } cupDay && cupDay < from) from = cupDay;
        // a career's first season is played from the world's first day, 1 January: the
        // calendar-year countries' competitions that start before their leagues do (a Libertadores
        // qualifying round in February) are the world's too
        if (first && WorldBegan() is { } began && began < from) from = began;
        // On a career's first day that includes your own league: a calendar-year league is half
        // played by 1 July, your club's matches with the rest, and you take it over where it stands
        // (CareerGame.MidSeason re-bases what the board asks of you from that table).
        var arriving = _beforeYouArrived;
        _beforeYouArrived = first || arriving;
        try
        {
            for (var d = from; d < date; d = d.AddDays(1))
                PlayWorldMatches(d, season);
        }
        finally { _beforeYouArrived = arriving; }
        // a round drawn on the way in (August's cup ties, drawn in the spring) has your club's tie
        // in it as the world's: it is yours to play, as it is for a manager who arrives later
        if (first && !arriving) ClaimDrawnTies(c.ClubId, date);
        PlayWorldMatches(date, season);

        var clubName = ClubName(c.ClubId);
        var league = _conn.ExecuteScalar<string>("SELECT name FROM competition WHERE id = @id", new { id = c.CompetitionId });
        if (!Managing(c))
        {
            Send(date, "news", $"The {SeasonCalendar.Label(season)} season begins",
                $"A new season starts without you. {OpenJobCount()} jobs are open around the world.");
            return;
        }
        if (first)
            Send(date, "board", $"Welcome to {clubName}",
                $"The board welcomes {c.ManagerName} as the new manager of {clubName}. Your first league match is on {FirstLeagueMatchLeft(c, YourSeason(c))}.",
                data: JobCard("appointed", c.ClubId));
        // what the board wants of you, written down once rather than worked out again every time
        // a screen asks for it (docs/objectives.md). A calendar-year league of yours is half way
        // through its season in July: the board asked on 1 January, and asks again next January.
        if (!OnCountryYear(c)) AnnounceYourSeason(Require(), date, season);
        Send(date, "news", "The summer transfer window is open", "You can sign players until 1 September.");
    }

    // ---- the state ----

    public CareerInfo Info()
    {
        var c = Current;
        if (c == null) return new CareerInfo(false);
        // a career started before contracts existed gets them (and potentials) the first time it's opened
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM contract") == 0) GiveContracts(c);
        // a career started before clubs earned money gets its first season's figures now, rather
        // than waiting until 30 June with nothing coming in and no wages going out (docs/economy.md)
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_club WHERE tv_income > 0") == 0) PlanFinances(c.Date);
        // and one started before there were any staff gets the coaching team its club has always
        // had, and a market to hire from (docs/training-and-staff.md)
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM staff") == 0)
        {
            if (Managing(c)) EnsureStaffAt(c.ClubId, c.Date);
            FillStaffMarket(c.Date);
        }
        // and staff taken on at the old world-wide rates are paid as their club pays
        RepriceStaff();
        // and a country's money brought down to what its football really pays, before the most any
        // one man there is paid is read off its books
        RescaleCountryMoney();
        CapContracts();
        // and each European night paid before nights were kept by competition, written down
        RecordPastNightsOnce();
        // and nobody in a senior squad paid under the least a professional is (Pay.LeastBase)
        FloorContractsOnce();
        // and sponsorship from before there were three slots is moved onto the three
        MoveToThreeSponsorSlots();
        // and a save from before managers were chosen to suit their squads gets them now
        // (docs/managers.md)
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_style") == 0) AssignStyles(c.Date);
        // and one from before managers were people gets its men now, each with the style his club had
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_manager") == 0) CreateManagers(c.Date);
        // a save an older build moved into its club's new division early belongs to the league it
        // is still playing; put it back before anything is shown
        RepairCareerLeague();
        // and a country taken after its stage was drawn gets the matches it was left to the world
        SyncCountryNights();
        SyncCountryFriendlies();
        // and two matches one team was drawn on the same day, by a build before draws looked at each other's days
        SpreadDrawnClashes();
        c = Require();
        var names = _conn.QuerySingle<(string Club, string Competition, string? Nation)>("""
            SELECT cl.name, co.name, n.name FROM club cl, competition co LEFT JOIN nation n ON n.id = co.nation_id
            WHERE cl.id = @club AND co.id = @competition
            """, new { club = c.ClubId, competition = c.CompetitionId });
        var unread = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM message WHERE read = 0");
        // a career started before B teams were one club with their first team gets its B team's
        // contracts and potentials the first time it is opened (CareerGame.Family)
        if (Managing(c) && MyClub(c) is { } mine && LowerSides(mine).Count > 0 && _conn.ExecuteScalar<long>("""
                SELECT count(*) FROM player p LEFT JOIN contract k ON k.player_id = p.id
                WHERE p.club_id IN (SELECT id FROM club WHERE parent_club_id = @mine) AND k.player_id IS NULL
                """, new { mine }) > 0)
            EnsurePeople(new() { [mine] = Squad(mine, c.Date) }, c.SeasonYear, c.Date);
        var position = Table().FirstOrDefault(r => r.Yours)?.Position;
        // your B team, the one the Team and Season screens can show beside the first team (CareerGame.Family)
        var reserve = Managing(c) ? MySidesBelow().FirstOrDefault() : null;
        return new CareerInfo(true, c.ManagerName, c.ClubId, names.Club, c.CompetitionId, names.Competition, names.Nation, c.GameDate,
            YourSeasonLabel(c, YourSeason(c)), unread, SeasonCalendar.Window(c.Date), (int)c.BoardConfidence, SeasonOverForNow(c), position,
            Managing(c), Arrives() is { } arrives ? Iso(arrives) : null,
            c.NationClubId, c.NationClubId is { } nation ? ClubName(nation) : null, FriendliesToChoose(c),
            reserve?.Id, reserve?.Name, reserve?.YouPlay ?? false);
    }

    /// <summary>Contracts for a running career that has none, with wage budgets that fit them.</summary>
    void GiveContracts(Row c)
    {
        var squads = Squads(c.CompetitionId, c.Date);
        EnsurePeople(squads, c.SeasonYear, c.Date);
        var bills = squads.Select(s => (Club: s.Key, Bill: WageBill(s.Key, s.Value))).ToList();
        using var tx = _conn.BeginTransaction();
        foreach (var (club, bill) in bills)
            _conn.Execute("UPDATE career_club SET wage_budget = max(wage_budget, @wage) WHERE club_id = @club", new { club, wage = Economy.Round(bill * 1.15) }, tx);
        tx.Commit();
    }

    // your league settling writes the career_season row; the career's own year closes later,
    // once nothing of yours is left to play anywhere
    /// <remarks>
    /// A season you spent between jobs has no row of yours to close (SettleYourSeason writes none,
    /// and the manager's record lists only the seasons he managed): it is over once the career has
    /// reached its last day.
    /// </remarks>
    bool YearOver(Row c) =>
        c.Date >= SeasonCalendar.End(c.SeasonYear) && YearClosed(c)
        // a save from before the year was marked closed on its own: its season's row says so
        || _conn.ExecuteScalar<long>("SELECT count(*) FROM career_season WHERE season = @s AND closed_on IS NOT NULL AND left_on IS NULL",
            new { s = c.Season }) > 0 && !OnCountryYear(c)
        || !Managing(c) && c.Date >= SeasonCalendar.End(c.SeasonYear) && !OnCountryYear(c);

    /// <summary>"Summer window" → "summer window", in the middle of a sentence; a month keeps its capital.</summary>
    static string InSentence(string label) =>
        label.StartsWith("January", StringComparison.Ordinal) ? label : label.ToLowerInvariant();

    public HomeView Home()
    {
        var c = Require();
        // between jobs you have no matches, no board and no money: your old club goes on playing
        // without you, its games are no more yours than any other club's, and its books are not
        // yours to read (CareerGame.Jobs, MyClub)
        var mine = MyClub(c);
        // a club's matches are its league's and the cup ties and European nights it plays itself:
        // a European qualifier in July comes before the league begins, and is the next match
        // and the country you manage beside it plays its qualifiers and tournaments on your fixture
        // list too: on its match day the next match is the country's — a friendly as much as a
        // qualifier, though a friendly is played from the national team's screen. The matches it
        // played before it was yours are only results, and not yours.
        var clubs = mine is { } at ? Fixtures(at).Concat(YourCupFixtures(at)) : [];
        var country = c.NationClubId != null ? NationFixtures().Where(f => f.Id > 0 || f.Id <= -FriendlyIds) : [];
        var fixtures = clubs.Concat(country).GroupBy(f => f.Id).Select(g => g.First())
            .OrderBy(f => f.Date, StringComparer.Ordinal).ThenBy(f => f.Id).ToList();
        var next = fixtures.FirstOrDefault(f => f.HomeGoals == null);
        // the last match read whole is a fixture's: a friendly keeps only its score
        var lastPlayed = fixtures.LastOrDefault(f => f.HomeGoals != null && f.Id > 0);
        // the whole league: Overview draws all of it, and the next opponent's place and the pace
        // lines on Fixtures are read off it, wherever those clubs stand
        var shown = Table();
        return new HomeView(Info(), next, lastPlayed == null ? null : Match(lastPlayed.Id),
            // the form line is competitive matches only: a pre-season friendly is no result
            fixtures.Where(f => f.HomeGoals != null && f.Kind != Friendly).TakeLast(5).Reverse().ToList(), shown, Inbox().Take(5).ToList(),
            mine is null ? null : BoardOf(c), mine is { } club ? Finance(club) : null);
    }

    // ---- time ----

    /// <summary>
    /// Moves on to the next matchday, playing every other match on it. It stops on a day with
    /// your match, which you then play in FL26 (and enter the score) or simulate.
    /// </summary>
    public ContinueResult Continue() => Continue(null, null);

    /// <summary>
    /// Continue, one day at a time: it goes through the next day only, and says when that is all
    /// that stopped it (<see cref="ContinueResult.More"/>), so the calendar can show each day as it
    /// is done. Called until More is false, it stops where Continue stops: your match day, news
    /// worth stopping for, the end of the season.
    /// </summary>
    public ContinueResult ContinueStep() => Continue(null, Require().Date.AddDays(1));

    /// <param name="budget">How long it may work before it stops between two days and answers,
    /// so a long run can be shown day by day as it goes.</param>
    /// <param name="until">A day it goes no further than, though the next matchday is later.</param>
    ContinueResult Continue(TimeSpan? budget, DateOnly? until)
    {
        var c = Require();
        // a career waiting for its first job plays the world's days up to it and nothing else
        if (Arrives() is { } arrive) return ToArrival(c, arrive, budget, until);
        // your season ended since the career last moved — your last match played on its own
        // screen — and that is the thing to show before another day goes by
        // — with its message, so the screen puts the season's card in front of you as it does when
        // the season ends in the middle of a run, not only a line at the bottom of the screen
        if (SeasonToReport() is { } ended) return new ContinueResult(c.GameDate, "season-end", 0, ended, News: SeasonMessage());
        // The world's year turns on 1 July inside the day loop, without stopping (Days, TurnTheYear).
        // A career sitting on 30 June with its year written up begins the next here and goes on.
        if (YearOver(c))
        {
            var mark = LastMessage();
            BeginNextYear();
            c = Require();
            // the board's expectations for a season starting today are worth stopping on
            if (RaisedSince(mark) is { Count: > 0 } raised)
                return Reached(c.GameDate, 0, raised, "The new season begins");
        }
        EnsureNationalTeamsOnce();
        EnsureCompetitionSeasonsOnce(c.SeasonYear);
        RepairOverrunningStagesOnce();
        // a friendly arranged in the next season's name before 1 July is put in its own day's (CareerGame.Friendlies)
        MendFriendlies(c);
        // a match of yours that is due and not played — today's, or a cup tie drawn while the
        // career went by — is the next thing to happen, whatever else is in the calendar
        if (MatchWaiting(0, []) is { } waiting) return waiting;

        // a league whose last regular match has just been played splits now, so the groups it
        // splits into are there to be found among what is left of the season
        StagesDue(c.SeasonYear);

        // the next day something of yours is on: a league match, or a cup tie of your own
        var next = _conn.ExecuteScalar<string?>("""
            SELECT min(date) FROM fixture
            WHERE season IN @s AND home_goals IS NULL
              AND (competition_id = @mine OR home_club_id IN @sides OR away_club_id IN @sides)
            """, new { s = MySeasons(c), mine = c.CompetitionId, sides = MySides(c) });
        // a window of your country's falls in the middle of the club season, and its matches are
        // days of yours too
        if (NextInternational(c) is { } mine_ && (next == null || string.CompareOrdinal(mine_.Date, next) < 0))
            next = mine_.Date;
        if (next == null)
        {
            // nothing of yours is laid out: the world plays on — through the turn of its year on
            // 1 July, which lays out your next season — until something of yours comes up. It is
            // done a few seconds at a time, so the career answers while it works instead of
            // appearing to have died. The calendar has no end of its own to stop at.
            var horizon = until ?? c.Date.AddYears(1);
            var world = Days(c.Date, horizon, budget ?? TimeSpan.FromSeconds(4));
            if (MatchWaiting(world.Played, world.Raised) is { } drawn) return drawn;
            return WithSeasonEnd(Reached(Iso(world.Day), world.Played, world.Raised, $"{world.Played} matches played")
                with { More = until != null && world.Raised.Count == 0 && !Due(Require(), world.Day) });
        }

        var day = DateOnly.ParseExact(next, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        // the days before your match day, or only those up to the day asked for
        var stopAt = until is { } stop && stop < day ? stop : day;
        var upTo = Days(c.Date, stopAt, budget);
        // the days stopped short of your match day — a contract running out, a tie of yours drawn
        // — so the career stops there too rather than running on past what you were told; or it
        // reached the day it was asked to stop at, and there is more of the same Continue to come
        if (upTo.Day < day)
        {
            // a tie of yours drawn on the day it is played — a cup round, a continental qualifier —
            // stopped the days on its own day: that is your match day, and the stop opens it, with
            // whatever else the day raised, rather than leaving it for one more Continue
            if (MatchWaiting(upTo.Played, upTo.Raised) is { } drawn) return drawn;
            return WithSeasonEnd(Reached(Iso(upTo.Day), upTo.Played, upTo.Raised, $"{upTo.Played} matches played")
                with { More = upTo.Raised.Count == 0 && upTo.Day == stopAt && !Due(Require(), upTo.Day) });
        }
        // the days may have turned the world's year on the way
        c = Require();
        // the match day's own news — a bid, the board, the press — is told with the day, as any
        // other day's is: it used to be dropped here, so a stop on a match day said only how many
        // matches were played and the board's or the press's question went by unseen
        var beforePlay = LastMessage();
        var played = PlayDay(day, MyClub(c) ?? 0);
        // your own league's matches are played here rather than by the world's day, so the day it
        // finishes is settled here too — a league ends its season on its own last match day
        RecordLeaguesFinishedOn(day, c.SeasonYear);
        StagesDue(c.SeasonYear);
        // a cup round is drawn on the day it is played, so a tie of yours can appear on a day
        // the career has just gone through: anything of yours up to here is still to be played
        var mineToday = _conn.ExecuteScalar<long?>("""
            SELECT id FROM fixture WHERE date <= @next AND home_goals IS NULL
              AND (home_club_id IN @sides OR away_club_id IN @sides)
            ORDER BY date, (home_club_id IN @lower OR away_club_id IN @lower), id LIMIT 1
            """, new { next, sides = MySides(c), lower = YourLowerSides(c) });
        var raisedToday = upTo.Raised.Concat(RaisedSince(beforePlay)).DistinctBy(m => m.Id).ToList();
        if (mineToday != null)
        {
            var news = Reached(next, played, raisedToday, "");
            return new ContinueResult(next, "match", played, "Match day: play your match in FL26, or simulate it",
                news.Alerts, Fixture: mineToday, News: news.News);
        }
        if (MatchWaiting(played, raisedToday) is { } international) return international;
        // a day of your league without a match of yours — a club without you in it, a career
        // between jobs still following its old league — is not a stop: the run goes on through it
        return WithSeasonEnd(Reached(next, played, raisedToday, $"{played} matches played")
            with { More = until != null && raisedToday.Count == 0 });
    }

    /// <summary>
    /// A match of yours that is due and not played — today's, or a tie drawn on the day it is
    /// played while the career went through it — or your country's, as the place the career stops,
    /// carrying the news the days raised on the way. Null when nothing of yours is waiting.
    /// </summary>
    ContinueResult? MatchWaiting(int played, IReadOnlyList<MessageView> raised)
    {
        var c = Require();
        var news = Reached(c.GameDate, played, raised, "");
        var waiting = _conn.Rows<(long Id, string Home, string Away, string Date)>("""
            SELECT f.id, h.name, a.name, f.date FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE f.season IN @s AND f.home_goals IS NULL AND f.date <= @date
              AND (f.home_club_id IN @sides OR f.away_club_id IN @sides)
            ORDER BY f.date, (f.home_club_id IN @lower OR f.away_club_id IN @lower), f.id
            """, new { s = MySeasons(c), date = c.GameDate, sides = MySides(c), lower = YourLowerSides(c) }).FirstOrDefault();
        if (waiting.Id != 0)
            return new ContinueResult(waiting.Date, "match", played, $"{waiting.Home} v {waiting.Away}: play it in FL26 and enter the score, or simulate it",
                                      news.Alerts, Fixture: waiting.Id, News: news.News);
        // your country's match, which the world has left for you
        if (NextInternational(c) is { } international && string.CompareOrdinal(international.Date, c.GameDate) <= 0)
            return new ContinueResult(international.Date, "international", played,
                $"{international.Home} v {international.Away}: your country plays today", news.Alerts, News: news.News);
        return null;
    }

    /// <summary>
    /// How far the calendar got, and why it stopped there: the news of the day it reached when
    /// there was any, and the warnings among that news so the screen can put them in front of
    /// you. With nothing raised it is an ordinary day and the plain line is what it says.
    /// </summary>
    static ContinueResult Reached(string date, int played, IReadOnlyList<MessageView> raised, string plain)
    {
        if (raised.Count == 0) return new ContinueResult(date, "day", played, plain);
        var alerts = raised.Where(m => m.Importance == Importance.Alert).ToList();
        // the warnings lead, because they are the reason you were stopped; the rest follow in the
        // order they happened. A day can raise several, and naming only one is how the other gets
        // missed, so the line says all of them up to a point and counts the remainder.
        var order = alerts.Concat(raised.Where(m => m.Importance != Importance.Alert)).ToList();
        var shown = order.Take(3).ToList();
        var text = string.Join(" · ", shown.Select(m => m.Subject));
        if (order.Count > shown.Count) text += $" — and {order.Count - shown.Count} more";
        // and everything it stopped for, warnings first, for the screen to put in front of you
        return new ContinueResult(date, "news", played, text, alerts, News: order);
    }

    /// <summary>
    /// Runs the career on to a day you choose, playing your own matches as it goes. It stops
    /// early for anything that wants a decision — a contract about to run out, the end of your
    /// season — and for its own time budget, so a long jump answers in pieces rather than
    /// appearing to hang. Call it again with the same date to carry on.
    /// </summary>
    /// <param name="budget">How long one call may work before it answers; a short one lets the
    /// calendar show each day done as it is done. Ten seconds when none is given.</param>
    /// <param name="leaveTheDay">Stop on the day itself with a match of yours on it still to play —
    /// the world's others that day played — rather than simulating it too. The calendar's "until
    /// this day" asks for this: the day you pick is the match you want to play.</param>
    public ContinueResult SimulateTo(string date, TimeSpan? budget = null, bool leaveTheDay = false)
    {
        var c = Require();
        var to = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : throw new ArgumentException("give the day to run to as yyyy-MM-dd");
        if (to <= c.Date) throw new ArgumentException($"{date} is not after today ({Iso(c.Date)})");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var played = 0;
        var last = new ContinueResult(Iso(c.Date), "day", 0, "nothing happened");
        while (true)
        {
            var now = Require();
            if (now.Date >= to) return last with { Simulated = played, Text = $"{played} of your matches played; it is {Iso(now.Date)}" };
            var r = Continue(budget, to);
            played += r.Simulated;
            last = r;
            // asked to leave the day: a match of yours on it is left for you to play (or simulate)
            // from its own screen, the world's others that day already played
            if (leaveTheDay && r.Stopped is "match" or "international" && r.Date == Iso(to))
                return r with { Simulated = played };
            // your match is the thing you asked to be simulated, so it is, and time goes on
            if (r.Stopped == "match")
            {
                if (NextToPlay(MySides(now)) is not { } fixtureId) return r;
                Simulate(fixtureId);
                played++;
                continue;
            }
            if (r.Stopped == "international")
            {
                if (NextInternational(now) is not { } match) return r;
                SimulateInternational(match.Id);
                played++;
                continue;
            }
            // a season ending is a report, not a wall: the next call begins the one after it and
            // the run carries on, so being run to a day in August from June is one call, not two
            if (r.Stopped is "season-end" or "season")
            {
                if (clock.Elapsed > (budget ?? TimeSpan.FromSeconds(10)))
                    return r with { Simulated = played, Text = $"{played} of your matches played; it is {r.Date}" };
                continue;
            }
            // a contract running out is still something to stop on
            if (r.Stopped != "day") return r;
            if (clock.Elapsed > (budget ?? TimeSpan.FromSeconds(10)))
                return r with { Simulated = played, Text = $"{played} of your matches played; it is {r.Date}" };
        }
    }

    /// <summary>
    /// Everything that happens on the days after <paramref name="from"/> up to <paramref name="to"/>,
    /// and the day it reached. Every match of those days is played by the match engine, a world of
    /// them at a time, so a month of football is minutes of work; given a <paramref name="budget"/>
    /// it stops at the end of the first day that runs past it and the caller comes back for the rest.
    /// </summary>
    (DateOnly Day, int Played, IReadOnlyList<MessageView> Raised) Days(DateOnly from, DateOnly to, TimeSpan? budget = null)
    {
        var c = Require();
        var clock = budget == null ? null : System.Diagnostics.Stopwatch.StartNew();
        var played = 0;
        for (var d = from.AddDays(1); d <= to; d = d.AddDays(1))
        {
            // where the day's own news begins, so what it raises can be told from what came before
            var mark = LastMessage();
            // 1 July: the world's year turns here, as one more day of the calendar rather than a
            // wall in front of it. It stops only if it has something to say — a board's
            // expectations for a season starting today — and a calendar-year league of yours,
            // half way through its season, goes straight on through it.
            if (d == SeasonCalendar.Start(c.SeasonYear + 1) && !_beforeYouArrived)
            {
                _conn.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date = Iso(d.AddDays(-1)) });
                // the 1st of July is a 1st of the month like any other for the players of June: a
                // calendar-year league plays through it, and the leagues abroad read the month from
                // marks taken on the 1st, so one skipped would make August's cover two months
                PlayerOfTheMonth(d);
                TurnTheYear();
                // and the parts of your fees that fall due today, off the season's new budget (CareerGame.DealClauses)
                DealClauses(d);
                c = Require();
                var turned = RaisedSince(mark);
                if (turned.Count > 0 || Due(c, d)) return (d, played, turned);
                continue;
            }
            var window = SeasonCalendar.Window(d);
            // the deals agreed out of a window move the day one opens, before anybody trades (CareerGame.Agreed)
            CompleteAgreed(d);
            // a window's news comes on its first day and on deadline day, its last, as in real life:
            // the window shuts that evening, so the day itself is still yours to do deals
            if (window != null && window != SeasonCalendar.Window(d.AddDays(-1)))
            {
                Send(d, "news", $"The {InSentence(window)} is open", "Clubs can sign players again.",
                    importance: Importance.Stop);
                // and the money a board promised you when you took the job is found, or not (CareerGame.JobPromises)
                KeepJobPromises(d);
                // and every club's budget as it stands, to judge its window by (CareerGame.Collapses)
                KeepWindowBudgets();
            }
            if (window != null && window != SeasonCalendar.Window(d.AddDays(1)))
                Send(d, "news", $"Deadline day: the {InSentence(window)} closes tonight",
                    "Today is the last day to sign players until the next window.", importance: Importance.Stop);
            played += PlayWorldMatches(d, c.SeasonYear);
            // and what the rest of the world did with its Saturday (docs/world-news.md)
            WorldNewsFor(d);
            // the clubs you told about each other, and what a leak brought, before any bid lapses (CareerGame.Bidding)
            BidRounds(d);
            LeaksHeard(d);
            ExpireOffers(d);
            // and a bid or a loan request of yours on its last day is put to you again (CareerGame.AnswersDue)
            RemindAnswersDue(d);
            Recover(d);
            // a scouting trip is days of the calendar, not a button: the men who are due back
            // report today (docs/scouting.md)
            ScoutsReport(d);
            if (d.DayOfWeek == DayOfWeek.Monday)
            {
                // the world's clubs put their men where they will play: the young outside the best
                // twenty down to the B team, a short first team filled from it (CareerGame.Family)
                FamilyMoves(d);
                PayWeekly();
                // and where that leaves your own books, kept week by week for the finances screen
                KeepFinanceWeek(d);
                TrainingInjuries(d);
                // and a week of being played, or not (docs/dressing-room.md)
                SettleMorale(d);
                // and the managers whose shape is not working try another (docs/managers.md)
                ReviewShapes(d, c.Season);
                // and a week on the training ground in the shape you play (CareerGame.MatchDay)
                if (MyClub(c) is { } drilling) DrilledInTraining(drilling, c.Formation, d);
                // and where the table leaves the supporters, read weekly like everything else
                if (MyClub(c) is { } supported) FansAfterWeek(supported);
                // and what you said that had to come true, then the week's questions: a reporter,
                // the board, one of your players — whoever the week gave something to ask
                // (docs/conversations.md)
                JudgePledges(d);
                // and a promise of yours the facts have turned against is put back to you, before
                // the week's other questions (docs/news-and-stories.md)
                StandByQuestions(d);
                ConversationsFor(d);
                // and what the board insists on, the money it held back until you sold, and once half
                // the league is played its second look at the league ask (docs/board.md)
                WatchDemands(d);
                ReleaseWaitingAsks(d);
                HalfwayReview(d);
                // and a man of yours whose contract is running down, with bigger clubs able to take him
                ClubsCircling(d);
                // and one you were warned about, in his last six months, may agree to join them
                AgreeElsewhere(d);
                if (window != null)
                {
                    // the clubs talk to the men whose deals are running down before anybody is
                    // bought or sold, so a man who will not sign is on the market the same week
                    // (CareerGame.Renewals)
                    RenewalTalks(d);
                    // and the players every other club has put up for sale are priced and come up
                    // (CareerGame.Listing)
                    ListingWeek(d);
                    Market(d);
                }
                // the paper: the week's rumours and storylines, the game of the week, and the
                // edition made of all of it (docs/news-and-stories.md)
                if (!_beforeYouArrived) PaperWeek(d);
            }
            // the rest of the world does its business on its own days: each country two weekdays and
            // deadline day, and from 1 May and 1 December deals agreed for the window to come
            // (CareerGame.WindowPlan)
            if (MarketOpen(d)) WorldMarket(d);
            if (d.DayOfWeek == DayOfWeek.Thursday && !_beforeYouArrived) MidweekEdition(d);
            // a loan of yours with an option to buy, a month from its end: the question is put (CareerGame.LoanOptions)
            OptionsDue(d);
            if (d.Day == 1)
            {
                // a month without the club's own young players on the pitch, where the board said not to
                WatchYouthMonth(d);
                // the deals with a review in them are looked at against where the club stands,
                // before the month's money is paid out of them (docs/sponsorship.md)
                ReviewSponsorsMonthly(d);
                PayMonthly();
                // money taken beyond the season's plan, shared out by your rule before the month's
                // report says where the budgets stand (CareerGame.MoneyRule)
                ShareWindfall(d);
                // and last month's crowd, read back by your assistant (CareerGame.CrowdReport)
                CrowdReport(d);
                // and the works on the ground paid for, and a stand opened on its day (CareerGame.Facilities)
                FacilityMonth(d);
                GroundMonth(d);
                // and what your players are learning on the training ground (CareerGame.Learning)
                LearnMonth(d);
                // and the new owners' money in and out (CareerGame.Takeovers)
                OwnersMonth(d);
                if (MyClub(c) is { } at) MonthlyReport(d, at);
                // and the B team coach's read of his young men (CareerGame.Family)
                if (!_beforeYouArrived) CoachesRead(d);
                PlayerOfTheMonth(d);
                // the month just gone, in the manager's diary (CareerGame.Diary)
                if (!_beforeYouArrived) WriteDiary(d);
            }
            // the spring day the veterans say the season is their last (CareerGame.Stories)
            if (d is { Month: 4, Day: 1 }) AnnounceRetirements(d);
            // the world's awards of the year (CareerGame.BallonDor)
            BallonDorDay(d);
            if (d is { Month: 1, Day: 1 })
            {
                NewYear(d);
                // a calendar-year league of yours begins its season with the year (CareerGame.YourSeason)
                OpenYourCountrySeason(d);
            }
            // a career begun on 1 January reaches a 30 June that ends a season it never played for
            // the July-to-June clubs: their squads are already next season's, so it has no summer
            if (d is { Month: 6, Day: 30 } && d >= SeasonCalendar.Start(c.SeasonYear)) Summer(d);
            // and 31 December is the same day for the clubs of the calendar-year countries
            if (d is { Month: 12, Day: 31 }) ClubsSeasonEnd(d, calendarYear: true, world: false);
            // A cup tie or a play-off round of yours is drawn on the day it is played, so one can
            // appear on a day the world is going through. The rest of its round waits on it: the
            // next round is only drawn once every tie of this one is decided. So the world stops
            // here and gives the match back to you, rather than running on past the days that
            // round would have been drawn on and leaving the knockout stuck for the season.
            // whatever a reserve side took or spent today is its first team's (CareerGame.Family)
            SweepFamilies();
            // a job falling open, a club making up its mind about you, an offer put to you
            JobsDay(d, c.SeasonYear);
            // and a contract of yours about to run out, which is a warning rather than news
            WarnAboutContracts(d);
            // a sponsor's slot still empty on the 1st: last month's offers go and new companies
            // make theirs (docs/sponsorship.md)
            RenewSponsorOffers(d);
            // a club that asked for one of your players on loan and got no answer
            ExpireLoanRequests(d);
            // an objective becomes askable on the day its competition does: the day you are drawn
            // into Europe, or the day your league splits into groups and the old place stops
            // meaning anything (docs/objectives.md). It leaves at once when nothing is missing.
            EnsureObjectives(c, d);
            // the clubs asking for a pre-season friendly, a few weeks before the first match that
            // counts, and the assistant's pick taken for you if the first date comes unanswered
            PreSeasonFriendlies(c, d);
            // a campaign of your country's that has just finished — a qualifying group, a finals
            // tournament — is written up the day it is over (CareerGame.NationReputation.cs)
            SettleNationalCampaigns(d);
            // and what the other side says to an offer of yours, on the day it said it would (CareerGame.Replies)
            AnswersComing(d);
            // and a man of yours whose release clause was paid says whether he goes (CareerGame.ContractExtras)
            ClauseAnswers(d);
            // what your deals still owe: a part of a fee due, an add-on reached (CareerGame.DealClauses)
            DealClauses(d);

            // What today raised is what decides whether the calendar goes on. There is no list of
            // special days here any more: a message says for itself whether it is worth stopping
            // for (Send, Importance), so a job offer, a window opening, your club going up or
            // down and a contract running out all stop the career on the day they happened —
            // where they can be acted on — instead of being found in the inbox a month later.
            // the last day of the world's year: what its seasons ended in is written up tonight,
            // and the next year begins tomorrow (the turn above). Between jobs the year is the
            // only season you have, and its end is where the calendar stops for it.
            var idleYearEnded = false;
            if (d == SeasonCalendar.End(c.SeasonYear) && !_beforeYouArrived && !YearClosed(c))
            {
                _conn.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date = Iso(d) });
                idleYearEnded = !Managing(c);
                FinishSeason();
                if (idleYearEnded) _idleYearEnded = $"The {SeasonCalendar.Label(c.SeasonYear)} season is over around the world.";
            }
            var raised = RaisedSince(mark);
            if (raised.Count > 0 || Due(c, d) || idleYearEnded
                // a day is never left half-played: the budget is only looked at between days
                || (clock != null && budget is { } limit && clock.Elapsed > limit && d < to))
            {
                _conn.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date = Iso(d) });
                return (d, played, raised);
            }
        }
        _conn.Execute("UPDATE career SET game_date = @date WHERE id = 1", new { date = Iso(to) });
        return (to, played, []);
    }

    /// <summary>The football the world plays on a day: its leagues, cups, play-offs and the rest.</summary>
    int PlayWorldMatches(DateOnly d, int season)
    {
        var played = PlayWorldDay(d);
        // a league that has just finished writes its final table now rather than at the end
        RecordLeaguesFinishedOn(d, season);
        StagesDue(season, d);
        played += PlayCupDay(d);
        played += PlaySuperCupDay(d);
        played += PlayPlayoffDay(d);
        played += PlayTitleDay(d);
        // what was drawn for today is played, and whatever round that decided is drawn for its own
        // day — the next round is known as soon as the one before it is over (CareerGame.Draws)
        played += PlayTiesDueOn(d);
        DrawAhead(d);
        played += PlayContinentalDay(d);
        // a cup or European run is judged the day it ends, not at the write-up
        JudgeLateObjectives(d);
        // and what the cup ties settled today pay (CareerGame.CupMoney)
        PayCupMoney();
        played += PlayNationalCupDay(d);
        ArrangeFriendliesAhead(d);
        played += PlayInternationalDay(d);
        // an edition won today takes the general folder's version of itself, now the day is done
        RefreshWon(d);
        // and a competition not started takes an edit made to the general folder since yesterday
        RefreshUpcoming(d);
        return played;
    }

    /// <summary>The first league match of the season still left for you to play.</summary>
    string? FirstLeagueMatchLeft(Row c, int season) => _conn.ExecuteScalar<string?>("""
        SELECT min(date) FROM fixture
        WHERE season = @season AND competition_id = @id AND home_goals IS NULL
          AND (home_club_id = @club OR away_club_id = @club)
        """, new { season, id = c.CompetitionId, club = c.ClubId });

    /// <summary>A match of yours that the world has reached and you have not played.</summary>
    bool Due(Row c, DateOnly d) => InternationalDue(c, d) || _conn.ExecuteScalar<long>(
        "SELECT count(*) FROM fixture WHERE season IN @season AND home_goals IS NULL AND date <= @day " +
        "AND (home_club_id IN @sides OR away_club_id IN @sides)",
        new { season = MySeasons(c), day = Iso(d), sides = MySides(c) }) > 0;

    /// <summary>
    /// The sides whose matches are yours to play: your club, and the country you manage. A career
    /// between club jobs has only its country; one with neither has a list of nobody, which no
    /// match can belong to.
    /// </summary>
    internal List<long> MySides(Row c)
    {
        var sides = new List<long>();
        if (Managing(c)) sides.Add(c.ClubId);
        if (c.NationClubId is { } team) sides.Add(team);
        // and your reserve sides whose matches you play yourself (CareerGame.Family)
        if (Managing(c)) sides.AddRange(SidesYouPlay(c));
        return sides.Count == 0 ? [0] : sides;
    }

    void MonthlyReport(DateOnly d, long club)
    {
        var f = Finance(club);
        var taken = f.Season.Gate + f.Season.Tv + f.Season.Commercial + f.Season.Prize + f.Season.TransfersIn;
        var spent = f.Season.Wages + f.Season.Running + f.Season.TransfersOut;
        Send(d, "finance", $"Finances for {d.AddDays(-1).ToString("MMMM", CultureInfo.InvariantCulture)}",
            $"Balance €{Money(f.Balance)}. This season you have taken €{Money(f.Season.Gate + f.Season.Tv + f.Season.Commercial + f.Season.Prize + f.Season.TransfersIn)} " +
            $"and spent €{Money(f.Season.Wages + f.Season.Running + f.Season.TransfersOut)}. " +
            $"Wages €{Money(f.WageBill)} a week of a €{Money(f.WageBudget)} budget. Transfer budget €{Money(f.TransferBudget)}.",
            data: new { card = "finance", month = d.AddDays(-1).ToString("MMMM", CultureInfo.InvariantCulture), balance = f.Balance,
                        taken, spent, wages = f.WageBill, wageBudget = f.WageBudget, transferBudget = f.TransferBudget });
    }

    /// <summary>The final table, the board's verdict and the season's record.</summary>
    /// <summary>
    /// Your own league's season is over: where you finished, what the board makes of it, and the
    /// season's awards. It happens on the day your league plays its last match, so it is written
    /// once and read afterwards — the career's year ending is no longer what causes it.
    /// </summary>
    internal string SettleYourSeason(DateOnly day, long? competitionId = null, int? of = null)
    {
        var c = Require();
        // the season of your league, which for a calendar-year league is its own year, not the career's
        var ys = of ?? YourSeason(c);
        // between jobs there is no season of yours to write up, whatever your old league did
        if (!Managing(c)) return "";
        // the season of the club you are at: a club you left during it has a row of its own
        var had = _conn.ExecuteScalar<string?>(
            "SELECT summary FROM career_season WHERE season = @s AND club_id = @club AND left_on IS NULL", new { s = ys, club = c.ClubId });
        if (had != null) return had;
        // the league you PLAYED that season, which is not always the one you are in now: a club
        // promoted in June belongs to its new division before its old season has been written up
        var played = competitionId ?? _conn.ExecuteScalar<long?>("""
            SELECT competition_id FROM fixture
            WHERE season = @s AND competition_id IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            GROUP BY competition_id ORDER BY count(*) DESC LIMIT 1
            """, new { s = ys, club = c.ClubId }) ?? c.CompetitionId;
        var table = Table(played, season: ys);
        var mine = table.FirstOrDefault(r => r.ClubId == c.ClubId);
        // you played no match in it at all (a career begun after its last matchday): there is no
        // season of yours to write up, and the career goes on to the next one
        if (mine == null) return "";
        // where a season ends in groups you are judged in the one you ended in, and on your place
        // in it: finishing 9th of twelve means one thing in a championship group and another in a
        // relegation group, and the board of a club in the second was never asking for the first.
        var group = mine.Group is { Length: > 0 } ? table.Where(r => r.Group == mine.Group).ToList() : table;
        var place = group.FindIndex(r => r.ClubId == c.ClubId) + 1;
        // the objective is read back as the board wrote it, not worked out again here: that is the
        // whole point of writing it down. Where the league split the board asked again at the
        // time, so the row waiting here is already the group's one (docs/objectives.md).
        EnsureObjectives(c, c.Date);
        var judgedNow = JudgeObjectives(c, c.Date, ys, place);
        var asked = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND kind = '{ObjectiveKinds.League}'
              AND outcome IS NOT '{ObjectiveOutcomes.Superseded}'
            ORDER BY id DESC LIMIT 1
            """, new { season = ys, club = c.ClubId }).FirstOrDefault();
        var squads = Squads(played, c.Date);
        var rank = StrengthRanks(squads).GetValueOrDefault(c.ClubId, table.Count);
        // a season played before objectives were written down still has to be judged somehow
        var (target, text) = asked != null
            ? ((int)asked.Target, asked.Text)
            : Board.Expectation(group.Count < table.Count ? Math.Max(1, rank - (table.Count - group.Count)) : rank, group.Count);
        // and a season is judged by what became of the club before anything else: going up is
        // every board's best season and going down its worst, whatever the table says
        var move = Moves(ys).FirstOrDefault(x => x.ClubId == c.ClubId);
        var confidence = (int)Math.Clamp(
            c.BoardConfidence + (move != null ? (move.Up ? 20 : -20) : (target - place) * 4), 0, 100);
        var champion = group[0];
        var verdict = move != null
            ? move.Up ? $"The board is delighted: you went up to {move.To}." : $"The board is dismayed: you went down to {move.To}."
            : place <= target ? "The board is happy: you met their target." : "The board is disappointed: you missed their target.";
        var where = mine.Group is { Length: > 0 } ending ? $" of the {ending}" : "";
        // and the cups and Europe have their own answers, which move the board a little
        var (beyond, afterCups) = ObjectiveVerdict(c, ys, confidence, judgedNow);
        confidence = afterCups;
        var summary = $"{champion.Club} are champions with {champion.Points} points. "
                    + $"You finished {Ordinal(place)}{where} with {mine.Points} points; the target was: {text}. {verdict}{beyond}";
        _conn.Execute("""
            INSERT INTO career_season (season, club_id, competition_id, position, points, board_confidence, summary)
            VALUES (@s, @club, @competition, @position, @points, @confidence, @summary)
            ON CONFLICT (season, club_id) DO UPDATE SET competition_id = excluded.competition_id, position = excluded.position,
                points = excluded.points, board_confidence = excluded.board_confidence, summary = excluded.summary,
                left_on = NULL, why = NULL, played = NULL
            """, new { s = ys, club = c.ClubId, competition = played, position = place, points = mine.Points, confidence, summary });
        // and the world's own opinion of you, which is not the board's: who knows you better for
        // this season, and what it has made you known for (CareerGame.Standing)
        var changed = ChangedSince(c, day.AddYears(-1).AddDays(1));
        if (changed.Count > 0)
        {
            summary += " " + string.Join(" ", changed);
            _conn.Execute("UPDATE career_season SET summary = @summary WHERE season = @s AND club_id = @club",
                new { summary, s = ys, club = c.ClubId });
        }
        BoardTo(day, confidence, move != null ? (move.Up ? $"Promoted to {move.To}" : $"Relegated to {move.To}") : $"The season: finished {Ordinal(place)}",
            $"the target was: {LowerFirst(text)}. {verdict}");
        // and your contract, read with how the season went: an offer, a wait settled, or the
        // relegation clause (CareerGame.Contract)
        ContractVerdict(c, day, met: move is { Up: true } || (move == null && place <= target), relegated: move is { Up: false }, promoted: move is { Up: true });
        SeasonAwards(c);
        // and what you said about where you would finish, judged here and shown on this screen
        // (CareerGame.Pledges), so the board's word on it comes after what it is about
        var pledges = SettleSeasonPledges(c, day, ys);
        if (pledges.Count > 0)
        {
            summary += " " + string.Join(" ", pledges.Select(p =>
                $"You {(p.Kept ? "kept" : "broke")} your word to {(p.To == Audience.Fans ? "the supporters" : "the board")}: {p.Detail}."));
            _conn.Execute("UPDATE career_season SET summary = @summary WHERE season = @s AND club_id = @club",
                new { summary, s = ys, club = c.ClubId });
            confidence = (int)Require().BoardConfidence;
        }
        // the end of your season is where the calendar stops for it, whatever day the world is on
        Send(day, "board", $"The {YourSeasonLabel(c, ys)} season is over", summary, importance: Importance.Stop,
            data: new
            {
                card = "season", label = YourSeasonLabel(c, ys), place, of = group.Count, group = mine.Group, points = mine.Points,
                // what the season review is opened with (CareerGame.SeasonReview)
                season = ys, clubId = c.ClubId,
                won = mine.Won, drawn = mine.Drawn, lost = mine.Lost, goalsFor = mine.GoalsFor, goalsAgainst = mine.GoalsAgainst,
                target, targetText = text, champion = CardClubOf(champion.ClubId), championPoints = champion.Points,
                move = move is { } mv ? (object)new { up = mv.Up, to = mv.To } : null, verdict,
                confidence, confidenceWas = (int)c.BoardConfidence,
                objectives = Objectives(ys).Select(o => new { name = o.Name, text = o.Text, outcome = o.Outcome, result = o.ResultText }).ToList(),
                pledges = pledges.Select(p => new { to = p.To, detail = p.Detail, kept = p.Kept, reactions = p.Reactions }).ToList(),
            });
        return summary;
    }

    string FinishSeason()
    {
        var c = Require();
        // a calendar-year league of yours is half way through its season when the career's year
        // turns: nothing of yours is written up, the world's year is, and your season goes on
        if (OnCountryYear(c))
        {
            RecordSeasonResults(c.SeasonYear);
            CloseYear(c);
            return $"The {SeasonCalendar.Label(c.SeasonYear)} year is over around the world. "
                   + $"Your {YourSeasonLabel(c, YourSeason(c))} season goes on.";
        }
        // your league has usually settled already, on its own last match day; this is the summary
        // it wrote then. A league still playing when the career's year ran out settles here.
        var summary = SettleYourSeason(c.Date);
        RecordSeasonResults(c.SeasonYear);
        _conn.Execute("UPDATE career_season SET closed_on = @day WHERE season = @s AND left_on IS NULL", new { day = Iso(c.Date), s = c.Season });
        CloseYear(c);
        return summary;
    }

    /// <summary>The world's next year, with the clubs now in their leagues: the turn of 1 July (TurnTheYear).</summary>
    void BeginNextYear()
    {
        var c = Require();
        if (!YearOver(c)) throw new InvalidOperationException("the season isn't over yet");
        var season = c.SeasonYear + 1;
        // the clubs that went up and down change divisions before the new season is laid out, and
        // your own career follows your club if it moved
        ApplyMoves(c.SeasonYear);
        // the turn of the year: the cups and confederation competitions not being played take the
        // general folder's version of themselves, and what the career has never had comes in — a
        // country's files, and its leagues, clubs and players (CareerGame.StructureRefresh, WorldSync)
        RefreshIdle(SeasonCalendar.Start(season));
        SyncWithWorld(SeasonCalendar.Start(season), null);
        // the career follows its club now, not when the club moved: until this moment the career
        // still belonged to the league it had just played
        _conn.Execute(
            "UPDATE career SET competition_id = (SELECT competition_id FROM club WHERE id = career.club_id) WHERE id = 1");
        var move = Moves(c.SeasonYear).FirstOrDefault(m => m.ClubId == c.ClubId);
        var after = Require();
        var squads = Squads(after.CompetitionId, SeasonCalendar.Start(season));
        if (Managing(after) && !squads.ContainsKey(after.ClubId))
            throw new InvalidOperationException("your club is no longer in the career's league");
        BeginSeason(season, squads, first: false);
        // what the season just gone did to the sponsorship deals, now that the new one is laid
        // out and the money has been worked out against it (docs/sponsorship.md): a change of
        // division moves the deals with a clause in them; a league finish is the monthly
        // review's business, and that starts again from where you finished
        var now = Require();
        if (move != null) TellAboutDivisionClauses(now, now.Date, move.Up);
        // the deals with a review are looked at against where the club finished, for the season ahead
        ReviewSponsorsAfterSeason(now.Date);
        // and the slots that fell empty with the season are put to you now, for this one: any
        // offers still open from the old season go, and the new season's companies make theirs
        _conn.Execute("DELETE FROM career_sponsor_offer WHERE club_id = @club", new { club = now.ClubId });
        OpenSponsorTalks(now.Date, season);
        return;
    }

    // ---- messages ----

    /// <summary>
    /// How much a message matters, which is the whole of what the calendar stops for. A career
    /// that only wrote news to the inbox let a month go by with a contract running out in it, so
    /// every message now says what it is worth and the day loop reads that and nothing else
    /// (docs/manager-market.md, CareerGame.Days).
    /// </summary>
    public static class Importance
    {
        /// <summary>The inbox, and no more: the calendar goes straight past it.</summary>
        public const string Normal = "normal";

        /// <summary>Big enough that the calendar stops on the day it happened and says what it was.</summary>
        public const string Stop = "stop";

        /// <summary>
        /// A warning there is no missing: the calendar stops, and the screen puts it in front of
        /// you rather than leaving it to be found in the inbox. For what wants an answer before
        /// it lapses — a bid, a job offer, a contract running out — and for bad news about your
        /// own job or squad.
        /// </summary>
        public const string Alert = "alert";
    }

    const string MessageColumns =
        "id AS Id, date AS Date, kind AS Kind, subject AS Subject, body AS Body, read AS Read, " +
        "link_kind AS LinkKind, link_id AS LinkId, importance AS Importance, data AS Data";

    static readonly System.Text.Json.JsonSerializerOptions CardJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <param name="read">Filed as already read: news worth keeping in the inbox but not worth
    /// counting as something you have still to look at.</param>
    /// <param name="data">The figures behind the text, kept as they were on the day, for the inbox
    /// to draw a card from (<see cref="MessageView.Data"/>). An object with a <c>card</c> field.</param>
    internal void Send(DateOnly date, string kind, string subject, string body, string? linkKind = null, long? linkId = null,
                       string importance = Importance.Normal, bool read = false, object? data = null) =>
        _conn.Execute("""
            INSERT INTO message (date, kind, subject, body, link_kind, link_id, importance, read, data)
            VALUES (@date, @kind, @subject, @body, @linkKind, @linkId, @importance, @read, @data)
            """, new { date = Iso(date), kind, subject, body, linkKind, linkId, importance, read = read ? 1 : 0,
                       data = data == null ? null : System.Text.Json.JsonSerializer.Serialize(data, CardJson) });

    public List<MessageView> Inbox() => Messages($"SELECT {MessageColumns} FROM message ORDER BY date DESC, id DESC LIMIT 500");

    List<MessageView> Messages(string sql, object? args = null) => _conn.Rows<MessageRow>(sql, args)
        .Select(m => new MessageView(m.Id, m.Date, m.Kind, m.Subject, m.Body, m.Read != 0, m.LinkKind, m.LinkId, m.Importance,
            CardOf(m.Data)))
        .ToList();

    /// <summary>A message's figures, read back; a payload that no longer parses is a message with only text.</summary>
    static System.Text.Json.JsonElement? CardOf(string? data)
    {
        if (string.IsNullOrEmpty(data)) return null;
        try { return System.Text.Json.JsonDocument.Parse(data).RootElement.Clone(); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    sealed record MessageRow(long Id, string Date, string Kind, string Subject, string Body, long Read, string? LinkKind, long? LinkId,
                             string Importance, string? Data);

    /// <summary>The last message written, so a day can be asked what it raised of its own.</summary>
    long LastMessage() => _conn.ExecuteScalar<long>("SELECT coalesce(max(id), 0) FROM message");

    /// <summary>Everything worth stopping for that was written after <paramref name="mark"/>, oldest first.</summary>
    List<MessageView> RaisedSince(long mark) => Messages(
        $"SELECT {MessageColumns} FROM message WHERE id > @mark AND importance <> @normal ORDER BY id",
        new { mark, normal = Importance.Normal });

    /// <summary>
    /// The warnings the screen still has to show: every <see cref="Importance.Alert"/> message
    /// that has not been seen. The career answers this after anything that moves time on, so a
    /// warning raised while the world was playing is put in front of you wherever you were.
    /// A bid or an offer that has since been answered or has lapsed is no longer a warning, so
    /// it is left to the inbox.
    /// </summary>
    public List<MessageView> Alerts() => Messages($"""
        SELECT {MessageColumns} FROM message m
        WHERE importance = @alert AND read = 0
          AND NOT (kind = 'offer' AND link_kind = 'player'
                   AND NOT EXISTS (SELECT 1 FROM transfer_offer o WHERE o.player_id = m.link_id AND o.status = 'pending')
                   AND NOT EXISTS (SELECT 1 FROM career_loan_request r WHERE r.player_id = m.link_id AND r.status = 'open'))
          AND NOT (kind = 'job' AND link_kind = 'job'
                   AND NOT EXISTS (SELECT 1 FROM career_job_offer j WHERE j.id = m.link_id AND j.status = 'open'))
        ORDER BY date, id
        """, new { alert = Importance.Alert });

    /// <summary>The message that closed your latest season (CareerGame.YourSeason), when there is one.</summary>
    List<MessageView> SeasonMessage() => Messages($"""
        SELECT {MessageColumns} FROM message m
        WHERE kind = 'board' AND json_extract(data, '$.card') = 'season'
        ORDER BY date DESC, id DESC LIMIT 1
        """);

    /// <summary>Marks warnings as seen, once the screen has shown them.</summary>
    public void MarkSeen(IReadOnlyList<long> ids)
    {
        if (ids.Count > 0) _conn.Execute("UPDATE message SET read = 1 WHERE id IN @ids", new { ids });
    }

    public void MarkRead(long id) => _conn.Execute("UPDATE message SET read = 1 WHERE id = @id", new { id });

    public void MarkAllRead() => _conn.Execute("UPDATE message SET read = 1");

    // ---- helpers ----

    string ClubName(long id) => _conn.ExecuteScalar<string>("SELECT name FROM club WHERE id = @id", new { id }) ?? "?";

    /// <summary>€12.5m, €850k, €4,000.</summary>
    public static string Money(long v) => Math.Abs(v) switch
    {
        >= 1_000_000 => (v / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + "m",
        >= 10_000 => (v / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k",
        _ => v.ToString("N0", CultureInfo.InvariantCulture),
    };

    static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
