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
    IReadOnlyList<string> Tags);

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
    IReadOnlyList<TransferSpend> ByLeague, IReadOnlyList<TransferNet> Net);

// The Transfer Centre: every move in the world in one window, the biggest of them up top
// (docs/transfer-centre.md).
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

    public TransferCentreView TransferCentre(TransferCentreQuery q)
    {
        var c = Require();
        var today = c.Date;
        var mine = MyClub(c);

        var periods = _conn.Rows<string>("SELECT DISTINCT substr(date, 1, 7) FROM transfer WHERE to_club_id IS NOT NULL UNION SELECT DISTINCT substr(started, 1, 7) FROM loan")
            .Select(PeriodOf).Append(PeriodOf(Iso(today))).Distinct().OrderDescending().ToList();
        // the window to open on: the one asked for, else the latest one that has moves in it
        var period = q.Period != null && periods.Contains(q.Period) ? q.Period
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
            """, new { from, to });

        var sides = _conn.Rows<SideRow>("""
            SELECT c.id AS Id, c.name AS Name, n.id AS NationId, n.name AS Country, n.confederation AS Confederation,
                   c.competition_id AS LeagueId, k.name AS League
            FROM club c JOIN nation n ON n.id = c.nation_id LEFT JOIN competition k ON k.id = c.competition_id
            WHERE c.id IN (SELECT from_club_id FROM transfer WHERE date BETWEEN @from AND @to
                           UNION SELECT to_club_id FROM transfer WHERE date BETWEEN @from AND @to
                           UNION SELECT owner_club_id FROM loan UNION SELECT club_id FROM loan)
            """, new { from, to })
            .ToDictionary(s => s.Id, s => new TransferSide(s.Id, s.Name, s.NationId, s.Country, ConfederationName(s.Confederation), s.LeagueId, s.League));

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

        // the part of the world asked for: a deal is in it when either club is
        bool InPart(TransferSide? s, string? conf, long? country, long? league) => s != null
            && (conf == null || string.Equals(s.Confederation, conf, StringComparison.OrdinalIgnoreCase))
            && (country == null || s.NationId == country)
            && (league == null || s.LeagueId == league);
        bool In(TransferDeal d, string? conf, long? country, long? league) =>
            InPart(d.From, conf, country, league) || InPart(d.To, conf, country, league);

        var conf = string.IsNullOrEmpty(q.Confederation) ? null : q.Confederation;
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

        // the table: the part of the world, then what kind of move, where he plays, who, and yours
        var search = q.Search?.Trim();
        var listed = scoped.Where(d =>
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
        var size = Math.Clamp(q.PageSize, 10, 100);
        var pages = Math.Max(1, (listed.Count + size - 1) / size);
        var page = Math.Clamp(q.Page, 1, pages);

        var byLeague = paid.Where(d => d.To.LeagueId != null && InPart(d.To, conf, q.Country, q.League))
            .GroupBy(d => d.To.LeagueId!.Value)
            .Select(g => new TransferSpend(g.Key, g.First().To.League ?? "", g.Sum(d => d.Fee)))
            .OrderByDescending(s => s.Spent).Take(6).ToList();
        var net = new Dictionary<long, (TransferSide Club, long Net)>();
        foreach (var d in paid)
        {
            if (InPart(d.To, conf, q.Country, q.League))
                net[d.To.Id] = (d.To, net.GetValueOrDefault(d.To.Id, (d.To, 0)).Net - d.Fee);
            if (d.From != null && InPart(d.From, conf, q.Country, q.League))
                net[d.From.Id] = (d.From, net.GetValueOrDefault(d.From.Id, (d.From, 0)).Net + d.Fee);
        }

        // only what is shown is read: a reading is a look-up per player, and there are thousands
        var known = new Dictionary<long, string>();
        TransferDeal Read(TransferDeal d) => d with
        {
            Level = known.TryGetValue(d.PlayerId, out var read) ? read
                : known[d.PlayerId] = ReadLevel(levels[d.Id], d.PlayerId, KnowledgeOf(d.PlayerId)),
        };

        var window = SeasonCalendar.Window(today);
        int? daysLeft = SeasonCalendar.WindowEnds(today) is { } ends ? ends.DayNumber - today.DayNumber : null;
        return new TransferCentreView(period, label, periods.Select(p => new TransferPeriod(p, PeriodRange(p).Label)).ToList(),
            window, daysLeft, confederations, countries, leagues,
            summary with { Record = summary.Record is { } rec ? Read(rec) : null }, headlines.Select(Read).ToList(),
            sorted.Skip((page - 1) * size).Take(size).Select(Read).ToList(), listed.Count, page, pages,
            scoped.Count == 0 ? 0 : scoped.Max(d => d.Fee), byLeague,
            net.Values.OrderByDescending(n => Math.Abs(n.Net)).Take(6).Select(n => new TransferNet(n.Club, n.Net)).ToList());

        bool HasDeals(string key)
        {
            var (a, b, _) = PeriodRange(key);
            return _conn.ExecuteScalar<long>("""
                SELECT EXISTS (SELECT 1 FROM transfer WHERE to_club_id IS NOT NULL AND date BETWEEN @a AND @b)
                    OR EXISTS (SELECT 1 FROM loan WHERE started BETWEEN @a AND @b)
                """, new { a, b }) > 0;
        }
    }
}
