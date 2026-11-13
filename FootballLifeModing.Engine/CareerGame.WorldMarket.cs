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
    /// <summary>
    /// How many of the world's countries do their business on one day of a window. Every country
    /// goes on every day of a window: a window holds about seven Mondays, so a club gets a dozen
    /// or so chances across a season, which is a market that moves without being a frenzy.
    /// </summary>
    const int CountriesADay = 400;
    /// <summary>The chance a club of the world goes after someone on the day its country trades.</summary>
    const double WorldBuyChance = 0.25;
    /// <summary>A club with this many players signs nobody else.</summary>
    const int WorldFullSquad = 24;

    /// <summary>
    /// How many of the world's best free agents every club can see, wherever it plays. A world
    /// file carries a quarter of a million players without a club and nearly all of them are
    /// nobody — but the thousand at the top of that list are men any club would know about, and
    /// before this they were invisible to everyone outside their own country.
    /// </summary>
    const int FreeAgentsWorldwide = 800;

    /// <summary>And how many of its own country's, who it would know about whatever their level.</summary>
    const int FreeAgentsAtHome = 500;

    sealed record Trader(long Club, long Competition, long? Nation, List<SquadPlayer> Squad, long Transfer, long Wage);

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
        // and nobody signs the same man twice in a day, now that two countries can want him
        var taken = new HashSet<long>();
        var from = (int)(Math.Abs((long)d.DayNumber * 31) % countries.Count);
        foreach (var n in Enumerable.Range(0, Math.Min(CountriesADay, countries.Count)).Select(i => countries[(from + i) % countries.Count]))
            TradeIn(n, d, c.Seed, c.CompetitionId, known, taken);
    }

    /// <summary>One country's clubs, each with a chance of one signing from the players to be had there.</summary>
    /// <param name="ownLeague">The competition you manage in, which trades in <see cref="Market"/> instead.</param>
    void TradeIn(long nation, DateOnly d, long seed, long ownLeague, List<SquadPlayer> known, HashSet<long> taken)
    {
        var squads = _conn.Rows<(long Club, long Competition, long Player, long Level, string BirthDate, long Position)>("""
            SELECT c.id, c.competition_id, p.id, p.level, p.birth_date, p.registered_position
            FROM club c JOIN competition co ON co.id = c.competition_id JOIN player p ON p.club_id = c.id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE co.nation_id = @nation AND coalesce(g.retired, 0) = 0
              AND p.id NOT IN (SELECT player_id FROM loan)
            """, new { nation });
        if (squads.Count == 0) return;

        var budgets = _conn.Rows<(long Club, long Transfer, long Wage)>("""
            SELECT k.club_id, k.transfer_budget, k.wage_budget FROM career_club k
            JOIN club c ON c.id = k.club_id JOIN competition co ON co.id = c.competition_id
            WHERE co.nation_id = @nation
            """, new { nation }).ToDictionary(b => b.Club, b => (b.Transfer, b.Wage));

        var traders = squads
            .GroupBy(r => (r.Club, r.Competition))
            .Where(g => g.Key.Competition != ownLeague)
            .Select(g => new Trader(g.Key.Club, g.Key.Competition, nation,
                g.Select(r => Known(r.Player, (int)r.Level, r.BirthDate, (int)r.Position, d)).ToList(),
                budgets.GetValueOrDefault(g.Key.Club).Transfer, budgets.GetValueOrDefault(g.Key.Club).Wage))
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
        var held = traders.ToDictionary(t => t.Club, t => t.Squad.Count);
        var pool = traders.SelectMany(t => t.Squad).Concat(free).ToList();
        // the day's signings, shared across every country trading today: a free agent the world
        // over can be wanted in two places at once and must not go to both
        var sold = taken;

        foreach (var club in traders)
        {
            var rng = Seeded.Rng(seed, 22, club.Club * 100_000 + d.DayNumber);
            if (rng.NextDouble() >= WorldBuyChance) continue;
            if (club.Squad.Count >= WorldFullSquad) continue;
            Sign(club, pool, at, byClub, held, sold, d, rng);
        }
        // and the ones with a youngster who is not getting a game send him out (CareerGame.Loans)
        LoansIn(traders, at, held, sold, d, seed);
    }

    /// <summary>One club's go at the line it is shortest of, within what it can pay.</summary>
    void Sign(Trader club, List<SquadPlayer> pool, Dictionary<long, long> at, Dictionary<long, Trader> byClub,
              Dictionary<long, int> held, HashSet<long> sold, DateOnly d, Random rng)
    {
        var strength = club.Squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
        // the same manager as picks the side picks the signing (CareerGame.Managers). Out here the
        // pool is a whole country read at once, so his abilities are not in it and the manager's
        // eye comes down to the shape he needs and the age he leans towards
        var style = StyleOf(club.Club);
        var needs = Needs(club.Club, club.Squad).OrderByDescending(n => n.Value).Select(n => n.Key).ToList();
        var positions = needs.Count > 0
            ? needs.Take(2).ToArray()
            : [style.Wants.Keys.ElementAt(rng.Next(style.Wants.Count))];
        var bill = club.Squad.Sum(p => Economy.Wage(Economy.Value(p.Level, p.Age)));

        // what a club sees when it looks at a man: not only the player he is, but the one he is
        // going to be. A nineteen-year-old three levels below your eleven with another ten in him
        // is a better signing than a thirty-year-old who is exactly what you have already, and a
        // market that read the current level alone could not see him at all — which is why every
        // transfer in the world was a man past twenty-eight (docs/youth-and-potential.md).
        double Reach(SquadPlayer p) =>
            p.Level + Economy.Upside(p.Level, p.Age, PotentialOf(p.Id, p.Level, p.Age, Nullable(at.GetValueOrDefault(p.Id))));

        var want = pool
            .Where(p => positions.Contains(p.Position) && !sold.Contains(p.Id) && at.GetValueOrDefault(p.Id) != club.Club)
            .Where(p => at.GetValueOrDefault(p.Id) is var seller && (seller == 0 || held.GetValueOrDefault(seller) > MinSquad))
            // how far below its eleven it will look depends on how young the man is, and what it
            // weighs him at depends on whether it is short of men his age (Sim/SquadAges.cs)
            .Where(p => Reach(p) >= strength - 3 - SquadAges.Allowance(p.Age) && p.Level <= strength + 5)
            .Where(p => p.Age <= (at.ContainsKey(p.Id) ? 31 : 33))
            .OrderByDescending(p => Reach(p) + SquadAges.Lean(club.Squad, p.Age)
                                             + style.Fit(p.Level, p.Age, p.Abilities)).Take(8).ToList();
        if (want.Count == 0) return;

        var p = want[rng.Next(want.Count)];
        var value = Economy.Value(p.Level, p.Age, PotentialOf(p.Id, p.Level, p.Age, Nullable(at.GetValueOrDefault(p.Id))));
        var status = StatusIn(club.Squad, p.Id, p.Level, p.Age);
        var wage = Contracts.Demand(value, status, 0, staying: false);
        if (bill + wage > club.Wage) return;

        long fee = 0;
        var seller = at.GetValueOrDefault(p.Id);
        if (seller != 0)
        {
            fee = Economy.Round(value * (1 + rng.NextDouble() * 0.3));
            // The selling club has a say, exactly as a club in your own league does: it asks more
            // for one of its best and can simply refuse. Without this the world's clubs could not
            // say no to anybody — a side's best player went to whoever could cover his value,
            // which is not a transfer market, it is a shop (docs/roadmap.md, CareerGame.Market).
            var (answer, asking) = TransferRules.Answer(fee, value, Key(byClub, seller, p.Id));
            if (answer == OfferAnswer.Countered && asking <= club.Transfer) fee = asking;
            else if (answer != OfferAnswer.Accepted) return;
            if (fee > club.Transfer) return;
        }
        Move(p.Id, seller == 0 ? null : seller, club.Club, fee, wage, Contracts.Years(p.Age, rng), status,
             Contracts.ReleaseClause(value, rng), d);
        sold.Add(p.Id);
        // the seller loses him from the side it is still trading with today, so the next club to
        // come in is weighed against the squad as it now is rather than as it was this morning
        if (seller != 0 && byClub.TryGetValue(seller, out var from)) from.Squad.RemoveAll(x => x.Id == p.Id);
        if (seller != 0) held[seller] = held.GetValueOrDefault(seller) - 1;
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

    /// <summary>How many of a club's best are the ones it asks more for.</summary>
    const int KeyPlayers = 3;

    /// <summary>A club id as the career keeps it, where 0 means nobody owns him.</summary>
    static long? Nullable(long club) => club == 0 ? null : club;

    /// <summary>Only what the market reads of a player: who, where he plays, how good and how old.</summary>
    static SquadPlayer Known(long id, int level, string birthDate, int position, DateOnly at) =>
        new(id, "", 0, position, level, PlayerItem.AgeAt(birthDate, at), 0, []);
}
