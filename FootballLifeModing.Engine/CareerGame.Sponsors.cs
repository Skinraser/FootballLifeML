using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Who pays to have their name on a club (docs/sponsorship.md).
//
// A club's commercial income was one number — a share of what its squad was worth, paid in
// twelfths and never thought about again. It is the sum of three signed deals now: the shirt,
// the kit and the sleeve. Each runs for a few seasons and then falls in, and what the
// next one is worth depends on how big a name the club has become since the last one.
//
// Every club in the world has them; only yours is ever ASKED. The world's boards take the best
// of what is in front of them the moment a slot falls empty, which is one statement over twelve
// thousand clubs. Yours puts three proposals of different shapes on your desk on the first day of
// the season — or of your career — and waits.
public sealed partial class CareerGame
{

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
    /// A deal that has run out is torn up. A slot with nothing in it is filled by the club's board
    /// taking the best of three proposals that moment — every club but yours. Yours is left empty
    /// here, on 30 June, and put to you on the first day of the new season instead
    /// (<see cref="OpenSponsorTalks"/>): a sponsor signs up for the season coming, not the one
    /// that has just been written up. A career that has not begun yet inherits what the club had
    /// signed, and <see cref="Start"/> then tears your club's up and asks you.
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
        var inEurope = _conn.Rows<long>("SELECT DISTINCT club_id FROM career_cont_entry WHERE edition IN @years",
            new { years = new[] { season, season + 1 } }).ToHashSet();
        // a sponsor whose deal now costs it more to keep than to leave pays its way out
        // (CareerGame.SponsorExit), and the slot is filled below like any other empty one
        WalkOutSponsors(season, at, worth, standings, tiers, inEurope);
        have = _conn.Rows<(long Club, string Slot)>("SELECT club_id, slot FROM career_sponsor").ToHashSet();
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
        foreach (var (club, value) in worth)
        {
            // yours is asked when the season starts, not decided here
            if (club == mine) continue;
            var appeal = Sponsorship.Appeal(standings.GetValueOrDefault(club, 40), inEurope.Contains(club));
            foreach (var (slot, _, share) in Sponsorship.Slots)
            {
                if (have.Contains((club, slot))) continue;
                var rng = Seeded.Rng(seed, 61, club * 10 + HashOf(slot) % 10 + season);
                // at what the club's country's football really earns (MoneyOf)
                var worthHere = Economy.Round(Sponsorship.SlotValue(value, share, appeal) * Math.Min(1, MoneyOf(club)));
                var standing = standings.GetValueOrDefault(club, 40);
                var three = Proposals(rng, slot, worthHere, standing).ToList();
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
        // what each club was when it signed, which is what a sponsor's price for leaving grows from
        if (signings.Count > 0)
            _conn.Execute("UPDATE career_sponsor SET signed_standing = @Standing WHERE club_id = @Club AND slot = @Slot AND signed_standing IS NULL",
                signings.Select(x => new { x.Club, x.Slot, Standing = standings.GetValueOrDefault(x.Club, 40) }));
        return Totals(tiers, finishes);
    }

    /// <summary>
    /// The first day of a season, or of a career: every slot of your club's that has no deal in it
    /// draws three proposals of different shapes, and they wait for you until the 1st of next
    /// month. A slot still empty then is still for sale, so those offers go and three new
    /// companies make theirs (<see cref="RenewSponsorOffers"/>) — every month, until one is signed.
    /// </summary>
    /// <param name="renewed">The month's new offers for a slot nobody signed, rather than the first ones.</param>
    internal void OpenSponsorTalks(DateOnly day, int season, bool newManager = false, bool renewed = false)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var club = c.ClubId;
        var taken = _conn.Rows<string>("""
            SELECT slot FROM career_sponsor WHERE club_id = @club
            UNION SELECT slot FROM career_sponsor_offer WHERE club_id = @club
            """, new { club }).ToHashSet();
        var empty = Sponsorship.Slots.Where(s => !taken.Contains(s.Slot)).ToList();
        if (empty.Count == 0) return;

        var squad = Squad(club, day);
        var value = squad.Sum(p => Economy.Value(p.Level, p.Age));
        var standing = squad.Count == 0 ? 40 : Standing(squad.Select(p => (double)p.Level).OrderByDescending(l => l).Take(11).Average());
        var inEurope = _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE club_id = @club AND edition IN @years",
            new { club, years = new[] { season, season + 1 } }) > 0;
        // and a ground that has turned is a worse advertisement than one that sings (docs/fans.md):
        // the people a sponsor is buying are the ones who look at the shirt
        var appeal = Sponsorship.Appeal(standing, inEurope) * Fans.Commercial(Reckoned(club));
        var (was, field) = LastFinishOf(club);
        // a club with no season behind it in the career is measured from where its squad ranks —
        // the place the board expects it to finish — so the review has something to move from in
        // the very first month rather than waiting a season to find out where "where you were" is
        if (was <= 0)
        {
            var squads = Squads(c.CompetitionId, day);
            if (squads.Count > 1)
                (was, field) = (StrengthRanks(squads).GetValueOrDefault(club, squads.Count), squads.Count);
        }
        // on the table until the 1st of next month, when what nobody signed is replaced
        var until = new DateOnly(day.Year, day.Month, 1).AddMonths(1);
        var offers = new List<OfferedDeal>();
        foreach (var (slot, _, share) in empty)
        {
            // a new month brings new companies, so the day is part of who they are
            var rng = Seeded.Rng(c.Seed, 61, club * 10 + HashOf(slot) % 10 + season + day.DayNumber * 100L);
            offers.AddRange(Proposals(rng, slot, Economy.Round(Sponsorship.SlotValue(value, share, appeal) * Math.Min(1, MoneyOf(club))), standing)
                .Select(o => new OfferedDeal(club, slot, o.Sponsor, o.Trade, o.Kind, o.Annual, o.BonusPc, o.Years,
                    o.DownPc, o.UpPc, o.ReviewPc, o.ReviewBoth ? 1 : 0, was, field, season, Iso(until))));
        }
        _conn.Execute("INSERT INTO career_sponsor_offer (club_id, slot, sponsor, trade, kind, annual, bonus_pc, years, " +
                      "down_pc, up_pc, review_pc, review_both, review_place, review_clubs, season, closes) " +
                      "VALUES (@Club, @Slot, @Sponsor, @Trade, @Kind, @Annual, @BonusPc, @Years, @DownPc, @UpPc, " +
                      "@ReviewPc, @ReviewBoth, @ReviewPlace, @ReviewClubs, @Season, @Closes)", offers);
        var names = empty.Select(s => s.Name.ToLowerInvariant()).ToList();
        var list = names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
        var one = names.Count == 1;
        Send(day, "sponsor",
             renewed ? $"New offers for the {list}"
                 : one ? $"Three offers for the {names[0]}" : $"Sponsors want the {list}",
             (renewed
                 ? $"Nobody signed for the {list} last month, so those offers have gone. The {(one ? "slot is" : "slots are")} "
                   + $"still empty and new companies want {(one ? "it" : "them")}: three offers for each. "
                 : newManager
                     ? $"A new manager, and the club's sponsorship is yours to sign: three companies want each of the {list}. "
                     : one
                         ? $"The club's {names[0]} deal ran out with the season, and three companies want it for this one. "
                         : $"The {list} deals ran out with the season, and three companies want each of them. ")
             + (Fans.Commercial(Reckoned(club)) switch
             {
                 < 0.97 => "The mood in the ground has not helped: a crowd that has turned is a worse advertisement, and the offers are lower for it. ",
                 > 1.03 => "A ground this happy is worth something to them, and the offers say so. ",
                 _ => "",
             })
             + "They are shaped differently — one safe, one betting on you, one that gets you back to the table in a "
             + $"year. An empty slot pays nothing; if none is signed by {until.ToString("d MMMM", CultureInfo.InvariantCulture)}, "
             + "these go and new companies make offers. Answer them on Board & club.",
             importance: Importance.Stop,
             data: new
             {
                 card = "sponsor", closes = Iso(until),
                 slots = empty.Select(s => new
                 {
                     slot = s.Slot, name = s.Name,
                     offers = offers.Where(o => o.Slot == s.Slot).Select(o => new
                     {
                         sponsor = o.Sponsor, trade = o.Trade, kind = o.Kind, annual = o.Annual, bonusPc = o.BonusPc, years = o.Years,
                     }).ToList(),
                 }).ToList(),
             });
    }

    /// <summary>The last season one club finished, and how big that table was.</summary>
    internal (int Place, int Clubs) LastFinishOf(long club)
    {
        var season = _conn.ExecuteScalar<long?>(
            "SELECT max(season) FROM career_league_final WHERE club_id = @club", new { club });
        if (season is not { } last) return (0, 0);
        // where a club has a place in two tables at once — a league playing a phase the division
        // below owns — its own league is the bigger of them, and that is the one a sponsor means
        var rows = _conn.Rows<(long Position, long Competition, long Clubs)>("""
            SELECT f.position, f.competition_id,
                   (SELECT count(*) FROM career_league_final o
                    WHERE o.season = f.season AND o.competition_id = f.competition_id)
            FROM career_league_final f WHERE f.season = @last AND f.club_id = @club
            """, new { last, club });
        if (rows.Count == 0) return (0, 0);
        var best = rows.MaxBy(r => r.Clubs);
        return ((int)best.Position, (int)best.Clubs);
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
                                          string Review, string Closes, int ExitPc = 0);

    /// <param name="Payable">What it pays in the division the club is in now, which is what it is being paid.</param>
    public sealed record SponsorDealView(string Slot, string SlotName, string Sponsor, string Trade, string Kind,
                                         string KindName, long Annual, long Payable, int BonusPc, long MostPerYear,
                                         int DownPc, int UpPc, string Clause, string Review, string Signed, string Until,
                                         int ExitPc = 0);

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
                SeasonCalendar.Label((int)x.Row.Signed), SeasonCalendar.Label((int)x.Row.Until),
                Sponsorship.ExitPc(x.Row.Kind, 0, null)))
            .ToList();
        var offers = _conn.Rows<SponsorOfferRow>($"SELECT {SponsorOfferColumns} FROM career_sponsor_offer WHERE club_id = @club",
                new { club })
            .OrderBy(o => Order(o.Slot)).ThenByDescending(o => o.Annual)
            .Select(o => new SponsorOfferView(o.Id, o.Slot, SlotName(o.Slot), o.Sponsor, o.Trade, o.Kind, KindName(o.Kind),
                Sponsorship.Shapes.First(s => s.Kind == o.Kind).Pitch, o.Annual, (int)o.BonusPc,
                Most(o.Annual, (int)o.BonusPc), (int)o.Years, (int)o.DownPc, (int)o.UpPc,
                Clause((int)o.DownPc, (int)o.UpPc),
                ReviewWords((int)o.ReviewPc, o.ReviewBoth != 0, (int)o.ReviewPlace, 0), o.Closes,
                Sponsorship.ExitPc(o.Kind, 0, null)))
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
            return $"Reviewed on the 1st of every month at {rate}% a place, measured from wherever you finish this season";
        var what = both
            ? $"Reviewed on the 1st of every month: {rate}% a place better or worse than {Ordinal(from)}"
            : $"Reviewed on the 1st of every month: {rate}% a place better than {Ordinal(from)}, and never less";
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
        var before = DealWorth(o.ClubId).Payable;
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
        EnsureSponsorExitColumn();
        _conn.Execute("UPDATE career_sponsor SET signed_standing = @standing WHERE club_id = @club AND slot = @slot",
            new { club = o.ClubId, slot = o.Slot, standing = SponsorPull(o.ClubId, Require().Date, season).Standing });
        // what the club earns has changed, so the season's commercial money changes with it
        RefreshCommercial(o.ClubId);
        // and so does what the board lets it pay: the wage budget is the wage share of what the
        // club earns (ClubFinance.WageBudget), so a new deal's share is added to it now rather
        // than at the end of the season. Only the money it guarantees: a bonus for winning things
        // is counted when it is won (PaySponsorBonuses)
        var added = DealWorth(o.ClubId).Payable - before;
        if (added != 0)
            _conn.Execute("UPDATE career_club SET wage_budget = max(0, wage_budget + @weekly) WHERE club_id = @club",
                new { club = o.ClubId, weekly = Economy.Round(added * ClubFinance.WageShare / 52.0) });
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
        // the last season this club actually finished, whichever it was. Counting back from the
        // career's own season gets it wrong in the days between the summer's plan and the new
        // season starting, when the money has already been worked out against a finish the
        // career has not moved past yet.
        var finish = ReviewedAgainst(club);
        return _conn.Rows<SponsorRow>($"SELECT {SponsorColumns} FROM career_sponsor WHERE club_id = @club", new { club })
            .Select(d =>
            {
                var places = Places((int)d.ReviewPlace, finish);
                return (d, Sponsorship.Worth(d.Annual, (int)d.SignedTier, tier, (int)d.DownPc, (int)d.UpPc,
                                             places, (int)d.ReviewPc, d.ReviewBoth != 0), places);
            })
            .ToList();
    }

    // ---- the monthly review ----

    /// <summary>Where your club stood on the 1st of the month, as "club:season:place:clubs".</summary>
    const string ReviewKey = "sponsor_review";

    /// <summary>
    /// What a deal with a review is measured against: for your club, where it stood on the 1st of
    /// this month; before the season has a match in it, or for any other club, where it finished
    /// last season. The reading is kept rather than taken live, so what the screen says a deal is
    /// worth is what it is being paid this month.
    /// </summary>
    (int Place, int Clubs) ReviewedAgainst(long club)
    {
        if (Current is { } c && db.GetMeta(ReviewKey) is { } kept
            && kept.Split(':') is [var at, var season, var place, var clubs]
            && long.Parse(at, CultureInfo.InvariantCulture) == club && int.Parse(season, CultureInfo.InvariantCulture) == c.SeasonYear)
            return (int.Parse(place, CultureInfo.InvariantCulture), int.Parse(clubs, CultureInfo.InvariantCulture));
        return LastFinishOf(club);
    }

    /// <summary>
    /// The 1st of the month: the deals of yours with a review in them are looked at against where
    /// the club stands now, measured from the place they were signed against, and pay accordingly
    /// for the month. A club that goes from fifteenth to fifth is a bigger name by the spring, and
    /// a sponsor who wrote a review into the deal pays for it without waiting for the summer —
    /// and takes it back, where the deal says it can, the month the club falls away.
    /// </summary>
    internal void ReviewSponsorsMonthly(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c) || YourSeasonOver(c)) return;
        var club = c.ClubId;
        var table = Table();
        if (table.FirstOrDefault(r => r.Yours && r.Played > 0) is not { } me) return;
        var before = DealsOf(club).ToDictionary(x => x.Row.Id, x => x.Worth);
        db.SetMeta(ReviewKey, string.Join(':', club, c.SeasonYear, me.Position, table.Count));
        var after = DealsOf(club);
        RefreshCommercial(club);
        var moved = after.Where(x => x.Row.ReviewPc > 0 && before.GetValueOrDefault(x.Row.Id, x.Worth) != x.Worth).ToList();
        if (moved.Count == 0) return;
        var up = moved.Sum(x => x.Worth - before[x.Row.Id]) > 0;
        var lines = moved.Select(x =>
            $"{x.Row.Sponsor} {(x.Worth > before[x.Row.Id] ? "up" : "down")} to €{Money(x.Worth)} a year for the "
            + $"{SlotName(x.Row.Slot).ToLowerInvariant()}");
        Send(day, "sponsor", up ? "Your sponsors have reviewed the deals upward" : "Your sponsors have reviewed the deals down",
             $"You are {Ordinal(me.Position)} of {table.Count} on the 1st of the month. The deals with a review in them "
             + $"have moved: {string.Join("; ", lines)}."
             + (moved.Count < after.Count ? " The rest pay what they always paid." : ""));
    }

    /// <summary>A new club: the review starts again from where it last finished.</summary>
    internal void ForgetSponsorReview() => db.SetMeta(ReviewKey, null);

    /// <summary>
    /// The 1st of the month: a slot of yours still empty is still for sale. Last month's offers
    /// for it go — the companies have taken their money elsewhere — and new ones arrive, from the
    /// club as it stands now. The board never signs for you: an empty slot is yours to fill.
    /// </summary>
    internal void RenewSponsorOffers(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        _conn.Execute("DELETE FROM career_sponsor_offer WHERE club_id = @club AND closes <= @day",
            new { club = c.ClubId, day = Iso(day) });
        // every empty slot with nothing on the table gets its three, whether last month's offers
        // have just gone or were gone already: it used to wait for stale offers to clear, so a slot
        // whose offers had disappeared some other way was never offered to anybody again
        OpenSponsorTalks(day, c.SeasonYear, renewed: true);
    }

    /// <summary>
    /// The season is over and the new one begins: the deals with a review in them are looked at
    /// against where the club finished, which is what they pay from now until the first monthly
    /// reading of the new season — and you are told what each one pays for the season ahead.
    /// </summary>
    internal void ReviewSponsorsAfterSeason(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var club = c.ClubId;
        var before = DealsOf(club).ToDictionary(x => x.Row.Id, x => x.Worth);
        ForgetSponsorReview();
        RefreshCommercial(club);
        var (place, clubs) = LastFinishOf(club);
        var reviewed = DealsOf(club).Where(x => x.Row.ReviewPc > 0 && x.Row.ReviewPlace > 0).ToList();
        if (place <= 0 || reviewed.Count == 0) return;
        var lines = reviewed.Select(x =>
        {
            var moved = (int)Math.Round((x.Worth / (double)Math.Max(1, x.Row.Annual) - 1) * 100);
            return $"{x.Row.Sponsor} €{Money(x.Worth)} a year for the {SlotName(x.Row.Slot).ToLowerInvariant()} "
                 + (moved == 0 ? "(what was signed)" : $"({(moved > 0 ? "+" : "")}{moved}% on what was signed)");
        });
        var changed = reviewed.Any(x => before.GetValueOrDefault(x.Row.Id, x.Worth) != x.Worth);
        Send(day, "sponsor", "Your sponsors have reviewed the deals after the season",
             $"You finished {Ordinal(place)} of {clubs}. The deals with a review in them are looked at against that "
             + $"for the season ahead{(changed ? "" : ", which is where they already stood")}: {string.Join("; ", lines)}. "
             + "Once the new season has a match in it, they move with the table again on the 1st of every month.");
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
        Send(day, "sponsor", up ? "Your sponsors have moved up with you" : "Your sponsors have cut their rates",
             (up
                 ? "Going up is worth money off the pitch as well as on it: the deals with a division clause in them "
                 : "The deals with a division clause in them have fallen to their lower rate: ")
             + string.Join("; ", lines) + ".", importance: Importance.Stop);
    }

    /// <summary>
    /// A save from before there were three slots: the stadium naming deals and offers go, and the
    /// rest are rescaled to their new share, so every club's commercial money is what it was.
    /// Run once a save, the first time it is opened.
    /// </summary>
    internal void MoveToThreeSponsorSlots()
    {
        const string key = "sponsor_slots", version = "3";
        if (db.GetMeta(key) == version) return;
        // a save made since has nothing of the four slots in it to move
        if (_conn.ExecuteScalar<long>("""
                SELECT (SELECT count(*) FROM career_sponsor WHERE slot = 'stadium')
                     + (SELECT count(*) FROM career_sponsor_offer WHERE slot = 'stadium')
                """) == 0)
        {
            db.SetMeta(key, version);
            return;
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("DELETE FROM career_sponsor WHERE slot = 'stadium'", transaction: tx);
        _conn.Execute("DELETE FROM career_sponsor_offer WHERE slot = 'stadium'", transaction: tx);
        foreach (var (slot, factor) in Sponsorship.FromFourSlots)
        {
            _conn.Execute("UPDATE career_sponsor SET annual = CAST(round(annual * @factor) AS INTEGER) WHERE slot = @slot",
                new { slot, factor }, tx);
            _conn.Execute("UPDATE career_sponsor_offer SET annual = CAST(round(annual * @factor) AS INTEGER) WHERE slot = @slot",
                new { slot, factor }, tx);
        }
        db.SetMeta(key, version, tx);
        tx.Commit();
        if (Current is { } c && Managing(c)) RefreshCommercial(c.ClubId);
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
        // and what is won can be paid out in wages: its wage share goes on the budget at once,
        // like a new deal's (Sign), and only now that the conditions it was signed on are met
        _conn.Execute("""
            UPDATE career_club SET balance = balance + @Bonus, in_commercial = in_commercial + @Bonus,
                                   wage_budget = wage_budget + @Weekly
            WHERE club_id = @Club
            """, paid.Select(p => new { p.Club, p.Bonus, Weekly = Economy.Round(p.Bonus * ClubFinance.WageShare / 52.0) }));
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
