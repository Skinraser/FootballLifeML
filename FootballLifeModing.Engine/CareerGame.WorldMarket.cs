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

    sealed record Trader(long Club, long Competition, long? Nation, List<SquadPlayer> Squad, long Transfer, long Wage);

    /// <summary>
    /// A day of a window for the world's clubs: a few countries trade, each of their clubs with a
    /// chance of one signing. Your own league is left to <see cref="Market"/>, which tells you
    /// about it.
    /// </summary>
    void WorldMarket(DateOnly d)
    {
        var c = Require();
        var countries = _conn.Rows<long>("SELECT DISTINCT nation_id FROM competition WHERE nation_id IS NOT NULL ORDER BY nation_id");
        if (countries.Count == 0) return;
        var from = (int)(Math.Abs((long)d.DayNumber * 31) % countries.Count);
        foreach (var n in Enumerable.Range(0, Math.Min(CountriesADay, countries.Count)).Select(i => countries[(from + i) % countries.Count]))
            TradeIn(n, d, c.Seed, c.CompetitionId);
    }

    /// <summary>One country's clubs, each with a chance of one signing from the players to be had there.</summary>
    /// <param name="ownLeague">The competition you manage in, which trades in <see cref="Market"/> instead.</param>
    void TradeIn(long nation, DateOnly d, long seed, long ownLeague)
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

        // who can be had in this country: everyone at its clubs, and the free agents of its own
        var free = _conn.Rows<(long Player, long Level, string BirthDate, long Position)>("""
            SELECT p.id, p.level, p.birth_date, p.registered_position FROM player p
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE p.club_id IS NULL AND p.nation_id = @nation AND coalesce(g.retired, 0) = 0 LIMIT 500
            """, new { nation })
            .Select(r => Known(r.Player, (int)r.Level, r.BirthDate, (int)r.Position, d))
            .ToList();

        var at = traders.SelectMany(t => t.Squad.Select(p => (p.Id, t.Club))).ToDictionary(x => x.Id, x => x.Club);
        // how many each club holds, kept up to date as players move, so a club at the floor is
        // never sold down below it
        var held = traders.ToDictionary(t => t.Club, t => t.Squad.Count);
        var pool = traders.SelectMany(t => t.Squad).Concat(free).ToList();
        var sold = new HashSet<long>();

        foreach (var club in traders)
        {
            var rng = Seeded.Rng(seed, 22, club.Club * 100_000 + d.DayNumber);
            if (rng.NextDouble() >= WorldBuyChance) continue;
            if (club.Squad.Count >= WorldFullSquad) continue;
            Sign(club, pool, at, held, sold, d, rng);
        }
        // and the ones with a youngster who is not getting a game send him out (CareerGame.Loans)
        LoansIn(traders, at, held, sold, d, seed);
    }

    /// <summary>One club's go at the line it is shortest of, within what it can pay.</summary>
    void Sign(Trader club, List<SquadPlayer> pool, Dictionary<long, long> at, Dictionary<long, int> held, HashSet<long> sold, DateOnly d, Random rng)
    {
        var strength = club.Squad.OrderByDescending(p => p.Level).Take(11).Average(p => (double)p.Level);
        var line = Lines.FirstOrDefault(l => club.Squad.Count(p => l.Positions.Contains(p.Position)) < l.Wanted);
        var positions = line.Line != null ? line.Positions : Lines[rng.Next(Lines.Length)].Positions;
        var bill = club.Squad.Sum(p => Economy.Wage(Economy.Value(p.Level, p.Age)));

        var want = pool
            .Where(p => positions.Contains(p.Position) && !sold.Contains(p.Id) && at.GetValueOrDefault(p.Id) != club.Club)
            .Where(p => at.GetValueOrDefault(p.Id) is var seller && (seller == 0 || held.GetValueOrDefault(seller) > MinSquad))
            .Where(p => p.Level >= strength - 3 && p.Level <= strength + 5)
            .Where(p => p.Age <= (at.ContainsKey(p.Id) ? 31 : 33))
            .OrderByDescending(p => p.Level).Take(8).ToList();
        if (want.Count == 0) return;

        var p = want[rng.Next(want.Count)];
        var value = Economy.Value(p.Level, p.Age);
        var status = StatusIn(club.Squad, p.Id, p.Level, p.Age);
        var wage = Contracts.Demand(value, status, 0, staying: false);
        if (bill + wage > club.Wage) return;

        long fee = 0;
        var seller = at.GetValueOrDefault(p.Id);
        if (seller != 0)
        {
            fee = Economy.Round(value * (1 + rng.NextDouble() * 0.3));
            if (fee > club.Transfer) return;
        }
        Move(p.Id, seller == 0 ? null : seller, club.Club, fee, wage, Contracts.Years(p.Age, rng), status,
             Contracts.ReleaseClause(value, rng), d);
        sold.Add(p.Id);
        if (seller != 0) held[seller] = held.GetValueOrDefault(seller) - 1;
        held[club.Club] = held.GetValueOrDefault(club.Club) + 1;
        at[p.Id] = club.Club;
        club.Squad.Add(p);
    }

    /// <summary>Only what the market reads of a player: who, where he plays, how good and how old.</summary>
    static SquadPlayer Known(long id, int level, string birthDate, int position, DateOnly at) =>
        new(id, "", 0, position, level, PlayerItem.AgeAt(birthDate, at), 0, []);
}
