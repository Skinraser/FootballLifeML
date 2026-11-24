using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What the national cups pay (docs/economy.md, cup money). A club that wins a round of its country's
// cup is paid for it (ClubFinance.CupPrize), more the further it goes; and a tie the world plays
// out of sight, with no fixture of its own, fills the home ground like any match does. The play-offs
// and title deciders that are run as cups are not cups, and pay nothing here.
public sealed partial class CareerGame
{
    /// <summary>
    /// Every cup tie settled since the last time: its winner is paid for the round, and the home
    /// side of a tie with no fixture its gate. Each tie is paid once (career_cup_paid).
    /// </summary>
    internal void PayCupMoney()
    {
        var cups = NationalCups();
        if (cups.Count == 0) return;
        var ties = _conn.Rows<(long Id, string Cup, int RoundNo, long Home, long? Away, long Winner, bool Legs, bool Fixture)>("""
            SELECT t.id, t.cup, t.round_no, t.home_club_id, t.away_club_id, t.winner_club_id,
                   t.second_home_goals IS NOT NULL, EXISTS (SELECT 1 FROM fixture f WHERE f.cup_tie_id = t.id)
            FROM career_cup_tie t
            WHERE t.winner_club_id IS NOT NULL AND t.id NOT IN (SELECT tie_id FROM career_cup_paid)
            """);
        if (ties.Count == 0) return;
        var tv = TopFlightTv();
        using var tx = _conn.BeginTransaction();
        foreach (var t in ties)
        {
            var prize = 0L;
            // a bye is no round won, and a play-off is not a cup
            if (t.Away != null && cups.TryGetValue(t.Cup, out var cup))
            {
                prize = ClubFinance.CupPrize(tv.GetValueOrDefault(cup.Country), t.RoundNo, cup.Rounds);
                if (prize > 0)
                    _conn.Execute("UPDATE career_club SET balance = balance + @prize, in_prize = in_prize + @prize WHERE club_id = @club",
                        new { prize, club = t.Winner }, tx);
                // the world's ties are played without a fixture, so nobody has paid their gate:
                // each club hosts one leg of a two-legged tie, the home side the only one of a single
                if (!t.Fixture)
                    _conn.Execute("UPDATE career_club SET balance = balance + gate_match, in_gate = in_gate + gate_match WHERE club_id IN @hosts",
                        new { hosts = t.Legs ? new[] { t.Home, t.Away.Value } : [t.Home] }, tx);
            }
            _conn.Execute("INSERT INTO career_cup_paid (tie_id, club_id, prize) VALUES (@tie, @club, @prize)",
                new { tie = t.Id, club = t.Winner, prize }, tx);
        }
        tx.Commit();
    }

    /// <summary>Each country's own cups — not the play-offs run as cups — with its country and how many rounds it has.</summary>
    Dictionary<string, (int Country, int Rounds)> NationalCups() =>
        _nationalCups ??= WorldLeagues().Select(l => l.Country).DistinctBy(c => c.Country)
            .SelectMany(c => c.Cups.Where(cup => cup.Kind == Domain.Structures.CupKinds.Knockout && cup.Rounds.Count > 0)
                .Select(cup => (cup.Id, Country: c.Country, cup.Rounds.Count)))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => (g.First().Country, g.First().Count));

    Dictionary<string, (int Country, int Rounds)>? _nationalCups;

    /// <summary>What a club of each country's top division takes from television in a season, on average.</summary>
    Dictionary<int, long> TopFlightTv()
    {
        var top = WorldLeagues().GroupBy(l => l.CountryCode).ToDictionary(g => g.Key, g => g.OrderBy(l => l.League.Level).First().CompetitionId);
        var tv = _conn.Rows<(long Competition, double Tv)>("""
            SELECT c.competition_id, avg(k.tv_income) FROM career_club k JOIN club c ON c.id = k.club_id
            WHERE c.competition_id IN @ids GROUP BY c.competition_id
            """, new { ids = top.Values.ToList() }).ToDictionary(x => x.Competition, x => (long)x.Tv);
        return top.ToDictionary(x => x.Key, x => tv.GetValueOrDefault(x.Value));
    }
}
