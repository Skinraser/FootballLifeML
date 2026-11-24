using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// What a league can afford to pay its players (docs/economy.md, the pay scale). A player's going
// wage comes from what he is worth (Contracts.Wage), and what he is worth comes from his ability
// alone — so a 70 cost the same in Romania's second division as in Germany's, while what the two
// earn is ten times apart, and the poorer leagues spent more on wages than they took in. Each
// league now pays at a scale of what the world's going rate is: the whole of it where the league
// earns enough to pay it, less where it does not, so its clubs pay about the share of their
// income that real clubs do. Worked out with the season's money and kept by league.
public sealed partial class CareerGame
{
    /// <summary>
    /// What a league's clubs spend on wages, as a share of what they earn, when they pay the going
    /// rate in full. Above it the league pays less than the going rate. It sits under the share a
    /// wage budget allows (ClubFinance.WageShare, 55%), so a club paying its league's rate has room
    /// to sign somebody; at 60% the typical club started the season over its own budget. Real clubs
    /// spend 50 to 75% of their turnover on wages, and with the costs a wage bill brings (35% of it)
    /// and the club's own (5 to 20% of income) little more than half is what pays its way.
    /// </summary>
    const double WageTarget = 0.5;

    Dictionary<long, double>? _payScales;

    /// <summary>
    /// What a club's league can afford of the going wage: 1 where money is no object, less in a
    /// poorer league. A club in no league, or one the season's money has not reached, pays in full.
    /// </summary>
    internal double PayScale(long club)
    {
        _payScales ??= _conn.Rows<(long Club, double Scale)>("""
                SELECT c.id, s.scale FROM club c JOIN career_pay_scale s ON s.competition_id = c.competition_id
                """).ToDictionary(x => x.Club, x => x.Scale);
        return _payScales.GetValueOrDefault(club, 1.0);
    }

    /// <summary>
    /// Each league's pay scale for the season: what its clubs earned over the season just gone —
    /// or, as a career begins, what they are reckoned to earn: the gate, the broadcasting, the
    /// sponsors, the merit money and what the owners put in — against what their men would cost at
    /// the going rate, each on a contract for his place in the squad.
    /// </summary>
    void PlanPayScales(Dictionary<long, long> worth, Dictionary<long, List<(long Player, long Wage)>> natural,
                       Dictionary<long, long> league, Dictionary<long, int> tiers, Dictionary<long, long> pulls,
                       Dictionary<long, long?> nations, Dictionary<long, string?> codes, HashSet<long> topFlights,
                       Dictionary<long, long> earned)
    {
        var scales = new List<object>();
        foreach (var clubs in worth.Keys.GroupBy(c => league[c]))
        {
            var competition = clubs.Key;
            var tier = tiers.GetValueOrDefault(competition, 1);
            var nation = nations.GetValueOrDefault(competition);
            var pull = nation is { } n ? pulls.GetValueOrDefault(n, 0) : 0;
            var backing = nation is { } owned ? ClubFinance.Backing(codes.GetValueOrDefault(owned), topFlights.Contains(competition)) : 0;
            double income = 0, bill = 0;
            foreach (var club in clubs)
            {
                // what it really took last season, once it has a season behind it: the reckoning
                // pays a gate for nineteen home matches, and a league of twelve plays eleven
                if (earned.GetValueOrDefault(club) is > 0 and var had) income += had;
                else
                {
                    var football = ClubFinance.Of(worth[club], tier, pull > 0 ? pull : worth[club]);
                    income += football.Total + football.Tv * ClubFinance.PrizeOfTv + backing;
                }
                bill += natural.TryGetValue(club, out var men) ? men.Sum(m => m.Wage) : 0;
            }
            // however little that is: a semi-professional league pays semi-professional wages
            var scale = bill <= 0 || income <= 0 ? 1.0 : Math.Min(1.0, WageTarget * income / (bill * 52));
            scales.Add(new { competition, scale });
        }
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("DELETE FROM career_pay_scale", transaction: tx);
            _conn.Execute("INSERT INTO career_pay_scale (competition_id, scale) VALUES (@competition, @scale)", scales, tx);
            tx.Commit();
        }
        _payScales = null;
    }

    /// <summary>
    /// What a man without a contract is paid, as his club's wage bill has him: a contract for his
    /// place in its squad, at its league's pay scale.
    /// </summary>
    long Uncontracted(long player, long club, DateOnly d, SqliteTransaction? tx = null)
    {
        var me = _conn.Rows<(long Level, string BirthDate)>("SELECT level, birth_date FROM player WHERE id = @player", new { player }, tx)
            .FirstOrDefault();
        if (me.BirthDate == null) return 0;
        var rank = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @club AND youth = 0 AND level > @level",
            new { club, level = me.Level }, tx);
        var age = PlayerItem.AgeAt(me.BirthDate, d);
        return Contracts.Wage(Economy.Value((int)me.Level, age), SquadStatus.Of(rank, age), PayScale(club));
    }
}
