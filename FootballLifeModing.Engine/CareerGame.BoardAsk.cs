using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Asking the board, between meetings (docs/board.md, part 3).
//
// A conversation you start: more to spend on transfers, more for wages, or money moved from one to
// the other. It is answered from three things — what the club has (the bank beyond two months of
// wages, against the season's income), how much the board trusts you, and what it is like — never a
// fixed rate. A yes can come with a condition: a careful or selling board's money waits until you
// have sold, a hungry one wants a better place for it. A no is remembered: asking again inside six
// weeks is asking a board that has already said no.
public sealed partial class CareerGame
{
    public static class BoardAskKinds
    {
        /// <summary>More transfer budget; more wage budget (a week's worth); transfer budget into wages; spare wages into transfers.</summary>
        public const string Transfer = "transfer", Wage = "wage", ToWages = "towages", ToTransfers = "totransfers";
    }

    /// <summary>How long a board remembers saying no.</summary>
    const int AskRemembered = 42;

    internal sealed record BoardAskRow(long Id, string Date, string Kind, long Amount, string Answer, string? Condition,
                                       long? SoldFrom, string Status, string Said);

    /// <summary>What you may ask the board for today, in three sizes each, and what you have asked this season.</summary>
    public BoardAskView? BoardAsks()
    {
        var c = Require();
        if (!Managing(c)) return null;
        var f = Finance(c.ClubId);
        var income = Math.Max(1, SeasonIncome(c.ClubId, f));
        var room = Math.Max(0, f.WageBudget - f.WageBill);
        var keep = f.WageBill * 9;
        var spare = Math.Max(0, f.Balance - keep);
        var bank = f.Balance <= keep
            ? $"The bank has €{Money(f.Balance)}, and two months of wages is €{Money(keep)}. I'm not sure there's anything to give."
            : $"The bank has €{Money(f.Balance)}, €{Money(spare)} of it beyond two months of wages.";
        var mood = c.BoardConfidence < Board.WarningBelow ? " With your job in question I wouldn't ask for money at all." : "";
        var baseTransfer = Math.Max(f.TransferBudget, Economy.Round(income * 0.05));
        var options = new List<BoardAskOption>
        {
            new(BoardAskKinds.Transfer, "More to spend on players", Sizes(baseTransfer, 0.2, 0.5, 1.0), bank + mood),
            new(BoardAskKinds.Wage, "More for wages, a week", Sizes(Math.Max(f.WageBudget, f.WageBill), 0.05, 0.1, 0.2),
                $"{bank} A wage rise is paid every week of every contract, which boards weigh more than a fee.{mood}"),
        };
        if (f.TransferBudget > 0)
            options.Add(new(BoardAskKinds.ToWages, "Move transfer money into wages", Sizes(f.TransferBudget, 0.1, 0.25, 0.5),
                "A fee is paid once and wages every week: a year's worth of wages is what moves. It costs the bank nothing this season."));
        if (room > 0)
            options.Add(new(BoardAskKinds.ToTransfers, "Move spare wages into transfers", Sizes(room, 0.25, 0.5, 1.0),
                $"There is €{Money(room)} a week of the wage budget not being paid. A year of it moves into transfers."));
        var asked = _conn.Rows<BoardAskRow>($"{AskColumns} WHERE club_id = @club AND season = @season ORDER BY id DESC",
                new { club = c.ClubId, season = YourSeason(c) })
            .Select(a => new BoardAskedView(a.Date, a.Kind, a.Amount, a.Answer, a.Condition, a.Status, a.Said)).ToList();
        return new BoardAskView(f.TransferBudget, f.WageBudget, f.WageBill, options, asked);
    }

    const string AskColumns = """
        SELECT id AS Id, date AS Date, kind AS Kind, amount AS Amount, answer AS Answer, condition AS Condition,
               sold_from AS SoldFrom, status AS Status, said AS Said FROM career_board_ask
        """;

    static IReadOnlyList<long> Sizes(long of, params double[] parts) =>
        parts.Select(p => Economy.Round(of * p)).Where(v => v > 0).Distinct().ToList();

    /// <summary>Asks the board for something, and returns what it said.</summary>
    public BoardAskResult AskTheBoard(string kind, long amount)
    {
        var c = Require();
        if (!Managing(c)) throw new InvalidOperationException("you have no club");
        if (amount <= 0) throw new InvalidOperationException("ask for something");
        var club = c.ClubId;
        var season = YourSeason(c);
        var day = c.Date;
        var f = Finance(club);
        var b = BoardCharacterOf(club, season);

        BoardAskResult Done(string answer, string? condition, string status, string said, long? soldFrom = null)
        {
            _conn.Execute("""
                INSERT INTO career_board_ask (club_id, season, date, kind, amount, answer, condition, sold_from, status, said)
                VALUES (@club, @season, @day, @kind, @amount, @answer, @condition, @soldFrom, @status, @said)
                """, new { club, season, day = Iso(day), kind, amount, answer, condition, soldFrom, status, said });
            return new BoardAskResult(answer, condition, said);
        }

        switch (kind)
        {
            case BoardAskKinds.ToWages:
            {
                if (amount > f.TransferBudget) throw new InvalidOperationException("there is not that much in the transfer budget");
                var weekly = amount / 52;
                var income = Math.Max(1, SeasonIncome(club, f));
                // the one move a careful board refuses: wages are what sink a club like this
                if (b is { Careful: >= 0.6 } && (f.WageBill + weekly) * 52 > income * 0.6)
                    return Done("no", null, "refused", "No. Wages are what sink clubs like this one. A fee is paid once.");
                _conn.Execute("UPDATE career_club SET transfer_budget = transfer_budget - @amount, wage_budget = wage_budget + @weekly WHERE club_id = @club",
                    new { amount, weekly, club });
                return Done("yes", null, "done", $"€{Money(amount)} of the transfer budget is now €{Money(weekly)} a week for wages.");
            }
            case BoardAskKinds.ToTransfers:
            {
                var room = Math.Max(0, f.WageBudget - f.WageBill);
                if (amount > room) throw new InvalidOperationException("there is not that much of the wage budget spare");
                var fee = amount * 52;
                _conn.Execute("UPDATE career_club SET wage_budget = wage_budget - @amount, transfer_budget = transfer_budget + @fee WHERE club_id = @club",
                    new { amount, fee, club });
                return Done("yes", null, "done", $"€{Money(amount)} a week of the wage budget is now €{Money(fee)} to spend on players.");
            }
            case BoardAskKinds.Transfer or BoardAskKinds.Wage:
                break;
            default:
                throw new InvalidOperationException("ask for transfer money, wages, or a move between them");
        }

        // money: the job first, then a no it has already given, then what it can find
        if (c.BoardConfidence < Board.WarningBelow)
        {
            BoardBy(day, -1, "You asked for money with your job in question");
            return Done("no", null, "refused", "Not while we are talking about your job.");
        }
        var since = Iso(day.AddDays(-AskRemembered));
        var lastNo = _conn.ExecuteScalar<string?>("""
            SELECT max(date) FROM career_board_ask WHERE club_id = @club AND kind = @kind AND answer = 'no' AND date >= @since
            """, new { club, kind, since });
        if (lastNo != null)
        {
            BoardBy(day, -1, "You asked again after a no");
            var ago = day.DayNumber - DateOnly.ParseExact(lastNo, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber;
            return Done("no", null, "refused", $"You asked {(ago == 0 ? "earlier today" : ago == 1 ? "yesterday" : $"{ago} days ago")}, and the answer has not changed.");
        }

        var willing = WillingToFind(c, f, b);
        // a wage rise is paid every week of every contract: a year of it is what the board weighs
        var cost = kind == BoardAskKinds.Wage ? amount * 52 : amount;
        if (kind == BoardAskKinds.Wage) willing = (long)(willing * (1 - 0.5 * (b?.Careful ?? 0.5)));
        var what = kind == BoardAskKinds.Wage ? $"€{Money(amount)} a week more for wages" : $"€{Money(amount)} more to spend";
        if (cost <= willing)
        {
            Grant(club, kind, amount);
            return Done("yes", null, "done", Gives(b, what));
        }
        if (cost <= willing * 2)
        {
            if (b != null && (b.Careful >= 0.5 || b.Develops >= 0.5))
                return Done("yes", "sell", "waiting",
                    $"{UpperFirst(what)}, once you have sold for €{Money(cost / 2)}. Sell first, then buy.",
                    soldFrom: f.Season.TransfersIn);
            if (b is { Hungry: >= 0.5 } && LeagueAsk(c, YourSeason(c)) is { Target: > 1 } league)
            {
                var better = league.Target - 1;
                var text = LeagueTextFor(c, league, better);
                ReplaceAsk(c, league, day, better, text,
                    $"{league.Detail} Raised when you asked the board for {what}.", ObjectiveWeights.Must,
                    $"Raised for {what}.");
                Grant(club, kind, amount);
                return Done("yes", "target", "done", $"{UpperFirst(what)}. And for it, {LowerFirst(text)}.");
            }
        }
        return Done("no", null, "refused", NoMoney(b, f));
    }

    /// <summary>
    /// What the board would find without asking anything back: a share of the bank beyond two
    /// months of wages, more for a backed board and one that trusts you, less for a careful one.
    /// </summary>
    static long WillingToFind(Row c, FinanceView f, BoardCharacter? b)
    {
        var spare = Math.Max(0, f.Balance - f.WageBill * 9);
        var share = Math.Clamp(0.2 + 0.4 * (b?.Backed ?? 0) - 0.25 * (b?.Careful ?? 0.5) + (c.BoardConfidence - 50) / 150.0, 0, 0.8);
        return (long)(spare * share);
    }

    void Grant(long club, string kind, long amount) =>
        _conn.Execute(kind == BoardAskKinds.Wage
            ? "UPDATE career_club SET wage_budget = wage_budget + @amount WHERE club_id = @club"
            : "UPDATE career_club SET transfer_budget = transfer_budget + @amount WHERE club_id = @club", new { amount, club });

    ObjectiveRow? LeagueAsk(Row c, int season) => _conn.Rows<ObjectiveRow>($"""
        SELECT {ObjectiveColumns} FROM career_objective
        WHERE season = @season AND club_id = @club AND kind = '{ObjectiveKinds.League}' AND outcome IS NULL
        """, new { season, club = c.ClubId }).FirstOrDefault();

    /// <summary>
    /// A yes that waits for sales: the money comes the week your fees received since the ask reach
    /// half of it. Read every Monday; a season that ends first ends it.
    /// </summary>
    internal void ReleaseWaitingAsks(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var season = YourSeason(c);
        var waiting = _conn.Rows<BoardAskRow>($"{AskColumns} WHERE club_id = @club AND status = 'waiting'", new { club = c.ClubId });
        if (waiting.Count == 0) return;
        var sold = Finance(c.ClubId).Season.TransfersIn;
        foreach (var a in waiting)
        {
            var asked = _conn.ExecuteScalar<long>("SELECT season FROM career_board_ask WHERE id = @id", new { id = a.Id });
            if (asked != season)
            {
                _conn.Execute("UPDATE career_board_ask SET status = 'lapsed' WHERE id = @id", new { id = a.Id });
                continue;
            }
            var cost = a.Kind == BoardAskKinds.Wage ? a.Amount * 52 : a.Amount;
            if (sold - (a.SoldFrom ?? 0) < cost / 2) continue;
            Grant(c.ClubId, a.Kind, a.Amount);
            _conn.Execute("UPDATE career_board_ask SET status = 'done' WHERE id = @id", new { id = a.Id });
            Send(day, "board", "The board has released the money",
                $"You have sold, as it asked: {(a.Kind == BoardAskKinds.Wage ? $"€{Money(a.Amount)} a week more for wages" : $"€{Money(a.Amount)} more to spend")} is yours.",
                importance: Importance.Normal);
        }
    }

    static string Gives(BoardCharacter? b, string what) => Leans(b) switch
    {
        "careful" => $"{UpperFirst(what)}. Every euro of it will be counted.",
        "hungry" => $"{UpperFirst(what)}. Spend it on winning.",
        "develops" => $"{UpperFirst(what)}. Spend it on players who will be worth more.",
        "local" => $"{UpperFirst(what)}. The town will want to see where it went.",
        _ => $"{UpperFirst(what)}. The board trusts you with it.",
    };

    static string NoMoney(BoardCharacter? b, FinanceView f) => Leans(b) switch
    {
        "careful" => $"No. There is €{Money(f.Balance)} in the bank and a wage bill of €{Money(f.WageBill)} a week to pay out of it.",
        "hungry" => "Not that much. Win with what you have, and ask again.",
        "develops" => "No. This club does not buy its way anywhere. Sell, and the money follows.",
        _ => "No. The money is not there for that.",
    };
}

/// <summary>What you may ask the board for, the budgets as they stand, and what you asked this season.</summary>
public sealed record BoardAskView(long TransferBudget, long WageBudget, long WageBill, IReadOnlyList<BoardAskOption> Options,
                                  IReadOnlyList<BoardAskedView> Asked);

/// <summary>One kind of ask, the amounts you can ask for (a week's for wages), and your assistant's read of the books.</summary>
public sealed record BoardAskOption(string Kind, string Label, IReadOnlyList<long> Amounts, string Read);

/// <summary>Something asked: yes or no, the condition on a yes (sell, target), whether it is done or waiting, and the board's words.</summary>
public sealed record BoardAskedView(string Date, string Kind, long Amount, string Answer, string? Condition, string Status, string Said);

public sealed record BoardAskResult(string Answer, string? Condition, string Said);
