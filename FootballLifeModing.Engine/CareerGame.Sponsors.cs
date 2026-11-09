using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Who pays to have their name on a club (docs/sponsorship.md).
//
// A club's commercial income was one number — a share of what its squad was worth, paid in
// twelfths and never thought about again. It is the sum of four signed deals now: the shirt, the
// kit, the ground and the sleeve. Each runs for a few seasons and then falls in, and what the
// next one is worth depends on how big a name the club has become since the last one.
//
// Every club in the world has them; only yours is ever ASKED. The world's boards take the best
// of what is in front of them the moment a slot falls empty, which is one statement over twelve
// thousand clubs. Yours puts three proposals of different shapes on your desk and waits.
public sealed partial class CareerGame
{
    /// <summary>Days a sponsor's proposal stays on the table before the board signs for you.</summary>
    const int SponsorDays = 30;

    internal sealed record SponsorRow(long Id, long ClubId, string Slot, string Sponsor, string Trade, string Kind,
                                      long Annual, long BonusPc, long DownPc, long UpPc, long SignedTier,
                                      long ReviewPc, long ReviewBoth, long ReviewPlace, long ReviewClubs,
                                      long Signed, long Until);

    internal sealed record SponsorOfferRow(long Id, long ClubId, string Slot, string Sponsor, string Trade, string Kind,
                                           long Annual, long BonusPc, long Years, long DownPc, long UpPc,
                                           long ReviewPc, long ReviewBoth, long ReviewPlace, long ReviewClubs,
                                           long Season, string Closes);

    const string SponsorColumns = "id AS Id, club_id AS ClubId, slot AS Slot, sponsor AS Sponsor, trade AS Trade, " +
                                  "kind AS Kind, annual AS Annual, bonus_pc AS BonusPc, down_pc AS DownPc, " +
                                  "up_pc AS UpPc, signed_tier AS SignedTier, review_pc AS ReviewPc, " +
                                  "review_both AS ReviewBoth, review_place AS ReviewPlace, review_clubs AS ReviewClubs, " +
                                  "signed AS Signed, until AS Until";

    const string SponsorOfferColumns = "id AS Id, club_id AS ClubId, slot AS Slot, sponsor AS Sponsor, trade AS Trade, " +
                                       "kind AS Kind, annual AS Annual, bonus_pc AS BonusPc, years AS Years, " +
                                       "down_pc AS DownPc, up_pc AS UpPc, review_pc AS ReviewPc, " +
                                       "review_both AS ReviewBoth, review_place AS ReviewPlace, " +
                                       "review_clubs AS ReviewClubs, season AS Season, closes AS Closes";

    // ---- signing them ----

    /// <summary>
    /// Settles every club's sponsorship for the season beginning, and answers what each one's
    /// deals are worth it a year — which is what its commercial income then is.
    ///
    /// A deal that has run out is torn up. A slot with nothing in it is filled: for the world,
    /// by its board taking the best of three proposals that moment; for your club, by putting
    /// the three in front of you, unless the career has not begun yet, in which case you inherit
    /// what the club had already signed before you walked in.
    /// </summary>
    internal Dictionary<long, long> SignSponsorships(int season, DateOnly at, Dictionary<long, long> worth,
                                                     Dictionary<long, int> standings, Dictionary<long, int> tiers)
    {
        if (worth.Count == 0) return [];
        _conn.Execute("DELETE FROM career_sponsor WHERE until < @season", new { season });
        var mine = Current is { } career && Managing(career) ? career.ClubId : (long?)null;
        var seed = Current?.Seed ?? 0;

        var have = _conn.Rows<(long Club, string Slot)>("SELECT club_id, slot FROM career_sponsor")
            .ToHashSet();
        var asked = _conn.Rows<(long Club, string Slot)>("SELECT club_id, slot FROM career_sponsor_offer")
            .ToHashSet();
        var inEurope = _conn.Rows<long>("SELECT DISTINCT club_id FROM career_cont_entry WHERE edition IN @years",
            new { years = new[] { season, season + 1 } }).ToHashSet();
        // where every club finished last season, which is both what a new deal is measured
        // against and what an old one's summer review reads
        var finishes = LastFinishes(season - 1);
        // A deal signed before the club had a season behind it has nothing to be measured
        // against. The first finish there is sets the mark, and the review starts from the
        // summer after it — which is what "reviewed against where you were" has to mean when
        // nobody knows yet where that was.
        if (finishes.Count > 0)
            _conn.Execute("""
                UPDATE career_sponsor SET review_place = @Place, review_clubs = @Clubs
                WHERE club_id = @Club AND review_pc > 0 AND review_place = 0
                """, finishes.Select(f => new { Club = f.Key, f.Value.Place, f.Value.Clubs }));

        var signings = new List<SignedDeal>();
        var offers = new List<OfferedDeal>();
        foreach (var (club, value) in worth)
        {
            var appeal = Sponsorship.Appeal(standings.GetValueOrDefault(club, 40), inEurope.Contains(club));
            foreach (var (slot, _, share) in Sponsorship.Slots)
            {
                if (have.Contains((club, slot))) continue;
                var rng = Seeded.Rng(seed, 61, club * 10 + HashOf(slot) % 10 + season);
                var worthHere = Sponsorship.SlotValue(value, share, appeal);
                var standing = standings.GetValueOrDefault(club, 40);
                var three = Proposals(rng, slot, worthHere, standing).ToList();
                // your club is asked; everybody else's board simply signs the best of them. A
                // career that has not started yet inherits what the club had already agreed.
                if (club == mine && Current != null)
                {
                    if (asked.Contains((club, slot))) continue;
                    var (was, field) = finishes.GetValueOrDefault(club, (0, 0));
                    offers.AddRange(three.Select(o => new OfferedDeal(club, slot, o.Sponsor, o.Trade, o.Kind,
                        o.Annual, o.BonusPc, o.Years, o.DownPc, o.UpPc, o.ReviewPc, o.ReviewBoth ? 1 : 0,
                        was, field, season, Iso(at.AddDays(SponsorDays)))));
                    continue;
                }
                var wants = Sponsorship.Preferred(rng, standing);
                var best = three.FirstOrDefault(o => o.Kind == wants) ?? three.MaxBy(Expected)!;
                var (finished, size) = finishes.GetValueOrDefault(club, (0, 0));
                signings.Add(new SignedDeal(club, slot, best.Sponsor, best.Trade, best.Kind, best.Annual,
                                            best.BonusPc, best.DownPc, best.UpPc, tiers.GetValueOrDefault(club, 1),
                                            best.ReviewPc, best.ReviewBoth ? 1 : 0, finished, size,
                                            season, season + best.Years - 1));
            }
        }
        if (signings.Count > 0)
            _conn.Execute("""
                INSERT OR IGNORE INTO career_sponsor (club_id, slot, sponsor, trade, kind, annual, bonus_pc,
                                                      down_pc, up_pc, signed_tier, review_pc, review_both,
                                                      review_place, review_clubs, signed, until)
                VALUES (@Club, @Slot, @Sponsor, @Trade, @Kind, @Annual, @BonusPc, @DownPc, @UpPc, @SignedTier,
                        @ReviewPc, @ReviewBoth, @ReviewPlace, @ReviewClubs, @Signed, @Until)
                """, signings);
        if (offers.Count > 0)
        {
            _conn.Execute("INSERT INTO career_sponsor_offer (club_id, slot, sponsor, trade, kind, annual, bonus_pc, years, " +
                          "down_pc, up_pc, review_pc, review_both, review_place, review_clubs, season, closes) " +
                          "VALUES (@Club, @Slot, @Sponsor, @Trade, @Kind, @Annual, @BonusPc, @Years, @DownPc, @UpPc, " +
                          "@ReviewPc, @ReviewBoth, @ReviewPlace, @ReviewClubs, @Season, @Closes)", offers);
            foreach (var slot in offers.Select(o => o.Slot).Distinct())
                if (Sponsorship.Slots.FirstOrDefault(s => s.Slot == slot) is { Name: { } name })
                    Send(at, "finance", $"Three offers for the {name.ToLowerInvariant()}",
                         $"The club's {name.ToLowerInvariant()} deal has run out and three companies want it. They are "
                         + "shaped differently — one safe, one betting on you, one that gets you back to the table in a "
                         + $"year — and the board will take the best of them for you if you leave it {SponsorDays} days.",
                         importance: Importance.Stop);
        }
        return Totals(tiers, finishes);
    }

    /// <summary>
    /// Where every club finished last season, and how big its league was. A club with no season
    /// behind it has no finish, and a deal measured against nothing simply never reviews.
    /// </summary>
    internal Dictionary<long, (int Place, int Clubs)> LastFinishes(int season)
    {
        var rows = _conn.Rows<(long Club, long Position, long Competition)>(
            "SELECT club_id, position, competition_id FROM career_league_final WHERE season = @season", new { season });
        var sizes = rows.GroupBy(r => r.Competition).ToDictionary(g => g.Key, g => g.Count());
        // a club can be in two final tables at once: where a league plays a phase the division
        // below owns, its clubs have a place in both. Its own league is the bigger of the two,
        // and that is the table a sponsor means by where you finished.
        return rows
            .GroupBy(r => r.Club)
            .ToDictionary(g => g.Key, g =>
            {
                var best = g.MaxBy(r => sizes.GetValueOrDefault(r.Competition, 0));
                return ((int)best.Position, sizes.GetValueOrDefault(best.Competition, 0));
            });
    }

    internal sealed record SignedDeal(long Club, string Slot, string Sponsor, string Trade, string Kind,
                                      long Annual, int BonusPc, int DownPc, int UpPc, int SignedTier,
                                      int ReviewPc, int ReviewBoth, int ReviewPlace, int ReviewClubs,
                                      int Signed, int Until);

    internal sealed record OfferedDeal(long Club, string Slot, string Sponsor, string Trade, string Kind,
                                       long Annual, int BonusPc, int Years, int DownPc, int UpPc,
                                       int ReviewPc, int ReviewBoth, int ReviewPlace, int ReviewClubs,
                                       int Season, string Closes);

    /// <summary>
    /// What every club's signed deals pay it a season, in the division it is in now: a deal is
    /// worth what its clause says it is worth down here, which is not always what was signed.
    /// </summary>
    Dictionary<long, long> Totals(Dictionary<long, int> tiers, Dictionary<long, (int Place, int Clubs)> finishes) => _conn
        .Rows<(long Club, long Annual, long DownPc, long UpPc, long SignedTier, long ReviewPc, long ReviewBoth, long ReviewPlace)>(
            "SELECT club_id, annual, down_pc, up_pc, signed_tier, review_pc, review_both, review_place FROM career_sponsor")
        .GroupBy(r => r.Club)
        .ToDictionary(g => g.Key, g => g.Sum(r => Sponsorship.Worth(r.Annual, (int)r.SignedTier,
            tiers.GetValueOrDefault(g.Key, (int)r.SignedTier), (int)r.DownPc, (int)r.UpPc,
            Places((int)r.ReviewPlace, finishes.GetValueOrDefault(g.Key)), (int)r.ReviewPc, r.ReviewBoth != 0)));

    /// <summary>
    /// How many places the club finished ABOVE what the deal is measured against. A deal with no
    /// baseline — signed before the club had a season behind it — reviews against nothing.
    /// </summary>
    static int Places(int from, (int Place, int Clubs) finish) =>
        from <= 0 || finish.Place <= 0 ? 0 : from - finish.Place;

    /// <param name="Sponsor">Who they are, and what they do.</param>
    internal sealed record Proposal(string Slot, string Sponsor, string Trade, string Kind, long Annual, int BonusPc,
                                    int Years, int DownPc, int UpPc, int ReviewPc, bool ReviewBoth);

    /// <summary>What a slot is worth as the three shapes a sponsor will put it in.</summary>
    IEnumerable<Proposal> Proposals(Random rng, string slot, long slotValue, int standing)
    {
        foreach (var shape in Sponsorship.Shapes)
        {
            // every company puts its own number on the same slot, so the three are a real choice
            // rather than the same money in three wrappers
            var jitter = 0.88 + rng.NextDouble() * 0.24;
            var (name, trade) = Sponsorship.Sponsor(rng, slot);
            var (down, up) = Sponsorship.Clause(rng, shape, standing);
            yield return new Proposal(slot, name, trade, shape.Kind, Sponsorship.Annual(slotValue, shape, jitter),
                                      shape.BonusPc, shape.Years, down, up,
                                      Sponsorship.Review(rng, shape, standing), shape.ReviewBoth);
        }
    }

    /// <summary>What a proposal is worth to a board weighing it: the money, and a share of the bonus.</summary>
    static double Expected(Proposal p) => p.Annual * (1 + p.BonusPc / 100.0 * 0.3);

    // ---- the ones in front of you ----

    /// <summary>What a sponsor is offering, as the screen shows it.</summary>
    /// <param name="DownPc">What the rate falls to a division down, as a percentage; 100 for no clause.</param>
    /// <param name="UpPc">And what it rises to a division up.</param>
    public sealed record SponsorOfferView(long Id, string Slot, string SlotName, string Sponsor, string Trade,
                                          string Kind, string KindName, string Pitch, long Annual, int BonusPc,
                                          long MostPerYear, int Years, int DownPc, int UpPc, string Clause,
                                          string Review, string Closes);

    /// <param name="Payable">What it pays in the division the club is in now, which is what it is being paid.</param>
    public sealed record SponsorDealView(string Slot, string SlotName, string Sponsor, string Trade, string Kind,
                                         string KindName, long Annual, long Payable, int BonusPc, long MostPerYear,
                                         int DownPc, int UpPc, string Clause, string Review, string Signed, string Until);

    /// <param name="Total">What the signed deals pay a season between them where the club is now, before any bonus.</param>
    /// <param name="Signed">
    /// What the deals say on the page. It differs from <paramref name="Total"/> only where the
    /// club has moved division since signing and a clause is paying it something else.
    /// </param>
    public sealed record SponsorsView(IReadOnlyList<SponsorDealView> Deals, IReadOnlyList<SponsorOfferView> Offers,
                                      long Total, long Signed);

    /// <summary>Your club's deals, and anything on the table.</summary>
    public SponsorsView Sponsors()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return new SponsorsView([], [], 0, 0);
        var deals = DealsOf(club)
            .OrderBy(x => Order(x.Row.Slot))
            .Select(x => new SponsorDealView(x.Row.Slot, SlotName(x.Row.Slot), x.Row.Sponsor, x.Row.Trade, x.Row.Kind,
                KindName(x.Row.Kind), x.Row.Annual, x.Worth, (int)x.Row.BonusPc,
                Most(x.Row.Annual, (int)x.Row.BonusPc), (int)x.Row.DownPc, (int)x.Row.UpPc,
                Clause((int)x.Row.DownPc, (int)x.Row.UpPc),
                ReviewWords((int)x.Row.ReviewPc, x.Row.ReviewBoth != 0, (int)x.Row.ReviewPlace, x.Places),
                SeasonCalendar.Label((int)x.Row.Signed), SeasonCalendar.Label((int)x.Row.Until)))
            .ToList();
        var offers = _conn.Rows<SponsorOfferRow>($"SELECT {SponsorOfferColumns} FROM career_sponsor_offer WHERE club_id = @club",
                new { club })
            .OrderBy(o => Order(o.Slot)).ThenByDescending(o => o.Annual)
            .Select(o => new SponsorOfferView(o.Id, o.Slot, SlotName(o.Slot), o.Sponsor, o.Trade, o.Kind, KindName(o.Kind),
                Sponsorship.Shapes.First(s => s.Kind == o.Kind).Pitch, o.Annual, (int)o.BonusPc,
                Most(o.Annual, (int)o.BonusPc), (int)o.Years, (int)o.DownPc, (int)o.UpPc,
                Clause((int)o.DownPc, (int)o.UpPc),
                ReviewWords((int)o.ReviewPc, o.ReviewBoth != 0, (int)o.ReviewPlace, 0), o.Closes))
            .ToList();
        return new SponsorsView(deals, offers, deals.Sum(d => d.Payable), deals.Sum(d => d.Annual));
    }

    /// <summary>What the division clause says, in the words the screen puts on it.</summary>
    static string Clause(int downPc, int upPc) => downPc == 100 && upPc == 100
        ? "The same rate in any division"
        : $"{downPc}% of it a division down, {upPc}% a division up";

    /// <summary>
    /// What the summer review says, in the words the screen puts on it — and, once there is a
    /// season to read, what it has actually done.
    /// </summary>
    static string ReviewWords(int perPlace, bool both, int from, int places)
    {
        if (perPlace <= 0) return "Nothing about the season can change it";
        var rate = (perPlace / 10.0).ToString("0.#", CultureInfo.InvariantCulture);
        // a deal signed before the club had a season behind it is measured from the first one it
        // plays, and starts moving the summer after that
        if (from <= 0)
            return $"Reviewed every summer at {rate}% a place, measured from wherever you finish this season";
        var what = both
            ? $"Reviewed every summer: {rate}% a place better or worse than {Ordinal(from)}"
            : $"Reviewed every summer: {rate}% a place better than {Ordinal(from)}, and never less";
        if (places == 0 || (places < 0 && !both)) return what;
        var moved = Math.Round((Sponsorship.Reviewed(places, perPlace, both) - 1) * 100);
        return $"{what} — {(moved >= 0 ? "+" : "")}{moved:0}% as things stand";
    }

    static int Order(string slot) => Array.FindIndex(Sponsorship.Slots, s => s.Slot == slot);

    static string SlotName(string slot) =>
        Sponsorship.Slots.FirstOrDefault(s => s.Slot == slot).Name ?? slot;

    static string KindName(string kind) =>
        Sponsorship.Shapes.FirstOrDefault(s => s.Kind == kind)?.Name ?? kind;

    /// <summary>The most a deal can pay in a season, with everything won.</summary>
    static long Most(long annual, int bonusPc) => annual + Economy.Round(annual * bonusPc / 100.0);

    /// <summary>Takes one of the proposals. The others go, and the slot is filled for its term.</summary>
    public string AcceptSponsor(long offerId)
    {
        var c = Require();
        var club = AtWork(c);
        var o = _conn.Rows<SponsorOfferRow>($"SELECT {SponsorOfferColumns} FROM career_sponsor_offer WHERE id = @offerId",
            new { offerId }).FirstOrDefault() ?? throw new InvalidOperationException("no such offer");
        if (o.ClubId != club) throw new InvalidOperationException("that offer is not yours to take");
        Sign(o, c.SeasonYear);
        return $"{o.Sponsor} have the {SlotName(o.Slot).ToLowerInvariant()} for "
             + $"{(o.Years == 1 ? "a season" : $"{o.Years} seasons")}, at €{Money(o.Annual)} a year.";
    }

    void Sign(SponsorOfferRow o, int season)
    {
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO career_sponsor (club_id, slot, sponsor, trade, kind, annual, bonus_pc, down_pc, up_pc,
                                        signed_tier, review_pc, review_both, review_place, review_clubs, signed, until)
            VALUES (@club, @slot, @sponsor, @trade, @kind, @annual, @bonusPc, @downPc, @upPc, @tier,
                    @reviewPc, @reviewBoth, @reviewPlace, @reviewClubs, @signed, @until)
            ON CONFLICT(club_id, slot) DO UPDATE SET sponsor = excluded.sponsor, trade = excluded.trade,
                kind = excluded.kind, annual = excluded.annual, bonus_pc = excluded.bonus_pc,
                down_pc = excluded.down_pc, up_pc = excluded.up_pc, signed_tier = excluded.signed_tier,
                review_pc = excluded.review_pc, review_both = excluded.review_both,
                review_place = excluded.review_place, review_clubs = excluded.review_clubs,
                signed = excluded.signed, until = excluded.until
            """, new
        {
            club = o.ClubId, slot = o.Slot, sponsor = o.Sponsor, trade = o.Trade, kind = o.Kind,
            annual = o.Annual, bonusPc = o.BonusPc, downPc = o.DownPc, upPc = o.UpPc, tier = TierOf(o.ClubId),
            reviewPc = o.ReviewPc, reviewBoth = o.ReviewBoth, reviewPlace = o.ReviewPlace, reviewClubs = o.ReviewClubs,
            signed = season, until = season + o.Years - 1,
        }, tx);
        _conn.Execute("DELETE FROM career_sponsor_offer WHERE club_id = @club AND slot = @slot",
            new { club = o.ClubId, slot = o.Slot }, tx);
        tx.Commit();
        // what the club earns has changed, so the season's commercial money changes with it
        RefreshCommercial(o.ClubId);
    }

    /// <summary>What division a club is in, for what its clauses are worth.</summary>
    internal int TierOf(long club) =>
        _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is { } competition
            ? LeagueTiers().GetValueOrDefault(competition, 1)
            : 1;

    /// <summary>The club's commercial income is what its deals pay; a signature moves it at once.</summary>
    void RefreshCommercial(long club) =>
        _conn.Execute("UPDATE career_club SET commercial_income = @total WHERE club_id = @club",
            new { club, total = DealWorth(club).Payable });

    /// <summary>
    /// What a club's deals pay it where it is now, against what they say on the page. A club that
    /// has gone down is being paid its relegation rate; one that has gone up, its promotion rate.
    /// </summary>
    internal (long Payable, long Signed) DealWorth(long club)
    {
        var deals = DealsOf(club);
        return (deals.Sum(d => d.Worth), deals.Sum(d => d.Row.Annual));
    }

    /// <summary>Every deal a club has, with what it is actually worth where the club is now.</summary>
    internal List<(SponsorRow Row, long Worth, int Places)> DealsOf(long club)
    {
        var tier = TierOf(club);
        var finish = LastFinishes((Current?.SeasonYear ?? 0) - 1).GetValueOrDefault(club);
        return _conn.Rows<SponsorRow>($"SELECT {SponsorColumns} FROM career_sponsor WHERE club_id = @club", new { club })
            .Select(d =>
            {
                var places = Places((int)d.ReviewPlace, finish);
                return (d, Sponsorship.Worth(d.Annual, (int)d.SignedTier, tier, (int)d.DownPc, (int)d.UpPc,
                                             places, (int)d.ReviewPc, d.ReviewBoth != 0), places);
            })
            .ToList();
    }

    /// <summary>
    /// A proposal nobody answered. The board waits a month and then takes the best of the three
    /// rather than leave the shirt blank, and says so.
    /// </summary>
    internal void CloseSponsorOffers(DateOnly day)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var late = _conn.Rows<SponsorOfferRow>(
            $"SELECT {SponsorOfferColumns} FROM career_sponsor_offer WHERE club_id = @club AND closes < @day",
            new { club, day = Iso(day) });
        if (late.Count == 0) return;
        foreach (var slot in late.Select(o => o.Slot).Distinct())
        {
            var best = late.Where(o => o.Slot == slot)
                .MaxBy(o => o.Annual * (1 + o.BonusPc / 100.0 * 0.3))!;
            Sign(best, c.SeasonYear);
            Send(day, "finance", $"The board has signed the {SlotName(slot).ToLowerInvariant()}",
                 $"Nobody answered the {SlotName(slot).ToLowerInvariant()} proposals, so the board took the one it "
                 + $"liked best: {best.Sponsor}, €{Money(best.Annual)} a year for "
                 + $"{(best.Years == 1 ? "a season" : $"{best.Years} seasons")}.", importance: Importance.Stop);
        }
    }

    internal sealed record BonusPaid(long Club, long Bonus);

    /// <summary>
    /// A club that has changed division is being paid a different rate by every deal with a
    /// clause in it, and the manager is told so in the words the deal uses rather than finding
    /// the commercial line quietly smaller.
    /// </summary>
    internal void TellAboutDivisionClauses(Row c, DateOnly day, bool up)
    {
        if (MyClub(c) is not { } club) return;
        var changed = DealsOf(club).Where(x => x.Worth != x.Row.Annual).ToList();
        if (changed.Count == 0) return;
        var lines = changed.Select(x =>
            $"{x.Row.Sponsor} now pay €{Money(x.Worth)} for the {SlotName(x.Row.Slot).ToLowerInvariant()}, "
            + $"against €{Money(x.Row.Annual)} before");
        Send(day, "finance", up ? "Your sponsors have moved up with you" : "Your sponsors have cut their rates",
             (up
                 ? "Going up is worth money off the pitch as well as on it: the deals with a division clause in them "
                 : "The deals with a division clause in them have fallen to their lower rate: ")
             + string.Join("; ", lines) + ".", importance: Importance.Stop);
    }

    /// <summary>
    /// The summer review: what a league finish, rather than a change of division, has done to the
    /// deals that allow it. A club that goes from fifteenth to fifth has not been promoted and
    /// has not won anything, but it is a bigger name in May than it was in August, and a deal
    /// with a review in it pays accordingly (docs/sponsorship.md).
    /// </summary>
    internal void TellAboutReviews(Row c, DateOnly day, int place, int clubs)
    {
        if (MyClub(c) is not { } club) return;
        var reviewed = DealsOf(club).Where(x => x.Row.ReviewPc > 0 && x.Places != 0).ToList();
        if (reviewed.Count == 0) return;
        var moved = reviewed.Where(x => Sponsorship.Reviewed(x.Places, (int)x.Row.ReviewPc, x.Row.ReviewBoth != 0) != 1.0)
            .ToList();
        if (moved.Count == 0) return;
        var better = moved[0].Places > 0;
        var lines = moved.Select(x =>
            $"{x.Row.Sponsor} to €{Money(x.Worth)} for the {SlotName(x.Row.Slot).ToLowerInvariant()}");
        Send(day, "finance",
             better ? "Your sponsors have reviewed the deals upward" : "Your sponsors have reviewed the deals down",
             $"You finished {Ordinal(place)} of {clubs}, {Math.Abs(moved[0].Places)} "
             + $"{(Math.Abs(moved[0].Places) == 1 ? "place" : "places")} {(better ? "better" : "worse")} than the deals "
             + $"are measured against. The ones with a review in them have moved: {string.Join("; ", lines)}. "
             + "The rest pay what they always paid.", importance: Importance.Stop);
    }

    // ---- what a season on the pitch is worth to them ----

    /// <summary>
    /// The deals that bet on the club rather than taking the safe money are paid out on what it
    /// actually did: everything for the title, most of it for a place in Europe, a little for the
    /// right half of the table. Paid to every club of the world, out of its own sponsors' pockets.
    /// </summary>
    internal void PaySponsorBonuses(int season, DateOnly day)
    {
        var finals = _conn.Rows<(long Club, long Position, long Competition)>("""
            SELECT club_id, position, competition_id FROM career_league_final WHERE season = @season
            """, new { season });
        if (finals.Count == 0) return;
        var sizes = finals.GroupBy(f => f.Competition).ToDictionary(g => g.Key, g => g.Count());
        var inEurope = _conn.Rows<long>("SELECT DISTINCT club_id FROM career_cont_entry WHERE edition IN @years",
            new { years = new[] { season, season + 1 } }).ToHashSet();
        // where every club finished last season, which is both what a new deal is measured
        // against and what an old one's summer review reads
        var finishes = LastFinishes(season - 1);
        // A deal signed before the club had a season behind it has nothing to be measured
        // against. The first finish there is sets the mark, and the review starts from the
        // summer after it — which is what "reviewed against where you were" has to mean when
        // nobody knows yet where that was.
        if (finishes.Count > 0)
            _conn.Execute("""
                UPDATE career_sponsor SET review_place = @Place, review_clubs = @Clubs
                WHERE club_id = @Club AND review_pc > 0 AND review_place = 0
                """, finishes.Select(f => new { Club = f.Key, f.Value.Place, f.Value.Clubs }));
        var deals = _conn.Rows<SponsorRow>(
            $"SELECT {SponsorColumns} FROM career_sponsor WHERE bonus_pc > 0").ToLookup(d => d.ClubId);
        var paid = new List<BonusPaid>();
        foreach (var f in finals)
        {
            var earned = Sponsorship.Earned((int)f.Position, sizes.GetValueOrDefault(f.Competition, 0),
                                            inEurope.Contains(f.Club));
            if (earned <= 0) continue;
            foreach (var d in deals[f.Club])
            {
                var bonus = Economy.Round(d.Annual * d.BonusPc / 100.0 * earned);
                if (bonus > 0) paid.Add(new BonusPaid(f.Club, bonus));
            }
        }
        if (paid.Count == 0) return;
        _conn.Execute("""
            UPDATE career_club SET balance = balance + @Bonus, in_commercial = in_commercial + @Bonus
            WHERE club_id = @Club
            """, paid);
        if (Current is { } c && MyClub(c) is { } mine)
        {
            var yours = paid.Where(p => p.Club == mine).Sum(p => p.Bonus);
            if (yours > 0)
                Send(day, "finance", "Your sponsors have paid out",
                     $"The deals that bet on the season rather than taking the safe money have come good: "
                     + $"€{Money(yours)} on top of what they already pay.");
        }
    }
}
