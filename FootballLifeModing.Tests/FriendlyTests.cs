using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Pre-season friendlies (docs/pre-season.md): clubs ask a few weeks before the first match, the
/// assistant puts six together, you change any date, and the picks are played as friendlies that
/// count for nothing but the money, the supporters' goodwill and the minutes.
/// </summary>
public class FriendlyTests
{
    /// <summary>Runs the calendar a day at a time until the clubs have asked.</summary>
    static FriendliesView UntilAsked(CareerGame game)
    {
        for (var i = 0; i < 120; i++)
        {
            if (game.Friendlies() is { Answered: false } v) return v;
            game.ContinueStep();
        }
        var c = game.Info();
        var first = game.Fixtures(clubId: c.ClubId).Select(f => f.Date + " " + f.Competition).Take(3);
        throw new Xunit.Sdk.XunitException($"nobody asked for a friendly; today {c.Date}, first {string.Join(", ", first)}, friendlies row {game.Friendlies()?.Dates.Count}");
    }

    [Fact]
    public void Clubs_ask_for_the_free_dates_before_the_season_and_the_assistant_takes_up_to_six()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db) { PreSeasonOn = true };
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var v = UntilAsked(game);

            Assert.True(game.Info().Friendlies);
            Assert.NotEmpty(v.Dates);
            Assert.True(v.Picked is > 0 and <= CareerGame.FriendliesRoom);
            var first = DateOnly.Parse(v.FirstMatch, CultureInfo.InvariantCulture);
            var today = DateOnly.Parse(game.Info().Date!, CultureInfo.InvariantCulture);
            foreach (var d in v.Dates.Select(x => DateOnly.Parse(x.Date, CultureInfo.InvariantCulture)))
            {
                Assert.True(d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Wednesday, $"{d} is a {d.DayOfWeek}");
                Assert.True(d > today && d < first, $"{d} is not between today and the first match");
            }
            // one club on a date at most, and only a club that asked for that date
            Assert.All(v.Dates, d => Assert.True(d.Offers.Count(o => o.Picked) <= 1));
            Assert.All(v.Dates.SelectMany(d => d.Offers), o =>
            {
                Assert.NotEqual(clubs[3], o.ClubId);
                Assert.False(string.IsNullOrWhiteSpace(o.Reason));
                Assert.True(o.Money > 0);
            });
            // the career stopped to say so
            Assert.Contains(game.Inbox(), m => m.LinkKind == "friendlies");
        }
    }

    [Fact]
    public void The_picks_go_into_the_fixtures_and_a_date_can_be_kept_free()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db) { PreSeasonOn = true };
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var v = UntilAsked(game);
            var date = v.Dates.First(d => d.Offers.Any(o => o.Picked)).Date;
            v = game.PickFriendly(date, null);
            Assert.DoesNotContain(v.Dates.Single(d => d.Date == date).Offers, o => o.Picked);
            var picked = v.Picked;

            game.ConfirmFriendlies();
            Assert.False(game.Info().Friendlies);
            var friendlies = game.YourCupFixtures(clubs[3]).Where(f => f.Competition == "Friendly").ToList();
            Assert.Equal(picked, friendlies.Count);
            Assert.DoesNotContain(friendlies, f => f.Date == date);
            Assert.All(friendlies, f => Assert.Equal("friendly", f.Kind));
            // and the popup is not asked for again
            Assert.Throws<InvalidOperationException>(() => game.ConfirmFriendlies());
        }
    }

    [Fact]
    public void A_friendly_pays_what_was_agreed_and_counts_for_no_season_table_or_board()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db) { PreSeasonOn = true };
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            UntilAsked(game);
            game.ConfirmFriendlies();
            var fixture = game.YourCupFixtures(clubs[3]).First(f => f.Competition == "Friendly");
            var money = db.Connection.ExecuteScalar<long>("SELECT money FROM career_friendly_offer WHERE fixture_id = @id", new { id = fixture.Id });

            // to the morning of the match, which is where the calendar stops for it
            for (var i = 0; i < 60 && string.CompareOrdinal(game.Info().Date, fixture.Date) < 0; i++) game.ContinueStep();
            Assert.Equal(fixture.Date, game.Info().Date);
            var before = db.Connection.QuerySingle<(long Balance, long Confidence)>(
                "SELECT cc.balance, c.board_confidence FROM career_club cc, career c WHERE cc.club_id = @club AND c.id = 1", new { club = clubs[3] });
            game.Simulate(fixture.Id);
            var after = db.Connection.QuerySingle<(long Balance, long Confidence)>(
                "SELECT cc.balance, c.board_confidence FROM career_club cc, career c WHERE cc.club_id = @club AND c.id = 1", new { club = clubs[3] });

            Assert.Equal(before.Confidence, after.Confidence);
            Assert.Equal(before.Balance + money, after.Balance);
            // the match is kept for its report, and in nobody's season
            Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player_match WHERE fixture_id = @id", new { id = fixture.Id }) > 0);
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT coalesce(sum(apps), 0) FROM player_season WHERE club_id = @club", new { club = clubs[3] }));
            Assert.All(game.Table(), r => Assert.Equal(0, r.Played));
        }
    }

    [Fact]
    public void A_friendly_written_in_the_next_season_s_name_still_stops_the_calendar_on_its_day()
    {
        // a friendly on 28 June used to carry the season after, which the calendar does not look
        // in until 1 July: it went by, and was found on 1 July with its day gone and no way to play it
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            var game = new CareerGame(db) { PreSeasonOn = false };
            game.Start("Test Manager", clubs[3], season: 2026, seed: 7);
            var today = DateOnly.Parse(game.Info().Date!, CultureInfo.InvariantCulture);
            string Day(int n) => today.AddDays(n).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            long Friendly(string date, long other) => db.Connection.ExecuteScalar<long>("""
                INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup)
                VALUES (2027, NULL, 0, @date, @home, @other, 'friendly') RETURNING id
                """, new { date, home = clubs[3], other });
            var missed = Friendly(Day(-1), clubs[4]);
            var ahead = Friendly(Day(3), clubs[5]);

            var r = game.ContinueStep();
            for (var i = 0; i < 10 && r.Stopped != "match"; i++) r = game.ContinueStep();

            // the one whose day had gone is called off rather than left in the way
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture WHERE id = @missed", new { missed }));
            Assert.Contains(game.Inbox(), m => m.Subject.Contains("called off"));
            // and the calendar stops on the other's own day, where it can be played
            Assert.Equal("match", r.Stopped);
            Assert.Equal(ahead, r.Fixture);
            Assert.Equal(Day(3), game.Info().Date);
        }
    }
}
