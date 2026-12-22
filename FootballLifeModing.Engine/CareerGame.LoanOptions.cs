using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// An option to buy a man at the end of his loan (docs/loans.md, "An option to buy").
//
// It used to be dead from end to end: the screen never sent one, the lending club would have
// written down any fee it was handed without a word, and nobody ever took one up — a loan ended in
// a transfer only when it carried an obligation, and no loan ever did. Now it is what it is in
// football: a fee argued with his club when the loan is agreed (CareerGame.Loans, Borrow), and a
// choice the borrowing club makes when the loan ends. Taking it is not the end of it: the player
// still has to agree his contract, and one who will not goes back to the club that owns him.
public sealed partial class CareerGame
{
    /// <summary>How long before a loan ends you are asked whether you will take the option.</summary>
    const int OptionNoticeDays = 30;

    /// <summary>
    /// What a club opens at for an option on one of its men: what he is worth to a buyer
    /// (<see cref="FeeValue"/>), and more for a young man with a good deal more in him, because
    /// what it is selling then is what he will become.
    /// </summary>
    internal long OptionPrice(long owner, long playerId, int level, int age, DateOnly d)
    {
        var potential = PotentialOf(playerId, level, age, owner);
        var worth = FeeValue(Economy.Value(level, age, potential), ContractOf(playerId)?.Ends, d);
        var future = 1 + Math.Min(OptionFutureMost, Math.Max(0, potential - level) * OptionFuturePerLevel);
        return Economy.Round(worth * future);
    }

    const double OptionFuturePerLevel = 0.03, OptionFutureMost = 0.5;

    /// <summary>
    /// Takes up the option on a man you have on loan: he joins for the fee agreed when the loan
    /// ends, if he agrees a contract. His answer is his own (<see cref="Goes"/>): asked to stay
    /// where he has spent the season, at what he asks, a man who would rather go home says so,
    /// and the option is gone.
    /// </summary>
    public LoanResult TakeOption(long playerId)
    {
        var c = Require();
        var at = AtWork(c);
        var loan = LoanOf(playerId) ?? throw new InvalidOperationException("he is not on loan");
        if (loan.ClubId != at) throw new InvalidOperationException("he is not on loan with you");
        if (loan.OptionFee is not { } fee) throw new InvalidOperationException("his loan has no option to buy");
        if (loan.Obligation != 0) throw new InvalidOperationException("his loan already obliges you to buy him");
        if (loan.OptionTaken is { } answered)
            throw new InvalidOperationException(answered == 1 ? "you have already taken up the option" : "the option has lapsed");
        var name = PlayerName(playerId);
        if (fee > Budgets(at).Transfer)
            return new LoanResult(false, $"The €{Money(fee)} to buy {name} is more than your transfer budget.");

        var level = LevelOf(playerId);
        var age = AgeOf(playerId, c.Date);
        var paid = ContractOf(playerId)?.Wage ?? Economy.Wage(Economy.Value(level, age));
        var wage = Asks(playerId, Economy.Value(level, age), level, age, paid, staying: false, 0, at, c.Date);
        var money = Finance(at);
        // what he will cost on top of the share of his wages you already pay
        var share = Economy.Round(paid * loan.WageShare / 100.0);
        if (money.WageBill - share + wage > money.WageBudget)
            return new LoanResult(false, $"{name} wants €{Money(wage)} a week to stay, which would take you over your wage budget.");
        var strength = LineCover.Eleven(Squad(at, c.Date).Select(p => p.Level));
        var (goes, why) = Goes(playerId, level, age, strength, wage, loan.OwnerClubId, at);
        if (!goes)
        {
            _conn.Execute("UPDATE loan SET option_taken = 0 WHERE player_id = @playerId", new { playerId });
            var text = $"{name} will not sign for you: he {why}. He goes back to {ClubName(loan.OwnerClubId)} when the loan ends.";
            Send(c.Date, "transfer", $"{name} turns the move down", text, "player", playerId);
            return new LoanResult(false, text);
        }
        _conn.Execute("UPDATE loan SET option_taken = 1, option_wage = @wage WHERE player_id = @playerId", new { playerId, wage });
        var done = $"You have taken up the option on {name}: he joins from {ClubName(loan.OwnerClubId)} for €{Money(fee)} "
                 + $"on {loan.Until}, on €{Money(wage)} a week.";
        Send(c.Date, "transfer", $"Option taken: {name}", done, "player", playerId);
        return new LoanResult(true, done);
    }

    /// <summary>Lets the option go: he goes back when the loan ends.</summary>
    public LoanResult DeclineOption(long playerId)
    {
        var c = Require();
        var at = AtWork(c);
        var loan = LoanOf(playerId) ?? throw new InvalidOperationException("he is not on loan");
        if (loan.ClubId != at || loan.OptionFee == null) throw new InvalidOperationException("there is no option of yours on him");
        if (loan.Obligation != 0) throw new InvalidOperationException("his loan obliges you to buy him");
        _conn.Execute("UPDATE loan SET option_taken = 0 WHERE player_id = @playerId", new { playerId });
        return new LoanResult(true, $"{PlayerName(playerId)} goes back to {ClubName(loan.OwnerClubId)} when the loan ends.");
    }

    /// <summary>
    /// A month before a loan of yours with an option ends, the question is put to you. Left
    /// unanswered, he goes back: an option nobody takes up is one let go.
    /// </summary>
    internal void OptionsDue(DateOnly d)
    {
        if (Current is not { } c || MyClub(c) is not { } at) return;
        var due = _conn.Rows<LoanRow>($"""
            SELECT {LoanColumns} FROM loan
            WHERE club_id = @at AND option_fee IS NOT NULL AND obligation = 0 AND option_taken IS NULL AND until = @day
            """, new { at, day = Iso(d.AddDays(OptionNoticeDays)) });
        foreach (var loan in due)
        {
            var name = PlayerName(loan.PlayerId);
            Send(d, "transfer", $"Option on {name}",
                $"{name}'s loan from {ClubName(loan.OwnerClubId)} ends on {loan.Until}. You can buy him for €{Money(loan.OptionFee!.Value)}, "
                + "if he agrees a contract; answer on Transfers → Loans. If you do nothing, he goes back.",
                "player", loan.PlayerId, importance: Importance.Stop);
        }
    }

    /// <summary>
    /// Whether a club of the world takes up its option on the man it has had on loan: he would
    /// start for it next season, it has the fee, the fee is no more than he is worth now — a man who
    /// grew on loan is a bargain, one who did not is not — and he will sign.
    /// </summary>
    internal bool TakesOption(LoanRow loan, DateOnly d)
    {
        if (loan.OptionFee is not { } fee) return false;
        if (fee > Budgets(loan.ClubId).Transfer) return false;
        var level = LevelOf(loan.PlayerId);
        var age = AgeOf(loan.PlayerId, d);
        var potential = PotentialOf(loan.PlayerId, level, age, loan.OwnerClubId);
        if (fee > FeeValue(Economy.Value(level, age, potential), ContractOf(loan.PlayerId)?.Ends, d)) return false;
        var squad = Squad(loan.ClubId, d);
        var others = squad.Where(p => p.Id != loan.PlayerId).Select(p => (p.Position, p.Level)).ToList();
        if (!LineCover.WouldStart(others, Formations.ByName(ShapeOf(loan.ClubId)), PositionOf(loan.PlayerId), level)) return false;
        var paid = ContractOf(loan.PlayerId)?.Wage ?? Economy.Wage(Economy.Value(level, age));
        var wage = Asks(loan.PlayerId, Economy.Value(level, age), level, age, paid, staying: false, 0, loan.ClubId, d);
        return Goes(loan.PlayerId, level, age, LineCover.Eleven(squad.Select(p => p.Level)), wage, loan.OwnerClubId, loan.ClubId).Goes;
    }
}
