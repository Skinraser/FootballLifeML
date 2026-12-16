using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Leaving a sponsorship early (docs/sponsorship.md, "Exit fees"). Every deal has a price for
// leaving it, both ways: a share of the guaranteed money still to come (Sponsorship.ExitPc). You can
// pay it to buy a deal out and put the slot back on the market; a sponsor pays it to walk away from
// a club that has fallen so far that staying costs it more than leaving (Sponsorship.Walks), read on
// 30 June when the divisions have changed. No chance in either: the figures decide.
public sealed partial class CareerGame
{
    bool _sponsorExitReady;

    /// <summary>The column a deal keeps its club's standing at signing in, added to a save from before it.</summary>
    void EnsureSponsorExitColumn()
    {
        if (_sponsorExitReady) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_sponsor'") > 0
            && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_sponsor') WHERE name = 'signed_standing'") == 0)
            _conn.Execute("ALTER TABLE career_sponsor ADD COLUMN signed_standing INTEGER");
        _sponsorExitReady = true;
    }

    /// <summary>What a club is to a sponsor today: what its squad is worth, its standing, and its appeal.</summary>
    (long Value, int Standing, double Appeal) SponsorPull(long club, DateOnly day, int season)
    {
        var squad = Squad(club, day);
        var value = squad.Sum(p => Economy.Value(p.Level, p.Age));
        var standing = squad.Count == 0 ? 40 : Standing(squad.Select(p => (double)p.Level).OrderByDescending(l => l).Take(11).Average());
        var inEurope = _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE club_id = @club AND edition IN @years",
            new { club, years = new[] { season, season + 1 } }) > 0;
        return (value, standing, Sponsorship.Appeal(standing, inEurope) * Fans.Commercial(Reckoned(club)));
    }

    /// <summary>What a slot of this shape would be offered today, a season.</summary>
    long SlotToday(long club, string slot, string kind, long value, double appeal)
    {
        var share = Sponsorship.Slots.First(s => s.Slot == slot).Share;
        var shape = Sponsorship.Shapes.First(s => s.Kind == kind);
        return Sponsorship.Annual(Economy.Round(Sponsorship.SlotValue(value, share, appeal) * Math.Min(1, MoneyOf(club))), shape, 1);
    }

    /// <summary>Seasons a deal still has to run from today, the rest of this one as a fraction.</summary>
    static double YearsLeft(long until, int season, DateOnly today)
    {
        var rest = Math.Clamp((SeasonCalendar.End(season).DayNumber - today.DayNumber) / 365.0, 0, 1);
        return Math.Max(0, until - season) + rest;
    }

    // ---- you buying one out ----

    /// <summary>What leaving one of your deals would cost, and what the slot would fetch today.</summary>
    public SponsorExitView SponsorExit(string slot)
    {
        var c = Require();
        var club = AtWork(c);
        EnsureSponsorExitColumn();
        var deal = DealsOf(club).FirstOrDefault(x => x.Row.Slot == slot);
        if (deal.Row == null) throw new InvalidOperationException("no deal in that slot");
        var standingThen = _conn.ExecuteScalar<long?>("SELECT signed_standing FROM career_sponsor WHERE id = @id", new { id = deal.Row.Id });
        var (value, standing, appeal) = SponsorPull(club, c.Date, c.SeasonYear);
        var years = YearsLeft(deal.Row.Until, c.SeasonYear, c.Date);
        var pc = Sponsorship.ExitPc(deal.Row.Kind, standing, (int?)standingThen);
        var fee = Sponsorship.ExitFee(deal.Worth, years, pc);
        var today = SlotToday(club, slot, deal.Row.Kind, value, appeal);
        var gain = Economy.Round((today - deal.Worth) * years) - fee;
        var read = deal.Row.Kind == Sponsorship.Kinds.Short
            ? "A one-year deal costs nothing to leave, but it is over in the summer anyway: there is little to gain by going now."
            : gain > deal.Worth / 4
                ? $"On these figures the club comes out about €{Money(gain)} ahead over what the deal has left, if a company pays what the slot is worth today."
                : gain > 0
                    ? $"It would just about pay: about €{Money(gain)} over what is left, and only if the new deal is as good as the slot is worth today."
                    : $"It would cost the club about €{Money(-gain)} over what is left. The slot is not worth enough more today to pay for leaving.";
        if (deal.Row.BonusPc > 0) read += " Leaving also gives up this season's bonus.";
        return new SponsorExitView(slot, SlotName(slot), deal.Row.Sponsor, deal.Worth, Math.Round(years, 1), pc, fee, today, gain, read);
    }

    /// <summary>Pays a deal off. The slot is empty from today and three offers come on the 1st.</summary>
    public string BuyOutSponsor(string slot)
    {
        var c = Require();
        var club = AtWork(c);
        var quote = SponsorExit(slot);
        var before = DealWorth(club).Payable;
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("DELETE FROM career_sponsor WHERE club_id = @club AND slot = @slot", new { club, slot }, tx);
            // booked against the commercial line, so next summer's budget reads it net
            _conn.Execute("UPDATE career_club SET balance = balance - @fee, in_commercial = in_commercial - @fee WHERE club_id = @club",
                new { club, fee = quote.Fee }, tx);
            tx.Commit();
        }
        RefreshCommercial(club);
        // and what it paid comes off the wage budget, as a new deal's share went on it (Sign)
        var lost = before - DealWorth(club).Payable;
        if (lost > 0)
            _conn.Execute("UPDATE career_club SET wage_budget = max(0, wage_budget - @weekly) WHERE club_id = @club",
                new { club, weekly = Economy.Round(lost * ClubFinance.WageShare / 52.0) });
        Send(c.Date, "sponsor", $"{quote.Sponsor} are off the {quote.SlotName.ToLowerInvariant()}",
            $"The club has paid €{Money(quote.Fee)} to end the deal. The slot is empty, and new companies make their offers on the 1st.");
        return $"{quote.Sponsor} are gone for €{Money(quote.Fee)}. Offers for the {quote.SlotName.ToLowerInvariant()} come on the 1st.";
    }

    // ---- a sponsor walking out ----

    /// <summary>
    /// 30 June, the divisions settled: every deal still to run is weighed by its sponsor, and one
    /// that now costs it more to keep than to leave is ended, its fee paid to the club. The world's
    /// clubs and yours alike; only yours is told.
    /// </summary>
    void WalkOutSponsors(int season, DateOnly at, Dictionary<long, long> worth, Dictionary<long, int> standings,
                         Dictionary<long, int> tiers, HashSet<long> inEurope)
    {
        EnsureSponsorExitColumn();
        var deals = _conn.Rows<(long Id, long Club, string Slot, string Sponsor, string Kind, long Annual, long DownPc, long UpPc,
                                long SignedTier, long Until, long? SignedStanding)>($"""
            SELECT id, club_id, slot, sponsor, kind, annual, down_pc, up_pc, signed_tier, until, signed_standing
            FROM career_sponsor WHERE until >= @season AND kind <> '{Sponsorship.Kinds.Short}'
            """, new { season }).ToList();
        var mine = Current is { } career && Managing(career) ? career.ClubId : (long?)null;
        var walked = new List<(long Id, long Club, string Slot, string Sponsor, long Fee)>();
        foreach (var d in deals)
        {
            if (!worth.TryGetValue(d.Club, out var value)) continue;
            var standing = standings.GetValueOrDefault(d.Club, 40);
            var appeal = Sponsorship.Appeal(standing, inEurope.Contains(d.Club));
            var today = SlotToday(d.Club, d.Slot, d.Kind, value, appeal);
            var payable = Sponsorship.Payable(d.Annual, (int)d.SignedTier, tiers.GetValueOrDefault(d.Club, 1), (int)d.DownPc, (int)d.UpPc);
            var years = d.Until - season + 1;
            var fee = Sponsorship.ExitFee(payable, years, Sponsorship.ExitPc(d.Kind, standing, (int?)d.SignedStanding));
            if (Sponsorship.Walks(payable, today, years, fee)) walked.Add((d.Id, d.Club, d.Slot, d.Sponsor, fee));
        }
        if (walked.Count == 0) return;
        // Dapper takes rows as objects with named members, not tuples
        var rows = walked.Select(w => new { w.Id, w.Club, w.Fee }).ToList();
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("DELETE FROM career_sponsor WHERE id = @Id", rows, tx);
            _conn.Execute("UPDATE career_club SET balance = balance + @Fee, in_commercial = in_commercial + @Fee WHERE club_id = @Club",
                rows, tx);
            tx.Commit();
        }
        foreach (var w in walked.Where(w => w.Club == mine))
            Send(at, "sponsor", $"{w.Sponsor} have walked away from the {SlotName(w.Slot).ToLowerInvariant()}",
                $"The deal had become worth far more than the club is to them now, so they have paid the €{Money(w.Fee)} it costs to leave "
                + "rather than keep paying it. The money is in the bank; the slot is empty, and new companies make their offers when the season starts.",
                importance: Importance.Stop);
    }
}

/// <param name="YearsLeft">Seasons the deal still has to run, the rest of this one as a fraction.</param>
/// <param name="ExitPc">The share of the money still to come that leaving costs.</param>
/// <param name="Today">What a slot of this shape would be offered today, a season.</param>
/// <param name="Gain">What leaving and signing at today's worth comes to over what is left, after the fee.</param>
public sealed record SponsorExitView(string Slot, string SlotName, string Sponsor, long Payable, double YearsLeft, int ExitPc,
                                     long Fee, long Today, long Gain, string Read);
