using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// A deal of yours that is agreed and waits for the window: a man coming in (<c>In</c>) or going
/// out, on a transfer or a loan, and the day he moves.
/// </summary>
public sealed record AgreedDealView(long PlayerId, string Player, string Position, int Age, int Level,
                                    long FromClubId, string FromClub, long ToClubId, string ToClub, string Kind, long Fee, long Wage,
                                    int Years, int? WageShare, long? OptionFee, bool Obligation, string AgreedOn, string MovesOn, bool In);

/// <summary>
/// The question an option to buy puts to you: the fee agreed with the loan, what he is worth now,
/// what he would ask to stay, and what you would have left.
/// </summary>
public sealed record OptionQuoteView(long PlayerId, string Player, long OwnerClubId, string Owner, long Fee, string Until, string DecideBy,
                                     long Value, long WageAsk, long Budget, long WageRoom, bool? Taken);

/// <summary>
/// A club spending past its means in the window that is open: what it has paid out net against
/// what it had when the window opened, and its wage bill and balance.
/// </summary>
public sealed record TransferOverspend(bool Over, long Spent, long Budget, long WageBill, long WageBudget, long Balance);

// What the market screens read beside the deals themselves (docs/world-market-plan.md, items 1, 6,
// 8 and 13): your deals agreed out of a window, the option on a man you have on loan, the deals of
// the world that fell through, and the clubs spending past their means.
public sealed partial class CareerGame
{
    const string AgreedViewSql = """
        SELECT a.player_id, p.name, p.registered_position, p.birth_date, p.level, a.from_club_id, f.name, a.to_club_id, t.name,
               a.kind, a.fee, a.wage, a.years, a.wage_share, a.option_fee, a.obligation, a.agreed_on, a.moves_on
        FROM transfer_agreed a JOIN player p ON p.id = a.player_id JOIN club f ON f.id = a.from_club_id JOIN club t ON t.id = a.to_club_id
        """;

    IEnumerable<AgreedDealView> AgreedViews(string where, object args, DateOnly d, long? mine) =>
        _conn.Rows<(long Player, string Name, long Position, string BirthDate, long Level, long From, string FromName, long To, string ToName,
                    string Kind, long Fee, long Wage, long Years, long? Share, long? Option, long Obligation, string AgreedOn, string MovesOn)>(
                AgreedViewSql + "\n" + where, args)
            .Select(r => new AgreedDealView(r.Player, r.Name, Positions.Names[(int)r.Position], PlayerItem.AgeAt(r.BirthDate, d), (int)r.Level,
                r.From, r.FromName, r.To, r.ToName, r.Kind, r.Fee, r.Wage, (int)r.Years, r.Share is { } s ? (int)s : null, r.Option,
                r.Obligation != 0, r.AgreedOn, r.MovesOn, r.To == mine));

    /// <summary>Every deal of yours agreed and waiting for the window, in and out, the soonest first.</summary>
    public List<AgreedDealView> AgreedDeals()
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return [];
        return AgreedViews("WHERE a.to_club_id = @mine OR a.from_club_id = @mine ORDER BY a.moves_on, p.name", new { mine }, c.Date, mine).ToList();
    }

    /// <summary>The deal a man has agreed, as a screen shows it, if he has one.</summary>
    internal AgreedDealView? AgreedViewOf(long playerId, DateOnly d, long? mine) =>
        AgreedViews("WHERE a.player_id = @playerId", new { playerId }, d, mine).FirstOrDefault();

    /// <summary>What his club opens at for an option to buy a man you are asking to borrow.</summary>
    public long OptionAsk(long playerId)
    {
        var c = Require();
        var owner = _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId })
                    ?? throw new InvalidOperationException("he has no club");
        return OptionPrice(owner, playerId, LevelOf(playerId), AgeOf(playerId, c.Date), c.Date);
    }

    /// <summary>What taking up the option on a man you have on loan would mean.</summary>
    public OptionQuoteView OptionQuote(long playerId)
    {
        var c = Require();
        var at = AtWork(c);
        var loan = LoanOf(playerId) ?? throw new InvalidOperationException("he is not on loan");
        if (loan.ClubId != at || loan.OptionFee is not { } fee) throw new InvalidOperationException("there is no option of yours on him");
        var level = LevelOf(playerId);
        var age = AgeOf(playerId, c.Date);
        var value = Economy.Value(level, age);
        var paid = ContractOf(playerId)?.Wage ?? Economy.Wage(value);
        var wage = Asks(playerId, value, level, age, paid, staying: false, 0, at, c.Date);
        var money = Finance(at);
        var share = Economy.Round(paid * loan.WageShare / 100.0);
        var until = DateOnly.Parse(loan.Until, CultureInfo.InvariantCulture);
        // worth as a buyer reads him, what he may become counted, as a club of the world weighs its own option (TakesOption)
        var worth = FeeValue(Economy.Value(level, age, PotentialOf(playerId, level, age, loan.OwnerClubId)), ContractOf(playerId)?.Ends, c.Date);
        return new OptionQuoteView(playerId, PlayerName(playerId), loan.OwnerClubId, ClubName(loan.OwnerClubId), fee, loan.Until,
            Iso(until), worth, wage, Budgets(at).Transfer,
            money.WageBudget - money.WageBill + share - Pending(at).Wages, loan.OptionTaken is { } t ? t == 1 : null);
    }

    /// <summary>
    /// Whether a club is spending past its means, read for the window that is open: null when the
    /// window asked about is not the one being played, since the budget kept is this window's.
    /// </summary>
    internal TransferOverspend? OverspendOf(long club, string period)
    {
        var d = Require().Date;
        if (period != PeriodOf(Iso(d))) return null;
        var (over, spent, budget) = Overspending(club, d);
        var row = _conn.Rows<(long Bill, long Wage, long Balance)>(
            "SELECT wage_bill, wage_budget, balance FROM career_club WHERE club_id = @club", new { club }).FirstOrDefault();
        return new TransferOverspend(over, spent, budget, row.Bill, row.Wage, row.Balance);
    }

    /// <summary>
    /// The deals of the world that fell through in a window, as Transfer Centre rows: the club that
    /// held him as From, the club that wanted him as To, the fee offered, and the stage and reason.
    /// </summary>
    List<TransferDeal> Collapses(string period)
    {
        var (from, to, _) = PeriodRange(period);
        var rows = _conn.Rows<(long Id, string Date, long Player, string Name, string? BirthDate, long Position, long? NationId, string? Nation,
                               long Level, long? From, long To, long Fee, long Wage, string Stage, string Reason)>("""
            SELECT w.id, w.date, w.player_id, p.name, p.birth_date, p.registered_position, p.nation_id, pn.name, p.level,
                   w.from_club_id, w.to_club_id, w.fee, w.wage, w.stage, w.reason
            FROM career_world_collapse w JOIN player p ON p.id = w.player_id LEFT JOIN nation pn ON pn.id = p.nation_id
            WHERE w.date BETWEEN @from AND @to
            """, new { from, to });
        if (rows.Count == 0) return [];
        var ids = rows.SelectMany(r => new[] { r.From, (long?)r.To }).OfType<long>().Distinct().ToList();
        var sides = _conn.Rows<SideRow>(SideSql + "\nWHERE c.id IN @ids", new { ids }).ToDictionary(s => s.Id, Side);
        var list = new List<TransferDeal>(rows.Count);
        foreach (var r in rows)
        {
            if (!sides.TryGetValue(r.To, out var buyer)) continue;
            var date = DateOnly.ParseExact(r.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var pos = (int)r.Position;
            list.Add(new TransferDeal(r.Id, r.Date, r.Player, r.Name,
                pos >= 0 && pos < Schemas.Positions.Length ? Schemas.Positions[pos] : "",
                pos >= 0 && pos < Lines.Length ? Lines[pos] : "", r.BirthDate != null ? PlayerItem.AgeAt(r.BirthDate, date) : 0,
                r.Nation, r.NationId, ReadLevel((int)r.Level, r.Player, KnowledgeOf(r.Player)), r.Fee, FellThrough,
                r.From is { } f ? sides.GetValueOrDefault(f) : null, buyer, false, [], r.Stage, r.Reason, r.Wage));
        }
        return list;
    }

    /// <summary>The Transfer Centre's name for a deal that fell through, which is also its filter.</summary>
    internal const string FellThrough = "Fell through";
}
