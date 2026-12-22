using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>What the Transfer Centre is asked for: one window, narrowed to a part of the world, and a page of it.</summary>
public sealed record TransferCentreQuery(
    string? Period = null, string? Confederation = null, long? Country = null, long? League = null,
    string? Type = null, string? Line = null, string? Search = null, bool Mine = false,
    string? Sort = null, bool Ascending = false, int Page = 1, int PageSize = 25);

public sealed record TransferSide(long Id, string Name, long NationId, string Country, string Confederation, long? LeagueId, string? League);

/// <summary>
/// One move: a sale, a free transfer or a loan. <c>From</c> is null for a free agent signing. <c>Level</c> is
/// how your scouts read him — a number for a man you know, a range for one you do not.
/// </summary>
public sealed record TransferDeal(long Id, string Date, long PlayerId, string Player, string Position, string Line, int Age,
    string? Nation, long? NationId, string Level, long Fee, string Type, TransferSide? From, TransferSide To, bool Yours,
    IReadOnlyList<string> Tags, string? Stage = null, string? Reason = null, long Wage = 0);

public sealed record TransferPeriod(string Key, string Label);
public sealed record TransferFacet(string Key, string Name, int Deals);
public sealed record TransferSummary(long Spent, int Paid, int Deals, int Loans, int Free, long Average, TransferDeal? Record);
public sealed record TransferSpend(long Id, string Name, long Spent);
public sealed record TransferNet(TransferSide Club, long Net);

public sealed record TransferCentreView(
    string Period, string PeriodLabel, IReadOnlyList<TransferPeriod> Periods, string? Window, int? DaysLeft,
    IReadOnlyList<TransferFacet> Confederations, IReadOnlyList<TransferFacet> Countries, IReadOnlyList<TransferFacet> Leagues,
    TransferSummary Summary, IReadOnlyList<TransferDeal> Headlines,
    IReadOnlyList<TransferDeal> Rows, int Total, int Page, int Pages, long TopFee,
    IReadOnlyList<TransferSpend> ByLeague, IReadOnlyList<TransferNet> Net,
    int FellThrough = 0, IReadOnlyList<TransferFacet>? FellStages = null);

/// <summary>
/// What a club did in a window. <c>Net</c> is what it took in less what it paid, so a club that
/// spent is below zero. <c>In</c> and <c>Out</c> count every move, loans and free ones too.
/// </summary>
public sealed record TransferClubTotals(TransferSide Club, long Spent, long Received, long Net, int In, int Out, TransferDeal? BiggestBuy,
    bool Overspending = false);

/// <summary>The same for a league: the sum of its clubs, as they are now.</summary>
public sealed record TransferLeagueTotals(long Id, string Name, long NationId, string Country, string Confederation,
    long Spent, long Received, long Net, int In, int Out, int Clubs, TransferDeal? BiggestBuy);

public sealed record TransferLeaguesView(string Period, IReadOnlyList<TransferLeagueTotals> Leagues);
public sealed record TransferClubsView(string Period, IReadOnlyList<TransferClubTotals> Rows, int Total, int Page, int Pages);
public sealed record TransferLeagueDetail(string Period, string PeriodLabel, TransferLeagueTotals Totals,
    IReadOnlyList<TransferDeal> Buys, IReadOnlyList<TransferDeal> Sales, IReadOnlyList<TransferClubTotals> Clubs);
public sealed record TransferClubDetail(string Period, string PeriodLabel, TransferClubTotals Totals,
    IReadOnlyList<TransferDeal> Ins, IReadOnlyList<TransferDeal> Outs, TransferOverspend? Overspend = null);

// The Transfer Centre: every move in the world in one window, the biggest of them up top, and
// what each league and each club made of it (docs/transfer-centre.md).
public sealed partial class CareerGame
{
    sealed class DealRow
    {
        public long Id { get; init; }
        public string Date { get; init; } = "";
        public long PlayerId { get; init; }
        public string Player { get; init; } = "";
        public string? BirthDate { get; init; }
        public long Position { get; init; }
        public long? PlayerNationId { get; init; }
        public string? PlayerNation { get; init; }
        public long? Level { get; init; }
        public long Fee { get; init; }
        public string Type { get; init; } = "";
        public long? FromId { get; init; }
        public long ToId { get; init; }
    }

    sealed class SideRow
    {
        public long Id { get; init; }
        public string Name { get; init; } = "";
        public long NationId { get; init; }
        public string Country { get; init; } = "";
        public long Confederation { get; init; }
        public long? LeagueId { get; init; }
        public string? League { get; init; }
    }

    /// <summary>
    /// One window's deals, read once for a question. A player's level is read the way your scouts
    /// see him only when a deal is about to be shown (<see cref="Read"/>): it is a look-up per
    /// player, and a window has thousands.
    /// </summary>
    sealed class WindowDeals
    {
        public required string Period { get; init; }
        public required string Label { get; init; }
        public required List<string> Periods { get; init; }
        public required List<TransferDeal> Deals { get; init; }
        public required Dictionary<long, int> Levels { get; init; }
        public Dictionary<long, string> Known { get; } = [];
    }

    /// <summary>"2026-summer" runs from June to December, "2027-january" from January to May.</summary>
    static string PeriodOf(string iso) =>
        int.Parse(iso[5..7], CultureInfo.InvariantCulture) >= 6 ? $"{iso[..4]}-summer" : $"{iso[..4]}-january";

    static (string From, string To, string Label) PeriodRange(string key)
    {
        var year = key[..4];
        return key.EndsWith("summer", StringComparison.Ordinal)
            ? ($"{year}-06-01", $"{year}-12-31", $"Summer {year}")
            : ($"{year}-01-01", $"{year}-05-31", $"January {year}");
    }

    static readonly string[] Lines = ["GK", "DEF", "DEF", "DEF", "MID", "MID", "MID", "MID", "MID", "ATT", "ATT", "ATT", "ATT"];

    const string SideSql = """
        SELECT c.id AS Id, c.name AS Name, n.id AS NationId, n.name AS Country, n.confederation AS Confederation,
               c.competition_id AS LeagueId, k.name AS League
        FROM club c JOIN nation n ON n.id = c.nation_id LEFT JOIN competition k ON k.id = c.competition_id
        """;

    TransferSide Side(SideRow s) =>
        new(s.Id, s.Name, s.NationId, s.Country, ConfederationName(s.Confederation), s.LeagueId, s.League);

    WindowDeals LoadWindow(string? asked)
    {
        var c = Require();
        var today = c.Date;
        var mine = MyClub(c);

        var periods = _conn.Rows<string>("SELECT DISTINCT substr(date, 1, 7) FROM transfer WHERE to_club_id IS NOT NULL UNION SELECT DISTINCT substr(started, 1, 7) FROM loan UNION SELECT DISTINCT substr(started, 1, 7) FROM loan_past")
            .Select(PeriodOf).Append(PeriodOf(Iso(today))).Distinct().OrderDescending().ToList();
        // the window to open on: the one asked for, else the latest one that has moves in it
        var period = asked != null && periods.Contains(asked) ? asked
            : periods.FirstOrDefault(p => p == PeriodOf(Iso(today)) && HasDeals(p)) ?? periods.FirstOrDefault(HasDeals) ?? periods[0];
        var (from, to, label) = PeriodRange(period);

        var rows = _conn.Rows<DealRow>("""
            SELECT t.id AS Id, t.date AS Date, t.player_id AS PlayerId, p.name AS Player, p.birth_date AS BirthDate,
                   p.registered_position AS Position, p.nation_id AS PlayerNationId, pn.name AS PlayerNation,
                   COALESCE(t.level, p.level) AS Level, t.fee AS Fee, CASE WHEN t.fee > 0 THEN 'Transfer' ELSE 'Free' END AS Type,
                   t.from_club_id AS FromId, t.to_club_id AS ToId
            FROM transfer t JOIN player p ON p.id = t.player_id LEFT JOIN nation pn ON pn.id = p.nation_id
            WHERE t.to_club_id IS NOT NULL AND t.date BETWEEN @from AND @to
            UNION ALL
            SELECT -l.player_id, l.started, l.player_id, p.name, p.birth_date, p.registered_position, p.nation_id, pn.name,
                   p.level, 0, 'Loan', l.owner_club_id, l.club_id
            FROM loan l JOIN player p ON p.id = l.player_id LEFT JOIN nation pn ON pn.id = p.nation_id
            WHERE l.started BETWEEN @from AND @to
            UNION ALL
            -- a loan that has ended is still a deal of the window it began in (loan_past)
            SELECT -(1000000000000 + l.id), l.started, l.player_id, p.name, p.birth_date, p.registered_position, p.nation_id, pn.name,
                   p.level, 0, 'Loan', l.owner_club_id, l.club_id
            FROM loan_past l JOIN player p ON p.id = l.player_id LEFT JOIN nation pn ON pn.id = p.nation_id
            WHERE l.started BETWEEN @from AND @to
            """, new { from, to });

        var sides = _conn.Rows<SideRow>(SideSql + """

            WHERE c.id IN (SELECT from_club_id FROM transfer WHERE date BETWEEN @from AND @to
                           UNION SELECT to_club_id FROM transfer WHERE date BETWEEN @from AND @to
                           UNION SELECT owner_club_id FROM loan UNION SELECT club_id FROM loan
                           UNION SELECT owner_club_id FROM loan_past WHERE started BETWEEN @from AND @to
                           UNION SELECT club_id FROM loan_past WHERE started BETWEEN @from AND @to)
            """, new { from, to })
            .ToDictionary(s => s.Id, Side);

        // the biggest fee each club and each league has ever paid in this career: a deal that
        // matches it is a record
        var clubRecords = _conn.Rows<(long Club, long Fee)>("SELECT to_club_id, max(fee) FROM transfer WHERE to_club_id IS NOT NULL AND fee > 0 GROUP BY to_club_id")
            .ToDictionary(r => r.Club, r => r.Fee);
        var leagueRecords = _conn.Rows<(long League, long Fee)>("""
            SELECT c.competition_id, max(t.fee) FROM transfer t JOIN club c ON c.id = t.to_club_id
            WHERE t.fee > 0 AND c.competition_id IS NOT NULL GROUP BY c.competition_id
            """).ToDictionary(r => r.League, r => r.Fee);

        var deals = new List<TransferDeal>(rows.Count);
        var levels = new Dictionary<long, int>(rows.Count);
        foreach (var r in rows)
        {
            if (!sides.TryGetValue(r.ToId, out var buyer)) continue;
            var seller = r.FromId is { } f ? sides.GetValueOrDefault(f) : null;
            var date = DateOnly.ParseExact(r.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var age = r.BirthDate != null ? PlayerItem.AgeAt(r.BirthDate, date) : 0;
            var yours = mine != null && (r.ToId == mine || r.FromId == mine);
            var tags = new List<string>();
            if (r.Fee > 0 && buyer.LeagueId is { } lg && leagueRecords.GetValueOrDefault(lg) == r.Fee) tags.Add($"{buyer.League} record");
            else if (r.Fee > 0 && clubRecords.GetValueOrDefault(r.ToId) == r.Fee) tags.Add("Club record");
            if (seller != null && seller.Confederation != buyer.Confederation && seller.Confederation != "" && buyer.Confederation != "")
                tags.Add($"{seller.Confederation} → {buyer.Confederation}");
            if (age is > 0 and <= 21) tags.Add("Wonderkid");
            if (yours) tags.Add("Your club");
            var pos = (int)r.Position;
            deals.Add(new TransferDeal(r.Id, r.Date, r.PlayerId, r.Player,
                pos >= 0 && pos < Schemas.Positions.Length ? Schemas.Positions[pos] : "",
                pos >= 0 && pos < Lines.Length ? Lines[pos] : "", age, r.PlayerNation, r.PlayerNationId, "",
                r.Fee, r.Type, seller, buyer, yours, tags));
            levels[r.Id] = (int)(r.Level ?? 0);
        }
        return new WindowDeals { Period = period, Label = label, Periods = periods, Deals = deals, Levels = levels };

        bool HasDeals(string key)
        {
            var (a, b, _) = PeriodRange(key);
            return _conn.ExecuteScalar<long>("""
                SELECT EXISTS (SELECT 1 FROM transfer WHERE to_club_id IS NOT NULL AND date BETWEEN @a AND @b)
                    OR EXISTS (SELECT 1 FROM loan WHERE started BETWEEN @a AND @b)
                    OR EXISTS (SELECT 1 FROM loan_past WHERE started BETWEEN @a AND @b)
                """, new { a, b }) > 0;
        }
    }

    /// <summary>A deal as it is shown: with his level as your scouts read it.</summary>
    TransferDeal Read(WindowDeals w, TransferDeal d) => d with
    {
        Level = w.Known.TryGetValue(d.PlayerId, out var read) ? read
            : w.Known[d.PlayerId] = ReadLevel(w.Levels[d.Id], d.PlayerId, KnowledgeOf(d.PlayerId)),
    };

    // the part of the world asked for: a deal is in it when either club is
    static bool InPart(TransferSide? s, string? conf, long? country, long? league) => s != null
        && (conf == null || string.Equals(s.Confederation, conf, StringComparison.OrdinalIgnoreCase))
        && (country == null || s.NationId == country)
        && (league == null || s.LeagueId == league);

    static bool In(TransferDeal d, string? conf, long? country, long? league) =>
        InPart(d.From, conf, country, league) || InPart(d.To, conf, country, league);

    static string? Conf(string? confederation) => string.IsNullOrEmpty(confederation) ? null : confederation;

    public TransferCentreView TransferCentre(TransferCentreQuery q)
    {
        var today = Require().Date;
        var w = LoadWindow(q.Period);
        var deals = w.Deals;
        var conf = Conf(q.Confederation);
        var scoped = deals.Where(d => In(d, conf, q.Country, q.League)).ToList();

        // the choices, each counted in the part above it, so a number on a chip is what you get
        var confederations = Schemas.Confederations.Where(x => x != "" && x != "OFC")
            .Select(x => new TransferFacet(x, x, deals.Count(d => In(d, x, null, null)))).ToList();
        var countries = deals.SelectMany(d => new[] { d.From, d.To }).OfType<TransferSide>()
            .Where(s => conf == null || string.Equals(s.Confederation, conf, StringComparison.OrdinalIgnoreCase))
            .Where(s => s.Confederation != "OFC")
            .DistinctBy(s => s.NationId)
            .Select(s => new TransferFacet(s.NationId.ToString(CultureInfo.InvariantCulture), s.Country, deals.Count(d => In(d, conf, s.NationId, null))))
            .OrderBy(f => f.Name, StringComparer.CurrentCulture).ToList();
        var leagues = q.Country == null ? [] : deals.SelectMany(d => new[] { d.From, d.To }).OfType<TransferSide>()
            .Where(s => s.NationId == q.Country && s.LeagueId != null)
            .DistinctBy(s => s.LeagueId)
            .Select(s => new TransferFacet(s.LeagueId!.Value.ToString(CultureInfo.InvariantCulture), s.League ?? "", deals.Count(d => In(d, conf, q.Country, s.LeagueId))))
            .OrderByDescending(f => f.Deals).ToList();

        var paid = scoped.Where(d => d.Type == "Transfer").ToList();
        var spent = paid.Sum(d => d.Fee);
        var summary = new TransferSummary(spent, paid.Count, scoped.Count, scoped.Count(d => d.Type == "Loan"),
            scoped.Count(d => d.Type == "Free"), paid.Count == 0 ? 0 : spent / paid.Count, paid.MaxBy(d => d.Fee));
        var headlines = paid.OrderByDescending(d => d.Fee).ThenBy(d => d.Date, StringComparer.Ordinal).Take(5).ToList();

        // the deals that fell through are not deals: they are kept out of every figure above, and
        // listed only when asked for (docs/world-market-plan.md, item 6)
        var fell = Collapses(w.Period).Where(d => In(d, conf, q.Country, q.League)).ToList();
        var fellStages = fell.GroupBy(d => d.Stage ?? "").OrderByDescending(g => g.Count())
            .Select(g => new TransferFacet(g.Key, g.Key, g.Count())).ToList();

        // the table: the part of the world, then what kind of move, where he plays, who, and yours
        var search = q.Search?.Trim();
        var listed = (q.Type == FellThrough ? fell : scoped).Where(d =>
                (string.IsNullOrEmpty(q.Type) || d.Type == q.Type)
                && (string.IsNullOrEmpty(q.Line) || d.Line == q.Line)
                && (!q.Mine || d.Yours)
                && (string.IsNullOrEmpty(search)
                    || d.Player.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                    || d.To.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                    || (d.From?.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false)))
            .ToList();
        IEnumerable<TransferDeal> sorted = (q.Sort ?? "fee") switch
        {
            "date" => listed.OrderBy(d => d.Date, StringComparer.Ordinal).ThenBy(d => d.Fee),
            "player" => listed.OrderBy(d => d.Player, StringComparer.CurrentCulture),
            "age" => listed.OrderBy(d => d.Age),
            "from" => listed.OrderBy(d => d.From?.Name ?? "", StringComparer.CurrentCulture),
            "to" => listed.OrderBy(d => d.To.Name, StringComparer.CurrentCulture),
            _ => listed.OrderBy(d => d.Fee).ThenBy(d => d.Date, StringComparer.Ordinal),
        };
        if (!q.Ascending) sorted = sorted.Reverse();
        var (page, pages, size) = Paging(listed.Count, q);

        var byLeague = LeagueTotals(scoped, conf, q.Country, q.League)
            .Where(l => l.Spent > 0).OrderByDescending(l => l.Spent).Take(6)
            .Select(l => new TransferSpend(l.Id, l.Name, l.Spent)).ToList();
        var net = ClubTotals(scoped, conf, q.Country, q.League)
            .Where(c => c.Net != 0).OrderByDescending(c => Math.Abs(c.Net)).Take(6)
            .Select(c => new TransferNet(c.Club, c.Net)).ToList();

        var window = SeasonCalendar.Window(today);
        int? daysLeft = SeasonCalendar.WindowEnds(today) is { } ends ? ends.DayNumber - today.DayNumber : null;
        return new TransferCentreView(w.Period, w.Label, w.Periods.Select(p => new TransferPeriod(p, PeriodRange(p).Label)).ToList(),
            window, daysLeft, confederations, countries, leagues,
            summary with { Record = summary.Record is { } rec ? Read(w, rec) : null }, headlines.Select(d => Read(w, d)).ToList(),
            sorted.Skip((page - 1) * size).Take(size).Select(d => d.Type == FellThrough ? d : Read(w, d)).ToList(), listed.Count, page, pages,
            q.Type == FellThrough ? (fell.Count == 0 ? 0 : fell.Max(d => d.Fee)) : scoped.Count == 0 ? 0 : scoped.Max(d => d.Fee),
            byLeague, net, fell.Count, fellStages);
    }

    static (int Page, int Pages, int Size) Paging(int count, TransferCentreQuery q)
    {
        var size = Math.Clamp(q.PageSize, 10, 100);
        var pages = Math.Max(1, (count + size - 1) / size);
        return (Math.Clamp(q.Page, 1, pages), pages, size);
    }

    /// <summary>What each club in the part of the world did with the deals given. Its biggest buy is not read yet.</summary>
    static List<TransferClubTotals> ClubTotals(IEnumerable<TransferDeal> deals, string? conf, long? country, long? league)
    {
        var clubs = new Dictionary<long, (TransferSide Club, long Spent, long Received, int In, int Out, TransferDeal? Buy)>();
        foreach (var d in deals)
        {
            if (InPart(d.To, conf, country, league))
            {
                var t = clubs.GetValueOrDefault(d.To.Id, (d.To, 0, 0, 0, 0, null));
                var paid = d.Type == "Transfer" ? d.Fee : 0;
                clubs[d.To.Id] = (t.Club, t.Spent + paid, t.Received, t.In + 1, t.Out,
                    paid > 0 && paid > (t.Buy?.Fee ?? 0) ? d : t.Buy);
            }
            if (d.From != null && InPart(d.From, conf, country, league))
            {
                var t = clubs.GetValueOrDefault(d.From.Id, (d.From, 0, 0, 0, 0, null));
                clubs[d.From.Id] = (t.Club, t.Spent, t.Received + (d.Type == "Transfer" ? d.Fee : 0), t.In, t.Out + 1, t.Buy);
            }
        }
        return clubs.Values.Select(t => new TransferClubTotals(t.Club, t.Spent, t.Received, t.Received - t.Spent, t.In, t.Out, t.Buy)).ToList();
    }

    /// <summary>The same summed by the league each club plays in now.</summary>
    static List<TransferLeagueTotals> LeagueTotals(IEnumerable<TransferDeal> deals, string? conf, long? country, long? league) =>
        ClubTotals(deals, conf, country, league)
            .Where(c => c.Club.LeagueId != null)
            .GroupBy(c => c.Club.LeagueId!.Value)
            .Select(g =>
            {
                var any = g.First().Club;
                var spent = g.Sum(c => c.Spent);
                var received = g.Sum(c => c.Received);
                return new TransferLeagueTotals(g.Key, any.League ?? "", any.NationId, any.Country, any.Confederation,
                    spent, received, received - spent, g.Sum(c => c.In), g.Sum(c => c.Out), g.Count(),
                    g.Select(c => c.BiggestBuy).OfType<TransferDeal>().MaxBy(d => d.Fee));
            })
            .ToList();

    /// <summary>Every league in the part of the world asked for, the biggest spender first.</summary>
    public TransferLeaguesView TransferLeagues(TransferCentreQuery q)
    {
        var w = LoadWindow(q.Period);
        var conf = Conf(q.Confederation);
        var leagues = LeagueTotals(w.Deals, conf, q.Country, null)
            .Where(l => l.Confederation != "OFC")
            .OrderByDescending(l => l.Spent).ThenByDescending(l => l.Received)
            .Select(l => l with { BiggestBuy = l.BiggestBuy is { } b ? Read(w, b) : null })
            .ToList();
        return new TransferLeaguesView(w.Period, leagues);
    }

    /// <summary>Every club in the part of the world asked for, a page at a time, sorted as asked.</summary>
    public TransferClubsView TransferClubs(TransferCentreQuery q)
    {
        var w = LoadWindow(q.Period);
        var search = q.Search?.Trim();
        var clubs = ClubTotals(w.Deals, Conf(q.Confederation), q.Country, q.League)
            .Where(c => c.Club.Confederation != "OFC")
            .Where(c => string.IsNullOrEmpty(search) || c.Club.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        // the default is the biggest spenders first: the most money gone the other way
        IEnumerable<TransferClubTotals> sorted = (q.Sort ?? "spent") switch
        {
            "name" => clubs.OrderBy(c => c.Club.Name, StringComparer.CurrentCulture),
            "received" => clubs.OrderBy(c => c.Received),
            "net" => clubs.OrderBy(c => c.Net),
            "in" => clubs.OrderBy(c => c.In),
            "out" => clubs.OrderBy(c => c.Out),
            _ => clubs.OrderBy(c => c.Spent).ThenBy(c => c.In),
        };
        if (!q.Ascending) sorted = sorted.Reverse();
        var (page, pages, size) = Paging(clubs.Count, q);
        return new TransferClubsView(w.Period,
            sorted.Skip((page - 1) * size).Take(size)
                .Select(c => c with
                {
                    BiggestBuy = c.BiggestBuy is { } b ? Read(w, b) : null,
                    Overspending = OverspendOf(c.Club.Id, w.Period)?.Over ?? false,
                }).ToList(),
            clubs.Count, page, pages);
    }

    /// <summary>One league's window: its totals, its biggest buys and sales, and each of its clubs.</summary>
    public TransferLeagueDetail TransferLeague(long leagueId, string? period)
    {
        var w = LoadWindow(period);
        var deals = w.Deals.Where(d => In(d, null, null, leagueId)).ToList();
        var totals = LeagueTotals(deals, null, null, leagueId).FirstOrDefault() ?? EmptyLeague(leagueId);
        var buys = deals.Where(d => d.To.LeagueId == leagueId && d.Fee > 0).OrderByDescending(d => d.Fee).Take(10);
        var sales = deals.Where(d => d.From?.LeagueId == leagueId && d.Fee > 0).OrderByDescending(d => d.Fee).Take(10);
        var clubs = ClubTotals(deals, null, null, leagueId).OrderBy(c => c.Net).ThenByDescending(c => c.In).ToList();
        return new TransferLeagueDetail(w.Period, w.Label,
            totals with { BiggestBuy = totals.BiggestBuy is { } b ? Read(w, b) : null },
            buys.Select(d => Read(w, d)).ToList(), sales.Select(d => Read(w, d)).ToList(),
            clubs.Select(c => c with { BiggestBuy = null }).ToList());
    }

    /// <summary>One club's window: its totals and every player in and out.</summary>
    public TransferClubDetail TransferClub(long clubId, string? period)
    {
        var w = LoadWindow(period);
        var deals = w.Deals.Where(d => d.To.Id == clubId || d.From?.Id == clubId).ToList();
        var side = deals.Select(d => d.To.Id == clubId ? d.To : d.From).FirstOrDefault()
            ?? _conn.Rows<SideRow>(SideSql + "\nWHERE c.id = @clubId", new { clubId }).Select(Side).FirstOrDefault()
            ?? throw new KeyNotFoundException($"no club {clubId}");
        var totals = ClubTotals(deals, null, null, null).FirstOrDefault(c => c.Club.Id == clubId)
            ?? new TransferClubTotals(side, 0, 0, 0, 0, 0, null);
        static IEnumerable<TransferDeal> Biggest(IEnumerable<TransferDeal> d) =>
            d.OrderByDescending(x => x.Fee).ThenBy(x => x.Date, StringComparer.Ordinal);
        return new TransferClubDetail(w.Period, w.Label,
            totals with { BiggestBuy = totals.BiggestBuy is { } b ? Read(w, b) : null },
            Biggest(deals.Where(d => d.To.Id == clubId)).Select(d => Read(w, d)).ToList(),
            Biggest(deals.Where(d => d.From?.Id == clubId)).Select(d => Read(w, d)).ToList(), OverspendOf(clubId, w.Period));
    }

    /// <summary>A league with nothing done in the window, named all the same.</summary>
    TransferLeagueTotals EmptyLeague(long leagueId)
    {
        var l = _conn.Rows<(string Name, long NationId, string Country, long Confederation)>("""
            SELECT k.name, n.id, n.name, n.confederation FROM competition k JOIN nation n ON n.id = k.nation_id WHERE k.id = @leagueId
            """, new { leagueId }).FirstOrDefault();
        if (l.Name == null) throw new KeyNotFoundException($"no league {leagueId}");
        return new TransferLeagueTotals(leagueId, l.Name, l.NationId, l.Country, ConfederationName(l.Confederation), 0, 0, 0, 0, 0, 0, null);
    }
}
