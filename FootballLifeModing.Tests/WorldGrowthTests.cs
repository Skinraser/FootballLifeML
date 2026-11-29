using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The world outside your league grows old too, and its clubs buy from each other across borders
/// (CareerGame.WorldGrowth, CareerGame.WorldMarket).
/// </summary>
public class WorldGrowthTests
{
    const int Season = 2026;

    static void PlayTo(CareerGame game, long mine, string until)
    {
        for (var i = 0; i < 4000; i++)
        {
            var step = game.Continue();
            // the end of your season is a stop, not the end of the calendar: it goes on to the day
            if (string.CompareOrdinal(step.Date, until) >= 0) return;
            if (step.Stopped == "match" && game.NextToPlay(mine) is { } f) game.Simulate(f);
        }
    }

    [Fact]
    public void Players_abroad_grow_and_age_and_the_oldest_retire()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var league = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[0] });
        var before = db.Connection.Query<(long Id, long Level, string Birth)>("""
            SELECT p.id, p.level, p.birth_date FROM player p JOIN club c ON c.id = p.club_id WHERE c.competition_id <> @league
            """, new { league }).ToList();
        int Age((long Id, long Level, string Birth) p) => Season - int.Parse(p.Birth[..4]);

        PlayTo(game, clubs[0], $"{Season + 1}-01-05");
        var after = db.Connection.Query<(long Id, long Level)>("SELECT id, level FROM player").ToDictionary(p => p.Id, p => p.Level);
        var young = before.Where(p => Age(p) <= 20).Average(p => after[p.Id] - p.Level);
        var old = before.Where(p => Age(p) >= 33).Average(p => after[p.Id] - p.Level);
        Assert.True(young > 0, $"the young abroad changed by {young:0.00}");
        Assert.True(old < 0, $"the old abroad changed by {old:0.00}");

        // and within two summers some of the oldest of them have stopped. One summer was enough
        // while a club let its last old reserve go to make room on its wage bill; with budgets
        // that pay a professional's floor it may keep him another year (Sim.Pay)
        PlayTo(game, clubs[0], $"{Season + 2}-07-05");
        var retired = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player_growth WHERE retired = 1 AND player_id IN @ids",
            new { ids = before.Where(p => Age(p) >= 34).Select(p => p.Id).ToList() });
        Assert.True(retired > 0, "nobody abroad retired");
    }

    [Fact]
    public void A_european_night_shows_in_the_books_by_its_competition_as_soon_as_it_is_paid()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 11);
        PlayTo(game, clubs[0], $"{Season}-10-01");
        // a club that has played in Europe by now, and what it was paid for it, kept by competition
        var played = db.Connection.Query<(long Club, long Amount)>("""
            SELECT club_id, sum(amount) FROM career_cont_prize WHERE edition = @Season GROUP BY club_id ORDER BY 2 DESC LIMIT 1
            """, new { Season }).Single();
        Assert.True(played.Amount > 0);
        var books = game.FinanceSeasons(played.Club).Single(b => b.Year == Season);
        Assert.True(books.Current);
        Assert.Equal(played.Amount, books.Continental.Sum(x => x.Amount));
        Assert.All(books.Continental, x => Assert.False(string.IsNullOrEmpty(x.Reached)));
    }

    [Fact]
    public void A_club_with_a_long_list_of_reserves_still_buys_and_nobody_is_sold_on_at_once()
    {
        // first the window as it is, to find the clubs abroad that buy in it. The market in a world
        // this small is a handful of deals, and which of a few clubs on two signings each comes out
        // on top is down to the order they fell in — so each of the busiest is tried, not one
        List<long> buyers;
        {
            var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
            using var _t = tmp;
            using var _d = db;
            var game = new CareerGame(db, structures);
            game.Start("Manager", clubs[0], seed: 11);
            db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");
            PlayTo(game, clubs[0], $"{Season}-09-01");
            buyers = db.Connection.Query<long>("""
                SELECT t.to_club_id FROM transfer t JOIN club c ON c.id = t.to_club_id
                WHERE c.competition_id <> (SELECT competition_id FROM club WHERE id = @mine)
                GROUP BY t.to_club_id ORDER BY count(*) DESC, t.to_club_id LIMIT 4
                """, new { mine = clubs[0] }).ToList();
            Assert.NotEmpty(buyers);
        }
        // then the same window with that club listed the way the source data lists the big ones:
        // its first team and forty youth and reserve players well below it
        {
            var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
            using var _t = tmp;
            using var _d = db;
            using (var tx = db.Connection.BeginTransaction())
            {
                foreach (var buyer in buyers)
                for (var i = 0; i < 40; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"Reserve {buyer}-{i}", ["birth_date"] = "2008-03-01",
                        ["nation_id"] = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @buyer", new { buyer }, tx), ["club_id"] = buyer,
                        ["registered_position"] = (long)(i % 12 + 1), ["height"] = 180L, ["weight"] = 75L,
                    };
                    // well below any first team in this small world, whose elevens are in the fifties: a
                    // reserve within twelve of the eleven counts as a first-teamer (FirstTeamBelow)
                    foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 40L;
                    db.Insert(Schemas.Player, values, tx);
                }
                tx.Commit();
            }
            var game = new CareerGame(db, structures);
            game.Start("Manager", clubs[0], seed: 11);
            db.Connection.Execute("UPDATE career_club SET transfer_budget = 500000000, wage_budget = 50000000");
            Assert.All(buyers, buyer => Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @buyer", new { buyer }) > 50));
            PlayTo(game, clubs[0], $"{Season}-09-01");

            // a head count called a list like that full from the first day; its first team is not
            Assert.True(buyers.Any(buyer => db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer WHERE to_club_id = @buyer", new { buyer }) > 0),
                "none of the clubs with the long list signed anybody");
            // and nobody bought in the window was sold on again in it
            var twice = db.Connection.Query<string>("""
                SELECT group_concat(t.date || ' ' || t.from_club_id || '>' || t.to_club_id || ' ' || t.fee, '; ')
                FROM transfer t WHERE t.player_id IN (SELECT player_id FROM transfer WHERE from_club_id IS NOT NULL AND to_club_id IS NOT NULL
                    GROUP BY player_id HAVING count(*) > 1) AND from_club_id IS NOT NULL AND to_club_id IS NOT NULL GROUP BY t.player_id
                """).ToList();
            Assert.True(twice.Count == 0, $"sold on again: {string.Join(" | ", twice)}");
        }
    }

    [Fact]
    public void A_club_left_without_keepers_brings_one_through_whatever_its_numbers()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 5);
        var club = clubs[^1];
        // a squad well past the head count that triggers a top-up, and not one keeper in it: its
        // keepers are re-registered as defenders, so the head count stays at the full squad
        db.Connection.Execute("UPDATE player SET registered_position = 1 WHERE club_id = @club AND registered_position = 0", new { club });
        Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @club", new { club }) >= CareerGame.MinSquad);

        game.FillThinSquads(new DateOnly(Season + 1, 6, 30));

        Assert.Equal(CareerGame.MinKeepers, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM player WHERE club_id = @club AND registered_position = 0", new { club }));
    }
}
