using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// A competition's prize money, as its organiser publishes it (docs/economy.md). A competition whose
// file has a "prizes" block pays round by round, the way UEFA's distribution circular does:
//
//  - every stage reached pays a fixed sum, on the day it is drawn: €175k a qualifying round, a
//    league phase's starting fee, a knockout round's;
//  - a knockout stage can pay the clubs knocked out of it (the Conference League's qualifiers);
//  - a table stage pays each win and draw as it is played, and each club by its final place once
//    it is played out;
//  - the clubs reaching the first table stage share a sum by standing (UEFA's value pillar);
//  - the winner is paid on top.
//
// Every sum is paid once, and remembered (career_cont_prize). A competition without a "prizes"
// block still pays each match a flat share of what its entrants earn (PayContinentalNights).
public sealed partial class CareerGame
{
    /// <summary>The prize money of a competition by its id; null where its file gives none.</summary>
    CompetitionPrizes? PrizesOf(string competition) =>
        ContinentalCompetitions().Where(x => x.Competition.Id == competition).Select(x => x.Competition.Prizes).FirstOrDefault();

    /// <summary>
    /// Pays a club one sum of a competition's prize money, unless it has been paid already. It is
    /// broadcasting money, as UEFA's is, so it is counted with the club's television income.
    /// </summary>
    void PayPrize(int edition, string competition, string what, long club, long amount, SqliteTransaction? tx = null)
    {
        if (amount <= 0) return;
        var fresh = _conn.Execute("""
            INSERT OR IGNORE INTO career_cont_prize (edition, competition, what, club_id, amount)
            VALUES (@edition, @competition, @what, @club, @amount)
            """, new { edition, competition, what, club, amount }, tx);
        if (fresh == 0) return;
        _conn.Execute("UPDATE career_club SET balance = balance + @amount, in_tv = in_tv + @amount WHERE club_id = @club",
            new { amount, club }, tx);
    }

    static bool IsTable(StageDef stage) => stage.Kind is "league_phase" or "groups" or "column_league";

    /// <summary>
    /// A stage has been drawn: every club in it is paid for reaching it, and — at the competition's
    /// first table stage — its share by standing.
    /// </summary>
    void PayStageReached(BodyStructure body, CompetitionDef competition, StageDef stage, int edition, IReadOnlyCollection<long> clubs)
    {
        if (competition.Prizes is not { } prizes || clubs.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        if (prizes.Reach.TryGetValue(stage.Id, out var reach))
            foreach (var club in clubs) PayPrize(edition, competition.Id, "reach:" + stage.Id, club, reach, tx);
        if (prizes.Value > 0 && competition.Stages.FirstOrDefault(IsTable)?.Id == stage.Id)
        {
            var order = StandingOrder(body, competition, clubs);
            for (var i = 0; i < order.Count; i++)
                PayPrize(edition, competition.Id, "value", order[i], prizes.Value * (order.Count - i), tx);
        }
        tx.Commit();
    }

    /// <summary>
    /// The clubs of a stage best first, as UEFA's value pillar ranks them: the average of where
    /// the club's country stands (its association's place in the ranking) and where the club
    /// itself does (its strength, which stands in for a club coefficient the career does not keep).
    /// </summary>
    List<long> StandingOrder(BodyStructure body, CompetitionDef competition, IReadOnlyCollection<long> clubs)
    {
        var strengths = Strengths(clubs);
        var own = clubs.OrderByDescending(c => strengths.GetValueOrDefault(c)).ToList();
        var countries = LiveOrder(body, competition.Entry.Ranking);
        int CountryRank(long club) => CountryOfClub(club) is { } code
            && countries.FindIndex(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? i : int.MaxValue;
        // the market order: countries in their ranking's order, each country's clubs by strength
        var market = clubs.OrderBy(CountryRank).ThenByDescending(c => strengths.GetValueOrDefault(c)).ToList();
        return clubs.OrderBy(c => (market.IndexOf(c) + own.IndexOf(c)) / 2.0).ThenBy(c => own.IndexOf(c)).ToList();
    }

    /// <summary>
    /// The prize money of the matches just played: each win and draw of a table stage. Returns the
    /// matches of competitions that pay this way, so they are not also paid the flat fee.
    /// </summary>
    HashSet<long> PayMatchPrizes(IReadOnlyList<(long Match, string Competition, long Home, long Away, int HomeGoals, int AwayGoals)> nights,
                                 SqliteTransaction? tx)
    {
        var paid = new HashSet<long>();
        foreach (var group in nights.GroupBy(n => n.Competition))
        {
            if (PrizesOf(group.Key) is not { } prizes) continue;
            var competition = ContinentalCompetitions().First(x => x.Competition.Id == group.Key).Competition;
            var tables = competition.Stages.Where(IsTable).Select(s => s.Id).ToHashSet();
            foreach (var n in group)
            {
                paid.Add(n.Match);
                var (edition, stage) = _conn.QuerySingle<(int, string)>(
                    "SELECT edition, stage FROM career_cont_match WHERE id = @id", new { id = n.Match }, tx);
                if (!tables.Contains(stage)) continue;
                var what = "match:" + n.Match;
                if (n.HomeGoals == n.AwayGoals)
                {
                    PayPrize(edition, group.Key, what, n.Home, prizes.Draw, tx);
                    PayPrize(edition, group.Key, what, n.Away, prizes.Draw, tx);
                }
                else PayPrize(edition, group.Key, what, n.HomeGoals > n.AwayGoals ? n.Home : n.Away, prizes.Win, tx);
            }
        }
        return paid;
    }

    /// <summary>
    /// A stage is over: a knockout stage pays the clubs it knocked out, a table stage pays each club
    /// by its final place.
    /// </summary>
    void PayStageDecided(CompetitionDef competition, StageDef stage, int edition)
    {
        if (competition.Prizes is not { } prizes) return;
        using var tx = _conn.BeginTransaction();
        if (prizes.Out.TryGetValue(stage.Id, out var knockedOut) && stage.Kind is "knockout" or "final")
            foreach (var club in ClubsLeaving(edition, competition.Id, stage, new Flow { Who = "losers" }))
                PayPrize(edition, competition.Id, "out:" + stage.Id, club, knockedOut, tx);
        if (prizes.Table is { } table && IsTable(stage))
        {
            // one table, as a league phase is; groups are ranked by place and then on their record
            var rows = ContinentalStandings(edition, competition.Id, stage.Id)
                .OrderBy(r => r.Position).ThenByDescending(r => r.Points)
                .ThenByDescending(r => r.GoalsFor - r.GoalsAgainst).ThenByDescending(r => r.GoalsFor).ToList();
            for (var i = 0; i < rows.Count; i++)
            {
                var place = i + 1;
                var band = table.Bands.Where(b => b.Places.Count > 0 && place >= b.Places[0] && place <= b.Places[^1]).Sum(b => b.Amount);
                PayPrize(edition, competition.Id, "table:" + stage.Id, rows[i].ClubId, table.Share * (rows.Count - i) + band, tx);
            }
        }
        tx.Commit();
    }

    /// <summary>The winner's prize, on top of everything it has been paid on the way.</summary>
    void PayWinner(CompetitionDef competition, int edition, long club)
    {
        if (competition.Prizes is { Winner: > 0 } prizes) PayPrize(edition, competition.Id, "winner", club, prizes.Winner);
    }
}
