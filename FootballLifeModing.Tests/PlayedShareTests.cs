using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// How much a man of a fully kept club has been playing (CareerGame.PlayedShare): his recent run,
/// only since he joined, and not counting matches he missed hurt or banned. It is what a player
/// weighs when he says he wants first-team football (Sim/Renewal.cs).
/// </summary>
public class PlayedShareTests
{
    static readonly DateOnly Day = new(2026, 12, 31);

    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Club, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[2], season: 2026, seed: 4);
        return (tmp, db, game, clubs[2], clubs);
    }

    /// <summary>Twenty played matches of the club, a week apart from 1 August, oldest first.</summary>
    static List<long> Matches(WorldDb db, long club, long other) =>
        Enumerable.Range(0, 20).Select(i => db.Connection.ExecuteScalar<long>("""
            INSERT INTO fixture (season, round, date, home_club_id, away_club_id, home_goals, away_goals)
            VALUES (2026, 100 + @i, @date, @club, @other, 1, 0) RETURNING id
            """, new { i, date = new DateOnly(2026, 8, 1).AddDays(7 * i).ToString("yyyy-MM-dd"), club, other })).ToList();

    static void Played(WorldDb db, long fixture, long player, long club) =>
        db.Connection.Execute("""
            INSERT INTO player_match (fixture_id, player_id, club_id, position, started, minute_on, minute_off, goals, assists, yellow, red, injured, rating)
            VALUES (@fixture, @player, @club, 0, 1, 0, 90, 0, 0, 0, 0, 0, 6.5)
            """, new { fixture, player, club });

    [Fact]
    public void A_man_left_out_in_the_autumn_who_plays_every_week_since_is_a_man_who_plays()
    {
        var (tmp, db, game, club, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First().Id;
        var matches = Matches(db, club, clubs[3]);
        // not in the side for the first five, every minute of the fifteen since
        foreach (var f in matches.Skip(5)) Played(db, f, man, club);

        Assert.Equal(1.0, game.PlayedShare(man, Day), 3);
    }

    [Fact]
    public void Matches_he_missed_hurt_or_banned_are_not_held_against_him()
    {
        var (tmp, db, game, club, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First().Id;
        var matches = Matches(db, club, clubs[3]);
        // out for the last five with an injury, every minute before it
        foreach (var f in matches.Take(15)) Played(db, f, man, club);
        foreach (var f in matches.Skip(15))
            db.Connection.Execute("INSERT INTO career_absence (fixture_id, player_id) VALUES (@f, @man)", new { f, man });

        Assert.Equal(1.0, game.PlayedShare(man, Day), 3);
    }

    [Fact]
    public void Only_the_matches_since_he_joined_count()
    {
        var (tmp, db, game, club, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First().Id;
        var matches = Matches(db, club, clubs[3]);
        // signed after the club's tenth match, and in every one since
        var joined = db.Connection.ExecuteScalar<string>("SELECT date FROM fixture WHERE id = @id", new { id = matches[9] });
        db.Connection.Execute("INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee) VALUES (@joined, @man, @from, @club, 0)",
            new { joined, man, from = clubs[3], club });
        foreach (var f in matches.Skip(10)) Played(db, f, man, club);

        Assert.Equal(1.0, game.PlayedShare(man, Day), 3);
    }

    [Fact]
    public void A_man_who_is_not_picked_still_reads_as_not_playing()
    {
        var (tmp, db, game, club, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var man = game.SquadList().First().Id;
        var matches = Matches(db, club, clubs[3]);
        // fit all along, and in one match in four of the last fifteen
        foreach (var f in matches.Skip(5).Where((_, i) => i % 4 == 0)) Played(db, f, man, club);

        Assert.Equal(4 / 15.0, game.PlayedShare(man, Day), 3);
    }
}
