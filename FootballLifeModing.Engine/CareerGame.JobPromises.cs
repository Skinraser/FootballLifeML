using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Taking a job: what the board will ask of you, and what it promises (docs/board.md, part 5).
//
// Before you sign, a club shows you what its first season's board will ask — the league place in its
// own words, and the other asks it is the kind of board to make — and you can ask it for promises: money
// for your first window, more for wages, time to build. How much it agrees to depends on how much it
// wants you (how far ahead of the other names on its list you are) and what it is like. The contract
// itself — wage, length, clauses — is the contracts plan's (docs/manager-contracts.md); these are the
// screens after its clauses and before you sign.
//
// A promise the board breaks — money it could not find when the window opened — lets you walk out
// without it costing your name, and holds its confidence in you up for a while.
public sealed partial class CareerGame
{
    public static class JobPromiseKinds
    {
        public const string Budget = "budget", Wages = "wages", Time = "time";
    }

    /// <summary>How long after a promise is broken the board will not sack you, nor a walk-out count against you.</summary>
    const int BrokenPromiseShelter = 90;

    internal sealed record BoardPromiseRow(long Id, long ClubId, long? OfferId, long? Season, string Kind, long Amount, string Status,
                                      string SetOn, string? ClosedOn, string Text, string? Note);

    const string PromiseColumns = """
        SELECT id AS Id, club_id AS ClubId, offer_id AS OfferId, season AS Season, kind AS Kind, amount AS Amount,
               status AS Status, set_on AS SetOn, closed_on AS ClosedOn, text AS Text, note AS Note FROM career_board_promise
        """;

    /// <summary>What a club's board will ask of you and what you may ask of it, for a club job on the table.</summary>
    public JobTermsView JobTerms(long offerId)
    {
        var c = Require();
        var o = OpenClubOffer(offerId);
        var club = o.ClubId;
        var day = c.Date;
        var competition = o.CompetitionId ?? throw new InvalidOperationException("that club plays in no league");
        EnsureBooksFor(club, competition, day);
        var squads = Squads(competition, day);
        var clubs = Math.Max(2, squads.Count);
        var rank = squads.Count > 1 ? StrengthRanks(squads).GetValueOrDefault(club, clubs) : 1;
        var (league, _, text, why) = LeagueTarget(competition, rank, clubs);
        var b = BoardCharacterToday(c, club, day);
        var started = SeasonCalendar.Window(day) == null && _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE competition_id = @competition AND home_goals IS NOT NULL
              AND (home_club_id = @club OR away_club_id = @club) AND season = (SELECT max(season) FROM fixture WHERE competition_id = @competition)
            """, new { competition, club }) > 0;

        var asks = new List<JobAskView>
        {
            new(league, ObjectiveWeights.Must, text, started
                ? $"{why} A season already running is asked of from the table on the day you arrive."
                : why),
            new("The books", WeightFor(ObjectiveKinds.Finance, b) ?? ObjectiveWeights.Should,
                "What the season does to the bank", "Put money back, break even, or lose no more than a figure, from where the bank stands."),
            new("The cups", WeightFor(ObjectiveKinds.Cup, b) ?? ObjectiveWeights.Should,
                "A round to reach in each cup", "Read from the draw, as each cup's field is known."),
        };
        var f = Finance(club);
        var income = Math.Max(1, SeasonIncome(club, f));
        if (b.Develops >= 0.45)
            asks.Add(new("Young players", b.Develops >= 0.75 ? ObjectiveWeights.Must : ObjectiveWeights.Should,
                "Minutes for the club's own young players", "The academy's boys and the ones who came for nothing, 21 or under."));
        if (b.Develops >= 0.5 && b.Careful >= 0.4)
            asks.Add(new("Sales", ObjectiveWeights.Should, "Money from sales", "About a tenth of a season's income in fees received."));
        if (b.Local >= 0.6)
            asks.Add(new("Home players", b.Local >= 0.8 ? ObjectiveWeights.Must : ObjectiveWeights.Should,
                "A share of the minutes for players from the club's own country", "Last season's share, less a little."));
        if (RivalOf(club) is { } rival && squads.Count > 1
            && Math.Abs(StrengthRanks(squads).GetValueOrDefault(rival, 99) - rank) <= 4)
            asks.Add(new("The derby", ObjectiveWeights.Should, $"Finish above {ClubName(rival)}", "Judged on the final table."));
        if (b.Careful >= 0.7 && f.WageBill * 52 > income * 0.6)
            asks.Add(new("The wage bill", ObjectiveWeights.Should, "Keep the wage bill down", "A little over what it is today."));

        var insists = new List<string>();
        if (b.Develops >= 0.6) insists.Add("Not a month without the club's young players on the pitch");
        if (f.Balance < 0 || b.Careful >= 0.85) insists.Add("Sell before you buy");
        if (b.Careful >= 0.6) insists.Add("Nobody paid above the club's scale");
        if (b.Local >= 0.5 || b.Develops >= 0.5) insists.Add("Don't sell the club's own best player");

        var asked = PromisesFor(offerId);
        var (points, read) = Goodwill(c, o, b);
        var options = PromiseOptions(c, club, f, income).Select(p =>
        {
            var had = asked.FirstOrDefault(a => a.Kind == p.Kind);
            return new JobPromiseOption(p.Kind, p.Text, p.Amount, had?.Status, had?.Note);
        }).ToList();
        return new JobTermsView(offerId, club, ClubName(club), league, asks, insists, options, read, JobContract(c, o), ReleaseRefused(c, c.Date));
    }

    /// <summary>
    /// The books of a club in a league the career has not kept them for yet, set up the way taking the
    /// job would set them up (CareerGame.Jobs), so what its board can promise is read from real money
    /// rather than from nothing. Both steps leave what is already there alone.
    /// </summary>
    void EnsureBooksFor(long club, long competition, DateOnly day)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_club WHERE club_id = @club", new { club }) > 0) return;
        var squads = Squads(competition, day);
        if (!squads.ContainsKey(club)) return;
        EnsurePeople(squads, Require().SeasonYear, day);
        EnsureFinances(squads, day);
    }

    JobOfferRow OpenClubOffer(long offerId)
    {
        var o = JobOffer(offerId) ?? throw new InvalidOperationException("no such offer");
        if (o.Status != "open" || o.Kind != "approach") throw new InvalidOperationException("that offer is no longer open");
        if (o.Job == "nation") throw new InvalidOperationException("a country makes no promises about money");
        return o;
    }

    List<BoardPromiseRow> PromisesFor(long offerId) =>
        _conn.Rows<BoardPromiseRow>($"{PromiseColumns} WHERE offer_id = @offerId ORDER BY id", new { offerId }).ToList();

    sealed record PromiseOffer(string Kind, string Text, long Amount, int Cost);

    List<PromiseOffer> PromiseOptions(Row c, long club, FinanceView f, long income)
    {
        var budget = Economy.Round(Math.Max(f.TransferBudget * 0.25, income * 0.03));
        var wages = Economy.Round(Math.Max(f.WageBudget, f.WageBill) * 0.1);
        return
        [
            new(JobPromiseKinds.Budget, $"€{Money(budget)} more to spend in your first window", budget, 1),
            new(JobPromiseKinds.Wages, $"€{Money(wages)} a week more for wages from your first window", wages, 1),
            new(JobPromiseKinds.Time, "Time to build: no sacking in your first season", 0, 1),
        ];
    }

    /// <summary>
    /// How much the club will agree to: more the further ahead of its other names you are, one more
    /// for a backed board, one less for a careful one; and your assistant's read of it, in words.
    /// </summary>
    (int Points, string Read) Goodwill(Row c, JobOfferRow o, BoardCharacter b)
    {
        var margin = Vacancy(o.ClubId) is { } v ? Weigh(c, CaseFor(c), v, c.Date).Margin : 0;
        var points = Math.Clamp(1 + margin / 6, 0, 3) + (b.Backed >= 0.5 ? 1 : 0) - (b.Careful >= 0.6 ? 1 : 0);
        var read = margin >= 12 ? "They want you, and badly. Ask for what you need."
            : margin >= 6 ? "You are ahead of the others they have talked to. There is room to ask for something."
            : margin >= 0 ? "It's close between you and the others. Ask for one thing, not three."
            : "You are not the name they wanted most. I wouldn't push.";
        return (Math.Max(0, points), read);
    }

    /// <summary>Asks a club for a promise before you sign. It agrees or it does not; asking again changes nothing.</summary>
    public JobTermsView AskJobPromise(long offerId, string kind)
    {
        var c = Require();
        var o = OpenClubOffer(offerId);
        var club = o.ClubId;
        if (o.CompetitionId is { } league) EnsureBooksFor(club, league, c.Date);
        var f = Finance(club);
        var income = Math.Max(1, SeasonIncome(club, f));
        var offer = PromiseOptions(c, club, f, income).FirstOrDefault(p => p.Kind == kind)
                    ?? throw new InvalidOperationException("ask for money, wages or time");
        var asked = PromisesFor(offerId);
        if (asked.Any(a => a.Kind == kind)) throw new InvalidOperationException("you have asked that already");
        var b = BoardCharacterToday(c, club, c.Date);
        var (points, _) = Goodwill(c, o, b);
        var spent = asked.Where(a => a.Status == "pending").Sum(_ => 1);
        string status, note;
        if (kind == JobPromiseKinds.Time && b.Hungry >= 0.6)
            (status, note) = ("refused", "A club like this one does not promise anybody time. The season is the season.");
        else if (kind != JobPromiseKinds.Time && Math.Max(0, f.Balance - f.WageBill * 9) < (kind == JobPromiseKinds.Wages ? offer.Amount * 52 : offer.Amount))
            (status, note) = ("refused", "The money is not there to promise. The board would rather say so now.");
        else if (spent + offer.Cost > points)
            (status, note) = ("refused", spent == 0
                ? "The board will not make promises to get you. The job is the job."
                : "The board has promised what it is going to promise.");
        else
            (status, note) = ("pending", kind switch
            {
                JobPromiseKinds.Time => "Agreed. Your first season is yours to build in.",
                _ => b.Careful >= 0.6 ? "Agreed, if the bank allows it when the window opens." : "Agreed.",
            });
        _conn.Execute("""
            INSERT INTO career_board_promise (club_id, offer_id, kind, amount, status, set_on, text, note)
            VALUES (@club, @offerId, @kind, @amount, @status, @day, @text, @note)
            """, new { club, offerId, kind, amount = offer.Amount, status, day = Iso(c.Date), text = offer.Text, note });
        return JobTerms(offerId);
    }

    /// <summary>
    /// The promises agreed for an offer become the board's word the day you take the job: money for
    /// the first window (paid now if one is open), and time for the season you walk into.
    /// </summary>
    void PromisesOnJoining(Row c, JobOfferRow o, DateOnly day)
    {
        var season = YourSeason(Require(), day);
        // what another club promised you is nothing to this one
        _conn.Execute("UPDATE career_board_promise SET status = 'lapsed', closed_on = @day WHERE status = 'agreed' AND club_id <> @club",
            new { club = o.ClubId, day = Iso(day) });
        _conn.Execute("UPDATE career_board_promise SET status = 'agreed', season = @season WHERE offer_id = @id AND status = 'pending'",
            new { id = o.Id, season });
        if (SeasonCalendar.Window(day) != null) KeepJobPromises(day);
    }

    /// <summary>
    /// The first day of a window: the money promised when you took the job is found, or it is not.
    /// A promise the bank cannot keep is broken, and the board knows it.
    /// </summary>
    internal void KeepJobPromises(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var due = _conn.Rows<BoardPromiseRow>($"""
            {PromiseColumns} WHERE club_id = @club AND status = 'agreed' AND kind IN ('{JobPromiseKinds.Budget}', '{JobPromiseKinds.Wages}')
            """, new { club = c.ClubId });
        foreach (var p in due)
        {
            var f = Finance(c.ClubId);
            var spare = Math.Max(0, f.Balance - f.WageBill * 9);
            var cost = p.Kind == JobPromiseKinds.Wages ? p.Amount * 52 : p.Amount;
            if (spare >= cost)
            {
                Grant(c.ClubId, p.Kind == JobPromiseKinds.Wages ? BoardAskKinds.Wage : BoardAskKinds.Transfer, p.Amount);
                _conn.Execute("UPDATE career_board_promise SET status = 'kept', closed_on = @day, note = 'Kept when the window opened.' WHERE id = @id",
                    new { id = p.Id, day = Iso(day) });
                Send(day, "board", "The board has kept its word", $"As promised when you took the job: {LowerFirst(p.Text)}.", importance: Importance.Normal);
                continue;
            }
            BreakPromise(c, p, day, $"€{Money(cost)} was promised; the bank had €{Money(spare)} to spare.");
        }
    }

    void BreakPromise(Row c, BoardPromiseRow p, DateOnly day, string why)
    {
        _conn.Execute("UPDATE career_board_promise SET status = 'broken', closed_on = @day, note = @why WHERE id = @id",
            new { id = p.Id, day = Iso(day), why });
        BoardBy(day, 5, "The board broke its word to you", why);
        Send(day, "board", "The board has broken its word",
            $"When you took the job the board promised {LowerFirst(p.Text)}. {why} It knows what it owes you: for the next three months "
            + "you can walk out without it counting against your name, and it will not sack you.",
            importance: Importance.Stop);
    }

    /// <summary>A promise of time still running at your club, or one the board broke lately: no sacking.</summary>
    internal bool Sheltered(Row c, DateOnly day)
    {
        var season = YourSeason(c, day);
        return _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM career_board_promise WHERE club_id = @club AND (
                (kind = '{JobPromiseKinds.Time}' AND status = 'agreed' AND season = @season)
                OR (status = 'broken' AND closed_on >= @since))
            """, new { club = c.ClubId, season, since = Iso(day.AddDays(-BrokenPromiseShelter)) }) > 0;
    }

    /// <summary>Whether the board broke its word to you lately, so walking out costs your name nothing.</summary>
    internal bool BoardBrokeItsWord(Row c, DateOnly day) => _conn.ExecuteScalar<long>("""
        SELECT count(*) FROM career_board_promise WHERE club_id = @club AND status = 'broken' AND closed_on >= @since
        """, new { club = c.ClubId, since = Iso(day.AddDays(-BrokenPromiseShelter)) }) > 0;

    /// <summary>At the season's write-up: the time you were given has run, and was kept.</summary>
    void KeepTimePromises(Row c, DateOnly day, int season) => _conn.Execute($"""
        UPDATE career_board_promise SET status = 'kept', closed_on = @day
        WHERE club_id = @club AND kind = '{JobPromiseKinds.Time}' AND status = 'agreed' AND season = @season
        """, new { club = c.ClubId, season, day = Iso(day) });
}

/// <summary>A club job's board before you sign: what it will ask, what it insists on, and the promises you may ask for.</summary>
/// <param name="Read">Your assistant's read of how much the club wants you, in words.</param>
public sealed record JobTermsView(long OfferId, long ClubId, string Club, string League, IReadOnlyList<JobAskView> Asks,
                                  IReadOnlyList<string> Insists, IReadOnlyList<JobPromiseOption> Promises, string Read,
                                  JobContractView? Contract = null, string? Blocked = null);

/// <summary>An ask the board will make in your first season, how hard it will press it, and in what words.</summary>
public sealed record JobAskView(string Name, string Weight, string Text, string Detail);

/// <summary>A promise you may ask for, and once asked whether the board agreed (pending until you sign) or refused, with its words.</summary>
public sealed record JobPromiseOption(string Kind, string Text, long Amount, string? Status, string? Said);
