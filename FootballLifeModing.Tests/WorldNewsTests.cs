using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// What happened everywhere else (docs/world-news.md). Every league in the world plays a full
/// season through the real engine and none of it reached you: you could manage ten years in
/// Ukraine without once hearing that the European champions had gone out to a third-division side.
/// </summary>
public class WorldNewsTests
{
    [Fact]
    public void A_shock_outranks_a_mans_good_afternoon()
    {
        // the bug this is here for: left level with hauls, a day's news was four men scoring four
        // against relegation sides and not one shock anywhere in the world
        var shock = WorldNews.Weight(winner: 40, loser: 75, margin: 1, cup: false);
        var fourGoals = WorldNews.HaulWeight(goals: 4, assists: 0, standing: 75);
        Assert.True(shock > fourGoals, $"a 35-point upset ({shock}) should beat a four-goal haul ({fourGoals})");

        // and a cup upset beats the same result in a league
        Assert.True(WorldNews.Weight(40, 75, 1, cup: true) > WorldNews.Weight(40, 75, 1, cup: false));
        // a bigger gap is a bigger story
        Assert.True(WorldNews.Weight(30, 80, 1, false) > WorldNews.Weight(50, 80, 1, false));
        // and more goals in it is worth more than fewer
        Assert.True(WorldNews.Weight(60, 62, 6, false) > WorldNews.Weight(60, 62, 4, false));
    }

    [Fact]
    public void An_ordinary_result_between_two_ordinary_sides_is_not_news()
    {
        Assert.Equal(0, WorldNews.Weight(winner: 70, loser: 72, margin: 1, cup: false));
        Assert.Equal(0, WorldNews.Weight(70, 72, 2, false));
        // it takes a gap or a scoreline
        Assert.True(WorldNews.Weight(70, 72, WorldNews.Thrashing, false) > 0);
        Assert.True(WorldNews.Weight(50, 50 + WorldNews.Upset, 1, false) > 0);
    }

    [Fact]
    public void You_hear_about_your_own_country_at_a_lower_bar()
    {
        var small = WorldNews.AtHome + 1;
        Assert.True(WorldNews.WorthWatching(small, small, yourCountry: true));
        Assert.False(WorldNews.WorthWatching(small, small, yourCountry: false));
        // and about the famous anywhere
        Assert.True(WorldNews.WorthWatching(WorldNews.Famous, 10, yourCountry: false));
        // but not about two clubs nobody has heard of in a country you have never been to
        Assert.False(WorldNews.WorthWatching(5, 5, yourCountry: false));
    }

    [Fact]
    public void The_same_shock_is_not_written_in_the_same_words_every_time()
    {
        var said = Enumerable.Range(0, 5)
            .Select(i => WorldNews.Result("Auxerre", "Paris Saint-Germain", 1, 0, winnerHome: false,
                gap: 30, margin: 1, cup: false, turn: i))
            .ToList();
        Assert.All(said, t => Assert.Contains("Paris Saint-Germain 0–1 Auxerre", t, StringComparison.Ordinal));
        Assert.True(said.Distinct().Count() > 1, "every shock was reported in identical words");

        // a hammering says so, and a cup tie says somebody is out
        Assert.Contains("not supposed to lose like that",
            WorldNews.Result("A", "B", 6, 1, true, 30, 5, false), StringComparison.Ordinal);
        Assert.Contains("are out",
            WorldNews.Result("A", "B", 1, 0, true, 30, 1, cup: true), StringComparison.Ordinal);
    }

    // ---- against a world that has actually played ----

    [Fact]
    public void A_shock_somewhere_else_reaches_you_and_the_round_up_knows_when_to_stop()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        for (var i = 0; i < 120; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }

        // nobody in a four-country test world is famous enough to make the news on merit, so the
        // result is made famous: a giant beaten out of sight by a side nobody had heard of
        var f = db.Connection.Rows<(long Id, string Date, long Home, long Away)>("""
            SELECT id, date, home_club_id, away_club_id FROM fixture
            WHERE home_goals IS NOT NULL AND home_club_id <> @mine AND away_club_id <> @mine LIMIT 1
            """, new { mine }).FirstOrDefault();
        Assert.True(f.Id != 0, "the world played nothing anybody else was involved in");
        db.Connection.Execute("UPDATE fixture SET home_goals = 0, away_goals = 5 WHERE id = @id", new { id = f.Id });
        db.Connection.Execute("UPDATE career_strength SET strength = 86 WHERE club_id = @c", new { c = f.Home });
        db.Connection.Execute("UPDATE career_strength SET strength = 58 WHERE club_id = @c", new { c = f.Away });
        db.Connection.Execute("DELETE FROM message WHERE kind = 'news'");

        game.WorldNewsFor(DateOnly.Parse(f.Date));

        var body = db.Connection.ExecuteScalar<string?>(
            "SELECT body FROM message WHERE kind = 'news' ORDER BY id DESC LIMIT 1");
        Assert.True(body != null, "a 0-5 against a side 28 points below them was not worth telling you about");
        var loser = db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @c", new { c = f.Home });
        Assert.Contains(loser, body!, StringComparison.Ordinal);
        Assert.Contains("0–5", body, StringComparison.Ordinal);

        var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.InRange(lines.Length, 1, WorldNews.MostInADay);
        // one match, one line: a hat-trick in a rout used to be reported twice, once as the haul
        // and once as the scoreline
        Assert.Equal(lines.Length, lines.Distinct().Count());
    }

    [Fact]
    public void Your_own_matches_are_not_reported_to_you_as_somebody_elses_news()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        for (var i = 0; i < 300; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }
        var mineName = db.Connection.ExecuteScalar<string>("SELECT name FROM club WHERE id = @mine", new { mine });
        var rounds = db.Connection.Rows<string>(
            "SELECT body FROM message WHERE kind = 'news' AND subject IN ('Around the grounds', 'Elsewhere')");
        Assert.All(rounds, b => Assert.DoesNotContain(mineName, b, StringComparison.Ordinal));
    }
}
