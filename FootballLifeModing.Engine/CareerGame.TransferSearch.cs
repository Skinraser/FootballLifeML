using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Finding a player (docs/transfers-search.md). The search reads the world as you see it: the level
// your scouts reckon, a potential only for a man they have watched enough of, and a personality the
// same. Where he plays, his contract, his wage, whether he is for sale and whether he would come are
// facts anyone in the game could find out, and are filtered on as they stand. Beside it: where your
// own squad is short, and what one man would be to you — the place he would take, against whom, and
// what he would cost.
public sealed partial class CareerGame
{
    public static class Availability
    {
        public const string Listed = "listed", Loan = "loan", Expiring = "expiring", Free = "free";
    }

    public static class Joins
    {
        public const string Keen = "keen", Open = "open", Unlikely = "unlikely";
    }

    public static class SearchSorts
    {
        public const string Fit = "fit", Level = "level", Potential = "potential", Value = "value", Wage = "wage",
            Age = "age", Contract = "contract";
    }

    /// <summary>How many men a search fetches before it reads them as you see them; the strongest first.</summary>
    const int SearchFetch = 5000;

    /// <summary>A contract ending inside this many months is "running out".</summary>
    const int ExpiringMonths = 6;

    /// <summary>A club this much stronger or weaker than yours is another level of football.</summary>
    const double LevelBand = 3;

    static readonly JsonSerializerOptions SearchJson = new(JsonSerializerDefaults.Web);

    /// <summary>The players in the world that match the filters, as you see them, a page at a time.</summary>
    public SearchResultView Find(SearchQuery q)
    {
        var c = Require();
        var d = c.Date;
        var mine = MyClub(c);
        var money = mine is { } m0 ? Finance(m0) : null;
        var room = money == null ? 0 : Math.Max(0, money.WageBudget - money.WageBill);
        var (myLeague, myCountry, _) = WhereYouWork();
        var myStrength = mine is { } ms ? ClubStrength(ms) : DefaultStrength;

        var where = new List<string> { "(p.club_id IS NULL OR p.club_id <> @club)", "coalesce(g.retired, 0) = 0", "p.youth = 0" };
        var args = new DynamicParameters();
        args.Add("club", mine ?? -1);
        args.Add("today", Iso(d));
        if (!string.IsNullOrWhiteSpace(q.Text)) { where.Add("p.name LIKE '%' || @text || '%'"); args.Add("text", q.Text.Trim()); }
        var picked = (q.Positions ?? []).Select(p => Array.IndexOf(Schemas.Positions, p)).Where(i => i >= 0).Distinct().ToList();
        if (picked.Count > 0)
            where.Add("(" + string.Join(" OR ", picked.Select(i =>
            {
                var col = Schemas.PositionColumn(Schemas.Positions[i]);
                // natural: his own position or one he plays as well; can play: a B or better
                return q.CanPlay ? $"p.registered_position = {i} OR p.{col} >= 1" : $"p.registered_position = {i} OR p.{col} = 2";
            })) + ")");
        if (q.MaxAge is { } oldest) { where.Add("p.birth_date > @bornAfter"); args.Add("bornAfter", Iso(d.AddYears(-(oldest + 1)))); }
        if (q.MinAge is { } youngest) { where.Add("p.birth_date <= @bornBefore"); args.Add("bornBefore", Iso(d.AddYears(-youngest))); }
        // the truth is only a bound on the fetch: what you asked for is applied to your guess below
        if (q.MinLevel is { } floor) { where.Add("p.level >= @floor"); args.Add("floor", floor - LevelGuesswork); }
        if (q.Confederation is { } conf and > 0) { where.Add("coalesce(cn.confederation, n.confederation) = @conf"); args.Add("conf", conf); }
        var countries = (q.Countries ?? []).Distinct().ToList();
        if (countries.Count > 0) where.Add($"coalesce(cl.nation_id, p.nation_id) IN ({string.Join(",", countries)})");
        if (q.League is { } league) { where.Add("cl.competition_id = @league"); args.Add("league", league); }
        if (q.Club is { } oneClub) { where.Add("p.club_id = @oneClub"); args.Add("oneClub", oneClub); }
        if (q.Nationality is { } nat) { where.Add("p.nation_id = @nat"); args.Add("nat", nat); }
        if (q.Foot is { } foot and >= 0) { where.Add("p.stronger_foot = @foot"); args.Add("foot", foot); }
        if (q.MinHeight is { } tall) { where.Add("p.height >= @tall"); args.Add("tall", tall); }
        if (q.Skill is { Length: > 0 } skill && Array.IndexOf(Schemas.Skills, skill) >= 0) where.Add($"p.{Schemas.SkillColumn(skill)} <> 0");
        if (q.HideInjured) where.Add("NOT EXISTS (SELECT 1 FROM player_state s WHERE s.player_id = p.id AND s.injured_until > @today)");
        if (q.HideRivals && myLeague is { } ownLeague) { where.Add("(cl.competition_id IS NULL OR cl.competition_id <> @own)"); args.Add("own", ownLeague); }
        if (q.ShortlistOnly) where.Add("p.id IN (SELECT player_id FROM shortlist)");
        // the men another club would lend you, and the share of the wages each would ask you to pay
        var loans = q.Availability == Availability.Loan ? LoanMen(d) : null;
        switch (q.Availability)
        {
            case Availability.Loan:
                where.Add("p.id IN (SELECT value FROM json_each(@loans))");
                args.Add("loans", JsonSerializer.Serialize(loans!.Keys));
                break;
            case Availability.Listed: where.Add("p.id IN (SELECT player_id FROM career_world_listed)"); break;
            case Availability.Free: where.Add("p.club_id IS NULL"); break;
            case Availability.Expiring:
                where.Add("p.id IN (SELECT player_id FROM contract WHERE ends <= @expires)");
                args.Add("expires", Iso(d.AddMonths(ExpiringMonths)));
                break;
        }

        var positionColumns = string.Join(", ", Schemas.Positions.Select(p => "p." + Schemas.PositionColumn(p)));
        var fetched = _conn.Query($"""
            SELECT p.id, p.name, p.registered_position, p.birth_date, p.level, p.club_id, cl.name AS club, n.name AS nation,
                   cl.competition_id, p.nation_id, n.confederation, coalesce(g.potential, 0) AS potential, co.name AS league,
                   (SELECT count(*) FROM player_state s WHERE s.player_id = p.id AND s.injured_until > @today) AS injured,
                   {positionColumns}
            FROM player p LEFT JOIN club cl ON cl.id = p.club_id LEFT JOIN nation n ON n.id = p.nation_id
            LEFT JOIN nation cn ON cn.id = cl.nation_id LEFT JOIN competition co ON co.id = cl.competition_id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE {string.Join(" AND ", where)}
            ORDER BY p.level DESC LIMIT {SearchFetch}
            """, args).Select(r => (IDictionary<string, object?>)r).ToList();

        var contracts = _conn.Rows<(long Player, long Wage, string Ends)>("SELECT player_id, wage, ends FROM contract")
            .ToDictionary(k => k.Player, k => (k.Wage, k.Ends));
        var listed = _conn.Rows<(long Player, long Asking)>("SELECT player_id, asking FROM career_world_listed")
            .ToDictionary(l => l.Player, l => l.Asking);
        var keyMen = KeyPlayersAt(fetched.Select(r => r["club_id"]).OfType<long>().Distinct());
        var letGo = _conn.Rows<long>("SELECT player_id FROM career_world_request WHERE granted = 1").ToHashSet();
        letGo.UnionWith(listed.Keys);
        var strengths = _conn.Rows<(long Club, double Strength)>("SELECT club_id, strength FROM career_strength")
            .ToDictionary(s => s.Club, s => s.Strength);
        var shortlist = _conn.Rows<long>("SELECT player_id FROM shortlist").ToHashSet();
        var ownSquad = mine is { } sq ? Squad(sq, d) : new List<SquadPlayer>();
        var starters = StartersByPosition(ownSquad);
        var myLevels = ownSquad.Select(p => p.Level).ToList();
        Pay? myScale = mine is { } scaleOf ? PayScale(scaleOf) : null;
        var potentialSpread = TrainingRules.PotentialSpread(mine is { } mc ? StaffAt(mc) : Coaching.None);
        var wages = UncontractedWages(fetched.Where(r => r["club_id"] is long id && !contracts.ContainsKey(L(r["id"])))
            .Select(r => (L(r["id"]), L(r["club_id"]), (int)L(r["level"]), PlayerItem.AgeAt((string)r["birth_date"]!, d))), d);

        var rows = new List<(SearchRow Row, double Fit, int PotentialHigh, long WageSort, string ContractSort)>();
        foreach (var r in fetched)
        {
            var id = L(r["id"]);
            var level = (int)L(r["level"]);
            var age = PlayerItem.AgeAt((string)r["birth_date"]!, d);
            long? clubId = r["club_id"] is long cid ? cid : null;
            var known = KnowledgeOf(id, clubId, r["competition_id"] as long?, r["nation_id"] as long?, r["confederation"] as long?, level);
            // how well known goes by who has actually been watched: a man nobody has seen is unknown,
            // whatever his league or his name tells you
            var looked = Seen(id, known);
            if (q.Knowledge == "well" && (!looked || known < 70)) continue;
            if (q.Knowledge == "partly" && (!looked || known >= 70)) continue;
            if (q.Knowledge == "unknown" && looked) continue;
            var reckon = Reckon(level, id, known);
            // a level you have no reading of cannot pass a level filter: only the men your scouts
            // have watched are known to be that good
            if (q.MinLevel is { } want && (!looked || reckon < want)) continue;

            // what he could become, only once your staff have watched enough of him to say
            string? potential = null;
            var high = 0;
            var seen = Seen(id, known);
            if (seen && known >= Scouting.EnoughForPotential)
            {
                var pot = L(r["potential"]) > 0 ? Growth.Reachable((int)L(r["potential"]), level, age) : PotentialOf(id, level, age, clubId);
                var spread = potentialSpread + Scouting.Spread(known);
                potential = Growth.Range(pot, level, spread);
                high = pot <= level + 1 ? level : Math.Min(99, pot + spread);
            }
            if (q.MinPotential is { } wantPot && high < wantPot) continue;
            if (q.Personality is { Length: > 0 } wantMind
                && (!seen || known < Scouting.EnoughForPotential || Personality.Of(c.Seed, id).Read() != wantMind)) continue;

            var position = (int)L(r["registered_position"]);
            var has = contracts.TryGetValue(id, out var k);
            var ends = has ? k.Ends : null;
            var wage = has ? k.Wage : clubId is { } at ? wages.GetValueOrDefault(id) : 0;
            var value = ValueAsRead(id, level, reckon, age, clubId, (int)L(r["potential"]));
            if (q.MinValue is { } worthLeast && value < worthLeast) continue;
            if (q.MaxValue is { } worthMost && value > worthMost) continue;
            var isListed = listed.TryGetValue(id, out var asking);
            // the fee is his club's, not your guess: a club prices the man it has, and asks the same
            // here as it does when you open his profile or make an offer. Your read of him (value)
            // stays a read: priced off the middle of a scout's range, a barely watched 81 read as
            // an 84 and listed at €90m against the €38m his club wanted
            var fee = clubId is not { } seller ? 0 : isListed ? asking
                : AskingFor(id, level, age, seller, ends, d, keyMen.Contains(id));
            var onLoanTerms = loans != null;
            var share = onLoanTerms ? loans!.GetValueOrDefault(id) : (int?)null;
            // a loan costs no fee, only a share of his wages
            if (!onLoanTerms && q.MaxFee is { } most && fee > most) continue;
            if (q.MaxWage is { } dearest && wage > dearest) continue;
            // a free agent is paid nothing now, and would ask what a man of his standing in your squad is paid
            var wants = clubId == null && mine is { } us
                ? Contracts.Wage(Economy.Value(level, age), SquadStatus.Of(myLevels.Count(x => x > level), age), myScale!.Value)
                : wage;
            var affordable = money != null && (share is { } part ? Economy.Round(wage * part / 100.0) <= room
                : fee <= money.TransferBudget && wants <= room);
            if (q.Affordable && !affordable) continue;

            var theirs = clubId is { } tc ? strengths.GetValueOrDefault(tc, DefaultStrength) : myStrength;
            var band = theirs > myStrength + LevelBand ? "stronger" : theirs < myStrength - LevelBand ? "weaker" : "similar";
            if (q.ClubLevels is { Length: > 0 } levels && clubId != null && !levels.Contains(band)) continue;

            // whether he would come: the same rule an offer meets, at the wage he is on now
            var home = age >= Wishes.VeteranAge && mine is { } buyer
                ? FirstClubs(d).TryGetValue(id, out var first) && first == buyer ? Wishes.HisClub
                  : r["nation_id"] is long pn && myCountry == pn ? Wishes.HisCountry : Wishes.Elsewhere
                : Wishes.Elsewhere;
            var (score, why) = Wishes.MoveScore(Personality.Of(c.Seed, id), level, myStrength, age, wage, wage,
                clubId != null && !letGo.Contains(id), home, mine is { } buying ? GroundGap(buying, clubId) : 0,
                mine is { } going ? Away(id, clubId, going) : Wishes.SameCountry);
            var join = score >= 1 ? Joins.Keen : score >= 0 ? Joins.Open : Joins.Unlikely;
            if (onLoanTerms)
            {
                // on loan he asks one thing, whether he would play: the rule Borrow answers by
                var ahead = ownSquad.Count(p => p.Position == position && p.Level > level);
                (join, why) = ahead >= 2 ? (Joins.Unlikely, "he would not get a game with you")
                    : ahead == 1 ? (Joins.Open, "you have a better man in his position") : (Joins.Keen, why);
            }
            if (q.Willing && join == Joins.Unlikely) continue;

            var alt = Schemas.Positions.Select((p, i) => (p, i))
                .Where(x => x.i != position && L(r[Schemas.PositionColumn(x.p)]) == 2).Select(x => x.p).Take(2);
            var status = onLoanTerms ? Availability.Loan : isListed ? Availability.Listed : clubId == null ? Availability.Free
                : ends != null && string.CompareOrdinal(ends, Iso(d.AddMonths(ExpiringMonths))) <= 0 ? Availability.Expiring : null;
            // an unwatched man has no level to sort or rank by: 0, and his value orders him among the rest
            var row = new SearchRow(id, (string)r["name"]!, Schemas.Positions[position], string.Join(", ", alt), age, looked ? reckon : 0,
                ReadLevel(level, id, known), known, WordOf(id, known), potential, clubId, r["club"] as string, r["league"] as string,
                r["nation"] as string, ends, wants, value, fee, isListed ? asking : null, status, join, join == Joins.Keen ? null : why,
                shortlist.Contains(id), L(r["injured"]) > 0, affordable, share);

            // how much he would be to you: the gap to the man he would replace, whether he would
            // come, whether you can pay for him, and for a young man the room he has to grow
            // — a gap there is only once a scout has watched him; until then his level adds nothing either way
            var gap = !looked ? 0 : reckon - (starters.TryGetValue(position, out var s) ? s.Level : reckon - 6);
            // and his age: a man past thirty is worth less to you every season he is signed for
            var fit = gap + (join == Joins.Keen ? 2 : join == Joins.Open ? 0 : -10) - (affordable ? 0 : 10)
                      - Math.Max(0, age - 29) * 1.5 + (age <= 23 && high > reckon ? (high - reckon) * 0.2 : 0);
            rows.Add((row, fit, high, wants, ends ?? "9999"));
        }

        IEnumerable<(SearchRow Row, double Fit, int PotentialHigh, long WageSort, string ContractSort)> sorted = q.Sort switch
        {
            // the watched by your read of them, then the rest by what the market makes of them
            SearchSorts.Level => rows.OrderByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value).ThenBy(x => x.Row.Age),
            SearchSorts.Potential => rows.OrderByDescending(x => x.PotentialHigh).ThenByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value),
            SearchSorts.Value => rows.OrderBy(x => x.Row.Fee).ThenByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value),
            SearchSorts.Wage => rows.OrderBy(x => x.WageSort).ThenByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value),
            SearchSorts.Age => rows.OrderBy(x => x.Row.Age).ThenByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value),
            SearchSorts.Contract => rows.OrderBy(x => x.ContractSort, StringComparer.Ordinal).ThenByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value),
            _ => rows.OrderByDescending(x => x.Fit).ThenByDescending(x => x.Row.Level).ThenByDescending(x => x.Row.Value),
        };
        var size = Math.Clamp(q.PageSize, 10, 200);
        var page = Math.Max(0, q.Page);
        return new SearchResultView(sorted.Skip(page * size).Take(size).Select(x => x.Row).ToList(), rows.Count, page, size,
            fetched.Count >= SearchFetch, WorldPlayers());
    }

    /// <summary>
    /// The men of the world their clubs would lend you, with the share of his wages each club would
    /// open at: a reason to lend (LoanTerms.Why, as between the world's clubs), and nothing in the
    /// way of it when you ask (Lends, Borrow). Not one already lent, moving, or signed in this window.
    /// </summary>
    Dictionary<long, int> LoanMen(DateOnly d)
    {
        var mine = MyClub(Require()) ?? -1;
        var listed = _conn.Rows<(long Player, string Reason)>("SELECT player_id, reason FROM career_world_listed")
            .ToDictionary(x => x.Player, x => x.Reason);
        var starts = Starts(d);
        var staying = _conn.Rows<long>("""
            SELECT player_id FROM loan UNION SELECT player_id FROM transfer_agreed
            UNION SELECT player_id FROM transfer WHERE date >= @since
            """, new { since = SettlingSince(d) }).ToHashSet();
        var men = new Dictionary<long, int>();
        foreach (var squad in _conn.Rows<(long Id, long Club, long Level, string Born)>("""
                     SELECT p.id, p.club_id, p.level, p.birth_date FROM player p JOIN club c ON c.id = p.club_id
                     WHERE p.youth = 0 AND c.kind = 0 AND p.club_id <> @mine
                     """, new { mine }).GroupBy(p => p.Club))
        {
            var held = squad.ToList();
            if (held.Count <= LendFloor || FamilyRoot(squad.Key) == mine) continue;
            var weakest = held.Select(p => p.Level).OrderDescending().Take(11).Min();
            foreach (var p in held)
            {
                // his club's eleven stays; and a young man it counts on is one close to it
                if (p.Level >= weakest || staying.Contains(p.Id)) continue;
                var age = PlayerItem.AgeAt(p.Born, d);
                if (age <= LoanTerms.DevelopmentAge && p.Level > weakest - SurplusBelow / 2) continue;
                var reason = listed.GetValueOrDefault(p.Id);
                if (LoanTerms.Why(age, starts.GetValueOrDefault(p.Id) < NotPlaying, p.Level <= weakest - SurplusBelow,
                        reason == ListingReasons.Surplus, reason == ListingReasons.Money) is not { } why) continue;
                men[p.Id] = LoanTerms.WageShare(why, age, (int)p.Level);
            }
        }
        return men;
    }

    /// <summary>The clubs of one league, by name: what the search's club filter is picked from.</summary>
    public IReadOnlyList<OptionView> SearchClubs(long league) =>
        _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club WHERE competition_id = @league AND kind = 0 AND id <> @mine ORDER BY name",
            new { league, mine = MyClub(Require()) ?? -1 }).Select(c => new OptionView(c.Id, c.Name, (int)league)).ToList();

    static long L(object? v) => v switch { long l => l, int i => i, null => 0, _ => Convert.ToInt64(v) };

    int? _worldPlayers;
    DateOnly _worldPlayersOn;

    /// <summary>How many players there are to look at, counted once a day.</summary>
    int WorldPlayers()
    {
        var d = Require().Date;
        if (_worldPlayers is { } n && _worldPlayersOn == d) return n;
        _worldPlayersOn = d;
        return (_worldPlayers = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM player p LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE p.youth = 0 AND coalesce(g.retired, 0) = 0
            """)).Value;
    }

    /// <summary>
    /// What the men without a written contract cost their clubs, as <see cref="Uncontracted"/> has it,
    /// for many at once: each club's squad is read once rather than once a man.
    /// </summary>
    Dictionary<long, long> UncontractedWages(IEnumerable<(long Id, long Club, int Level, int Age)> men, DateOnly d)
    {
        var list = men.ToList();
        var result = new Dictionary<long, long>();
        if (list.Count == 0) return result;
        var clubs = list.Select(m => m.Club).Distinct().ToList();
        var levels = new Dictionary<long, List<int>>();
        foreach (var chunk in clubs.Chunk(900))
            foreach (var (club, level) in _conn.Rows<(long Club, long Level)>(
                         $"SELECT club_id, level FROM player WHERE youth = 0 AND club_id IN ({string.Join(",", chunk)})"))
                (levels.TryGetValue(club, out var l) ? l : levels[club] = []).Add((int)level);
        var scales = new Dictionary<long, Pay>();
        foreach (var m in list)
        {
            var rank = levels.TryGetValue(m.Club, out var l) ? l.Count(x => x > m.Level) : 0;
            var scale = scales.TryGetValue(m.Club, out var sc) ? sc : scales[m.Club] = PayScale(m.Club);
            result[m.Id] = Contracts.Wage(Economy.Value(m.Level, m.Age), SquadStatus.Of(rank, age: m.Age), scale);
        }
        return result;
    }

    /// <summary>The best man you have for each position, playing it naturally: his name and level.</summary>
    static Dictionary<int, (string Name, int Level)> StartersByPosition(IReadOnlyList<SquadPlayer> squad) =>
        Enumerable.Range(0, Schemas.Positions.Length)
            .Select(i => (i, best: squad.Where(p => Natural(p, i)).OrderByDescending(p => p.Level).FirstOrDefault()))
            .Where(x => x.best != null)
            .ToDictionary(x => x.i, x => (x.best!.Name, x.best!.Level));

    static bool Natural(SquadPlayer p, int position) => p.Position == position || p.PositionRatings[position] == 2;

    // ---- where your squad is short ----

    /// <summary>
    /// The holes in your squad, read off the side you put out: a position with fewer natural players
    /// than the formation needs, or none behind them, a starter whose contract is running out, one
    /// getting old, and one well below the rest of the eleven. The worst first.
    /// </summary>
    public List<SquadNeedView> SquadNeeds()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return [];
        var d = c.Date;
        var squad = Squad(club, d);
        if (squad.Count == 0) return [];
        var lineup = LineupOf(club, squad);
        var xi = lineup.Players.Where(p => p != null).Select(p => p!).ToList();
        var average = xi.Count == 0 ? 0 : xi.Average(p => p.Level);
        var expires = Iso(d.AddMonths(ExpiringMonths));
        var needs = new List<(int Weight, SquadNeedView Need)>();
        foreach (var g in lineup.Formation.Slots.GroupBy(s => s.Position))
        {
            var pos = Schemas.Positions[g.Key];
            var wanted = g.Count();
            var naturals = squad.Where(p => Natural(p, g.Key)).OrderByDescending(p => p.Level).ToList();
            string Who(SquadPlayer p) => $"{Surname(p.Name)} ({p.Level})";
            if (naturals.Count < wanted)
                needs.Add((4, new SquadNeedView(pos, naturals.Count == 0 ? $"Nobody plays {pos}" : $"Short at {pos}",
                    naturals.Count == 0 ? "the formation needs one and nobody plays there naturally"
                        : $"{string.Join(", ", naturals.Select(Who))} and somebody out of position", "short")));
            else if (naturals.Count == wanted)
                needs.Add((3, new SquadNeedView(pos, g.Key == Positions.GK ? "No back-up keeper" : $"No cover at {pos}",
                    $"{string.Join(", ", naturals.Select(Who))} {(wanted == 1 ? "plays" : "play")} every game; nobody behind", "cover")));
            foreach (var s in naturals.Take(wanted))
            {
                var k = ContractOf(s.Id);
                if (k != null && string.CompareOrdinal(k.Ends, expires) <= 0)
                    needs.Add((3, new SquadNeedView(pos, "Contract running out", $"{Who(s)}, {s.Age} · ends {Day(DateOnly.Parse(k.Ends))}", "contract")));
                if (s.Age >= 32)
                    needs.Add((2, new SquadNeedView(pos, "Ageing starter", $"{Who(s)} is {s.Age}", "age")));
                if (average > 0 && s.Level <= average - 4)
                    needs.Add((2, new SquadNeedView(pos, "Weak link", $"{Who(s)}, against an eleven averaging {average:0}", "weak")));
            }
        }
        return needs.OrderByDescending(n => n.Weight).Select(n => n.Need)
            .DistinctBy(n => (n.Position, n.Kind)).Take(5).ToList();
    }

    static string Surname(string name) => name.Contains(' ') ? name[(name.LastIndexOf(' ') + 1)..] : name;

    // ---- what one man would be to you ----

    static readonly (string Label, string[] Abilities)[] OutfieldGroups =
    [
        ("Pace", ["Speed", "Acceleration"]),
        ("Attacking", ["Offensive Awareness", "Finishing"]),
        ("Passing", ["Low Pass", "Lofted Pass"]),
        ("Technique", ["Ball Control", "Dribbling"]),
        ("Defending", ["Defensive Awareness", "Ball Winning"]),
        ("Physical", ["Physical Contact", "Stamina", "Jump"]),
    ];

    static readonly (string Label, string[] Abilities)[] KeeperGroups =
    [
        ("Awareness", ["GK Awareness"]), ("Catching", ["GK Catching"]), ("Reflexes", ["GK Reflexes"]),
        ("Reach", ["GK Reach"]), ("Clearing", ["GK Clearing"]), ("Passing", ["Low Pass", "Lofted Pass"]),
    ];

    /// <summary>
    /// What a man would be at your club: the place he would take and from whom, how he measures up
    /// against him (his abilities as your scouts read them), and what he would cost — the fee his club
    /// would want, the wage he would ask and whether you could pay it — and whether he would come.
    /// </summary>
    public TransferFitView? TransferFit(long id)
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var p = Player(id);
        if (p.Yours || p.Retired) return null;
        var pos = Array.IndexOf(Schemas.Positions, p.Position);
        var squad = Squad(club, c.Date);
        var lineup = LineupOf(club, squad);
        // the man he would be measured against: the weakest you play in his position, or failing that
        // in another he plays as well as his own. A formation without his position says so
        var ratings = p.Positions.ToDictionary(x => x.Label, x => x.Value);
        var places = new[] { pos }.Concat(Enumerable.Range(0, Schemas.Positions.Length)
            .Where(i => i != pos && ratings.GetValueOrDefault(Schemas.Positions[i]) == 2)).ToList();
        SquadPlayer? against = null;
        var at = pos;
        foreach (var place in places)
        {
            against = lineup.Formation.Slots.Select((s, i) => (s, player: lineup.Players[i]))
                .Where(x => x.s.Position == place && x.player != null).Select(x => x.player!)
                .OrderBy(x => x.Level).FirstOrDefault();
            if (against != null) { at = place; break; }
        }
        var where = at == pos ? p.Position : $"{Schemas.Positions[at]}, which he plays as well as {p.Position}";
        var reckon = p.Reckon;
        // nobody has watched him: there is nothing to measure against your man but his price
        var seen = p.LevelRead != Scouting.Unseen;
        string fit;
        if (against == null) fit = $"Your formation has no place for a {p.Position}: he would play out of position.";
        else if (!seen) fit = $"Your scouts haven't watched him, so how he compares with {Surname(against.Name)} ({against.Level}) at {where} is anybody's guess: send one.";
        else if (reckon >= against.Level + 2) fit = $"Would start at {where}, ahead of {Surname(against.Name)} ({against.Level}).";
        else if (reckon >= against.Level - 1) fit = $"On a par with {Surname(against.Name)} ({against.Level}) at {where}: competition for the place, not an upgrade.";
        else fit = $"Behind {Surname(against.Name)} ({against.Level}) at {where}: cover rather than a starter"
                   + (p.Age <= 21 && p.Potential != null ? ", and one for later." : ".");
        if (seen && p.Known < 45) fit += " Your scouts have barely seen him, so the level is a guess.";

        var his = p.Abilities.ToDictionary(a => a.Label, a => a.Value);
        Dictionary<string, int>? ours = null;
        if (against != null)
        {
            var row = db.Row(Schemas.Player, against.Id);
            ours = Schemas.Abilities.ToDictionary(a => a, a => Convert.ToInt32(row[Schemas.ColumnOf(a)]));
        }
        var groups = pos == Positions.GK ? KeeperGroups : OutfieldGroups;
        var compare = !seen ? [] : groups.Select(g => new CompareView(g.Label,
            (int)Math.Round(g.Abilities.Average(a => his.GetValueOrDefault(a))),
            ours == null ? 0 : (int)Math.Round(g.Abilities.Average(a => ours.GetValueOrDefault(a))))).ToList();

        var money = Finance(club);
        var room = Math.Max(0, money.WageBudget - money.WageBill);
        var fee = p.ClubId == null ? 0 : _conn.ExecuteScalar<long?>("SELECT asking FROM career_world_listed WHERE player_id = @id", new { id })
                                         ?? p.Asking ?? 0;
        var wage = p.Terms?.Wage ?? p.Wage;
        var share = money.TransferBudget > 0 ? (int)Math.Min(999, Math.Round(fee * 100.0 / money.TransferBudget)) : fee > 0 ? 999 : 0;
        var wageNote = wage <= room ? "the wage fits your wage room" : $"the wage is €{Money(wage - room)} a week over your wage room";
        var home = p.Age >= Wishes.VeteranAge ? Homecoming(id, club) : Wishes.Elsewhere;
        var paid = p.ClubId == null ? 0 : p.Wage;
        var (score, why) = Wishes.MoveScore(Personality.Of(c.Seed, id), p.Level, ClubStrength(club), p.Age, Math.Max(wage, paid), paid,
            p.ClubId is { } from && !LetGo(id, from), home, GroundGap(club, p.ClubId), Away(id, p.ClubId, club));
        var join = score >= 1 ? Joins.Keen : score >= 0 ? Joins.Open : Joins.Unlikely;
        return new TransferFitView(id, fit, against?.Name, against?.Level, compare, fee, wage, p.Contract?.Ends, share, wageNote,
            fee <= money.TransferBudget && wage <= room, join, join == Joins.Keen ? null : why,
            seen && p.Known >= Scouting.EnoughForPotential ? Personality.Of(c.Seed, id).Read() : null);
    }

    // ---- saved searches ----

    public List<SavedSearchView> SavedSearches() =>
        _conn.Rows<(long Id, string Name, string Query)>("SELECT id, name, query FROM career_saved_search ORDER BY name")
            .Select(s => new SavedSearchView(s.Id, s.Name, JsonSerializer.Deserialize<SearchQuery>(s.Query, SearchJson) ?? new SearchQuery()))
            .ToList();

    /// <summary>Keeps a search under a name; the same name again replaces it.</summary>
    public SavedSearchView SaveSearch(string name, SearchQuery q)
    {
        var c = Require();
        name = name.Trim();
        if (name.Length == 0) throw new ArgumentException("a saved search needs a name");
        _conn.Execute("DELETE FROM career_saved_search WHERE name = @name", new { name });
        var id = _conn.ExecuteScalar<long>("INSERT INTO career_saved_search (name, query, saved) VALUES (@name, @query, @day) RETURNING id",
            new { name, query = JsonSerializer.Serialize(q with { Page = 0 }, SearchJson), day = Iso(c.Date) });
        return new SavedSearchView(id, name, q with { Page = 0 });
    }

    public void DeleteSearch(long id) => _conn.Execute("DELETE FROM career_saved_search WHERE id = @id", new { id });
}

/// <summary>What the transfer screen asks for. Every filter left null or empty is not applied.</summary>
/// <param name="Positions">Position names; a man counts if he plays any of them.</param>
/// <param name="CanPlay">Also a man who can play there (a B), not only one who plays it naturally.</param>
/// <param name="MinLevel">At least this, as your scouts reckon him.</param>
/// <param name="MinPotential">At least this at the top of what your staff think he could become; a man they cannot judge yet is left out.</param>
/// <param name="Affordable">The fee within your transfer budget and the wage he is on within your wage room.</param>
/// <param name="Availability">listed, loan (his club would lend him), expiring (inside six months) or free.</param>
/// <param name="Willing">Leave out the men who would not consider you.</param>
/// <param name="Countries">Where he plays: his club's country, or his own for a free agent.</param>
/// <param name="ClubLevels">stronger, similar, weaker: his club against yours.</param>
/// <param name="Personality">What the staff would say about him (Personality.Read), for a man watched enough to know.</param>
/// <param name="Knowledge">well, partly or unknown.</param>
/// <param name="Club">The men of one club.</param>
/// <param name="MinValue">Worth at least this, as your scouts read him; not what his club would ask.</param>
/// <param name="Sort">fit, level, potential, value, wage, age or contract.</param>
public sealed record SearchQuery(
    string? Text = null, string[]? Positions = null, bool CanPlay = false, int? MinAge = null, int? MaxAge = null,
    int? MinLevel = null, int? MinPotential = null, long? MaxFee = null, long? MaxWage = null, bool Affordable = false,
    string? Availability = null, bool Willing = false, bool HideInjured = false, bool HideRivals = false,
    int? Confederation = null, long[]? Countries = null, long? League = null, long? Nationality = null, string[]? ClubLevels = null,
    int? Foot = null, int? MinHeight = null, string? Skill = null, string? Personality = null, string? Knowledge = null,
    bool ShortlistOnly = false, string Sort = "fit", int Page = 0, int PageSize = 50,
    long? Club = null, long? MinValue = null, long? MaxValue = null);

/// <param name="Level">Your guess at his level.</param>
/// <param name="Potential">What your staff think he could become, or null until they have watched enough of him.</param>
/// <param name="Wage">What he is paid now; for a free agent, what he would ask of you.</param>
/// <param name="Fee">What his club would want: its listing price, the fee his contract leaves, none for a free agent.</param>
/// <param name="Asking">His club's price, when it has listed him.</param>
/// <param name="LoanShare">On the loan list, the percentage of his wages his club would ask you to pay.</param>
/// <param name="Status">listed, loan, expiring, free, or null.</param>
/// <param name="Join">keen, open or unlikely: whether he would come to you.</param>
/// <param name="JoinWhy">Why not, when he is not keen.</param>
public sealed record SearchRow(long Id, string Name, string Position, string Alt, int Age, int Level, string LevelRead, int Known,
                               string Word, string? Potential, long? ClubId, string? Club, string? League, string? Nation,
                               string? ContractEnds, long Wage, long Value, long Fee, long? Asking, string? Status, string Join,
                               string? JoinWhy, bool Shortlisted, bool Injured, bool Affordable, int? LoanShare = null);

/// <param name="Total">How many match, of what was fetched.</param>
/// <param name="Capped">The fetch hit its limit: narrow the search to see everybody.</param>
/// <param name="World">How many players there are in the world.</param>
public sealed record SearchResultView(IReadOnlyList<SearchRow> Rows, int Total, int Page, int PageSize, bool Capped, int World);

/// <param name="Kind">short, cover, contract, age or weak.</param>
public sealed record SquadNeedView(string Position, string Title, string Detail, string Kind);

/// <param name="His">His, as your scouts read him.</param>
/// <param name="Ours">The man he is measured against.</param>
public sealed record CompareView(string Label, int His, int Ours);

/// <param name="Against">The man he would be measured against, if you have one there.</param>
/// <param name="BudgetShare">The fee as a share of your transfer budget, in per cent.</param>
/// <param name="Personality">What the staff would say about him, once he is known well enough.</param>
public sealed record TransferFitView(long PlayerId, string Fit, string? Against, int? AgainstLevel, IReadOnlyList<CompareView> Compare,
                                     long Fee, long Wage, string? ContractEnds, int BudgetShare, string WageNote, bool Affordable,
                                     string Join, string? JoinWhy, string? Personality);

public sealed record SavedSearchView(long Id, string Name, SearchQuery Query);

public sealed partial class CareerGame
{
    /// <summary>What the search's lists hold: the countries with clubs, their leagues, the skills, and the words for a personality.</summary>
    public SearchOptionsView SearchOptions()
    {
        Require();
        var countries = _conn.Rows<(long Id, string Name, long? Confederation)>("""
            SELECT n.id, n.name, n.confederation FROM nation n
            WHERE n.id IN (SELECT DISTINCT nation_id FROM club WHERE nation_id IS NOT NULL AND kind = 0)
              AND coalesce(n.confederation, 0) <> 6
            ORDER BY n.name
            """).Select(n => new OptionView(n.Id, n.Name, (int)(n.Confederation ?? 0))).ToList();
        var leagues = _conn.Rows<(long Id, string Name, long? Nation)>("""
            SELECT co.id, co.name, co.nation_id FROM competition co
            WHERE co.id IN (SELECT DISTINCT competition_id FROM club WHERE competition_id IS NOT NULL AND kind = 0)
            ORDER BY co.name
            """).Select(l => new OptionView(l.Id, l.Name, (int)(l.Nation ?? 0))).ToList();
        string[] minds = ["ambitious", "loyal", "a model professional", "level-headed", "determined",
                          "unambitious", "mercenary", "unprofessional", "temperamental", "faint-hearted"];
        return new SearchOptionsView(Schemas.Confederations.Select((n, i) => new OptionView(i, n, 0)).Where(o => o.Id is > 0 and < 6).ToList(),
            countries, leagues, Schemas.Skills, minds);
    }
}

/// <param name="Group">A country's confederation; a league's country.</param>
public sealed record OptionView(long Id, string Name, int Group);

public sealed record SearchOptionsView(IReadOnlyList<OptionView> Confederations, IReadOnlyList<OptionView> Countries,
                                       IReadOnlyList<OptionView> Leagues, IReadOnlyList<string> Skills, IReadOnlyList<string> Personalities);
