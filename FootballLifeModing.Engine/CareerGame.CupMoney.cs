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
        using var tx = _conn.BeginTransaction();
        foreach (var t in ties)
        {
            var prize = 0L;
            // a bye is no round won, and a play-off is not a cup
            if (t.Away != null && cups.TryGetValue(t.Cup, out var cup))
            {
                prize = ClubFinance.CupRoundPrize(cup.Prize, t.RoundNo, cup.Rounds, cup.From);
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

    /// <summary>A country's own cup, as its money is paid: how many rounds, what its winner earns over the run, and from which round.</summary>
    internal sealed record CupPurse(int Country, int Rounds, long Prize, int From);

    /// <summary>
    /// Each country's own cups — not the play-offs run as cups — with what each pays. A cup's
    /// prize is the real one its structure gives (<see cref="Domain.Structures.CupStructure.Prize"/>);
    /// otherwise it is worked out from the best league in it, so a cup for the non-league clubs pays
    /// what non-league clubs earn and not what the national cup does, and a second cup for the same
    /// clubs as the national cup pays a part of it. Its rounds are counted from where that league comes in.
    /// </summary>
    internal Dictionary<string, CupPurse> NationalCups()
    {
        // read afresh each time: what the clubs earn moves every season
        var leagues = WorldLeagues();
        var tv = _conn.Rows<(long Competition, double Tv)>("""
            SELECT c.competition_id, avg(k.tv_income) FROM career_club k JOIN club c ON c.id = k.club_id
            WHERE c.competition_id IS NOT NULL GROUP BY c.competition_id
            """).ToDictionary(x => x.Competition, x => x.Tv);
        var purses = new Dictionary<string, CupPurse>();
        foreach (var country in leagues.GroupBy(l => l.Country.Country))
        {
            var structure = country.First().Country;
            var top = country.Min(l => l.League.Level);
            var mainTaken = false;
            foreach (var cup in structure.Cups.Where(c => c.Kind == Domain.Structures.CupKinds.Knockout && c.Rounds.Count > 0))
            {
                // the leagues each entry names, a parallel-league group's by its leagues
                List<WorldLeague> Named(string id)
                {
                    var group = structure.Groups.FirstOrDefault(g => g.Id == id)?.Leagues ?? [id];
                    return country.Where(l => group.Contains(l.League.Id)).ToList();
                }
                var entering = cup.Entries.SelectMany(e => Named(e.League).Select(l => (e.Round, League: l))).ToList();
                var best = entering.Count == 0 ? top : entering.Min(e => e.League.League.Level);
                var bestIn = entering.Where(e => e.League.League.Level == best).ToList();
                var from = bestIn.Count == 0 ? 0
                    : bestIn.Min(e => Math.Max(0, cup.Rounds.FindIndex(r => r.Id == e.Round)));
                var prize = cup.Prize ?? 0;
                if (cup.Prize == null)
                {
                    var earns = bestIn.Select(e => tv.GetValueOrDefault(e.League.CompetitionId)).Where(x => x > 0)
                        .DefaultIfEmpty(0).Average();
                    var second = best == top && mainTaken;
                    prize = Economy.Round(earns * ClubFinance.CupWinnerShare * (second ? ClubFinance.SecondCupShare : 1));
                }
                if (best == top) mainTaken = true;
                purses.TryAdd(cup.Id, new CupPurse(structure.Country, cup.Rounds.Count, prize, from));
            }
        }
        return purses;
    }
}
