using System.Globalization;
using System.Text.RegularExpressions;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The season meeting (docs/board.md, part 2).
//
// The board used to hand you its objectives in a letter. Now it sits down with you: from the day it
// first asks until your first league match, each ask can be accepted, argued down with a reason, or
// traded — a better place promised for money now, or for a season's grace. The reasons you can give
// are only true ones, read from the club today; what the board makes of them depends on what it is
// like, which is how you learn what it is like. Your assistant reads the reason, never the board.
//
// An ask that changes is superseded, not edited, like a league that splits: the old row stays, the
// new one says why it exists. After the meeting the usual rule holds: written once, judged as written.
public sealed partial class CareerGame
{
    public static class MeetingAnswers
    {
        public const string Accepted = "accepted", Argued = "argued", Offered = "offered";
    }

    public static class MeetingVerdicts
    {
        /// <summary>Yes, yes at a price, no — and a trade the board has priced and you have still to take.</summary>
        public const string Yes = "yes", Price = "price", No = "no", Proposed = "proposed";
    }

    internal sealed record MeetingRow(long ClubId, long Season, string Opened, string Closes, string? Closed);

    internal sealed record MeetingAnswerRow(long ObjectiveId, string Answer, string? Reason, string Verdict, string Said,
                                            string Date, long? ReplacedBy, long? Amount, long? Target);

    /// <summary>Opens the season's meeting, the day the league ask is written. Closes with the first league match.</summary>
    void OpenMeeting(Row c, DateOnly on, int season)
    {
        var first = FirstLeagueMatchLeft(c, season) is { } day ? DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture) : on.AddDays(14);
        // a job taken the day before a match still gets a week to sit down
        var closes = first < on.AddDays(7) ? on.AddDays(7) : first;
        var made = _conn.Execute("""
            INSERT OR IGNORE INTO career_meeting (club_id, season, opened, closes) VALUES (@club, @season, @on, @closes)
            """, new { club = c.ClubId, season, on = Iso(on), closes = Iso(closes) });
        if (made == 0) return;
        Send(on, "board", "The board would like to sit down with you",
             $"Before the season starts the board wants to go through what it is asking of you, one thing at a time. "
             + $"You can take each ask as it is, argue it down, or offer more for something. It sits until {Long(closes)}; "
             + "whatever is not talked about by then stands as written.",
             importance: Importance.Stop, data: new { card = "meeting", closes = Iso(closes) });
    }

    static string Long(DateOnly d) => d.ToString("d MMMM", CultureInfo.InvariantCulture);

    MeetingRow? MeetingOf(long club, int season) => _conn.Rows<MeetingRow>("""
        SELECT club_id AS ClubId, season AS Season, opened AS Opened, closes AS Closes, closed AS Closed
        FROM career_meeting WHERE club_id = @club AND season = @season
        """, new { club, season }).FirstOrDefault();

    static bool IsOpen(MeetingRow m, DateOnly today) =>
        m.Closed == null && string.CompareOrdinal(Iso(today), m.Closes) <= 0;

    List<MeetingAnswerRow> MeetingAnswersOf(long club, int season) => _conn.Rows<MeetingAnswerRow>("""
        SELECT objective_id AS ObjectiveId, answer AS Answer, reason AS Reason, verdict AS Verdict, said AS Said, date AS Date,
               replaced_by AS ReplacedBy, amount AS Amount, target AS Target
        FROM career_meeting_answer WHERE club_id = @club AND season = @season
        """, new { club, season }).ToList();

    // ---- what the screen reads ----

    /// <summary>The season's meeting: every ask, what you said to it, and what you may still say. Null with none.</summary>
    public BoardMeetingView? BoardMeeting()
    {
        var c = Require();
        if (!Managing(c)) return null;
        EnsureObjectives(c, c.Date);
        var season = YourSeason(c);
        if (MeetingOf(c.ClubId, season) is not { } m) return null;
        var open = IsOpen(m, c.Date);
        var answers = MeetingAnswersOf(c.ClubId, season);
        var asks = CurrentAsks(c, season);
        var items = asks.Select(o =>
        {
            var a = answers.FirstOrDefault(x => x.ObjectiveId == o.Id || x.ReplacedBy == o.Id);
            var options = !open ? []
                : a == null ? OptionsFor(c, o, asks)
                : a.Verdict == MeetingVerdicts.Proposed
                    ? [new MeetingOptionView("take", "take", "Take it", $"€{Money(a.Amount ?? 0)} now, and {LowerFirst(LeagueTextFor(c, o, a.Target ?? o.Target))} is yours to deliver."),
                       new MeetingOptionView("leave", "leave", "Leave it as it was", "The ask stays where it was, and so does the money.")]
                    : (IReadOnlyList<MeetingOptionView>)[];
            return new MeetingAskView(ToView(o), a?.Answer, a?.Verdict, a?.Said, a?.Amount, a?.Target, options);
        }).ToList();
        return new BoardMeetingView(open, m.Closes, open ? null : m.Closed ?? m.Closes, items);
    }

    /// <summary>This season's asks as they stand: nothing superseded, nothing judged.</summary>
    List<ObjectiveRow> CurrentAsks(Row c, int season) => _conn.Rows<ObjectiveRow>($"""
        SELECT {ObjectiveColumns} FROM career_objective
        WHERE season = @season AND club_id = @club AND outcome IS NULL ORDER BY id
        """, new { season, club = c.ClubId }).ToList();

    /// <summary>Accept, the true reasons there are to argue it down, and for the league what you may offer.</summary>
    List<MeetingOptionView> OptionsFor(Row c, ObjectiveRow o, List<ObjectiveRow> asks)
    {
        var options = new List<MeetingOptionView>
        {
            new("accept", "accept", "Accept it", "Nothing to argue: you take it as it is written."),
        };
        if (Eased(c, o) != null)
            foreach (var r in Reasons(c, o, asks))
                options.Add(new MeetingOptionView("argue:" + r.Id, "argue", r.Label, Read(c, r.Strength, r.Note)));
        if (o.Kind == ObjectiveKinds.League)
        {
            if (o.Target > 1)
                options.Add(new("offer:one", "offer", $"Promise {Ordinal((int)o.Target - 1)} for money now",
                    MoneyRead(c)));
            if (o.Target > 2)
                options.Add(new("offer:two", "offer", $"Promise {Ordinal((int)o.Target - 2)} for more money",
                    MoneyRead(c)));
            if (Eased(c, o) is { } easier)
                options.Add(new("offer:time", "offer", $"{UpperFirst(LowerFirst(easier.Text))} now, better next season",
                    "It depends whether this board thinks in seasons. Some will give you a year if you give them the next one."));
        }
        return options;
    }

    /// <summary>
    /// Your assistant's read of a reason: how true it is and how the board's mood is, never what the
    /// board is like — that is for you to find out from its answer.
    /// </summary>
    static string Read(Row c, double strength, string note)
    {
        var r = strength + (c.BoardConfidence - 50) / 100.0;
        var lean = r >= 0.7 ? "They should listen to that."
            : r >= 0.45 ? "It's a fair point. They may want something for it."
            : strength <= 0.15 ? "They read the squad themselves. I think they'll hear an excuse."
            : "I don't think it lands on its own, not the way things stand with them.";
        return $"{note} {lean}".Trim();
    }

    string MoneyRead(Row c)
    {
        var f = Finance(c.ClubId);
        var keep = f.WageBill * 9;
        return f.Balance <= keep
            ? $"There's €{Money(f.Balance)} in the bank, and about €{Money(keep)} of it is two months of wages. I'm not sure there's money to find."
            : $"There's €{Money(f.Balance)} in the bank, about €{Money(keep)} of it two months of wages. What they find for you is up to them, and a target you buy is yours to miss.";
    }

    // ---- the reasons ----

    sealed record MeetingReason(string Id, string Label, double Strength, string Note);

    /// <summary>
    /// The reasons that are true today for arguing this ask down, each with how strong it is. The
    /// excuse is always there; the board hears it as one.
    /// </summary>
    List<MeetingReason> Reasons(Row c, ObjectiveRow o, List<ObjectiveRow> asks)
    {
        var club = c.ClubId;
        var list = new List<MeetingReason>();
        var league = asks.FirstOrDefault(a => a.Kind == ObjectiveKinds.League);
        var clubs = LeagueClubs(c);
        var topHalf = league != null && league.Target <= Math.Max(1, clubs / 2);
        switch (o.Kind)
        {
            case ObjectiveKinds.League:
            {
                var wr = WageRank(c);
                if (wr - o.Target >= 1)
                    list.Add(new("wages", $"The wage bill is only the league's {Ordinal(wr)}",
                        Math.Clamp(0.3 + (wr - o.Target) * 0.15, 0, 1), $"The bill is the {Ordinal(wr)} biggest of {clubs}, and they're asking for {Ordinal((int)o.Target)}."));
                if (SoldSince(c, o.SetOn) is { Count: > 0 } sold)
                    list.Add(new("sold", sold.Count == 1 ? $"{sold[0]} has gone since they judged the squad" : $"{sold.Count} of the side have gone since they judged the squad",
                        Math.Clamp(0.35 + sold.Count * 0.25, 0, 1), "They judged a squad you no longer have."));
                if (topHalf && asks.FirstOrDefault(a => a.Kind is ObjectiveKinds.Youth or ObjectiveKinds.HomeGrown
                                                        && ObjectiveWeights.Of(a.Kind, a.Weight) != ObjectiveWeights.Like) is { } pulling)
                    list.Add(new("pull:" + pulling.Kind, $"{pulling.Name} and {Ordinal((int)o.Target)} pull against each other",
                        0.45, "Both asks are real, and they want the same minutes."));
                list.Add(new("squad", "The squad isn't good enough for it", 0.1, ""));
                break;
            }
            case ObjectiveKinds.Cup or ObjectiveKinds.Continental:
                list.Add(new("league", "The league has to come first", 0.35, "Every manager says it, and most boards agree up to a point."));
                list.Add(new("squad", "The squad isn't good enough for it", 0.1, ""));
                break;
            case ObjectiveKinds.Finance:
            {
                var f = Finance(club);
                if (f.WageBill > f.WageBudget)
                    list.Add(new("bill", "The wage bill came with the job", 0.5, $"It is €{Money(f.WageBill)} a week against a budget of €{Money(f.WageBudget)}."));
                list.Add(new("spend", "The squad needs spending on", 0.1, ""));
                break;
            }
            case ObjectiveKinds.Youth or ObjectiveKinds.HomeGrown:
                if (topHalf && league != null)
                    list.Add(new("pull:" + o.Kind, $"These minutes and {Ordinal((int)league.Target)} pull against each other",
                        0.45, "Both asks are real, and they want the same minutes."));
                list.Add(new("squad", "There aren't enough of them good enough", 0.1, ""));
                break;
            case ObjectiveKinds.Sales:
                if (topHalf && league != null)
                    list.Add(new("league", $"Selling and {Ordinal((int)league.Target)} pull against each other", 0.4, "You can't sell the side and climb with it."));
                list.Add(new("spend", "Nobody is worth selling", 0.1, ""));
                break;
            case ObjectiveKinds.Wages:
                list.Add(new("spend", "The squad needs what it is paid", 0.1, ""));
                break;
            case ObjectiveKinds.Rival:
                list.Add(new("league", "The league is what matters", 0.3, "True, but derbies are not only about points."));
                break;
        }
        return list;
    }

    int LeagueClubs(Row c) => Math.Max(2, (int)_conn.ExecuteScalar<long>(
        "SELECT count(*) FROM club WHERE competition_id = @competition", new { competition = c.CompetitionId }));

    /// <summary>Where your wage bill ranks in your league, 1 = biggest.</summary>
    int WageRank(Row c)
    {
        var bills = _conn.Rows<(long Club, long Bill)>("""
            SELECT k.id, coalesce(f.wage_bill, 0) FROM club k LEFT JOIN career_club f ON f.club_id = k.id
            WHERE k.competition_id = @competition ORDER BY coalesce(f.wage_bill, 0) DESC, k.id
            """, new { competition = c.CompetitionId });
        var at = bills.FindIndex(b => b.Club == c.ClubId);
        return at < 0 ? bills.Count : at + 1;
    }

    /// <summary>The players of the side sold for a fee since a day: anybody good enough for its eleven today or better.</summary>
    List<string> SoldSince(Row c, string since)
    {
        var eleventh = _conn.ExecuteScalar<long?>(
            "SELECT level FROM player WHERE club_id = @club AND youth = 0 ORDER BY level DESC LIMIT 1 OFFSET 10", new { club = c.ClubId }) ?? 0;
        return _conn.Rows<string>("""
            SELECT p.name FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.from_club_id = @club AND t.fee > 0 AND t.date >= @since AND t.level >= @eleventh
            ORDER BY t.level DESC
            """, new { club = c.ClubId, since, eleventh }).ToList();
    }

    /// <summary>How the board takes a reason: the reason's own weight, what the board is like, its mood, how hard it presses.</summary>
    static double Hears(BoardCharacter? b, string reason, ObjectiveRow o, double strength, long confidence)
    {
        var fit = 0.0;
        if (b != null)
            fit = reason switch
            {
                "wages" or "bill" => 0.25 * b.Careful - 0.2 * b.Hungry,
                "sold" => 0.25 * b.Develops - 0.15 * b.Hungry,
                "pull:youth" => 0.4 * b.Develops - 0.35 * b.Hungry,
                "pull:homegrown" => 0.4 * b.Local - 0.35 * b.Hungry,
                "league" => 0.2 * b.Patient - (o.Kind == ObjectiveKinds.Continental ? 0.4 : 0.2) * b.Hungry,
                _ => 0.1 * b.Patient - 0.3 * b.Hungry,
            };
        var press = ObjectiveWeights.Of(o.Kind, o.Weight) switch { ObjectiveWeights.Must => -0.15, ObjectiveWeights.Like => 0.15, _ => 0 };
        return strength + fit + (confidence - 50) / 100.0 + press;
    }

    // ---- an easier ask ----

    sealed record EasedAsk(long Target, string Text, string Detail, string Weight);

    /// <summary>
    /// The ask one step easier: a lower place, a smaller number, or — where the target is a round or
    /// a rival — pressed less. Null where there is nothing easier to give.
    /// </summary>
    EasedAsk? Eased(Row c, ObjectiveRow o)
    {
        var weight = ObjectiveWeights.Of(o.Kind, o.Weight);
        var lighter = weight switch { ObjectiveWeights.Must => ObjectiveWeights.Should, ObjectiveWeights.Should => ObjectiveWeights.Like, _ => null };
        switch (o.Kind)
        {
            case ObjectiveKinds.League:
            {
                var clubs = LeagueClubs(c);
                var drop = DropFrom(c.CompetitionId);
                var last = drop > 1 ? drop - 1 : clubs - 1;
                var to = Math.Min(o.Target + Math.Max(1, clubs / 10), last);
                if (to <= o.Target) return null;
                return new EasedAsk(to, LeagueTextFor(c, o, to), o.Detail, weight);
            }
            case ObjectiveKinds.Finance:
            {
                var income = Math.Max(1, SeasonIncome(c.ClubId, Finance(c.ClubId)));
                var to = o.Target - Economy.Round(income * 0.03);
                return new EasedAsk(to, BooksText(to), o.Detail, weight);
            }
            case ObjectiveKinds.Youth:
            {
                var to = (long)(Math.Round(o.Target * 0.75 / 50) * 50);
                return to < 90 || to >= o.Target ? null : new EasedAsk(to, $"Give young players {to:N0} minutes", o.Detail, weight);
            }
            case ObjectiveKinds.Sales:
            {
                var to = Economy.Round(o.Target * 0.6);
                return to <= 0 ? null : new EasedAsk(to, $"Bring in €{Money(to)} from sales", o.Detail, weight);
            }
            case ObjectiveKinds.HomeGrown:
            {
                var to = Math.Max(40, o.Target - 10);
                return to >= o.Target ? null : new EasedAsk(to, Regex.Replace(o.Text, @"\d+%", $"{to}%"), o.Detail, weight);
            }
            case ObjectiveKinds.Wages:
            {
                var to = Economy.Round(o.Target * 1.05);
                return new EasedAsk(to, $"Keep the wage bill under €{Money(to)} a week", o.Detail, weight);
            }
            default:
                // a round to reach or a rival to beat has no smaller number: it is pressed less
                return lighter == null ? null : new EasedAsk(o.Target, o.Text, o.Detail, lighter);
        }
    }

    /// <summary>The league ask's words for another place, read off the squad as the board reads it today.</summary>
    string LeagueTextFor(Row c, ObjectiveRow o, long place)
    {
        var squads = Squads(c.CompetitionId, c.Date);
        var clubs = Math.Max(2, squads.Count);
        var rank = squads.Count > 1 ? StrengthRanks(squads).GetValueOrDefault(c.ClubId, clubs) : 1;
        return LeagueWords((int)place, rank, clubs, o.Name, DropFrom(c.CompetitionId)).Text;
    }

    static string BooksText(long target) => target switch
    {
        > 0 => $"Put €{Money(target)} back in the bank",
        0 => "Break even",
        _ => $"Lose no more than €{Money(-target)} over the season",
    };

    /// <summary>Supersedes an ask with another and returns the new row's id.</summary>
    long ReplaceAsk(Row c, ObjectiveRow o, DateOnly on, long target, string text, string detail, string weight, string reason)
    {
        _conn.Execute($"UPDATE career_objective SET outcome = '{ObjectiveOutcomes.Superseded}', closed_on = @on WHERE id = @id",
            new { id = o.Id, on = Iso(on) });
        return Objective(c, on, (int)o.Season, o.Kind, o.Competition, o.Name, target, text, detail, reason, weight);
    }

    // ---- answering ----

    /// <summary>Says something to one ask at the meeting, and returns the meeting as it now stands.</summary>
    public BoardMeetingView AnswerMeeting(long objectiveId, string option)
    {
        var c = Require();
        if (!Managing(c)) throw new InvalidOperationException("you have no club");
        var season = YourSeason(c);
        var m = MeetingOf(c.ClubId, season) ?? throw new InvalidOperationException("the board has not called a meeting");
        if (!IsOpen(m, c.Date)) throw new InvalidOperationException("the meeting is over");
        var asks = CurrentAsks(c, season);
        var o = asks.FirstOrDefault(a => a.Id == objectiveId) ?? throw new InvalidOperationException("no such ask");
        var had = MeetingAnswersOf(c.ClubId, season).FirstOrDefault(a => a.ObjectiveId == o.Id || a.ReplacedBy == o.Id);
        var b = BoardCharacterOf(c.ClubId, season);
        var day = c.Date;

        if (had is { Verdict: MeetingVerdicts.Proposed })
        {
            if (option == "take") TakeTrade(c, o, had, b, day);
            else if (option == "leave")
                _conn.Execute("UPDATE career_meeting_answer SET verdict = 'no', said = @said WHERE objective_id = @id",
                    new { id = had.ObjectiveId, said = "You left it as it was. The money stays in the bank." });
            else throw new InvalidOperationException("take it or leave it");
            return BoardMeeting()!;
        }
        if (had != null) throw new InvalidOperationException("you have already talked about that");

        if (option == "accept")
            Answer(c, o, MeetingAnswers.Accepted, null, MeetingVerdicts.Yes, "Agreed.", day);
        else if (option.StartsWith("argue:", StringComparison.Ordinal))
            Argue(c, o, option[6..], asks, b, day);
        else if (option is "offer:one" or "offer:two")
            OfferForMoney(c, o, option == "offer:two" ? 2 : 1, b, day);
        else if (option == "offer:time")
            OfferForTime(c, o, b, day, season);
        else throw new InvalidOperationException("you can accept, argue or offer");
        return BoardMeeting()!;
    }

    void Answer(Row c, ObjectiveRow o, string answer, string? reason, string verdict, string said, DateOnly day,
                long? replacedBy = null, long? amount = null, long? target = null) =>
        _conn.Execute("""
            INSERT INTO career_meeting_answer (objective_id, club_id, season, answer, reason, verdict, said, date, replaced_by, amount, target)
            VALUES (@id, @club, @season, @answer, @reason, @verdict, @said, @day, @replacedBy, @amount, @target)
            """, new { id = o.Id, club = c.ClubId, season = o.Season, answer, reason, verdict, said, day = Iso(day), replacedBy, amount, target });

    void Argue(Row c, ObjectiveRow o, string reasonId, List<ObjectiveRow> asks, BoardCharacter? b, DateOnly day)
    {
        var reason = Reasons(c, o, asks).FirstOrDefault(r => r.Id == reasonId)
                     ?? throw new InvalidOperationException("that is not true of the club today");
        var easier = Eased(c, o) ?? throw new InvalidOperationException("there is nothing easier to ask for");
        var heard = Hears(b, reason.Id, o, reason.Strength, c.BoardConfidence);
        var verdict = heard >= 0.7 ? MeetingVerdicts.Yes : heard >= 0.45 ? MeetingVerdicts.Price : MeetingVerdicts.No;
        // arguing always costs a little; an excuse costs more
        BoardBy(day, verdict == MeetingVerdicts.No ? -3 : -1, $"You argued {LowerFirst(o.Text)} down",
            verdict == MeetingVerdicts.No ? "the board heard an excuse" : reason.Label);
        if (verdict == MeetingVerdicts.No)
        {
            Answer(c, o, MeetingAnswers.Argued, reason.Id, verdict, Refuses(b), day);
            return;
        }
        var said = Agrees(b, easier.Text);
        if (verdict == MeetingVerdicts.Price)
        {
            var budget = Finance(c.ClubId).TransferBudget;
            var kept = Economy.Round(budget * 0.10);
            if (kept > 0)
            {
                _conn.Execute("UPDATE career_club SET transfer_budget = max(0, transfer_budget - @kept) WHERE club_id = @club",
                    new { kept, club = c.ClubId });
                said = $"{UpperFirst(LowerFirst(easier.Text))}, then. But €{Money(kept)} of the budget stays in the bank.";
            }
            else
            {
                BoardBy(day, -2, "The board gave way, and will remember it");
                said = $"{UpperFirst(LowerFirst(easier.Text))}, then. The board will remember that it gave way.";
            }
        }
        var replaced = ReplaceAsk(c, o, day, easier.Target, easier.Text,
            $"{easier.Detail} Agreed at the season meeting: {LowerFirst(reason.Label)}.", easier.Weight,
            $"Argued down at the season meeting: {LowerFirst(reason.Label)}.");
        Answer(c, o, MeetingAnswers.Argued, reason.Id, verdict, said, day, replaced);
    }

    /// <summary>
    /// What the board can find for a better place: some of what the bank holds beyond two months of
    /// wages, bounded by the season's income, more for a backed board and one that trusts you, less
    /// for a careful one. Never a fixed rate; nothing when there is nothing.
    /// </summary>
    long FindableFor(Row c, BoardCharacter? b, int places)
    {
        var f = Finance(c.ClubId);
        var income = Math.Max(1, SeasonIncome(c.ClubId, f));
        var spare = Math.Max(0, f.Balance - f.WageBill * 9);
        var backed = b?.Backed ?? 0;
        var careful = b?.Careful ?? 0.5;
        var share = Math.Clamp(0.03 + 0.07 * backed - 0.03 * careful, 0, 0.1) * (0.5 + c.BoardConfidence / 100.0);
        var one = Math.Min(spare * 0.5, income * share);
        if (careful >= 0.6) one *= 0.5;
        var amount = Economy.Round(one * (places == 2 ? 2.2 : 1));
        return amount < Math.Max(income * 0.005, 10_000) ? 0 : amount;
    }

    void OfferForMoney(Row c, ObjectiveRow o, int places, BoardCharacter? b, DateOnly day)
    {
        if (o.Kind != ObjectiveKinds.League || o.Target - places < 1) throw new InvalidOperationException("there is no better place to promise");
        var amount = FindableFor(c, b, places);
        var target = o.Target - places;
        if (amount <= 0)
        {
            var f = Finance(c.ClubId);
            Answer(c, o, MeetingAnswers.Offered, "money", MeetingVerdicts.No,
                $"There is nothing to find. €{Money(f.Balance)} in the bank, and two months of wages is €{Money(f.WageBill * 9)} of it.", day);
            return;
        }
        var careful = b is { Careful: >= 0.6 };
        Answer(c, o, MeetingAnswers.Offered, "money", MeetingVerdicts.Proposed,
            careful
                ? $"The board can find €{Money(amount)} for {Ordinal((int)target)}, and only out of what you sell: it comes when you have sold for half of it."
                : $"The board can find €{Money(amount)} for {Ordinal((int)target)}.",
            day, amount: amount, target: target);
    }

    void TakeTrade(Row c, ObjectiveRow o, MeetingAnswerRow had, BoardCharacter? b, DateOnly day)
    {
        var amount = had.Amount ?? 0;
        var target = had.Target ?? o.Target;
        var text = LeagueTextFor(c, o, target);
        var replaced = ReplaceAsk(c, o, day, target, text,
            $"{o.Detail} You asked for €{Money(amount)} for it at the season meeting: a miss is yours, not the squad's.",
            ObjectiveWeights.Must, $"Bought at the season meeting for €{Money(amount)}.");
        if (b is { Careful: >= 0.6 })
            // the careful board's money comes out of sales: a yes that waits for them (CareerGame.BoardAsk)
            _conn.Execute("""
                INSERT INTO career_board_ask (club_id, season, date, kind, amount, answer, condition, sold_from, status, said)
                VALUES (@club, @season, @day, 'transfer', @amount, 'yes', 'sell', @sold, 'waiting', @said)
                """, new { club = c.ClubId, season = o.Season, day = Iso(day), amount, sold = Finance(c.ClubId).Season.TransfersIn,
                           said = $"€{Money(amount)} for {Ordinal((int)target)}, once you have sold for €{Money(amount / 2)}" });
        else
            _conn.Execute("UPDATE career_club SET transfer_budget = transfer_budget + @amount WHERE club_id = @club",
                new { amount, club = c.ClubId });
        _conn.Execute("UPDATE career_meeting_answer SET verdict = 'yes', replaced_by = @replaced, said = @said WHERE objective_id = @id",
            new { id = had.ObjectiveId, replaced, said = $"{had.Said} Done: {LowerFirst(text)}." });
        BoardBy(day, 1, $"You took on {LowerFirst(text)}", $"for €{Money(amount)}");
    }

    void OfferForTime(Row c, ObjectiveRow o, BoardCharacter? b, DateOnly day, int season)
    {
        if (o.Kind != ObjectiveKinds.League) throw new InvalidOperationException("only the league can wait a season");
        var easier = Eased(c, o) ?? throw new InvalidOperationException("there is nothing easier to ask for");
        var thinks = b != null && (b.Patient >= 0.45 || b.Develops >= 0.5) && b.Hungry < 0.6;
        if (!thinks)
        {
            Answer(c, o, MeetingAnswers.Offered, "time", MeetingVerdicts.No,
                b is { Hungry: >= 0.6 } ? "There is no next year at a club like this. This one is the season."
                                        : "The board would rather have this season than a promise about the next.", day);
            return;
        }
        var next = Math.Max(1, o.Target - 1);
        var replaced = ReplaceAsk(c, o, day, easier.Target, easier.Text,
            $"{o.Detail} Eased at the season meeting, for {Ordinal((int)next)} or better next season.", easier.Weight,
            "Eased at the season meeting for a better place next season.");
        _conn.Execute("""
            INSERT INTO career_board_promise (club_id, season, kind, amount, status, set_on, text)
            VALUES (@club, @next, 'league', @place, 'agreed', @day, @text)
            """, new { club = c.ClubId, next = season + 1, place = next, day = Iso(day),
                       text = $"Finish {Ordinal((int)next)} or better next season" });
        Answer(c, o, MeetingAnswers.Offered, "time", MeetingVerdicts.Yes,
            $"{UpperFirst(LowerFirst(easier.Text))} this season, then — and {Ordinal((int)next)} or better the next. The board will hold you to it.",
            day, replaced, target: next);
    }

    /// <summary>Ends the meeting: whatever was not talked about stands as written.</summary>
    public BoardMeetingView? CloseMeeting()
    {
        var c = Require();
        if (!Managing(c)) throw new InvalidOperationException("you have no club");
        var season = YourSeason(c);
        if (MeetingOf(c.ClubId, season) is not { } m || !IsOpen(m, c.Date)) throw new InvalidOperationException("there is no meeting sitting");
        _conn.Execute("UPDATE career_meeting SET closed = @day WHERE club_id = @club AND season = @season",
            new { day = Iso(c.Date), club = c.ClubId, season });
        // a trade still on the table is left
        _conn.Execute("UPDATE career_meeting_answer SET verdict = 'no', said = said || ' You left it.' WHERE club_id = @club AND season = @season AND verdict = 'proposed'",
            new { club = c.ClubId, season });
        return BoardMeeting();
    }

    /// <summary>
    /// A league ask promised a season ago: the board asks for at least what you promised, whatever
    /// the squad now says. Applied as the league ask is written; the promise is then kept or not by the table.
    /// </summary>
    (long Place, string Note)? PromisedPlace(long club, int season)
    {
        var row = _conn.Rows<(long Id, long Place)>("""
            SELECT id, amount FROM career_board_promise WHERE club_id = @club AND season = @season AND kind = 'league' AND status = 'agreed'
            """, new { club, season }).FirstOrDefault();
        if (row.Id == 0) return null;
        return (row.Place, $"You promised {Ordinal((int)row.Place)} or better a season ago, for an easier one then.");
    }

    // ---- how a board talks ----

    /// <summary>The way this board leans most, for its words; null for one that leans no way much.</summary>
    static string? Leans(BoardCharacter? b)
    {
        if (b == null) return null;
        var (name, value) = new[] { ("careful", b.Careful), ("hungry", b.Hungry), ("develops", b.Develops), ("local", b.Local) }
            .MaxBy(x => x.Item2);
        return value >= 0.5 ? name : null;
    }

    static string Agrees(BoardCharacter? b, string text) => Leans(b) switch
    {
        "careful" => $"The numbers say the same thing. {UpperFirst(LowerFirst(text))}, then.",
        "hungry" => $"Fine. {UpperFirst(LowerFirst(text))}. Don't make us regret it.",
        "develops" => $"We would rather you built something. {UpperFirst(LowerFirst(text))}.",
        "local" => $"The town will understand. {UpperFirst(LowerFirst(text))}.",
        _ => $"The board accepts that. {UpperFirst(LowerFirst(text))}.",
    };

    static string Refuses(BoardCharacter? b) => Leans(b) switch
    {
        "careful" => "The bank does not care about reasons. The ask stands.",
        "hungry" => "We hired you to win, not to explain. The ask stands.",
        "develops" => "That is not how this club sees it. The ask stands.",
        "local" => "The town would not hear that, and neither will we. The ask stands.",
        _ => "The board has heard you, and the ask stands.",
    };
}

/// <summary>The season's meeting: whether it sits, until when, and each ask in it.</summary>
/// <param name="Closed">The day it ended, once it has.</param>
public sealed record BoardMeetingView(bool Open, string Closes, string? Closed, IReadOnlyList<MeetingAskView> Asks);

/// <summary>
/// One ask at the meeting, what you said to it and what the board answered (<paramref name="Verdict"/>:
/// yes, price, no, or proposed for a trade still to take), and what you may still say.
/// </summary>
public sealed record MeetingAskView(ObjectiveView Ask, string? Answer, string? Verdict, string? Said, long? Offered,
                                    long? OfferedTarget, IReadOnlyList<MeetingOptionView> Options);

/// <summary>Something you can say: its id for the answer, accept/argue/offer/take/leave, its words, and your assistant's read.</summary>
public sealed record MeetingOptionView(string Id, string Kind, string Label, string Read);
