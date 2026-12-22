using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Every club its own way (docs/home-and-abroad-plan.md).
//
// Where a club signs from was a rule for the world: a roll, then a curve by level, then tiers by
// size. Each fixed one country and broke another, because real clubs differ inside one league
// far more than leagues differ: Dynamo Kyiv is mostly Ukrainian and Shakhtar half Brazilian,
// Barcelona more Spanish than Real Madrid. So each club has what makes that difference:
// - its scouting network: the countries its scouts work in, and how well they judge. Abroad it
//   knows only the men in those countries, and the world-famous;
// - its purpose: what it is trying to do in the market (Sim/ClubWay.cs).
// Both are read from the club's real squad when the career starts: its countries are where its
// foreigners come from, its purpose from how many it holds against its league, how young they
// are and how much money it has. The world's share from home, each country's and each level's
// are what follows; the market report checks them, nothing sets them.
public sealed partial class CareerGame
{
    /// <summary>A club's way: its purpose, how well its scouts work, and its share of foreigners when its way was read.</summary>
    internal sealed record Way(ClubWay.Purpose Purpose, double Quality, double Share);

    Dictionary<long, Way> _ways = [];

    /// <summary>Each club's scouting countries, and how many of its men came from each, read once for the day.</summary>
    Dictionary<long, Dictionary<long, int>> _network = [];

    /// <summary>
    /// Every club's way, read from its squad as it stands: when a career starts, and for a save
    /// that began before clubs had one.
    /// </summary>
    internal void FillClubWays(DateOnly d)
    {
        // a man out on loan is his own club's: it chose him. And a club is its family: its B team's
        // men are its men, moving between the sides as they are picked (CareerGame.Family), so the
        // family is read as one, in its first team's league
        var leagueOf = _conn.Rows<(long Club, long Competition, long? Nation)>("""
            SELECT c.id, c.competition_id, co.nation_id FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.kind = 0
            """).ToDictionary(x => x.Club, x => (x.Competition, x.Nation));
        var seniors = _conn.Rows<(long Club, long? Nation, string Born)>("""
            SELECT coalesce(l.owner_club_id, p.club_id), p.nation_id, p.birth_date FROM player p
            LEFT JOIN loan l ON l.player_id = p.id WHERE p.youth = 0 AND p.club_id IS NOT NULL
            """).Select(p => (Root: FamilyRoot(p.Club), p.Nation, p.Born))
            .Where(p => leagueOf.ContainsKey(p.Root))
            .Select(p => (Club: p.Root, Competition: leagueOf[p.Root].Competition, LeagueNation: leagueOf[p.Root].Nation, p.Nation, p.Born))
            .ToList();
        var budgets = _conn.Rows<(long Club, long Budget)>("SELECT club_id, wage_budget FROM career_club").ToDictionary(x => x.Club, x => x.Budget);
        var sorted = budgets.Values.Order().ToList();
        double StatureAt(long club) => budgets.TryGetValue(club, out var b) ? Stature.Of(b, sorted) : 0.5;
        bool Foreign((long Club, long Competition, long? LeagueNation, long? Nation, string Born) p) =>
            p.Nation is not { } n || n != p.LeagueNation;

        var leagues = seniors.GroupBy(p => p.Competition).ToDictionary(g => g.Key, g =>
        {
            var share = g.Count(Foreign) / (double)g.Count();
            var statures = g.Select(p => p.Club).Distinct().Select(StatureAt).Order().ToList();
            var middle = statures[statures.Count / 2];
            var peers = g.Where(p => StatureAt(p.Club) >= middle).ToList();
            return (Share: share, Peers: peers.Count == 0 ? share : peers.Count(Foreign) / (double)peers.Count, Stature: middle);
        });
        var ways = new List<object>();
        var countries = new List<object>();
        foreach (var g in seniors.GroupBy(p => (p.Club, p.Competition)))
        {
            var foreigners = g.Where(Foreign).ToList();
            var share = foreigners.Count / (double)g.Count();
            var young = foreigners.Count == 0 ? 0
                : foreigners.Count(p => AgeOn(p.Born, d) <= ClubWay.YoungForeigner) / (double)foreigners.Count;
            var stature = StatureAt(g.Key.Club);
            var league = leagues[g.Key.Competition];
            var from = foreigners.Where(p => p.Nation != null).GroupBy(p => p.Nation!.Value).ToList();
            var purpose = ClubWay.Of(share, league.Peers, league.Share, young, stature, league.Stature);
            ways.Add(new { club = g.Key.Club, purpose = ClubWay.Name(purpose), quality = ClubWay.Quality(stature, from.Count), share, since = Iso(d) });
            foreach (var n in from) countries.Add(new { club = g.Key.Club, nation = n.Key, weight = n.Count() });
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("DELETE FROM career_club_way", transaction: tx);
        _conn.Execute("DELETE FROM career_club_scouting", transaction: tx);
        _conn.Execute("INSERT INTO career_club_way (club_id, purpose, quality, share, since) VALUES (@club, @purpose, @quality, @share, @since)", ways, tx);
        _conn.Execute("INSERT INTO career_club_scouting (club_id, nation_id, weight) VALUES (@club, @nation, @weight)", countries, tx);
        tx.Commit();
    }

    static int AgeOn(string born, DateOnly d) =>
        DateOnly.TryParse(born, System.Globalization.CultureInfo.InvariantCulture, out var b) ? (int)((d.DayNumber - b.DayNumber) / 365.25) : 25;

    /// <summary>Every club's way and network for the day, read off the tables; filled first for a save that has none.</summary>
    void ReadClubWays(DateOnly d)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_club_way") == 0) FillClubWays(d);
        _ways = _conn.Rows<(long Club, string Purpose, double Quality, double Share)>("SELECT club_id, purpose, quality, share FROM career_club_way")
            .ToDictionary(x => x.Club, x => new Way(ClubWay.Parse(x.Purpose), x.Quality, x.Share));
        _network = _conn.Rows<(long Club, long Nation, long Weight)>("SELECT club_id, nation_id, weight FROM career_club_scouting")
            .GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Nation, x => (int)x.Weight));
        _familyOf = Parents().Keys.GroupBy(FamilyRoot).ToDictionary(g => g.Key, g => g.Prepend(g.Key).ToList());
    }

    /// <summary>A club's way: its first team's, for a reserve side.</summary>
    Way WayOf(long club) => _ways.TryGetValue(FamilyRoot(club), out var w) ? w : new Way(ClubWay.Purpose.GetBy, 0.3, 0.1);

    /// <summary>Whether a club's scouts work in a country: its first team's scouts, for a reserve side.</summary>
    bool Scouts(long club, long? nation) => RouteMen(club, nation) > 0;

    /// <summary>How many of a club's men came from a country when its way was read: how worn its route there is.</summary>
    int RouteMen(long club, long? nation) =>
        nation is { } n && _network.TryGetValue(FamilyRoot(club), out var set) ? set.GetValueOrDefault(n) : 0;

    /// <summary>
    /// How far a club's share of foreigners has gone past what it held when its way was read (0 if
    /// it has not): its whole family's, as its way was read, since its young men move between its
    /// sides with no transfer at all.
    /// </summary>
    double DriftOf(long club)
    {
        var root = FamilyRoot(club);
        int seniors = 0, foreign = 0;
        foreach (var side in _familyOf.TryGetValue(root, out var sides) ? sides : [root])
            if (_foreigners.TryGetValue(side, out var f)) (seniors, foreign) = (seniors + f.Seniors, foreign + f.Foreign);
        return seniors > 0 ? Math.Max(0, foreign / (double)seniors - WayOf(root).Share) : 0;
    }

    /// <summary>Each first team's sides, itself first, read with the ways.</summary>
    Dictionary<long, List<long>> _familyOf = [];

    /// <summary>How many levels better than the man at home a man from abroad of this age, playing in this country, has to look to this club (ClubWay.AwayCost).</summary>
    double AwayCostFor(long club, int age, long? from)
    {
        var way = WayOf(club);
        return ClubWay.AwayCost(way.Purpose, way.Quality, age, DriftOf(club), RouteMen(club, from));
    }
}
