using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The rest of the world's transfer market. CareerGame.Market is your own league, where a club's
// signing is news you read and a bid for your player is yours to answer; this is everybody else.
//
// It is the same market and the same rules — a club looks at the line it is shortest of, finds a
// player around its own level, and signs him if the fee fits its transfer budget and his wage
// fits its wage bill — but it has twelve thousand clubs to get through rather than twenty, so it
// works a country at a time with the squads and the players to be had read in two queries, and
// matches them up in memory. A few countries go each day of a window, so every club gets its
// turn over a few weeks and no single day costs much.
public sealed partial class CareerGame
{
    /// <summary>The chance a club of the world goes after someone on the day its country trades.</summary>
    const double WorldBuyChance = 0.25;
    /// <summary>
    /// A club with this many first-team players — within <see cref="FirstTeamBelow"/> of its best
    /// eleven — signs only a man good enough for that eleven. It used to be a head count, and the
    /// source data lists whole clubs, youth and reserves too: City carry fifty-five names and
    /// Liverpool sixty-four, so every big club in the world was always full and signed nobody.
    /// </summary>
    const int WorldFullSquad = 24;

    /// <summary>
    /// From this level a player is known the world over: every country's clubs can come in for
    /// him, not only his own country's. Below it a club shops at home, which is most of football.
    /// Before this nobody bought abroad at all, so City could look only at the other English big
    /// clubs — whose best men are not for sale — and the top leagues made one signing in four years.
    /// </summary>
    const int KnownAbroad = 75;

    /// <summary>
    /// The senior players — the academy not counted — below which a club sells nobody. It used to
    /// be the sixteen a side needs to take the field, counted with the boys in the academy, and
    /// the big clubs were sold down until fewer than eleven men were left to play: Bayern spent a
    /// season with five of their own in the side and stand-ins for the rest. Now the squad every
    /// club is filled to (<see cref="MinSquad"/>): nobody sells below it.
    /// </summary>
    const int WorldSellFloor = MinSquad;

    /// <summary>A club with fewer senior players than this is in the market every day it can be.</summary>
    const int WorldShortSquad = 20;

    /// <summary>
    /// How many of the world's best free agents every club can see, wherever it plays. A world
    /// file carries a quarter of a million players without a club and nearly all of them are
    /// nobody — but the thousand at the top of that list are men any club would know about, and
    /// before this they were invisible to everyone outside their own country.
    /// </summary>
    const int FreeAgentsWorldwide = 800;

    /// <summary>And how many of its own country's, who it would know about whatever their level.</summary>
    const int FreeAgentsAtHome = 500;

    sealed record Trader(long Club, long Competition, long? Nation, List<SquadPlayer> Squad, long Transfer, long Wage, long Bill = 0);

    /// <summary>
    /// The clubs the world can buy from abroad on the day: every club with a player of
    /// <see cref="KnownAbroad"/> or better, with its whole squad, so it can be asked what it wants
    /// and is never sold below its floor. Shared by every country trading that day.
    /// </summary>
    Dictionary<long, Trader> _abroad = [];
    Dictionary<long, int> _abroadHeld = [];

    /// <summary>
    /// The day from which a man who moved is left where he is: the day the open window opened. A man
    /// moves once in a window and may move again in the next one — bought in the summer he can go in
    /// January, bought in January he can go in the summer. Before any rule the same player went
    /// round five clubs in one summer, each selling him on the week after buying him; a 180-day
    /// rule after that held a man bought late in August through the whole of January.
    /// </summary>
    internal static string SettlingSince(DateOnly d) => Iso(SeasonCalendar.WindowOpened(d) ?? d.AddDays(1));

    /// <summary>The men who moved in the open window, read once for the day (<see cref="SettlingSince"/>).</summary>
    HashSet<long> _settling = [];

    /// <summary>
    /// How likely a signing is to come from abroad, for a club or a man of this level: about a
    /// quarter in the middle of the world's football, from an eighth at the bottom, where a club knows
    /// its own country and little else, to over half at the top, where clubs scout everywhere
    /// and the best men move furthest. A club that looks abroad sees the men other clubs have put
    /// up for sale there (<see cref="_foreignShelf"/>); at home it sees everybody.
    ///
    /// Before, a man below <see cref="KnownAbroad"/> could be signed abroad only off another club's
    /// list, by whichever club stood first in line anywhere, and three of every four moves crossed a
    /// border; with that fixed, none of them did. Most of what a club signs is from its own country —
    /// sixty to seventy in a hundred — and the rest from abroad.
    /// </summary>
    internal static double AbroadShare(double level) =>
        Math.Clamp(AbroadMiddle + AbroadPerLevel * (level - AbroadMiddleLevel), AbroadLeast, AbroadMost);

    const double AbroadMiddle = 0.28, AbroadPerLevel = 0.02, AbroadMiddleLevel = 65, AbroadLeast = 0.12, AbroadMost = 0.55;

    /// <summary>
    /// How much a club looks past its own confederation when it looks abroad: half as often as within
    /// it, and a level's worth less keen when it ranks what it finds (<see cref="FarAway"/>).
    /// </summary>
    const double FarAwayChance = 0.5, FarAway = 1.0;

    /// <summary>
    /// The share of a club's senior squad that may be from other countries before it stops looking
    /// abroad, by the level of its eleven: what the world's squads hold when a career starts — about
    /// one in eight at 60, one in six at 66, one in five at 72, a third at 78, two in five past 80.
    /// It is what keeps the world's signings mostly local: a club under it looks abroad for a share
    /// of what it signs (<see cref="AbroadShare"/>), one over it looks at home. Without it a club
    /// abroad, where every man is one put up for sale, always found somebody, and at home, where a
    /// club guards its starters, it often did not, so four in five signings came from abroad.
    /// </summary>
    internal static double ForeignTarget(double eleven) =>
        Math.Clamp(ForeignAt66 * Math.Exp(ForeignGrowth * (eleven - 66)), ForeignLeast, ForeignMost);

    const double ForeignAt66 = 0.16, ForeignGrowth = 0.055, ForeignLeast = 0.08, ForeignMost = 0.6;

    /// <summary>Each club's senior players, and how many of them are from another country than its league's, read once for the day.</summary>
    Dictionary<long, (int Seniors, int Foreign)> _foreigners = [];

    void ReadForeigners() =>
        _foreigners = _conn.Rows<(long Club, long Seniors, long Foreign)>("""
            SELECT p.club_id, count(*), sum(coalesce(p.nation_id, -1) <> co.nation_id) FROM player p
            JOIN club c ON c.id = p.club_id JOIN competition co ON co.id = c.competition_id
            WHERE p.youth = 0 GROUP BY p.club_id
            """).ToDictionary(x => x.Club, x => ((int)x.Seniors, (int)x.Foreign));

    /// <summary>Whether a club has room in its squad for another man from abroad (<see cref="ForeignTarget"/>).</summary>
    bool RoomForForeigner(long club, double eleven) =>
        !_foreigners.TryGetValue(club, out var f) || f.Seniors == 0 || f.Foreign < ForeignTarget(eleven) * f.Seniors;

    /// <summary>A man has moved: the two squads' counts of men from abroad follow him.</summary>
    void CountMove(long player, long? from, long to)
    {
        var nation = _conn.ExecuteScalar<long?>("SELECT nation_id FROM player WHERE id = @player", new { player });
        long? LeagueNation(long club) => _conn.ExecuteScalar<long?>(
            "SELECT co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @club", new { club });
        void Shift(long club, int by)
        {
            var f = _foreigners.GetValueOrDefault(club);
            _foreigners[club] = (f.Seniors + by, f.Foreign + (nation != LeagueNation(club) ? by : 0));
        }
        Shift(to, 1);
        if (from is { } seller) Shift(seller, -1);
    }

    /// <summary>Each country's confederation, read once for the day.</summary>
    Dictionary<long, long> _confederationOf = [];

    void ReadConfederations() =>
        _confederationOf = _conn.Rows<(long Nation, long Confederation)>("SELECT id, confederation FROM nation")
            .ToDictionary(x => x.Nation, x => x.Confederation);

    /// <summary>
    /// The men below <see cref="KnownAbroad"/> whom clubs have put up for sale, laid out once for the
    /// day for the clubs that look abroad (<see cref="AbroadShare"/>), with each man's club and country.
    /// A club abroad buys a man who is for sale: it does not know the rest of a foreign squad well
    /// enough to prise a man out of it, which is what <see cref="KnownAbroad"/> is for.
    /// </summary>
    Shelf? _foreignShelf;
    Dictionary<long, (long Club, long? Nation)> _foreignAt = [];

    /// <summary>How much ahead of everybody else a listed man stands when a club ranks what it could sign.</summary>
    const double ListedFirst = 2.0;

    /// <summary>The men other clubs have put up for sale, and what each asks, read once for the day.</summary>
    Dictionary<long, long> _listedAsking = [];

    /// <summary>How long a club that sold a man needs a reason to buy him back.</summary>
    const int BuyBackYears = 2;

    /// <summary>What each club sold within <see cref="BuyBackYears"/>, and the man's level on the day.</summary>
    Dictionary<(long Club, long Player), long?> _soldLately = [];

    /// <summary>How much better a man has to have become for a club that sold him to want him back.</summary>
    const int BuyBackBetter = 3;

    /// <summary>
    /// Whether a club has a real reason to buy back a man it sold lately: he comes on a free; he has
    /// become a better player than the one it let go; or it is short of starters in his line and he
    /// would walk into it. Without one it does not — Frimpong went from Liverpool to Arsenal and back
    /// inside seven months, Camavinga from Real Madrid to Atlético and back inside six.
    /// </summary>
    internal static bool BuyBackReason(long? soldAt, int level, bool free, bool wantedForLine) =>
        free || wantedForLine || (soldAt is { } then && level >= then + BuyBackBetter);

    /// <summary>
    /// A day of a window for the world's clubs: a few countries trade, each of their clubs with a
    /// chance of one signing. Your own league is left to <see cref="Market"/>, which tells you
    /// about it.
    /// </summary>
    internal void WorldMarket(DateOnly d)
    {
        var c = Require();
        var countries = _conn.Rows<long>("SELECT DISTINCT nation_id FROM competition WHERE nation_id IS NOT NULL ORDER BY nation_id");
        if (countries.Count == 0) return;
        // the best players in the world who are nobody's: read once for the day and shown to
        // every country, so a free agent worth having is not hidden behind a border
        var known = _conn.Rows<(long Player, long Level, string BirthDate, long Position)>("""
            SELECT p.id, p.level, p.birth_date, p.registered_position FROM player p
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE p.club_id IS NULL AND coalesce(g.retired, 0) = 0
            ORDER BY p.level DESC LIMIT @limit
            """, new { limit = FreeAgentsWorldwide })
            .Select(r => Known(r.Player, (int)r.Level, r.BirthDate, (int)r.Position, d))
            .ToList();
        // and the clubs with players the whole world knows about, whom any country may come in for
        _abroad = _conn.Rows<(long Club, long Competition, long? Nation, long Player, long Level, string BirthDate, long Position)>("""
                SELECT c.id, c.competition_id, co.nation_id, p.id, p.level, p.birth_date, p.registered_position
                FROM club c JOIN competition co ON co.id = c.competition_id JOIN player p ON p.club_id = c.id
                LEFT JOIN player_growth g ON g.player_id = p.id
                WHERE c.competition_id <> @mine AND coalesce(g.retired, 0) = 0 AND p.youth = 0
                  AND p.id NOT IN (SELECT player_id FROM loan)
                  AND c.id IN (SELECT club_id FROM player WHERE level >= @known AND club_id IS NOT NULL)
                """, new { mine = c.CompetitionId, known = KnownAbroad })
            .GroupBy(r => (r.Club, r.Competition, r.Nation))
            .ToDictionary(g => g.Key.Club, g => new Trader(g.Key.Club, g.Key.Competition, g.Key.Nation,
                g.Select(r => Known(r.Player, (int)r.Level, r.BirthDate, (int)r.Position, d)).ToList(), 0, 0));
        _abroadHeld = _abroad.ToDictionary(t => t.Key, t => t.Value.Squad.Count);
        _abroadShelf = Shelve(
            _abroad.Values.SelectMany(t => t.Squad.Where(p => p.Level >= KnownAbroad)).ToList(),
            _abroad.Values.SelectMany(t => t.Squad.Select(p => (p.Id, t.Club))).ToDictionary(x => x.Id, x => x.Club));
        ForgetSquads();
        // the players other clubs have put up for sale, and what they ask (CareerGame.Listing)
        _listedAsking = _conn.Rows<(long Player, long Asking)>("SELECT player_id, asking FROM career_world_listed WHERE waiting = 0")
            .ToDictionary(x => x.Player, x => x.Asking);
        // and the ones below world fame, for the clubs that look abroad for their next man
        ReadConfederations();
        ReadForeigners();
        var foreign = _conn.Rows<(long Player, long Club, long? Nation, long Level, string BirthDate, long Position)>("""
            SELECT p.id, l.club_id, co.nation_id, p.level, p.birth_date, p.registered_position
            FROM career_world_listed l JOIN player p ON p.id = l.player_id AND p.club_id = l.club_id
            JOIN club c ON c.id = l.club_id JOIN competition co ON co.id = c.competition_id
            WHERE l.waiting = 0 AND p.level < @known AND p.id NOT IN (SELECT player_id FROM loan)
            """, new { known = KnownAbroad });
        _foreignAt = foreign.ToDictionary(x => x.Player, x => (x.Club, x.Nation));
        _foreignShelf = Shelve(foreign.Select(x => Known(x.Player, (int)x.Level, x.BirthDate, (int)x.Position, d)).ToList(),
            foreign.ToDictionary(x => x.Player, x => x.Club));
        _settling = _conn.Rows<long>("SELECT DISTINCT player_id FROM transfer WHERE date >= @since",
            new { since = SettlingSince(d) }).ToHashSet();
        // and what each club has sold lately, so it does not simply buy a man back
        _soldLately = _conn.Rows<(long Club, long Player, long? Level)>("""
                SELECT from_club_id, player_id, level FROM transfer
                WHERE from_club_id IS NOT NULL AND date >= @since ORDER BY date
                """, new { since = Iso(d.AddYears(-BuyBackYears)) })
            // the latest sale of a man by a club is the one that counts: the rows come oldest first
            .GroupBy(x => (x.Club, x.Player)).ToDictionary(g => g.Key, g => g.Last().Level);
        // and the veterans a club can reach for above its usual band: who is bankrolled, and where
        // each man past thirty comes from (Veteran)
        ReadVeterans(d, known);
        // and who at the world's clubs is on his way out, whom a club plans to replace (Successor)
        ReadGoing(d);
        // and nobody signs the same man twice in a day, now that two countries can want him
        var taken = new HashSet<long>();
        foreach (var n in countries)
            TradeIn(n, d, c.Seed, c.CompetitionId, known, taken);
    }

    /// <summary>One country's clubs, each with a chance of one signing from the players to be had there.</summary>
    /// <param name="ownLeague">The competition you manage in, which trades in <see cref="Market"/> instead.</param>
    void TradeIn(long nation, DateOnly d, long seed, long ownLeague, List<SquadPlayer> known, HashSet<long> taken)
    {
        var squads = _conn.Rows<(long Club, long Competition, long Player, long Level, string BirthDate, long Position, long Youth)>("""
            SELECT c.id, c.competition_id, p.id, p.level, p.birth_date, p.registered_position, p.youth
            FROM club c JOIN competition co ON co.id = c.competition_id JOIN player p ON p.club_id = c.id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE co.nation_id = @nation AND coalesce(g.retired, 0) = 0
              AND p.id NOT IN (SELECT player_id FROM loan)
            """, new { nation });
        if (squads.Count == 0) return;

        var budgets = _conn.Rows<(long Club, long Transfer, long Wage, long Bill)>("""
            SELECT k.club_id, k.transfer_budget, k.wage_budget, k.wage_bill FROM career_club k
            JOIN club c ON c.id = k.club_id JOIN competition co ON co.id = c.competition_id
            WHERE co.nation_id = @nation
            """, new { nation }).ToDictionary(b => b.Club, b => (b.Transfer, b.Wage, b.Bill));

        var traders = squads
            .GroupBy(r => (r.Club, r.Competition))
            .Where(g => g.Key.Competition != ownLeague)
            .Select(g => new Trader(g.Key.Club, g.Key.Competition, nation,
                g.Select(r => Known(r.Player, (int)r.Level, r.BirthDate, (int)r.Position, d)).ToList(),
                budgets.GetValueOrDefault(g.Key.Club).Transfer, budgets.GetValueOrDefault(g.Key.Club).Wage,
                budgets.GetValueOrDefault(g.Key.Club).Bill))
            .ToList();

        // who can be had here: everyone at the country's clubs, the free agents of its own —
        // whom it would know about whatever their level — and the best free agents anywhere
        var free = _conn.Rows<(long Player, long Level, string BirthDate, long Position)>("""
            SELECT p.id, p.level, p.birth_date, p.registered_position FROM player p
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE p.club_id IS NULL AND p.nation_id = @nation AND coalesce(g.retired, 0) = 0 LIMIT @limit
            """, new { nation, limit = FreeAgentsAtHome })
            .Select(r => Known(r.Player, (int)r.Level, r.BirthDate, (int)r.Position, d))
            .ToList();
        var home = free.Select(p => p.Id).ToHashSet();
        free.AddRange(known.Where(p => !home.Contains(p.Id)));

        var at = traders.SelectMany(t => t.Squad.Select(p => (p.Id, t.Club))).ToDictionary(x => x.Id, x => x.Club);
        // the squads are in hand, so a selling club can be asked what it wants for a player
        // without a query of its own (Sign)
        var byClub = traders.ToDictionary(t => t.Club);
        // how many each club holds, kept up to date as players move, so a club at the floor is
        // never sold down below it
        var seniors = squads.Where(r => r.Youth == 0).GroupBy(r => r.Club).ToDictionary(g => g.Key, g => g.Count());
        var held = traders.ToDictionary(t => t.Club, t => seniors.GetValueOrDefault(t.Club));
        var pool = traders.SelectMany(t => t.Squad).Concat(free).ToList();
        // and the men the whole world knows about, at clubs in other countries
        foreach (var owner in _abroad.Values.Where(t => t.Nation != nation))
        {
            byClub.TryAdd(owner.Club, owner);
            held.TryAdd(owner.Club, _abroadHeld.GetValueOrDefault(owner.Club));
            // they are not added to this country's pool: they stand on the day's own shelf, built
            // once for the world rather than sorted again for each of its hundred-odd countries
            foreach (var p in owner.Squad.Where(p => p.Level >= KnownAbroad))
                at.TryAdd(p.Id, owner.Club);
        }
        // and the men for sale abroad, for a club that looks there: who holds each of them
        foreach (var (player, f) in _foreignAt)
            if (f.Nation != nation) at.TryAdd(player, f.Club);
        // the day's signings, shared across every country trading today: a free agent the world
        // over can be wanted in two places at once and must not go to both
        var sold = taken;
        // and the day's market as a club reads it, laid out once for the country rather than
        // walked end to end by every club in it
        var shelf = Shelve(pool, at, _abroadShelf);

        foreach (var club in traders)
        {
            // a reserve side's men are its first team's, and so is the buying (CareerGame.Family)
            if (IsLowerSide(club.Club)) continue;
            var rng = Seeded.Rng(seed, 22, club.Club * 100_000 + d.DayNumber);
            // a club without the keepers it needs is in the market every day it can be, not one in four
            // a club with a line it cannot fill from its own starters is in the market every day it
            // can be, not one in four, and so is one with fewer than two keepers
            var needy = ShortLines(club).Count > 0 || Cover(club).Keepers < MinKeepers;
            var short_ = held.GetValueOrDefault(club.Club) < WorldShortSquad;
            // a club about to lose a man from its side with nobody to take his place is in the
            // market every day for one, as a club short of a line is (Successor)
            var going = needy ? null : Successor(club, shelf);
            if (!needy && !short_ && going == null && rng.NextDouble() >= WorldBuyChance) continue;
            // a first team as big as a squad needs takes only a man who would walk into its eleven
            var eleven = club.Squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
            var full = club.Squad.Count(p => p.Level >= eleven - FirstTeamBelow) >= WorldFullSquad;
            // and whether it looks abroad for him this time, or at home (AbroadShare)
            var abroad = RoomForForeigner(club.Club, eleven) && rng.NextDouble() < AbroadShare(eleven);
            Sign(club, shelf, at, byClub, held, sold, d, rng, upgradesOnly: full && !needy && going == null, replacing: going, abroad: abroad);
        }
        // and the ones with a youngster who is not getting a game send him out (CareerGame.Loans)
        LoansIn(traders, at, held, sold, d, seed);
    }

    /// <summary>
    /// The day's market laid out so that a club looks only where it could sign somebody.
    ///
    /// Every club used to walk the whole pool — some sixteen thousand players, a country's own and
    /// every man in the world the whole world knows about — and put each one through ten tests to
    /// find the handful it could actually want. Two of those tests are a band: nobody signs a man
    /// better than five above his eleven, and nobody looks further below it than a young player's
    /// allowance. So the pool is sorted once and each club is handed its band.
    ///
    /// It is split by age because of what reach means. Past twenty-six there is no upside left
    /// (Economy.Upside), so a man's reach is simply his level and a list sorted by level can be
    /// cut at both ends exactly. Below that a boy's ceiling can lift him into a band his level
    /// says he is nowhere near, so the young are sorted by reach instead and cut by the most
    /// generous allowance there is, with the exact test left to the filters that follow. Nobody is
    /// hidden from a club that would have found him before.
    /// </summary>
    /// <param name="Shared">
    /// The day's shelf under this one: the men the whole world knows about, at clubs anywhere.
    /// They are the same men for every country trading today — fifteen thousand of the sixteen —
    /// so they are laid out once a day rather than once a country, which was itself half of what
    /// a window Monday cost. A country's own men are on top and the shared ones are read after
    /// them, skipping any this country already holds.
    /// </param>
    sealed record Shelf(Dictionary<int, List<SquadPlayer>> Settled, Dictionary<int, List<SquadPlayer>> Young,
                        Dictionary<long, double> Reach, Shelf? Shared = null)
    {
        /// <summary>What a man may become, from whichever shelf he stands on.</summary>
        public double Of(SquadPlayer p) =>
            Reach.TryGetValue(p.Id, out var own) ? own : Shared?.Of(p) ?? p.Level;

        /// <summary>The men of these positions a club of this strength could sign, best first.</summary>
        public IEnumerable<SquadPlayer> Within(int[] positions, double strength, double below = 3)
        {
            foreach (var p in Mine(positions, strength, below)) yield return p;
            if (Shared == null) yield break;
            // a man of this country is on both shelves only if he is here already, and he is
            // never offered twice
            foreach (var p in Shared.Mine(positions, strength, below))
                if (!Reach.ContainsKey(p.Id)) yield return p;
        }

        IEnumerable<SquadPlayer> Mine(int[] positions, double strength, double below)
        {
            var ceiling = strength + 5;
            foreach (var position in positions.Distinct())
            {
                // the settled: level is reach, so the band is exact at both ends
                if (Settled.TryGetValue(position, out var settled))
                    for (var i = From(settled, p => p.Level, ceiling); i < settled.Count; i++)
                    {
                        if (settled[i].Level < strength - below) break;
                        yield return settled[i];
                    }
                // and the young, by what they may become, cut at the widest allowance any age gets
                if (!Young.TryGetValue(position, out var young)) continue;
                for (var i = From(young, p => Reach.GetValueOrDefault(p.Id, p.Level), ceiling + MostUpside); i < young.Count; i++)
                {
                    if (Reach.GetValueOrDefault(young[i].Id, young[i].Level) < strength - below - MostAllowance) break;
                    if (young[i].Level <= ceiling) yield return young[i];
                }
            }
        }

        /// <summary>The first of a list sorted high to low that is at or below the bound.</summary>
        static int From(List<SquadPlayer> sorted, Func<SquadPlayer, double> key, double bound)
        {
            int low = 0, high = sorted.Count;
            while (low < high)
            {
                var mid = (low + high) / 2;
                if (key(sorted[mid]) > bound) low = mid + 1;
                else high = mid;
            }
            return low;
        }
    }

    /// <summary>The widest a young man's allowance gets (Sim/SquadAges.cs), which is how far below its eleven a club will look.</summary>
    const double MostAllowance = 6.0;

    /// <summary>
    /// How far a boy's reach can stand above his level, which is what the young list is cut by at
    /// the top. A reach above the ceiling is no reason to skip him — his level may still be under
    /// it — so the cut is made wide and <see cref="Shelf.Within"/> tests the level itself.
    /// </summary>
    const double MostUpside = 99;

    /// <summary>The age from which a man is what he is: no upside left, so his reach is his level.</summary>
    const int SettledAge = 27;

    /// <summary>The men the whole world knows about, laid out once for the day.</summary>
    Shelf? _abroadShelf;

    /// <summary>The pool, sorted and split as <see cref="Shelf"/> describes.</summary>
    Shelf Shelve(List<SquadPlayer> pool, Dictionary<long, long> at, Shelf? shared = null)
    {
        // a man's reach is his own, not the buyer's: the same number whoever is asking, so it is
        // worked out once for the day rather than again for every club that looks at him
        // a man who has said this season is his last is nobody's to sign (CareerGame.Stories)
        var retiring = _conn.Rows<long>("SELECT player_id FROM career_retiring").ToHashSet();
        if (retiring.Count > 0) pool = pool.Where(p => !retiring.Contains(p.Id)).ToList();
        var reach = new Dictionary<long, double>(pool.Count);
        foreach (var p in pool)
            reach[p.Id] = p.Level + Economy.Upside(p.Level, p.Age, PotentialOf(p.Id, p.Level, p.Age, Nullable(at.GetValueOrDefault(p.Id))));
        return new Shelf(
            pool.Where(p => p.Age >= SettledAge).GroupBy(p => p.Position)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Level).ToList()),
            pool.Where(p => p.Age < SettledAge).GroupBy(p => p.Position)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(p => reach[p.Id]).ToList()),
            reach, shared);
    }

    // ---- planning ahead: the man who is going, and the boy who will come ----

    /// <summary>A man of a club's side it is about to lose: his line, and how good he is.</summary>
    internal sealed record Going(int Line, int Level);

    /// <summary>The men at the world's clubs who are on their way out (<see cref="ReadGoing"/>), read once a day.</summary>
    HashSet<long> _going = [];

    /// <summary>How close to a departing man a successor has to be: three levels, or younger and on his way there.</summary>
    const int SuccessorBelow = 3;

    /// <summary>The age from which a club starts to plan for a man's going: past it he has a season or two left at its level.</summary>
    const int OutfieldGoing = 33, KeeperGoing = 35;

    /// <summary>How old a boy a club buys for what he will be may be.</summary>
    const int TalentAge = 21;

    /// <summary>How far short of the club's eleven a boy's reach may be and still be worth bringing on.</summary>
    const double TalentShort = 1.0;

    /// <summary>How many such boys a club holds at once: past that it plays them, lends them or sells them.</summary>
    const int TalentsHeld = 3;

    /// <summary>
    /// Who is going: a man whose deal ends within a year and has not signed again, who has asked to
    /// go and been let, or who wanted a move his club turned down (CareerGame.Suitors).
    /// </summary>
    void ReadGoing(DateOnly d) =>
        _going = _conn.Rows<long>("""
            SELECT k.player_id FROM contract k JOIN player p ON p.id = k.player_id AND p.club_id = k.club_id
            LEFT JOIN career_renewal r ON r.player_id = k.player_id AND r.club_id = k.club_id AND r.contract_ends = k.ends
            WHERE k.ends <= @year AND coalesce(r.answer, '') <> @signed
            UNION SELECT player_id FROM career_suitor
            UNION SELECT player_id FROM career_world_request WHERE granted = 1
            """, new { year = Iso(d.AddYears(1)), signed = RenewalAnswers.Signed }).ToHashSet();

    /// <summary>
    /// The man of a club's side it is about to lose and has nobody to replace, if there is one: one
    /// who is going (<see cref="ReadGoing"/>) or old enough that he soon will be, in a line where no
    /// man outside the side is near his level or young enough to reach it. A top club does not
    /// wait for its centre-back to leave on a free before it looks for the next one.
    /// </summary>
    Going? Successor(Trader club, Shelf shelf)
    {
        var starting = Best(club).Men;
        foreach (var p in club.Squad.Where(p => starting.Contains(p.Id)).OrderByDescending(p => p.Level))
        {
            var leaving = _going.Contains(p.Id) || p.Age >= (p.Position == Positions.GK ? KeeperGoing : OutfieldGoing);
            if (!leaving) continue;
            var line = LineCover.Of(p.Position);
            var covered = club.Squad.Any(q => q.Id != p.Id && !starting.Contains(q.Id) && LineCover.Of(q.Position) == line
                                              && (q.Level >= p.Level - SuccessorBelow || q.Age <= TalentAge + 2 && shelf.Of(q) >= p.Level));
            if (!covered) return new Going(line, p.Level);
        }
        return null;
    }

    /// <summary>How many boys a club already holds who may one day start for it.</summary>
    static int Talents(Trader club, Shelf shelf, double strength) =>
        club.Squad.Count(p => p.Age <= TalentAge && shelf.Of(p) >= strength - TalentShort);

    /// <summary>
    /// How far above its usual band a club reaches for a man past his best whom it can draw: a club
    /// whose owners bankroll it, or one that is home to him. It pays what a club five or more levels
    /// better would have paid, and makes up the step down in money (<see cref="VeteranLure"/>).
    /// </summary>
    const int VeteranReach = 8;

    /// <summary>How much more a reaching club offers for each level a man drops to come: a tenth.</summary>
    const double VeteranLure = 0.10;

    /// <summary>The top-division clubs whose owners put money in (ClubFinance.OwnerMoney).</summary>
    HashSet<long> _bankrolled = [];

    /// <summary>The top divisions of the world, the ones a man comes home to.</summary>
    HashSet<long> _topFlights = [];
    int _topFlightsSeason;

    /// <summary>For every man past thirty good enough to be wanted abroad: the country he plays for, and the club he started at.</summary>
    Dictionary<long, (long? Nation, long? First)> _veterans = [];

    /// <summary>
    /// The veterans a club could reach for, laid out on a shelf of their own: a few hundred men
    /// rather than the fifteen thousand of the day's shelf, which every top-flight club in the world
    /// would otherwise walk a second time, thirteen levels deep.
    /// </summary>
    Shelf? _veteranShelf;

    void ReadVeterans(DateOnly d, List<SquadPlayer> free)
    {
        var codes = NationCodes();
        // the top divisions do not change inside a season: read once a season, not every day of a window
        if (_topFlightsSeason != Require().SeasonYear) (_topFlights, _topFlightsSeason) = (TopFlights(LeagueTiers()), Require().SeasonYear);
        var owned = _conn.Rows<(long Id, long? Nation)>("SELECT id, nation_id FROM competition")
            .Where(l => l.Nation is { } n && ClubFinance.Backing(codes.GetValueOrDefault(n), _topFlights.Contains(l.Id)) > 0)
            .Select(l => l.Id).ToList();
        _bankrolled = _conn.Rows<long>("SELECT id FROM club WHERE competition_id IN @owned", new { owned }).ToHashSet();
        var first = FirstClubs(d);
        _veterans = _conn.Rows<(long Player, long? Nation)>(
                "SELECT id, nation_id FROM player WHERE level >= @known AND birth_date <= @born",
                new { known = KnownAbroad, born = Iso(d.AddYears(-Wishes.VeteranAge)) })
            .ToDictionary(x => x.Player, x => (x.Nation, first.TryGetValue(x.Player, out var f) ? f : (long?)null));
        bool Reachable(SquadPlayer p) => p.Age >= Wishes.VeteranAge && _veterans.ContainsKey(p.Id);
        var at = new Dictionary<long, long>();
        var pool = new List<SquadPlayer>();
        foreach (var t in _abroad.Values)
            foreach (var p in t.Squad.Where(p => p.Level >= KnownAbroad && Reachable(p)))
            {
                pool.Add(p);
                at[p.Id] = t.Club;
            }
        pool.AddRange(free.Where(Reachable));
        _veteranShelf = Shelve(pool, at);
    }

    /// <summary>
    /// Whether a club can reach for this man above its band: he is past thirty, and the club is
    /// bankrolled, is the club he started at, or is a top-division club of his own country.
    /// </summary>
    bool Veteran(Trader club, SquadPlayer p) =>
        p.Age >= Wishes.VeteranAge && _veterans.TryGetValue(p.Id, out var v)
        && (_bankrolled.Contains(club.Club) || v.First == club.Club || (_topFlights.Contains(club.Competition) && v.Nation == club.Nation));

    /// <summary>One club's go at the line it is shortest of, within what it can pay.</summary>
    void Sign(Trader club, Shelf shelf, Dictionary<long, long> at, Dictionary<long, Trader> byClub,
              Dictionary<long, int> held, HashSet<long> sold, DateOnly d, Random rng, bool upgradesOnly = false, bool lineFirst = true,
              Going? replacing = null, bool talent = false, bool abroad = false)
    {
        // a club with no room left in its wage budget can pay nobody, so it does not go looking: a
        // club over its budget is in the market every day for the line it is short of, and walking
        // the whole day's shelf to find a man it could not pay was most of what a window cost
        // once budgets came from income (ClubFinance.WageBudget)
        if (club.Bill > 0 && club.Bill >= club.Wage) return;
        var strength = club.Squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
        // the same manager as picks the side picks the signing (CareerGame.Managers). Out here the
        // pool is a whole country read at once, so his abilities are not in it and the manager's
        // eye comes down to the shape he needs and the age he leans towards
        var style = StyleOf(club.Club);
        var needs = Needs(club.Club, club.Squad).OrderByDescending(n => n.Value).Select(n => n.Key).ToList();
        // a club short of keepers looks for one before anything else, and one short of starters in
        // any line of its shape looks for that line: a man good enough to start, not one more body
        var lines = lineFirst ? ShortLines(club) : [];
        // short of starters somewhere (or of keepers): what a club fills first, and the one reason
        // to buy back a man it sold that has nothing to do with him
        var shortLine = lineFirst && (lines.Count > 0 || Cover(club).Keepers < MinKeepers);
        var forLine = !lineFirst ? null
            : Cover(club).Keepers < MinKeepers ? LineCover.Keeper
            : lines.Count > 0 ? lines[0]
            // the line of the man it is about to lose
            : replacing?.Line;
        var shape = Formations.ByName(ShapeOf(club.Club));
        var squadLines = club.Squad.Select(x => (x.Position, x.Level)).ToList();
        // a club with a squad already shops for the weakest place in its eleven, not for a
        // position picked out of its manager's wishes: that was how Real Madrid came to own six
        // first-choice central midfielders and play two of them out wide
        if (lineFirst && forLine == null && upgradesOnly) forLine = LineCover.Weakest(squadLines, shape);
        var positions = forLine is { } line
            ? LineCover.PositionsOf(line, shape)
            : needs.Count > 0
                ? needs.Take(2).ToArray()
                : [style.Wants.Keys.ElementAt(rng.Next(style.Wants.Count))];
        // what it really pays: the source data's whole lists of youth and reserves priced at a
        // first-team wage came to more than a big club's wage budget, so none of them could add a man
        var bill = club.Bill > 0 ? club.Bill
            : club.Squad.OrderByDescending(p => p.Level).Select((p, rank) => Contracts.Wage(Economy.Value(p.Level, p.Age),
                SquadStatus.Of(rank, p.Age), PayScale(club.Club))).Sum();

        // what a club sees when it looks at a man: not only the player he is, but the one he is
        // going to be. A nineteen-year-old three levels below your eleven with another ten in him
        // is a better signing than a thirty-year-old who is exactly what you have already, and a
        // market that read the current level alone could not see him at all — which is why every
        // transfer in the world was a man past twenty-eight (docs/youth-and-potential.md).
        double Reach(SquadPlayer p) => shelf.Of(p);

        // a club filling a line it is short of looks as far down as a man who would start there, not
        // only three below its eleven: the world's best keepers are 83 to 85, so a side whose
        // eleven is 85 could otherwise never find one
        var below = forLine != null ? LineCover.StarterBelow : 3.0;
        // a club short of a keeper good enough to start for it takes one clearly better than the
        // one it has, where nobody that good can be had: a side of foreign imports in India or
        // Malaysia, rated in the seventies, kept the 54 the source data gave it in goal season
        // after season because no keeper of 66 was for sale anywhere it looked, and conceded two
        // goals a match it should not have (docs/match-engine.md)
        var keeperBar = strength - LineCover.StarterBelow;
        if (forLine == LineCover.Keeper && replacing == null)
        {
            var best = club.Squad.Where(p => p.Position == Positions.GK).Select(p => p.Level).DefaultIfEmpty(0).Max();
            keeperBar = Math.Min(keeperBar, Math.Max(best + KeeperGain, strength - KeeperReach));
            below = strength - keeperBar;
        }
        // a club that can draw a veteran above its band looks there too (Veteran)
        var reaches = _bankrolled.Contains(club.Club) || _topFlights.Contains(club.Competition);
        var above = reaches && _veteranShelf != null
            ? _veteranShelf.Within(positions, strength + VeteranReach, VeteranReach).Where(p => p.Level > strength + 5 && Veteran(club, p))
            : [];
        // abroad, the men other clubs there have put up for sale; at home, everybody (AbroadShare)
        var homeConf = club.Nation is { } cn ? _confederationOf.GetValueOrDefault(cn) : 0;
        double Far(SquadPlayer p) => abroad && _foreignAt.TryGetValue(p.Id, out var f) && f.Nation is { } fn
                                     && _confederationOf.GetValueOrDefault(fn) != homeConf ? FarAway : 0;
        var room = RoomForForeigner(club.Club, strength);
        var looked = abroad && _foreignShelf != null
            ? _foreignShelf.Within(positions, strength, below).Where(p => _foreignAt.TryGetValue(p.Id, out var f) && f.Nation != club.Nation)
            : shelf.Within(positions, strength, below).Concat(above)
                // the men the whole world knows about are on every country's shelf, but a club with
                // as many foreigners as it holds (ForeignTarget) takes none of them from abroad either
                .Where(p => room || !(byClub.TryGetValue(at.GetValueOrDefault(p.Id), out var owner) && owner.Nation != club.Nation));
        var want = looked
            .Where(p => !sold.Contains(p.Id) && at.GetValueOrDefault(p.Id) != club.Club)
            // a man his club has put up for sale it does not need: none of what follows protects him
            .Where(p => _listedAsking.ContainsKey(p.Id)
                        || at.GetValueOrDefault(p.Id) is var seller && (seller == 0 || held.GetValueOrDefault(seller) > WorldSellFloor))
            .Where(p => !_settling.Contains(p.Id))
            // and not a man it sold lately, unless there is a reason to have him back
            .Where(p => !_soldLately.TryGetValue((club.Club, p.Id), out var soldAt)
                        || BuyBackReason(soldAt, p.Level, free: at.GetValueOrDefault(p.Id) == 0, wantedForLine: forLine is { } l2 && shortLine && LineCover.Of(p.Position) == l2))
            // a club lets a man from its eleven go only to a club at least as strong as itself:
            // stars move up, not down, and a big club does not sell its centre-back to a side in
            // the bottom half because the fee covered his value
            .Where(p => _listedAsking.ContainsKey(p.Id)
                        || at.GetValueOrDefault(p.Id) is var seller && (seller == 0 || !byClub.TryGetValue(seller, out var owner)
                        || !InEleven(owner, p.Id) || strength >= Eleven(owner)
                        // past thirty, a man who is not one of its three best goes where he is wanted:
                        // the club takes the fee while there is one to take
                        || Veteran(club, p) && !Key(byClub, seller, p.Id)))
            // how far below its eleven it will look depends on how young the man is, and what it
            // weighs him at depends on whether it is short of men his age (Sim/SquadAges.cs)
            .Where(p => Reach(p) >= strength - below - SquadAges.Allowance(p.Age)
                        && (p.Level <= strength + 5 || Veteran(club, p) && p.Level <= strength + 5 + VeteranReach))
            // and a man bought to improve it has to walk into it: better than the weakest man the
            // shape starts in his line, whatever the rest of the eleven is worth
            .Where(p => !upgradesOnly || LineCover.WouldStart(squadLines, shape, p.Position, p.Level))
            // bought to fill a line, he has to be good enough to play in it
            .Where(p => forLine == null || (replacing is { } r && forLine == r.Line
                // bought to take a departing man's place: as good as him, near enough, or young
                // enough to become it
                ? p.Level >= r.Level - SuccessorBelow || p.Age <= TalentAge + 2 && Reach(p) >= r.Level
                : p.Level >= (forLine == LineCover.Keeper ? keeperBar : strength - LineCover.StarterBelow)))
            // bought for what he will be: young, and good enough one day to start here
            .Where(p => !talent || p.Age <= TalentAge && Reach(p) >= strength - TalentShort)
            // nobody sells a man it cannot spare: one whose line would be left with fewer starters
            // than its shape needs, or a keeper it has only two of. Werder Bremen once sold two
            // keepers in a summer, lost the third at the end of his contract and played a
            // centre-back in goal until January
            .Where(p => _listedAsking.ContainsKey(p.Id)
                        || at.GetValueOrDefault(p.Id) is var sellerClub && (sellerClub == 0
                        || !byClub.TryGetValue(sellerClub, out var selling)
                        || Cover(selling).CanSpare(p.Position, p.Level)))
            // a man openly for sale is the first a club looks at: he can be had
            .OrderByDescending(p => (_listedAsking.ContainsKey(p.Id) ? ListedFirst : 0) + Reach(p) + SquadAges.Lean(club.Squad, p.Age)
                                             + style.Fit(p.Level, p.Age, p.Abilities) - AgeWeight(p.Age, p.Position) - Far(p)).Take(8).ToList();
        if (want.Count == 0 && abroad)
        {
            // nobody abroad it wants: it looks at home as it would have
            Sign(club, shelf, at, byClub, held, sold, d, rng, upgradesOnly, lineFirst, replacing, talent);
            return;
        }
        if (want.Count == 0)
        {
            // nobody to be had for the line it is short of: it shops as it otherwise would
            // — and a full first team, as everywhere, only for a man who walks into its eleven
            if (forLine != null && lineFirst)
                Sign(club, shelf, at, byClub, held, sold, d, rng,
                    upgradesOnly: club.Squad.Count(x => x.Level >= strength - FirstTeamBelow) >= WorldFullSquad, lineFirst: false);
            // nobody who would improve its eleven: a club with the money looks for a boy who will,
            // so long as it is not already holding as many as it can bring on
            else if (upgradesOnly && !talent && Talents(club, shelf, strength) < TalentsHeld)
                Sign(club, shelf, at, byClub, held, sold, d, rng, lineFirst: false, talent: true);
            return;
        }

        var p = want[rng.Next(want.Count)];
        var value = Economy.Value(p.Level, p.Age, PotentialOf(p.Id, p.Level, p.Age, Nullable(at.GetValueOrDefault(p.Id))));
        var status = StatusIn(club.Squad, p.Id, p.Level, p.Age);
        var seller = at.GetValueOrDefault(p.Id);
        // what it offers him a week, and whether he will come for it at all (CareerGame.Wishes)
        var paid = seller != 0 ? ContractOf(p.Id)?.Wage ?? 0 : 0;
        var wage = WageOffered(p.Id, p.Level, value, status, paid, club.Wage - bill, p.Age, seller == 0 ? MonthsFree(p.Id, d) : 0, club.Club, d);
        // a club reaching down to him makes up the step down in money, as far as its room allows:
        // a tenth more for every level he drops beyond the few nobody minds
        if (Veteran(club, p) && p.Level - strength > 3)
            wage = Math.Max(wage, Math.Min(club.Wage - bill, Economy.Round(wage * (1 + VeteranLure * (p.Level - strength - 3)))));
        if (bill + wage > club.Wage) return;
        if (!Goes(p.Id, p.Level, p.Age, strength, wage, seller == 0 ? null : seller, club.Club).Goes) return;

        long fee = 0;
        if (seller != 0)
        {
            // the fee is on what he is worth for the time left on his deal (FeeValue); his wage above is not
            var worth = FeeValue(value, ContractOf(p.Id)?.Ends, d);
            fee = Economy.Round(worth * (1 + rng.NextDouble() * 0.3));
            // a listed man is had for what his club asks: the price is its answer already
            if (_listedAsking.TryGetValue(p.Id, out var asked))
            {
                if (asked > club.Transfer) return;
                fee = asked;
            }
            else
            {
                // The selling club has a say, exactly as a club in your own league does: it asks more
                // for one of its best and can simply refuse. Without this the world's clubs could not
                // say no to anybody — a side's best player went to whoever could cover his value,
                // which is not a transfer market, it is a shop (docs/roadmap.md, CareerGame.Market).
                var (answer, asking) = TransferRules.Answer(fee, worth, Key(byClub, seller, p.Id));
                if (answer == OfferAnswer.Countered && asking <= club.Transfer) fee = asking;
                else if (answer != OfferAnswer.Accepted)
                {
                    // his club kept him — it said no, or asked more than the buyer has — from a move
                    // he may have wanted, and he may not forget it (CareerGame.Suitors)
                    Turned(p.Id, seller, club.Club, wage, d);
                    return;
                }
                if (fee > club.Transfer) return;
            }
        }
        Move(p.Id, seller == 0 ? null : seller, club.Club, fee, wage, Contracts.Years(p.Age, rng), status,
             Contracts.ReleaseClause(value, rng), d);
        sold.Add(p.Id);
        CountMove(p.Id, seller == 0 ? null : seller, club.Club);
        // the seller loses him from the side it is still trading with today, so the next club to
        // come in is weighed against the squad as it now is rather than as it was this morning
        if (seller != 0 && byClub.TryGetValue(seller, out var from))
        {
            from.Squad.RemoveAll(x => x.Id == p.Id);
            Forget(from);
        }
        Forget(club);
        if (seller != 0) held[seller] = held.GetValueOrDefault(seller) - 1;
        if (seller != 0 && _abroadHeld.ContainsKey(seller)) _abroadHeld[seller]--;
        held[club.Club] = held.GetValueOrDefault(club.Club) + 1;
        at[p.Id] = club.Club;
        club.Squad.Add(p);
    }

    /// <summary>
    /// One of the selling club's three best, which is what it asks half as much again for. Read
    /// off the squad already in memory rather than the database: this runs for every club of
    /// every country on every Monday of a window.
    /// </summary>
    static bool Key(Dictionary<long, Trader> byClub, long seller, long player) =>
        byClub.TryGetValue(seller, out var owner)
        && owner.Squad.OrderByDescending(x => x.Level).Take(KeyPlayers).Any(x => x.Id == player);

    /// <summary>
    /// A club's lines as the market reads them: its bar for a starter, how many starters it has in
    /// each line and how many its shape needs, and its keepers. Worked out once and kept until the
    /// club buys or sells: read for every candidate of every club on every trading day it cost a
    /// summer window five times as long as the trading itself.
    /// </summary>
    sealed record LineState(double Floor, Dictionary<int, int> Starters, Dictionary<int, int> Wanted, int Keepers)
    {
        public bool CanSpare(int position, int level)
        {
            // a keeper goes if two fit for the first team are left behind him, or if he is not one
            // of them. A club does not need two keepers good enough to start — nobody has that —
            // so it was never able to sell its first choice to anyone, and a big club whose keeper
            // retired could buy nobody: Bayern played a 60 in goal for a season after Neuer
            if (position == Positions.GK) return level < Floor - KeeperBelow || Keepers > MinKeepers;
            if (level < Floor) return true;
            var line = LineCover.Of(position);
            return Starters.GetValueOrDefault(line) - 1 >= Wanted.GetValueOrDefault(line);
        }

        public List<int> Short() => Wanted.Select(w => (Line: w.Key, Short: w.Value - Starters.GetValueOrDefault(w.Key)))
            .Where(x => x.Short > 0).OrderByDescending(x => x.Short).ThenBy(x => x.Line).Select(x => x.Line).ToList();
    }

    readonly Dictionary<Trader, LineState> _cover = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// What is remembered about a squad, dropped: everything here is read off the players a
    /// <see cref="Trader"/> holds, so a man leaving it or joining it makes all of it wrong at
    /// once. Both caches are dropped together, through one call, because they went out of date
    /// together and the loans below once forgot one of them.
    /// </summary>
    void Forget(Trader club)
    {
        _cover.Remove(club);
        _eleven.Remove(club);
    }

    /// <summary>And the whole of it, for a new day: the traders are built again anyway.</summary>
    void ForgetSquads()
    {
        _cover.Clear();
        _eleven.Clear();
    }

    LineState Cover(Trader club)
    {
        if (_cover.TryGetValue(club, out var known)) return known;
        var squad = club.Squad.Select(p => (p.Position, p.Level)).ToList();
        var floor = LineCover.Eleven(squad.Select(p => p.Level)) - LineCover.StarterBelow;
        return _cover[club] = new LineState(floor, LineCover.Starters(squad), LineCover.Wanted(Formations.ByName(ShapeOf(club.Club))),
            // the keepers it counts are the ones fit for its first team: Real Madrid's four academy
            // keepers, rated 53 to 70, let it sell Lunin with Courtois a season from retiring, and
            // then kept it from ever buying one when he went
            squad.Count(p => p.Position == Positions.GK && p.Level >= floor - KeeperBelow));
    }

    /// <summary>
    /// What a man's age takes off him in a buyer's eyes: nothing to 30 (32 for a keeper), then
    /// half a level a year. A club signs an older man when he is clearly the better player, or when
    /// its manager likes experience (ManagerStyle.Fit, which is worth about a level either way),
    /// and a younger one when there is little between them — there is no age past which nobody
    /// would look. There used to be: nobody signed a man of 32 from a club or 34 without one, which
    /// left half the world's good keepers, who play to 35 or 36, too old to be bought.
    /// </summary>
    internal static double AgeWeight(int age, int position) =>
        Math.Max(0, age - (position == Positions.GK ? KeeperPrime : OutfieldPrime)) * AgeWeightPerYear;

    const int OutfieldPrime = 30, KeeperPrime = 32;
    const double AgeWeightPerYear = 0.5;

    /// <summary>How far below a side's starters a keeper can be and still count as one of its two.</summary>
    const int KeeperBelow = 6;

    /// <summary>
    /// How much better than its best keeper a club short of one wants his replacement to be, where
    /// none good enough to start for it can be found; and how far below its eleven it looks at most.
    /// </summary>
    const int KeeperGain = 3, KeeperReach = 20;

    /// <summary>The lines of a club's shape it has too few starters for (Sim/LineCover.cs).</summary>
    List<int> ShortLines(Trader club) => Cover(club).Short();

    /// <summary>
    /// A squad's best eleven: who they are, and how good they are. Kept beside <see cref="_cover"/>
    /// and cleared with it, because it goes out of date on the same event — a player leaving a
    /// squad or joining one. Both the questions below are asked of the selling club for every
    /// player a buyer looks at, and sorting the seller's whole squad again each time was half of
    /// what a window Monday cost.
    /// </summary>
    readonly Dictionary<Trader, (HashSet<long> Men, double Level)> _eleven = new(ReferenceEqualityComparer.Instance);

    (HashSet<long> Men, double Level) Best(Trader owner)
    {
        if (_eleven.TryGetValue(owner, out var known)) return known;
        var best = owner.Squad.OrderByDescending(x => x.Level).Take(11).ToList();
        // the men it starts are the best of each line of its shape, not its eleven best by level: a
        // sixth central midfielder does not play, and a club lets him go like any man who does not
        return _eleven[owner] = (LineCover.StartingMen(owner.Squad.Select(x => (x.Id, x.Position, x.Level)), Formations.ByName(ShapeOf(owner.Club))),
                                 best.Count == 0 ? 0 : best.Average(x => (double)x.Level));
    }

    /// <summary>Whether a man starts for the squad that holds him: one of the best of his line, as many as its shape plays there.</summary>
    bool InEleven(Trader owner, long player) => Best(owner).Men.Contains(player);

    /// <summary>The level of a squad's best eleven, which is what the clubs of the market weigh each other by.</summary>
    double Eleven(Trader owner) => Best(owner).Level;

    /// <summary>How many of a club's best are the ones it asks more for.</summary>
    const int KeyPlayers = 3;

    /// <summary>A club id as the career keeps it, where 0 means nobody owns him.</summary>
    static long? Nullable(long club) => club == 0 ? null : club;

    /// <summary>Only what the market reads of a player: who, where he plays, how good and how old.</summary>
    static SquadPlayer Known(long id, int level, string birthDate, int position, DateOnly at) =>
        new(id, "", 0, position, level, PlayerItem.AgeAt(birthDate, at), 0, []);
}
