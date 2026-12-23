using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// What a deal leaves behind (docs/transfer-deals-plan.md, 1.1 to 1.3).
//
// A fee was one number paid on the day. Now a deal of yours can be paid over seasons, carry money
// that follows only if something happens, and give the club that sold a share of the profit when he
// is sold on. What is still to come is a row in career_deal_clause, looked at once a day: a part
// falls due on 1 July, an add-on when he gets there, a share the day he is sold, and what can no
// longer happen lapses. Only deals with you on one side write any: the world's own stay one fee.

/// <summary>What a side counts each of the terms at, for the popup: never what it would settle for.</summary>
/// <param name="Words">Why, for each term that has one to give, by its name.</param>
public sealed record DealCountView(long Fee, long Now, DealCount Count, IReadOnlyDictionary<string, string> Words);

/// <summary>One thing still to be paid on a transfer, or that may be.</summary>
/// <param name="Kind">instalment, apps, goals, trophy or sell_on.</param>
/// <param name="Amount">The money; for a share of the profit, what he has to be sold over.</param>
/// <param name="In">Whether it comes to you.</param>
/// <param name="So">How far along he is, when that can be counted.</param>
public sealed record OwedRow(long Id, string Kind, long PlayerId, string Player, string Club, long ClubId, long Amount, int? Share, int? Threshold,
                             string? Due, bool In, int? So, int Left);

/// <param name="NextSeason">What next 1 July does to the transfer budget.</param>
public sealed record OwedView(long Owe, long MayOwe, long Owed, long NextSeason, string? NextDue, IReadOnlyList<OwedRow> Rows);

public sealed partial class CareerGame
{
    internal static class ClauseKinds
    {
        public const string Instalment = "instalment", Apps = "apps", Goals = "goals", Trophy = "trophy", SellOn = "sell_on";
    }

    sealed record ClauseRow(long Id, long PlayerId, string Kind, long Payer, long Payee, long Amount, long? Share, long? Threshold,
                            long Base, string? Due);

    const string ClauseColumns = """
        id AS Id, player_id AS PlayerId, kind AS Kind, payer_club_id AS Payer, payee_club_id AS Payee, amount AS Amount, share AS Share,
        threshold AS Threshold, base AS Base, due AS Due
        """;

    // ---- the terms an offer carries while it is still an offer ----

    static class TermsOf { public const string Sent = "sent", Asked = "asked", Agreed = "agreed", Bid = "bid",
        SentContract = "sent-contract", AskedContract = "asked-contract"; }

    static readonly JsonSerializerOptions TermsJson = new(JsonSerializerDefaults.Web);

    /// <summary>Keeps what an offer carries beside its fee. A plain fee keeps nothing.</summary>
    /// <param name="later">What of the fee is not paid on the day, which is not held from the budget either.</param>
    void KeepTerms(string of, long id, DealTerms? t, long later = 0, SqliteTransaction? tx = null)
    {
        _conn.Execute("DELETE FROM career_deal_terms WHERE of = @of AND ref_id = @id", new { of, id }, tx);
        if (t is { Plain: false })
            _conn.Execute("INSERT INTO career_deal_terms (of, ref_id, terms, later) VALUES (@of, @id, @terms, @later)",
                new { of, id, terms = JsonSerializer.Serialize(t, TermsJson), later }, tx);
    }

    DealTerms? TermsKept(string of, long id) =>
        _conn.ExecuteScalar<string?>("SELECT terms FROM career_deal_terms WHERE of = @of AND ref_id = @id", new { of, id }) is { } json
            ? JsonSerializer.Deserialize<DealTerms>(json, TermsJson) : null;

    // ---- what they are worth ----

    /// <summary>What a club weighing his move from one side to the other can see of what may follow.</summary>
    /// <param name="counting">The club doing the counting, whose need for money today it is.</param>
    DealOutlook OutlookFor(long playerId, long? counting, long buyer, int years, DateOnly d)
    {
        var level = LevelOf(playerId);
        var age = AgeOf(playerId, d);
        var potential = PotentialNow(playerId, level, age);
        var need = counting is { } k && _conn.Rows<(long Balance, long Budget, long Bill)>(
            "SELECT balance, wage_budget, wage_bill FROM career_club WHERE club_id = @k", new { k = FamilyRoot(k) }).FirstOrDefault() is var m
            ? Listing.Need(m.Balance, m.Budget, m.Bill) : 0;
        var status = StatusIn(Squad(buyer, d), playerId, level, age);
        var playing = status switch { SquadStatus.Key => 0.85, SquadStatus.Regular => 0.75, SquadStatus.Rotation => 0.4, _ => 0.15 };
        // what he has scored in his last two seasons on the pitch; a man with none to go by is read by his place
        var season = Require().SeasonYear;
        var (apps, goals) = _conn.Rows<(long, long)>(
            "SELECT coalesce(sum(apps), 0), coalesce(sum(goals), 0) FROM player_season WHERE player_id = @playerId AND season >= @since",
            new { playerId, since = season - 1 }).First();
        var position = PositionOf(playerId);
        var usual = position == Positions.GK ? 0 : LineCover.Of(position) switch { var l when l == LineCover.Of(Positions.CF) => 0.4, _ => 0.08 };
        // ten matches of the usual weigh against what he has done, so three goals in four games is not a striker for ever
        var perMatch = (goals + usual * 10) / (apps + 10.0);
        // half of what he may still become, at the age he is best sold: what a club selling a future has in mind
        var later = Economy.Value((int)Math.Round(level + Math.Max(0, potential - level) * 0.6), Math.Max(age, BestSold));
        return new DealOutlook(need, playing, perMatch, DealCounting.TitleChance(PlaceByStrength(buyer)), later, Math.Max(0, BestSold - age), years);
    }

    /// <summary>The age a man is sold for the most.</summary>
    const int BestSold = 25;

    /// <summary>A seller asks for a share of the next sale only of a man this young.</summary>
    const int AsksShareTo = 23;

    /// <summary>His ceiling as the career has it, or as it would work it out.</summary>
    int PotentialNow(long playerId, int level, int age) => (int)(
        _conn.ExecuteScalar<long?>("SELECT potential FROM player_growth WHERE player_id = @playerId", new { playerId })
        ?? PotentialOf(playerId, level, age, _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId })));

    /// <summary>Where a club's strength puts it in its own league: 1 for the strongest.</summary>
    int PlaceByStrength(long club) => 1 + _conn.ExecuteScalar<int>("""
        SELECT count(*) FROM career_strength s JOIN club c ON c.id = s.club_id JOIN club me ON me.id = @club
        WHERE c.competition_id = me.competition_id AND s.club_id <> @club
          AND s.strength > coalesce((SELECT strength FROM career_strength WHERE club_id = @club), 0)
        """, new { club });

    /// <summary>What his club would count this offer of yours at, for the popup as you change it.</summary>
    public DealCountView CountTerms(long playerId, long fee, DealTerms terms, int? years = null)
    {
        terms.Check();
        var c = Require();
        var mine = AtWork(c);
        var seller = _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId });
        var o = OutlookFor(playerId, seller, mine, years ?? 3, c.Date);
        var count = DealCounting.Count(fee, terms, o);
        var words = new Dictionary<string, string>();
        if (terms.Seasons > 1) words["seasons"] = o.Need > 0.2 ? "they need the money now" : "for the wait";
        if (terms.Apps > 0) words["apps"] = o.Playing >= 0.7 ? "he would start for you" : o.Playing >= 0.4 ? "he would be in and out of your side" : "they do not see him playing for you";
        if (terms.Goals > 0) words["goals"] = count.Goals >= terms.Goals * 0.6 ? "he scores enough" : "they do not see him scoring that many";
        if (terms.Trophy > 0) words["trophy"] = o.TitleChance >= 0.3 ? "you are among the favourites" : "they do not expect you to win one";
        if (terms.SellOn > 0) words["sellOn"] = count.SellOn > 0 ? "he can still get better" : "he will not be sold for more";
        if (count.Capped)
            foreach (var k in new[] { "apps", "goals", "trophy" }.Where(words.ContainsKey).ToList()) words[k] = "they want more of it as a fee";
        return new DealCountView(fee, terms.Now(fee), count, words);
    }

    /// <summary>
    /// The share of the next sale that would make this offer do, for a club selling a young man it
    /// thinks will be worth more: null when he is not one, or no share they could ask would close it.
    /// </summary>
    int? ShareTheyWant(DealOutlook o, int age, long fee, DealTerms t, long wants)
    {
        if (age > AsksShareTo || o.Later <= fee) return null;
        for (var share = Math.Max(t.SellOn + DealTerms.SellOnStep, 10); share <= DealTerms.MostSellOn; share += DealTerms.SellOnStep)
            if (DealCounting.Count(fee, t with { SellOn = share }, o).Total >= wants) return share;
        return null;
    }

    // ---- a deal is done ----

    /// <summary>What he has done for a club so far, which an add-on counts on from.</summary>
    (long Apps, long Goals) DoneFor(long playerId, long club, SqliteTransaction? tx = null) => _conn.Rows<(long, long)>(
        "SELECT coalesce(sum(apps), 0), coalesce(sum(goals), 0) FROM player_season WHERE player_id = @playerId AND club_id = @club",
        new { playerId, club }, tx).First();

    /// <summary>Every league, cup and continental title a club has won in the career.</summary>
    long TitlesOf(long club, SqliteTransaction? tx = null) => _conn.ExecuteScalar<long>("""
        SELECT (SELECT count(*) FROM career_league_final WHERE club_id = @club AND position = 1)
             + (SELECT count(*) FROM career_cup_won WHERE club_id = @club)
             + (SELECT count(*) FROM career_cont_won WHERE club_id = @club)
        """, new { club }, tx);

    void WriteClauses(long playerId, long from, long to, long fee, int years, DealTerms t, DateOnly d, SqliteTransaction tx)
    {
        void Row(string kind, long amount, int? share = null, int? threshold = null, long start = 0, DateOnly? due = null) => _conn.Execute("""
            INSERT INTO career_deal_clause (player_id, kind, payer_club_id, payee_club_id, amount, share, threshold, base, due, status, made)
            VALUES (@playerId, @kind, @to, @from, @amount, @share, @threshold, @start, @due, 'open', @made)
            """, new { playerId, kind, to, from, amount, share, threshold, start, due = due is { } x ? Iso(x) : null, made = Iso(d) }, tx);
        var season = ContractSeason(d);
        for (var i = 1; i < t.Seasons; i++) Row(ClauseKinds.Instalment, t.Part(fee), due: new DateOnly(season + i, 7, 1));
        // an add-on runs as long as the contract he signs with the deal
        var ends = ClubSeasonEnd(to, SeasonCalendar.End(season - 1 + Math.Max(1, years)));
        var (apps, goals) = DoneFor(playerId, to, tx);
        if (t.Apps > 0) Row(ClauseKinds.Apps, t.Apps, threshold: t.AppsAt, start: apps, due: ends);
        if (t.Goals > 0) Row(ClauseKinds.Goals, t.Goals, threshold: t.GoalsAt, start: goals, due: ends);
        if (t.Trophy > 0) Row(ClauseKinds.Trophy, t.Trophy, start: TitlesOf(to, tx), due: ends);
        if (t.SellOn > 0) Row(ClauseKinds.SellOn, fee, share: t.SellOn);
    }

    List<ClauseRow> OpenClauses(string where, object args, SqliteTransaction? tx = null) =>
        _conn.Rows<ClauseRow>($"SELECT {ClauseColumns} FROM career_deal_clause WHERE status = 'open' AND {where} ORDER BY id", args, tx);

    /// <summary>
    /// What the seller owes the club it bought him from, now that it has sold him: its share of what
    /// it made on him. Read before the money moves, because it comes off the fee the budgets see.
    /// </summary>
    List<(ClauseRow Clause, long Money)> SharesDue(long playerId, long seller, long fee) =>
        OpenClauses("player_id = @playerId AND kind = 'sell_on'", new { playerId })
            .Where(x => FamilyRoot(x.Payer) == FamilyRoot(seller))
            .Select(x => (x, Math.Max(0, fee - x.Amount) * (x.Share ?? 0) / 100)).ToList();

    void PayShares(List<(ClauseRow Clause, long Money)> shares, long fee, DateOnly d)
    {
        foreach (var (x, money) in shares)
        {
            if (money <= 0) { Close(x, "lapsed", d); continue; }
            // his sale has already put what is left of the fee in the budget, so this is the bank's
            PayClause(x, money, d, budget: false);
            Tell(x, d, money, $"{ClubName(x.Payer)} sold {PlayerName(x.PlayerId)} for €{Money(fee)}, a profit of €{Money(fee - x.Amount)}.",
                $"{x.Share}% of it is {ClubName(x.Payee)}'s");
        }
    }

    // ---- what falls due ----

    /// <summary>Once a day: the parts due, the add-ons reached, and what can no longer happen.</summary>
    internal void DealClauses(DateOnly d)
    {
        foreach (var x in OpenClauses("(kind <> 'instalment' OR due <= @d)", new { d = Iso(d) }))
        {
            var name = PlayerName(x.PlayerId);
            if (x.Kind == ClauseKinds.Instalment)
            {
                PayClause(x, x.Amount, d);
                Tell(x, d, x.Amount, $"A part of {name}'s fee was due today.", "It comes off this season's transfer budget");
                continue;
            }
            // his club, or the one he is on loan from: gone from the buyer, nothing more can come of it
            var at = LoanOf(x.PlayerId)?.OwnerClubId ?? _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @PlayerId", x);
            if (at is not { } club || FamilyRoot(club) != FamilyRoot(x.Payer) || (x.Due is { } last && string.CompareOrdinal(last, Iso(d)) < 0))
            {
                Close(x, "lapsed", d);
                continue;
            }
            if (x.Kind == ClauseKinds.SellOn) continue;
            var done = So(x);
            if (done < (x.Threshold ?? 1)) continue;
            PayClause(x, x.Amount, d);
            Tell(x, d, x.Amount, x.Kind switch
            {
                ClauseKinds.Apps => $"{name} has played {x.Threshold} matches for {ClubName(x.Payer)}.",
                ClauseKinds.Goals => $"{name} has scored {x.Threshold} goals for {ClubName(x.Payer)}.",
                _ => $"{ClubName(x.Payer)} have won a trophy with {name}.",
            }, "It was part of the deal that brought him");
        }
    }

    /// <summary>How far along an add-on is: matches, goals or titles since he came.</summary>
    long So(ClauseRow x) => x.Kind switch
    {
        ClauseKinds.Apps => DoneFor(x.PlayerId, x.Payer).Apps - x.Base,
        ClauseKinds.Goals => DoneFor(x.PlayerId, x.Payer).Goals - x.Base,
        ClauseKinds.Trophy => TitlesOf(x.Payer) - x.Base,
        _ => 0,
    };

    void Close(ClauseRow x, string status, DateOnly d) =>
        _conn.Execute("UPDATE career_deal_clause SET status = @status, settled = @d WHERE id = @Id", new { status, d = Iso(d), x.Id });

    /// <summary>The money changes hands: from the payer's bank and transfer budget, to the payee as any fee is.</summary>
    void PayClause(ClauseRow x, long money, DateOnly d, bool budget = true)
    {
        var payer = FamilyRoot(x.Payer);
        var payee = FamilyRoot(x.Payee);
        var (transfers, weekly) = payee == MyClub(Require()) ? SaleToBudgets(payee, money) : (money / 2, 0L);
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            UPDATE career_club SET balance = balance - @money, out_transfers = out_transfers + @money,
                                   transfer_budget = CASE WHEN @budget THEN max(min(transfer_budget, 0), transfer_budget - @money) ELSE transfer_budget END
            WHERE club_id = @payer
            """, new { money, payer, budget }, tx);
        _conn.Execute("""
            UPDATE career_club SET balance = balance + @money, in_transfers = in_transfers + @money,
                                   transfer_budget = transfer_budget + @transfers, wage_budget = wage_budget + @weekly
            WHERE club_id = @payee
            """, new { money, payee, transfers, weekly }, tx);
        _conn.Execute("UPDATE career_deal_clause SET status = 'paid', settled = @d, paid = @money WHERE id = @Id", new { d = Iso(d), money, x.Id }, tx);
        tx.Commit();
    }

    /// <summary>A line in the inbox, when it is your club's money.</summary>
    void Tell(ClauseRow x, DateOnly d, long money, string what, string why)
    {
        if (MyClub(Require()) is not { } mine) return;
        var paying = FamilyRoot(x.Payer) == mine;
        if (!paying && FamilyRoot(x.Payee) != mine) return;
        var text = paying
            ? $"{what} {why}: €{Money(money)} to {ClubName(x.Payee)}."
            : $"{what} {ClubName(x.Payer)} have paid you €{Money(money)}.";
        Send(d, "finance", paying ? $"€{Money(money)} paid for {PlayerName(x.PlayerId)}" : $"€{Money(money)} in for {PlayerName(x.PlayerId)}",
            text, "player", x.PlayerId);
    }

    // ---- what you see of it ----

    /// <summary>What your club owes on its transfers, what it may, and what it is owed.</summary>
    public OwedView Owed()
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return new OwedView(0, 0, 0, 0, null, []);
        string[] order = [ClauseKinds.Instalment, ClauseKinds.Apps, ClauseKinds.Goals, ClauseKinds.Trophy, ClauseKinds.SellOn];
        var family = LowerSides(mine).Append(mine).ToList();
        var open = OpenClauses("(payer_club_id IN @family OR payee_club_id IN @family)", new { family });
        var rows = open.Select(x =>
        {
            var comes = family.Contains(x.Payee);
            var other = comes ? x.Payer : x.Payee;
            var left = x.Kind == ClauseKinds.Instalment ? open.Count(y => y.PlayerId == x.PlayerId && y.Kind == x.Kind && y.Payer == x.Payer) : 1;
            return new OwedRow(x.Id, x.Kind, x.PlayerId, PlayerName(x.PlayerId), ClubName(other), other, x.Amount, (int?)x.Share, (int?)x.Threshold,
                x.Due, comes, x.Kind is ClauseKinds.Apps or ClauseKinds.Goals ? (int)So(x) : null, left);
        }).OrderBy(r => r.In).ThenBy(r => Array.IndexOf(order, r.Kind)).ThenBy(r => r.Due).ThenBy(r => r.Player).ToList();
        bool Certain(OwedRow r) => r.Kind == ClauseKinds.Instalment;
        var next = rows.Where(Certain).Min(r => r.Due);
        var coming = rows.Where(r => Certain(r) && r.Due == next).ToList();
        return new OwedView(rows.Where(r => Certain(r) && !r.In).Sum(r => r.Amount),
            rows.Where(r => !Certain(r) && !r.In && r.Kind != ClauseKinds.SellOn).Sum(r => r.Amount),
            rows.Where(r => Certain(r) && r.In).Sum(r => r.Amount),
            coming.Where(r => r.In).Sum(r => SaleToBudgets(mine, r.Amount).Transfers) - coming.Where(r => !r.In).Sum(r => r.Amount), next, rows);
    }
}
