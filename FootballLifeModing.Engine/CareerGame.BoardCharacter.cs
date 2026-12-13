using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// What a board is like (docs/board.md).
//
// Every board used to be the same board: the same four asks, pressed the same way, worth the same
// to its confidence. A club living on its academy and one whose owner has just put money in wanted
// the same things of you. Now each board leans a few ways, and the leanings are read off the club,
// not drawn: the bank against the wage bill, money beyond a season's income, the academy and what
// the club sells, where its squad ranks, how much of its squad is from its own country. The same
// club on the same day is always the same board.
//
// The character is never shown. No screen says "a careful board". You learn it from what it asks
// for, how hard it presses each ask, and how it answers you, which is how you learn what anybody
// is like.
public sealed partial class CareerGame
{
    /// <summary>
    /// A board's leanings, each 0 to 1. Careful: the bank is thin against the wages. Backed: there is
    /// money beyond a season's income. Develops: a good academy and a club that sells more than it
    /// buys. Hungry: a squad near the top of its league, which expects trophies. Local: a squad mostly
    /// from the club's own country. Patient: the board's own temperament, less what hunger takes off.
    /// </summary>
    internal sealed record BoardCharacter(double Careful, double Backed, double Develops, double Hungry, double Local,
                                          double Patient)
    {
        /// <summary>
        /// What the character adds to how long the board waits before a sacking: −2 for the hungriest,
        /// up to +2 for a board that is local and develops its own. Its temperament is counted already.
        /// </summary>
        public int PatienceLean => (int)Math.Clamp(Math.Round(-2 * Hungry + Local + Develops), -2, 2);
    }

    /// <summary>
    /// The character this board had for a season, as it was kept the day that season's objectives
    /// were written; null for a season begun before boards had one.
    /// </summary>
    internal BoardCharacter? BoardCharacterOf(long club, int season) =>
        _conn.Rows<BoardCharacter>("""
            SELECT careful AS Careful, backed AS Backed, develops AS Develops, hungry AS Hungry, local AS Local, patient AS Patient
            FROM career_board WHERE club_id = @club AND season = @season
            """, new { club, season }).FirstOrDefault();

    /// <summary>Works out a board's character today and keeps it for the season, once.</summary>
    /// <param name="rank">Where the squad ranks by strength in its league, 1 = strongest.</param>
    internal BoardCharacter KeepBoardCharacter(Row c, long club, int season, DateOnly on, int rank, int clubs)
    {
        if (BoardCharacterOf(club, season) is { } kept) return kept;
        var b = ReadBoardCharacter(c, club, on, rank, clubs);
        _conn.Execute("""
            INSERT OR IGNORE INTO career_board (club_id, season, careful, backed, develops, hungry, local, patient)
            VALUES (@club, @season, @Careful, @Backed, @Develops, @Hungry, @Local, @Patient)
            """, new { club, season, b.Careful, b.Backed, b.Develops, b.Hungry, b.Local, b.Patient });
        return b;
    }

    /// <summary>
    /// Any club's board as it is today, read on demand and not kept: what a board you have not
    /// joined is like, for what it offers you (docs/manager-contracts.md). Its strength rank is read
    /// from its own league. The character kept when you join is read the same way on the day it is
    /// first asked for, so it is this one unless the club's facts moved in between.
    /// </summary>
    internal BoardCharacter BoardCharacterToday(Row c, long club, DateOnly on)
    {
        var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club });
        var squads = competition is { } id ? Squads(id, on) : [];
        var clubs = Math.Max(1, squads.Count);
        var rank = squads.Count > 1 ? StrengthRanks(squads).GetValueOrDefault(club, clubs) : 1;
        return ReadBoardCharacter(c, club, on, rank, clubs);
    }

    /// <summary>The character the club's facts make today. Nothing in it is drawn but the temperament it always had.</summary>
    internal BoardCharacter ReadBoardCharacter(Row c, long club, DateOnly on, int rank, int clubs)
    {
        var f = Finance(club);
        var income = Math.Max(1, SeasonIncome(club, f));
        var month = Math.Max(1.0, f.WageBill * 52 / 12.0);

        // the bank against the wages: nothing in it is as careful as a board gets, six months of
        // wages in hand is not careful at all, and a wage bill eating most of the income makes it more so
        var months = f.Balance / month;
        var careful = Clamp01((6 - months) / 6) + (f.WageBill * 52 > income * 0.7 ? 0.2 : 0);
        // money beyond what a season brings in did not come from the season: somebody put it there
        var backed = Clamp01(((double)f.Balance / income - 0.5) / 1.0);
        careful = Clamp01(careful - backed * 0.5);

        // a good academy, and a club that has sold more than it bought these last two years
        var academy = Clamp01((AcademyRatingOf(club) - 40) / 45.0);
        var since = Iso(on.AddYears(-2));
        var sold = _conn.ExecuteScalar<long>(
            "SELECT coalesce(sum(fee), 0) FROM transfer WHERE from_club_id = @club AND date >= @since AND fee > 0", new { club, since });
        var bought = _conn.ExecuteScalar<long>(
            "SELECT coalesce(sum(fee), 0) FROM transfer WHERE to_club_id = @club AND date >= @since AND fee > 0", new { club, since });
        var seller = sold + bought == 0 ? 0.5 : (double)sold / (sold + bought);
        var develops = Clamp01(0.6 * academy + 0.4 * Clamp01((seller - 0.3) / 0.5));

        // the strongest of a league expect to win things; a backed board more so
        var q = clubs > 1 ? (rank - 1) / (double)(clubs - 1) : 0.5;
        var hungry = Clamp01(1 - q * 2.5 + backed * 0.3);

        // how much of the senior squad is from the club's own country; a rich club buys abroad
        var (home, all) = _conn.Rows<(long Home, long All)>("""
            SELECT coalesce(sum(CASE WHEN p.nation_id = k.nation_id THEN 1 ELSE 0 END), 0), count(*) FROM player p JOIN club k ON k.id = p.club_id
            WHERE p.club_id = @club AND p.youth = 0
            """, new { club }).FirstOrDefault();
        var local = all == 0 ? 0 : Clamp01(((double)home / all - 0.55) / 0.35 - backed * 0.3);

        var patient = Clamp01(Temper(c, club, 7) / 6.0 - hungry * 0.4 + local * 0.2 + develops * 0.2);
        return new BoardCharacter(R2(careful), R2(backed), R2(develops), R2(hungry), R2(local), R2(patient));
    }

    /// <summary>What a season brings the club in, reckoned on the crowd it is actually going to get (docs/fans.md).</summary>
    long SeasonIncome(long club, FinanceView f) => f.Income.Total - f.Income.Gate + ExpectedGate(club, f.Income.Gate);

    static double Clamp01(double v) => Math.Clamp(v, 0, 1);
    static double R2(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>A character in words, for the tests and the logs, never for a screen.</summary>
    internal static string Describe(BoardCharacter b) => string.Create(CultureInfo.InvariantCulture,
        $"careful {b.Careful:0.00} backed {b.Backed:0.00} develops {b.Develops:0.00} hungry {b.Hungry:0.00} local {b.Local:0.00} patient {b.Patient:0.00}");
}
