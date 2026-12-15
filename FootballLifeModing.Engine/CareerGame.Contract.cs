using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Your contract (docs/manager-contracts.md). No wage for now: a contract is how long it runs, how it
// ends, and the board's stance on renewing it.
//
//   length     One to four seasons from the board and the situation, never a fixed number; you may
//              answer any offer with a length of your own, one to five, inside a range the board has.
//   stance     The board's position on renewing: none, offer, wait (the season's verdict decides),
//              run (it lets the contract end). Read silently on the 1st of each month in the last
//              year; you are told only when it moves. Each line has a margin, so it does not flip.
//   asking     You can ask for a new contract yourself; early or weak asks are turned down and
//              remembered for the rest of the season.
//   ending     Sacked, resigned, left for another club, relegated with the clause, or run out. A
//              contract that runs out costs you nothing; it is how most managers leave.
public sealed partial class CareerGame
{
    public static class ContractStances
    {
        public const string None = "none", Offer = "offer", Wait = "wait", Run = "run";
    }

    /// <summary>Months before the end that the board starts reading your contract; a delighted board starts earlier.</summary>
    const int MgrRenewalMonths = 12, EarlyMgrRenewalMonths = 18;

    /// <summary>Confidence a board wants to offer a new deal, and how far it falls before it takes one back.</summary>
    const int OfferLine = 55, WithdrawLine = 45;

    /// <summary>Below this a board will not renew; it takes ten more points to stop waiting and let it run.</summary>
    const int RunLine = 40, RunFrom = 30, RunBackLine = 65;

    /// <summary>Fewer days than this left in a season, and a first contract does not count it as one.</summary>
    const int SeasonTooShort = 90;

    /// <summary>Days before the end that an offer still unanswered is put to you once more.</summary>
    const int RemindDays = 92;

    /// <summary>Days before the end when your board can no longer hold you to your contract.</summary>
    const int FreeToTalkDays = 183;

    internal sealed record MgrContractRow(long Id, long JobId, long ClubId, string Signed, string Expires, long Seasons, string? Relegation,
                                       string? Ended, string? Why, string Stance, string? StanceSince, long? OfferSeasons,
                                       string? OfferSaid, long Reminded, string? AskedOn, string? AskAgain, string? Events = null);

    const string MgrContractColumns = """
        SELECT id AS Id, job_id AS JobId, club_id AS ClubId, signed AS Signed, expires AS Expires, seasons AS Seasons,
               relegation AS Relegation, ended AS Ended, why AS Why, stance AS Stance, stance_since AS StanceSince,
               offer_seasons AS OfferSeasons, offer_said AS OfferSaid, reminded AS Reminded, asked_on AS AskedOn,
               ask_again AS AskAgain, events AS Events FROM career_manager_contract
        """;

    /// <summary>The contract you are on at your club, if you have one.</summary>
    internal MgrContractRow? OpenContract() =>
        _conn.Rows<MgrContractRow>($"{MgrContractColumns} WHERE ended IS NULL ORDER BY id DESC LIMIT 1").FirstOrDefault();

    // ---- when seasons end ----

    /// <summary>The last day of the season a club is playing on a day: 31 December, or 30 June.</summary>
    DateOnly SeasonEndOn(long club, DateOnly day) =>
        OnCalendarYear(club) ? new DateOnly(day.Year, 12, 31)
            : new DateOnly(day.Month >= 7 ? day.Year + 1 : day.Year, 6, 30);

    /// <summary>
    /// The end of a first contract of so many seasons signed on a day: the season under way counts
    /// as one unless there is too little of it left to mean anything.
    /// </summary>
    internal DateOnly ContractEnd(long club, DateOnly day, int seasons)
    {
        var end = SeasonEndOn(club, day);
        if (end.DayNumber - day.DayNumber < SeasonTooShort) end = end.AddYears(1);
        return end.AddYears(Math.Max(1, seasons) - 1);
    }

    static int ContractMonthsLeft(string expires, DateOnly day) =>
        (int)Math.Floor((DateOnly.ParseExact(expires, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber - day.DayNumber) / 30.44);

    // ---- what the board can see ----

    /// <summary>The board's league ask this season, if it has made one, and whether the side is on course for it.</summary>
    (ObjectiveRow? Ask, bool OnCourse, bool StayUp) LeagueAskOf(Row c, long club)
    {
        var season = YourSeason(c);
        var ask = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND kind = '{ObjectiveKinds.League}'
              AND outcome IS NOT '{ObjectiveOutcomes.Superseded}'
            ORDER BY id DESC LIMIT 1
            """, new { season, club }).FirstOrDefault();
        var stayUp = ask?.Text.StartsWith("Stay up", StringComparison.OrdinalIgnoreCase) == true;
        if (ask == null) return (null, true, false);
        if (ask.Outcome == ObjectiveOutcomes.Met) return (ask, true, stayUp);
        if (ask.Outcome == ObjectiveOutcomes.Missed) return (ask, false, stayUp);
        // a table a few weeks in says nothing yet: the side is on course until it says otherwise
        if (_conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is not { } league)
            return (ask, true, stayUp);
        var row = Table(league, season: season).FirstOrDefault(r => r.ClubId == club);
        return (ask, row is not { Played: >= 6 } || row.Position <= ask.Target, stayUp);
    }

    /// <summary>How the season before this one went with you, as the board remembers it: met, missed, or nothing to say.</summary>
    bool? LastSeasonWent(Row c, long club)
    {
        var last = YourSeason(c) - 1;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_season WHERE season = @last AND club_id = @club AND position = 1 AND left_on IS NULL",
                new { last, club }) > 0) return true;
        var outcome = _conn.ExecuteScalar<string?>($"""
            SELECT outcome FROM career_objective WHERE season = @last AND club_id = @club AND kind = '{ObjectiveKinds.League}'
              AND outcome IS NOT '{ObjectiveOutcomes.Superseded}' ORDER BY id DESC LIMIT 1
            """, new { last, club });
        return outcome == ObjectiveOutcomes.Met ? true : outcome == ObjectiveOutcomes.Missed ? false : null;
    }

    BoardCharacter BoardFor(Row c, long club, DateOnly day) =>
        (Managing(c) && club == c.ClubId ? BoardCharacterOf(club, YourSeason(c)) : null) ?? BoardCharacterToday(c, club, day);

    /// <summary>
    /// How many seasons a board offers, read from what it can see: its own leanings, your record with
    /// it, how big you are against the club, and how the season is going. Starts at two; one to four.
    /// With it, what the board says, in its own words: the strongest reason, never its character.
    /// </summary>
    internal (int Seasons, string Said) ReadContractLength(Row c, long club, DateOnly day, bool first)
    {
        var b = BoardFor(c, club, day);
        var standing = StandingOf(club, "club");
        var reasons = new List<(int Delta, string Said)>();
        if (b.Patient >= 0.6 || b.Develops >= 0.6)
            reasons.Add((1, b.Develops >= b.Patient
                ? "The board wants you here while the academy's players come through."
                : "The board plans in years, not months."));
        if (b.Careful >= 0.6) reasons.Add((-1, "The board will not tie itself down with the bank as it is."));
        var mine = !first && Managing(c) && club == c.ClubId;
        if (mine && b.Hungry >= 0.6 && LastSeasonWent(c, club) is { } went)
            reasons.Add(went ? (1, "The board wants the man who brought it success.") : (-1, "After last season the board wants to see more first."));
        if (StatureOf(PastOfYou(), day) >= standing + 10) reasons.Add((1, "The board wants a long deal to keep other clubs away from you."));
        if (first && standing > CaseFor(c).Biggest + 15) reasons.Add((-1, "It is a first chance at this level, not a promise."));
        var (ask, onCourse, stayUp) = mine ? LeagueAskOf(c, club) : (null, true, false);
        if (first && !mine)
        {
            // a club not yet yours: what it will ask of the season, from where its squad stands
            if (_conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is { } league)
            {
                var squads = Squads(league, day);
                if (squads.Count > 1)
                {
                    var rank = StrengthRanks(squads).GetValueOrDefault(club, squads.Count);
                    stayUp = LeagueTarget(league, rank, squads.Count).Text.StartsWith("Stay up", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        if (mine && SeasonsAt(c, day) >= 2 && onCourse && ask != null)
            reasons.Add((1, "You have been here long enough for the board to trust what you are building."));
        if (stayUp || !onCourse)
            reasons.Add((-1, stayUp ? "With the club fighting to stay up, the board looks no further than the summer."
                                    : "With the season in doubt, the board will not commit for long."));
        var seasons = Math.Clamp(2 + reasons.Sum(r => r.Delta), 1, 4);
        var strongest = reasons.OrderByDescending(r => Math.Abs(r.Delta)).ThenBy(r => r.Delta).Select(r => r.Said).FirstOrDefault();
        var plain = $"The board offers {SeasonsWord(seasons)}.";
        return (seasons, strongest == null ? plain : $"{plain} {strongest}");
    }

    static string SeasonsWord(long n) => n == 1 ? "one season" : $"{NumberWord(n)} seasons";

    static string NumberWord(long n) => n switch { 1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", _ => n.ToString(CultureInfo.InvariantCulture) };

    /// <summary>Whole seasons you have been in the job you hold.</summary>
    int SeasonsAt(Row c, DateOnly day) =>
        _conn.ExecuteScalar<string?>("SELECT started FROM career_job WHERE ended IS NULL AND kind = 'club' ORDER BY id DESC LIMIT 1") is { } s
            ? (day.DayNumber - DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber) / 365
            : 0;

    /// <summary>
    /// How far from its own figure a board will go when you name a length: longer, shorter, and what
    /// it says when you ask for more than that. Never shown; only its answer is.
    /// </summary>
    (int Up, int Down, string NoLonger, string NoShorter) LengthRange(Row c, long club, DateOnly day, bool wantsBadly)
    {
        var b = BoardFor(c, club, day);
        var standing = StandingOf(club, "club");
        var stature = StatureOf(PastOfYou(), day);
        var bigger = stature >= standing + 10;
        var mine = Managing(c) && club == c.ClubId;
        var failed = mine && LastSeasonWent(c, club) == false;
        int up = 1, down = 2;
        var noLonger = "The board will not go further than that.";
        var noShorter = "The board wants you for longer than that.";
        if (b.Careful >= 0.6 || failed)
        {
            up = 0;
            noLonger = failed ? "After the season we have had, the board will not go further." : "The board will not go further with the bank as it is.";
        }
        if (bigger || wantsBadly)
        {
            up = 2;
            down = 1;
        }
        if (bigger && (b.Hungry >= 0.5 || stature >= standing + 20))
        {
            down = 0;
            noShorter = "The board will not let you go cheaply: it wants you for as long as it offered.";
        }
        return (up, down, noLonger, noShorter);
    }

    /// <summary>The board's answer to a length of yours: agreed at yours, or the nearest it would sign and why.</summary>
    internal static (int Seasons, bool Agreed, string Said) AnswerLength(int board, int asked, (int Up, int Down, string NoLonger, string NoShorter) range)
    {
        var lo = Math.Max(1, board - range.Down);
        var hi = Math.Min(5, board + range.Up);
        if (asked >= lo && asked <= hi)
            return (asked, true, asked == board ? $"Agreed: {SeasonsWord(asked)}." : $"The board agrees to {SeasonsWord(asked)}.");
        return asked > hi
            ? (hi, false, $"{range.NoLonger} It will sign for {SeasonsWord(hi)}.")
            : (lo, false, $"{range.NoShorter} It will sign for {SeasonsWord(lo)}.");
    }

    // ---- signing ----

    /// <summary>
    /// The contract of the job you hold, written if it is not there: on the day a spell begins, or for
    /// a save from before contracts, from the day its spell began (two seasons, or to the end of next
    /// season where that has already passed).
    /// </summary>
    internal void EnsureContract(Row c, DateOnly day, int? seasons = null, string? relegation = null)
    {
        if (!Managing(c)) return;
        var spell = _conn.Rows<(long Id, long Club, string Started)>(
            "SELECT id, club_id, started FROM career_job WHERE ended IS NULL AND kind = 'club' ORDER BY id DESC LIMIT 1").FirstOrDefault();
        if (spell.Id == 0 || spell.Club != c.ClubId) return;
        // a contract left open on a spell that is no longer the one you hold has nothing to run on
        _conn.Execute("UPDATE career_manager_contract SET ended = signed, why = 'replaced' WHERE ended IS NULL AND job_id <> @id",
            new { id = spell.Id });
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_manager_contract WHERE job_id = @id AND ended IS NULL", new { id = spell.Id }) > 0)
            return;
        var started = DateOnly.ParseExact(spell.Started, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        int n;
        DateOnly expires;
        if (started < day && seasons == null)
        {
            n = 2;
            expires = ContractEnd(spell.Club, started, n);
            if (expires < day) expires = ContractEnd(spell.Club, day, 2);
        }
        else
        {
            n = seasons ?? ReadContractLength(c, spell.Club, day, first: true).Seasons;
            expires = ContractEnd(spell.Club, day, n);
        }
        _conn.Execute("""
            INSERT INTO career_manager_contract (job_id, club_id, signed, expires, seasons, relegation)
            VALUES (@job, @club, @signed, @expires, @n, @relegation)
            """, new { job = spell.Id, club = spell.Club, signed = Iso(started < day && seasons == null ? started : day), expires = Iso(expires), n, relegation });
    }

    /// <summary>Closes the contract of the job you are leaving, saying how it ended.</summary>
    void CloseContract(DateOnly day, string why, Microsoft.Data.Sqlite.SqliteTransaction? tx = null) =>
        _conn.Execute("UPDATE career_manager_contract SET ended = @day, why = @why WHERE ended IS NULL",
            new { day = Iso(day), why = ContractEnding(why) }, tx);

    static string ContractEnding(string why) =>
        why.StartsWith("left for", StringComparison.Ordinal) ? "left"
        : why is "sacked" or "resigned" or "renewed" or "expired" or "relegation" ? why
        : why.Contains("expired", StringComparison.Ordinal) ? "expired" : why;

    // ---- the board's stance, month by month ----

    /// <summary>
    /// Your contract's day: written if it is missing, run out on the day after its last, read by the
    /// board on the 1st of the month in its last year, and an offer still unanswered put to you once
    /// more when the end is near. Returns the line the career stops on, if any.
    /// </summary>
    internal string? ContractDay(DateOnly day)
    {
        var c = Require();
        if (!Managing(c)) return null;
        EnsureContract(c, day);
        if (OpenContract() is not { } k) return null;
        if (string.CompareOrdinal(k.Expires, Iso(day)) < 0) return ContractRunsOut(c, k, day);
        // something happened that the board reads at once (a trophy, a promise judged, relegation certain)
        var events = ContractEvents(c, k);
        if (k.Events != events)
        {
            _conn.Execute("UPDATE career_manager_contract SET events = @events WHERE id = @id", new { id = k.Id, events });
            if (k.Events != null) ReviewContract(c, k, day, verdict: null, cause: Changed(k.Events, events));
        }
        else if (day.Day == 1) ReviewContract(c, k, day, verdict: null);
        k = OpenContract()!;
        if (k.Stance == ContractStances.Offer && k.Reminded == 0
            && DateOnly.ParseExact(k.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber - day.DayNumber <= RemindDays)
        {
            _conn.Execute("UPDATE career_manager_contract SET reminded = 1 WHERE id = @id", new { id = k.Id });
            ContractNews(day, k, "remind", $"The board is waiting on your answer",
                $"The board's offer of {SeasonsWord(k.OfferSeasons ?? 2)} more is still on the table, and your contract ends on {LongDay(k.Expires)}.",
                Importance.Stop);
        }
        return null;
    }

    /// <summary>
    /// The board reads your contract: on the 1st of the month (silently, and only in its last year),
    /// or on the day your season is judged with how it went (<paramref name="verdict"/>: met, missed,
    /// or relegated). It moves its stance only on a real change, and says so when it does.
    /// </summary>
    internal void ReviewContract(Row c, MgrContractRow k, DateOnly day, string? verdict, string? cause = null)
    {
        if (k.ClubId != c.ClubId) return;
        var months = ContractMonthsLeft(k.Expires, day);
        // its confidence, and what it weighs beside it (ContractLean)
        var lean = ContractLean(c, k, day);
        if (verdict == "promoted") lean.Add((10, "Promotion has earned you the board's trust."));
        var conf = (int)c.BoardConfidence + lean.Sum(l => l.Points);
        // a trophy or promotion makes a board talk earlier than it otherwise would
        var window = cause == "trophy" || verdict == "promoted" ? 24 : conf >= 80 ? EarlyMgrRenewalMonths : MgrRenewalMonths;
        if (months > window && k.Stance == ContractStances.None) return;
        var (_, onCourse, _) = LeagueAskOf(c, k.ClubId);
        var now = k.Stance;
        string next;
        // the words for a change: the event, or the strongest thing pushing the way it moved
        string Why(bool up) => lean.Where(l => up ? l.Points > 0 : l.Points < 0).OrderByDescending(l => Math.Abs(l.Points))
            .Select(l => " " + l.Said).FirstOrDefault() ?? "";
        if (cause == "relegation" || verdict == "relegated")
        {
            // going down: the board lets the contract run unless it badly wants you to bring it back up
            next = conf >= RunBackLine && now != ContractStances.Run ? ContractStances.Wait : ContractStances.Run;
        }
        else if (verdict != null)
        {
            // the season's verdict settles a board that was waiting, and can change one that was not
            var met = verdict is "met" or "promoted";
            next = now switch
            {
                ContractStances.Wait or ContractStances.None when months <= window || now == ContractStances.Wait =>
                    (met ? conf >= RunLine : conf >= OfferLine) ? ContractStances.Offer : ContractStances.Run,
                ContractStances.Run => met && conf >= RunBackLine - 5 ? ContractStances.Offer : ContractStances.Run,
                ContractStances.Offer => !met && conf < WithdrawLine ? ContractStances.Wait : ContractStances.Offer,
                _ => now,
            };
        }
        else
        {
            next = now switch
            {
                ContractStances.None => conf >= OfferLine && onCourse ? ContractStances.Offer
                    : conf < RunLine ? ContractStances.Run : ContractStances.Wait,
                ContractStances.Wait => conf >= OfferLine + 5 && onCourse ? ContractStances.Offer
                    : conf < RunFrom ? ContractStances.Run : ContractStances.Wait,
                ContractStances.Offer => conf < WithdrawLine ? ContractStances.Wait : ContractStances.Offer,
                ContractStances.Run => conf >= RunBackLine && onCourse ? ContractStances.Offer : ContractStances.Run,
                _ => now,
            };
        }
        // a stance you set yourself by turning the offer down is yours, and stands
        if (now == ContractStances.Run && k.OfferSaid == DeclinedSaid) next = ContractStances.Run;
        if (next == ContractStances.Offer)
        {
            var (seasons, said) = ReadContractLength(c, k.ClubId, day, first: false);
            if (now != ContractStances.Offer)
            {
                SetStance(k, next, day, seasons, said);
                ContractNews(day, k, "offer", "The board offers you a new contract",
                    $"{said}{Why(true)} Answer it from your contract on the Jobs screen, or name a length of your own.", Importance.Stop);
            }
            else if ((verdict is "met" or "promoted" || cause == "trophy") && seasons > (k.OfferSeasons ?? 0))
            {
                SetStance(k, next, day, seasons, $"After the season, the board improves its offer. {said}");
                ContractNews(day, k, "better", "The board improves its offer",
                    $"After the season, the board now offers {SeasonsWord(seasons)} more.", Importance.Stop);
            }
            return;
        }
        if (next == now) return;
        SetStance(k, next, day, null, null);
        if (next == ContractStances.Wait)
            ContractNews(day, k, now == ContractStances.Offer ? "withdrawn" : "wait",
                now == ContractStances.Offer ? "The board takes back its offer" : "The board will talk about your future in the summer",
                now == ContractStances.Offer
                    ? $"With the way things have gone, the board has taken its offer off the table.{Why(false)} It will decide when the season is judged."
                    : $"The board wants to see how the season ends before it talks about a new contract.{Why(false)}");
        else if (next == ContractStances.Run)
            ContractNews(day, k, "run", "The board will let your contract run out",
                (cause == "relegation" || verdict == "relegated" ? "With the club going down, the board will not offer you a new contract. "
                    : $"The board does not intend to offer you a new contract.{Why(false)} ") + $"Yours ends on {LongDay(k.Expires)}.", Importance.Stop);
    }

    // ---- what moves the board, besides its confidence ----

    /// <summary>
    /// What the board weighs on top of its confidence when it reads your contract, each with the
    /// words it would give: trophies won here, promises to it kept or broken, its own character
    /// turning, and, slower, the crowd, the side's recent form and the season's other objectives.
    /// </summary>
    internal List<(int Points, string Said)> ContractLean(Row c, MgrContractRow k, DateOnly day)
    {
        var club = k.ClubId;
        var season = YourSeason(c);
        var lean = new List<(int, string)>();
        // trophies won since the contract was signed
        var won = Titles(club, k.Signed, null);
        if (won.Count > 0)
            lean.Add((Math.Min(12, 8 * won.Count), $"The board has not forgotten the {won[^1].Name}."));
        // promises between you and the board, kept or broken, since the contract was signed
        var pledges = _conn.Rows<(string Status, long N)>("""
            SELECT status, count(*) FROM career_pledge WHERE club_id = @club AND audience = 'board' AND judged >= @signed
              AND status IN ('kept', 'broken') GROUP BY status
            """, new { club, signed = k.Signed }).ToDictionary(x => x.Status, x => (int)x.N);
        var demands = _conn.Rows<(string Status, long N)>("""
            SELECT status, count(*) FROM career_demand WHERE club_id = @club AND closed_on >= @signed
              AND status IN ('kept', 'broken') GROUP BY status
            """, new { club, signed = k.Signed }).ToDictionary(x => x.Status, x => (int)x.N);
        var kept = 4 * pledges.GetValueOrDefault("kept") + 3 * demands.GetValueOrDefault("kept");
        var broken = 6 * pledges.GetValueOrDefault("broken") + 5 * demands.GetValueOrDefault("broken");
        if (kept - broken != 0)
            lean.Add((Math.Clamp(kept - broken, -10, 10), kept > broken
                ? "You have kept your word to the board, and it notices."
                : "The board remembers the promises you did not keep."));
        // the board itself turning: a tighter purse, more patience, a hunger the side is not feeding
        if (BoardCharacterOf(club, season) is { } now && BoardCharacterOf(club, season - 1) is { } before)
        {
            if (now.Careful - before.Careful >= 0.2) lean.Add((-6, "Money is tighter at the club, and the board is wary of commitments."));
            if (now.Patient - before.Patient >= 0.2) lean.Add((4, "The board has grown more patient with its plans."));
            if (now.Hungry - before.Hungry >= 0.2 && !LeagueAskOf(c, club).OnCourse)
                lean.Add((-4, "The board wants more than the side is giving it."));
        }
        // the crowd: 60 is settled
        if (_conn.ExecuteScalar<double?>("SELECT confidence FROM career_fans WHERE club_id = @club", new { club }) is { } fans
            && (int)Math.Round((fans - 60) / 4) is var crowd and not 0)
            lean.Add((Math.Clamp(crowd, -6, 6), crowd > 0 ? "The supporters are behind you." : "The supporters have turned against you."));
        // the side's form: points a game over its last eight league matches
        var last = _conn.Rows<(long Home, long HomeGoals, long AwayGoals)>("""
            SELECT home_club_id, home_goals, away_goals FROM fixture
            WHERE competition_id = @league AND season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            ORDER BY date DESC LIMIT 8
            """, new { league = c.CompetitionId, season, club });
        if (last.Count >= 5)
        {
            var points = last.Sum(f =>
            {
                var (mine, theirs) = f.Home == club ? (f.HomeGoals, f.AwayGoals) : (f.AwayGoals, f.HomeGoals);
                return mine > theirs ? 3 : mine == theirs ? 1 : 0;
            });
            var form = (int)Math.Round(((double)points / last.Count - 1.4) * 5);
            if (form != 0)
                lean.Add((Math.Clamp(form, -6, 6), form > 0 ? "The side is in good form." : "The side's form worries the board."));
        }
        // the season's other objectives, as far as they have been judged
        var others = _conn.Rows<(string Outcome, long N)>($"""
            SELECT outcome, count(*) FROM career_objective WHERE season = @season AND club_id = @club AND kind <> '{ObjectiveKinds.League}'
              AND outcome IN ('{ObjectiveOutcomes.Met}', '{ObjectiveOutcomes.Missed}') GROUP BY outcome
            """, new { season, club }).ToDictionary(x => x.Outcome, x => (int)x.N);
        var objectives = 3 * others.GetValueOrDefault(ObjectiveOutcomes.Met) - 4 * others.GetValueOrDefault(ObjectiveOutcomes.Missed);
        if (objectives != 0)
            lean.Add((Math.Clamp(objectives, -6, 6), objectives > 0 ? "The board's other targets for the season are being met." : "The board's other targets for the season have been missed."));
        return lean;
    }

    /// <summary>Whether your side can no longer stay up: it cannot reach the points the last safe club already has.</summary>
    internal bool RelegationCertain(Row c)
    {
        var league = c.CompetitionId;
        var drop = DropFrom(league);
        if (drop <= 1) return false;
        var season = YourSeason(c);
        var table = Table(league, season: season);
        if (table.FirstOrDefault(r => r.ClubId == c.ClubId) is not { } me || me.Position < drop) return false;
        var remaining = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE competition_id = @league AND season = @season AND home_goals IS NULL
              AND (home_club_id = @club OR away_club_id = @club)
            """, new { league, season, club = c.ClubId });
        var safe = table.FirstOrDefault(r => r.Position == drop - 1)?.Points ?? 0;
        return me.Points + 3 * remaining < safe;
    }

    /// <summary>
    /// The things that make a board read your contract the day they happen rather than on the 1st:
    /// a trophy, a promise judged, the board's character for a new season, relegation becoming
    /// certain. Kept as one line, so a change in it is the event.
    /// </summary>
    string ContractEvents(Row c, MgrContractRow k)
    {
        var club = k.ClubId;
        var trophies = Titles(club, k.Signed, null).Count;
        var judged = _conn.ExecuteScalar<long>("""
            SELECT (SELECT count(*) FROM career_pledge WHERE club_id = @club AND audience = 'board' AND judged >= @signed AND status IN ('kept', 'broken'))
                 + (SELECT count(*) FROM career_demand WHERE club_id = @club AND closed_on >= @signed AND status IN ('kept', 'broken'))
            """, new { club, signed = k.Signed });
        var character = BoardCharacterOf(club, YourSeason(c)) is { } b ? $"{b.Careful:0.0}/{b.Patient:0.0}/{b.Hungry:0.0}" : "-";
        return $"t{trophies}|j{judged}|b{character}|r{(RelegationCertain(c) ? 1 : 0)}";
    }

    /// <summary>What changed between two event lines: a trophy, relegation, or anything else the board reads.</summary>
    static string Changed(string before, string now)
    {
        var a = before.Split('|');
        var b = now.Split('|');
        if (a.Length == 4 && b.Length == 4)
        {
            if (a[3] != b[3] && b[3] == "r1") return "relegation";
            if (a[0] != b[0]) return "trophy";
        }
        return "event";
    }

    const string DeclinedSaid = "You have told the board you will see your contract out.";

    void SetStance(MgrContractRow k, string stance, DateOnly day, int? seasons, string? said) =>
        _conn.Execute("""
            UPDATE career_manager_contract SET stance = @stance, stance_since = @day, offer_seasons = @seasons, offer_said = @said,
                                               reminded = CASE WHEN @stance = 'offer' THEN reminded ELSE 0 END
            WHERE id = @id
            """, new { id = k.Id, stance, day = Iso(day), seasons, said });

    void ContractNews(DateOnly day, MgrContractRow k, string stage, string subject, string body, string importance = Importance.Normal) =>
        Send(day, "job", subject, body, importance: importance, data: JobCard("contract-" + stage, k.ClubId, why: LongDay(k.Expires)));

    static string LongDay(string iso) =>
        DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The day after its last: you leave free, with no reputation lost, and the club goes on the market.</summary>
    string ContractRunsOut(Row c, MgrContractRow k, DateOnly day)
    {
        var name = ClubName(k.ClubId);
        var why = k.Why == "relegation" || k.Relegation == "triggered" ? "relegation" : "expired";
        LeaveJob(c, day, why == "relegation" ? "contract ended on relegation" : "contract expired", "club");
        _conn.Execute("UPDATE career_manager_contract SET why = @why WHERE id = @id", new { id = k.Id, why });
        Send(day, "board", $"Your contract at {name} has ended",
            why == "relegation"
                ? $"Relegation has ended your contract at {name}, as it said it would. You leave free, and nobody holds it against you."
                : $"Your contract at {name} has run out and you leave free. Nobody holds it against you: it is how most managers move on.",
            importance: Importance.Alert, data: JobCard("expired", k.ClubId));
        return $"Your contract at {name} has ended";
    }

    /// <summary>
    /// The season of your club has been judged: the board reads your contract with how it went, and a
    /// relegation clause, where the contract has one, ends it.
    /// </summary>
    internal void ContractVerdict(Row c, DateOnly day, bool met, bool relegated, bool promoted = false)
    {
        if (!Managing(c)) return;
        EnsureContract(c, day);
        if (OpenContract() is not { } k) return;
        if (relegated && k.Relegation == "ends")
        {
            _conn.Execute("""
                UPDATE career_manager_contract SET relegation = 'triggered', expires = @day, stance = 'none', offer_seasons = NULL, offer_said = NULL
                WHERE id = @id
                """, new { id = k.Id, day = Iso(day) });
            ContractNews(day, k, "relegation", "Relegation ends your contract",
                $"Your contract at {ClubName(k.ClubId)} ends with relegation. You leave when the season is over.", Importance.Stop);
            return;
        }
        ReviewContract(Require(), k, day, promoted ? "promoted" : relegated ? "relegated" : met ? "met" : "missed");
    }

    // ---- answering it ----

    /// <summary>Your contract, the board's stance on it, and any offer on the table.</summary>
    public ManagerContractView? Contract()
    {
        var c = Require();
        var nation = c.NationClubId is { } team
            ? $"{ClubName(team)} keep you from campaign to campaign; the association decides after each one is judged whether you stay for the next."
            : null;
        if (!Managing(c)) return nation == null ? null : new ManagerContractView(null, null, null, null, 0, null, null, ContractStances.None, null, null, null, false, null, nation);
        EnsureContract(c, c.Date);
        if (OpenContract() is not { } k) return null;
        var months = ContractMonthsLeft(k.Expires, c.Date);
        var stanceWords = k.Stance switch
        {
            ContractStances.Offer => k.OfferSaid ?? $"The board offers {SeasonsWord(k.OfferSeasons ?? 2)} more.",
            ContractStances.Wait => "The board will talk about your future when the season is judged.",
            ContractStances.Run => k.OfferSaid == DeclinedSaid ? DeclinedSaid : "The board does not intend to offer you a new contract.",
            _ => months > MgrRenewalMonths ? "Nothing to talk about yet." : "The board has said nothing about a new contract yet.",
        };
        var (canAsk, askRead) = CanAskForContract(c, k, c.Date);
        return new ManagerContractView(k.ClubId, ClubName(k.ClubId), k.Signed, k.Expires, (int)k.Seasons,
            k.Relegation == "ends" ? "Ends if the club is relegated" : k.Relegation == "triggered" ? "Ended by relegation" : null,
            months, k.Stance, stanceWords, k.Stance == ContractStances.Offer ? (int?)(k.OfferSeasons ?? 2) : null,
            k.Stance == ContractStances.Offer ? k.OfferSaid : null, canAsk, askRead, nation);
    }

    /// <summary>Names a length of your own against the board's offer: agreed, or the nearest it would sign.</summary>
    public ContractAnswer ProposeContractLength(int seasons)
    {
        var c = Require();
        if (seasons is < 1 or > 5) throw new InvalidOperationException("a contract runs one to five seasons");
        var k = OpenOffer(c);
        var board = (int)(k.OfferSeasons ?? 2);
        var (n, agreed, said) = AnswerLength(board, seasons, LengthRange(c, k.ClubId, c.Date, wantsBadly: c.BoardConfidence >= 80));
        return new ContractAnswer(n, agreed, said);
    }

    /// <summary>Signs the board's offer at a length it has agreed to: its own, or one of yours it accepted.</summary>
    public string TakeContract(int seasons)
    {
        var c = Require();
        var k = OpenOffer(c);
        var board = (int)(k.OfferSeasons ?? 2);
        var (n, agreed, said) = AnswerLength(board, seasons, LengthRange(c, k.ClubId, c.Date, wantsBadly: c.BoardConfidence >= 80));
        if (!agreed) throw new InvalidOperationException(said);
        var day = c.Date;
        var (_, _, stayUp) = LeagueAskOf(c, k.ClubId);
        var relegation = stayUp && BoardFor(c, k.ClubId, day).Careful >= 0.5 ? "ends" : null;
        var expires = DateOnly.ParseExact(k.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddYears(n);
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE career_manager_contract SET ended = @day, why = 'renewed' WHERE id = @id", new { id = k.Id, day = Iso(day) }, tx);
            _conn.Execute("""
                INSERT INTO career_manager_contract (job_id, club_id, signed, expires, seasons, relegation)
                VALUES (@job, @club, @day, @expires, @n, @relegation)
                """, new { job = k.JobId, club = k.ClubId, day = Iso(day), expires = Iso(expires), n, relegation }, tx);
            tx.Commit();
        }
        BoardBy(day, 2, "You signed a new contract");
        return $"You have signed {SeasonsWord(n)} more at {ClubName(k.ClubId)}, to {LongDay(Iso(expires))}."
               + (relegation != null ? " It ends if the club is relegated." : "");
    }

    /// <summary>Turns the board's offer down: you will see the contract out and leave free at its end.</summary>
    public string DeclineContract()
    {
        var c = Require();
        var k = OpenOffer(c);
        SetStance(k, ContractStances.Run, c.Date, null, DeclinedSaid);
        BoardBy(c.Date, -2, "You turned down a new contract");
        return $"You have turned the offer down. Your contract ends on {LongDay(k.Expires)}.";
    }

    MgrContractRow OpenOffer(Row c)
    {
        if (!Managing(c)) throw new InvalidOperationException("you have no club");
        EnsureContract(c, c.Date);
        var k = OpenContract() ?? throw new InvalidOperationException("you have no contract");
        if (k.Stance != ContractStances.Offer) throw new InvalidOperationException("the board has no offer on the table");
        return k;
    }

    // ---- asking for one ----

    /// <summary>Whether asking the board for a new contract today would be heard, and your assistant's read of it.</summary>
    (bool Can, string Read) CanAskForContract(Row c, MgrContractRow k, DateOnly day)
    {
        if (k.Stance == ContractStances.Offer) return (false, "There is an offer on the table already.");
        if (k.AskAgain is { } again && string.CompareOrdinal(again, Iso(day)) > 0)
            return (false, $"The board said no, and will not talk about it again before {LongDay(again)}.");
        var months = ContractMonthsLeft(k.Expires, day);
        if (months > EarlyMgrRenewalMonths) return (true, "It is early: with more than a year and a half left, the board is likely to say it is too soon.");
        var (_, onCourse, _) = LeagueAskOf(c, k.ClubId);
        if (c.BoardConfidence < OfferLine || !onCourse)
            return (true, "I'd wait. The board isn't sure about you, and a no now is remembered for the rest of the season.");
        return (true, "A good time to ask: the board is happy with you.");
    }

    /// <summary>
    /// Asks the board for a new contract, the way you ask it for money: too early, or from a weak
    /// position, and it says no and remembers it for the rest of the season; otherwise it makes you an
    /// offer, the same one it would have made itself.
    /// </summary>
    public BoardAskResult AskForContract()
    {
        var c = Require();
        if (!Managing(c)) throw new InvalidOperationException("you have no club");
        var day = c.Date;
        EnsureContract(c, day);
        var k = OpenContract() ?? throw new InvalidOperationException("you have no contract");
        if (k.Stance == ContractStances.Offer) throw new InvalidOperationException("the board has already offered you a new contract");
        if (k.AskAgain is { } again && string.CompareOrdinal(again, Iso(day)) > 0)
            throw new InvalidOperationException($"the board will not talk about it again before {LongDay(again)}");
        var until = Iso(SeasonEndOn(k.ClubId, day).AddDays(1));
        BoardAskResult No(string said)
        {
            _conn.Execute("UPDATE career_manager_contract SET asked_on = @day, ask_again = @until WHERE id = @id",
                new { id = k.Id, day = Iso(day), until });
            return new BoardAskResult("no", null, said);
        }
        if (ContractMonthsLeft(k.Expires, day) > EarlyMgrRenewalMonths)
            return No("It's too early to talk about that. You have well over a year left. We'll talk next season.");
        var (_, onCourse, _) = LeagueAskOf(c, k.ClubId);
        if (c.BoardConfidence < OfferLine || !onCourse)
            return No("Not now. Let's see where the season takes us first.");
        var (seasons, said) = ReadContractLength(c, k.ClubId, day, first: false);
        SetStance(k, ContractStances.Offer, day, seasons, said);
        _conn.Execute("UPDATE career_manager_contract SET asked_on = @day WHERE id = @id", new { id = k.Id, day = Iso(day) });
        return new BoardAskResult("yes", null, $"{said} Answer it from your contract on the Jobs screen.");
    }

    // ---- a job's terms, before you sign ----

    /// <summary>The contract a club offers with a job: its length and clause, as it stands after anything you asked.</summary>
    internal JobContractView JobContract(Row c, JobOfferRow o)
    {
        var day = c.Date;
        var (board, said) = ReadContractLength(c, o.ClubId, day, first: true);
        var row = _conn.Rows<(long? Seasons, string? Said, string? Relegation)>(
            "SELECT contract_seasons, contract_said, relegation FROM career_job_offer WHERE id = @id", new { id = o.Id }).First();
        if (row.Seasons == null)
        {
            // the clause is the club's own, put in when it is fighting to stay up and careful with money
            var clause = RelegationClauseFor(c, o, day) ? "ends" : null;
            _conn.Execute("UPDATE career_job_offer SET contract_seasons = @board, contract_said = @said, relegation = @clause WHERE id = @id",
                new { id = o.Id, board, said, clause });
            row = (board, said, clause);
        }
        return new JobContractView(board, (int)row.Seasons!.Value, row.Said ?? said,
            row.Relegation == "ends" ? "The contract ends if the club is relegated." : row.Relegation == "removed" ? "No relegation clause." : null,
            row.Relegation == "ends");
    }

    bool RelegationClauseFor(Row c, JobOfferRow o, DateOnly day)
    {
        if (o.CompetitionId is not { } league) return false;
        var squads = Squads(league, day);
        if (squads.Count < 2) return false;
        var rank = StrengthRanks(squads).GetValueOrDefault(o.ClubId, squads.Count);
        return LeagueTarget(league, rank, squads.Count).Text.StartsWith("Stay up", StringComparison.OrdinalIgnoreCase)
               && BoardCharacterToday(c, o.ClubId, day).Careful >= 0.5;
    }

    /// <summary>Names a length of your own for a job's contract, before you sign.</summary>
    public JobTermsView ProposeJobContract(long offerId, int seasons)
    {
        var c = Require();
        if (seasons is < 1 or > 5) throw new InvalidOperationException("a contract runs one to five seasons");
        var o = OpenClubOffer(offerId);
        if (o.CompetitionId is { } league) EnsureBooksFor(o.ClubId, league, c.Date);
        var (board, _) = ReadContractLength(c, o.ClubId, c.Date, first: true);
        var b = BoardCharacterToday(c, o.ClubId, c.Date);
        var (points, _) = Goodwill(c, o, b);
        var (n, _, said) = AnswerLength(board, seasons, LengthRange(c, o.ClubId, c.Date, wantsBadly: points >= 3));
        _conn.Execute("UPDATE career_job_offer SET contract_seasons = @n, contract_said = @said WHERE id = @id", new { id = offerId, n, said });
        return JobTerms(offerId);
    }

    /// <summary>Asks a club to take its relegation clause out: it does when it wants you badly, and otherwise it stands.</summary>
    public JobTermsView AskJobClauseOff(long offerId)
    {
        var c = Require();
        var o = OpenClubOffer(offerId);
        if (o.CompetitionId is { } league) EnsureBooksFor(o.ClubId, league, c.Date);
        var view = JobContract(c, o);
        if (!view.ClauseCanGo) throw new InvalidOperationException("there is no relegation clause to take out");
        var (points, _) = Goodwill(c, o, BoardCharacterToday(c, o.ClubId, c.Date));
        if (points >= 2)
            _conn.Execute("UPDATE career_job_offer SET relegation = 'removed', contract_said = @said WHERE id = @id",
                new { id = offerId, said = "The board takes the relegation clause out. It wants you more than it fears going down." });
        else
            _conn.Execute("UPDATE career_job_offer SET contract_said = @said WHERE id = @id",
                new { id = offerId, said = "The clause stays. A club in this position cannot be tied to a manager in the division below." });
        return JobTerms(offerId);
    }

    /// <summary>The length and clause agreed for a job's contract, for the day you take it.</summary>
    (int? Seasons, string? Relegation) AgreedJobContract(long offerId) =>
        _conn.Rows<(long? Seasons, string? Relegation)>(
                "SELECT contract_seasons, relegation FROM career_job_offer WHERE id = @offerId", new { offerId })
            .Select(x => ((int?)x.Seasons, x.Relegation == "ends" ? "ends" : null)).FirstOrDefault();

    // ---- another club wanting you while you are in a job ----

    /// <summary>Points either side of a line that make a race a coin toss.</summary>
    const int KnifeEdge = 3;

    /// <summary>
    /// Whether your board holds you to your contract when you want to take another club's job, and
    /// what it says. Clubs come to you and the choice is yours; the board stands in the way only when
    /// the season is on a knife-edge: a fight against the drop, or a race for the title, promotion or
    /// a continental place that the club wants and is within a few points of either way. In the last
    /// six months of a contract, with one it is letting run out, or between seasons, it cannot.
    /// </summary>
    internal string? ReleaseRefused(Row c, DateOnly day)
    {
        if (!Managing(c)) return null;
        EnsureContract(c, day);
        if (OpenContract() is not { } k) return null;
        var left = DateOnly.ParseExact(k.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber - day.DayNumber;
        if (left <= FreeToTalkDays || k.Stance == ContractStances.Run) return null;
        var league = c.CompetitionId;
        var season = YourSeason(c);
        var table = Table(league, season: season);
        if (table.FirstOrDefault(r => r.ClubId == c.ClubId) is not { } me) return null;
        var remaining = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE competition_id = @league AND season = @season AND home_goals IS NULL
              AND (home_club_id = @club OR away_club_id = @club)
            """, new { league, season, club = c.ClubId });
        // a season not yet a third played, or already over, is not one to be held to
        if (remaining == 0 || me.Played < 6 || me.Played < (me.Played + remaining) / 3) return null;
        int PointsAt(int position) => table.FirstOrDefault(r => r.Position == position)?.Points ?? 0;
        var club = ClubName(c.ClubId);

        var drop = DropFrom(league);
        if (drop > 1 && (me.Position >= drop || me.Points - PointsAt(drop) <= KnifeEdge))
            return $"{club} are fighting to stay up, and the board will not let its manager walk out in the middle of it. " +
                   "Your contract stands until the season is over.";

        var (ask, _, _) = LeagueAskOf(c, c.ClubId);
        var hungry = BoardFor(c, c.ClubId, day).Hungry >= 0.5;
        var structure = WorldLeagues().FirstOrDefault(l => l.CompetitionId == league);
        var lines = new List<(int Line, string Race)> { (1, "the title race") };
        if (structure?.League.Promotion.SelectMany(m => m.Places).DefaultIfEmpty(0).Max() is > 0 and var up)
            lines.Add((up, "the promotion race"));
        if (structure != null)
            foreach (var g in QualificationPlaces(structure.League.Id).Where(m => m.Way == null && m.Group == null).GroupBy(m => m.Short))
                lines.Add((g.Max(m => m.Position), $"the race for the {g.Key}"));
        foreach (var (line, race) in lines.OrderBy(l => l.Line))
        {
            if (line >= table.Count) continue;
            var wanted = hungry || (ask != null && ask.Target <= line);
            if (!wanted) continue;
            var close = me.Position <= line
                ? me.Points - PointsAt(line + 1) <= KnifeEdge
                : PointsAt(line) - me.Points <= KnifeEdge;
            if (close)
                return $"{club} are in {race}, a few points either way with {remaining} matches left, and the board will not let you go now. " +
                       "Your contract stands until the season is over.";
        }
        return null;
    }
}

/// <summary>Your contract and where the board stands on it.</summary>
/// <param name="Relegation">The clause in words, when there is one.</param>
/// <param name="Stance">none, offer, wait or run.</param>
/// <param name="OfferSeasons">The seasons more the board offers, while it has an offer on the table.</param>
/// <param name="CanAsk">Whether you may ask for a new contract today, and <paramref name="AskRead"/> your assistant's read of it.</param>
/// <param name="Nation">How a national job of yours runs, in words, when you hold one.</param>
public sealed record ManagerContractView(long? ClubId, string? Club, string? Signed, string? Expires, int Seasons, string? Relegation,
                                  int? MonthsLeft, string Stance, string? StanceWords, int? OfferSeasons, string? OfferSaid,
                                  bool CanAsk, string? AskRead, string? Nation);

/// <summary>The board's answer to a length of yours.</summary>
public sealed record ContractAnswer(int Seasons, bool Agreed, string Said);

/// <summary>A job's contract before you sign: the board's length, where it stands after what you asked, its words, and its clause.</summary>
public sealed record JobContractView(int Board, int Seasons, string Said, string? Clause, bool ClauseCanGo);
