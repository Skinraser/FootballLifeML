using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Not knowing everything (docs/scouting.md). The transfer search used to return every player in
/// the world with his true level on it, so there was nothing to find out and nothing to decide.
/// </summary>
public class ScoutingTests
{
    // ---- the model itself ----

    [Fact]
    public void A_man_you_know_is_read_exactly_and_one_you_do_not_is_a_range()
    {
        Assert.Equal("70", Scouting.Read(70, seed: 7, playerId: 1234, knowledge: Scouting.Yours));
        Assert.Equal(70, Scouting.Reckon(70, 7, 1234, Scouting.Yours));
        Assert.Equal(0, Scouting.Spread(Scouting.Yours));

        var guess = Scouting.Read(70, 7, 1234, Scouting.Abroad);
        Assert.Contains("–", guess, StringComparison.Ordinal);
        Assert.True(Scouting.Spread(Scouting.Abroad) > 0);
    }

    [Fact]
    public void How_wrong_you_are_is_a_bias_and_not_noise()
    {
        // the same career always gets the same man wrong in the same direction, which is what
        // makes a scouting report something you can be fooled by rather than a flickering number
        var first = Scouting.Reckon(70, 7, 1234, Scouting.Abroad);
        for (var again = 0; again < 20; again++)
            Assert.Equal(first, Scouting.Reckon(70, 7, 1234, Scouting.Abroad));

        // a different career reads him differently, and so does a different player
        Assert.Contains(Enumerable.Range(1, 40), s => Scouting.Reckon(70, s, 1234, Scouting.Abroad) != first);
        Assert.Contains(Enumerable.Range(1, 40), p => Scouting.Reckon(70, 7, p, Scouting.Abroad) != first);
    }

    [Fact]
    public void Knowing_him_better_moves_your_guess_towards_the_truth_and_closes_the_range()
    {
        const int truth = 70;
        var off = new List<int>();
        var wide = new List<int>();
        foreach (var k in new[] { 0, 20, 40, 60, 80, 100 })
        {
            off.Add(Math.Abs(Scouting.Reckon(truth, 7, 1234, k) - truth));
            wide.Add(Scouting.Spread(k));
        }
        for (var i = 1; i < off.Count; i++)
        {
            Assert.True(off[i] <= off[i - 1], $"the guess got worse going from {off[i - 1]} to {off[i]}");
            Assert.True(wide[i] <= wide[i - 1], "the range should only ever narrow");
        }
        Assert.Equal(0, off[^1]);
        Assert.Equal(0, wide[^1]);
    }

    [Fact]
    public void A_scout_tells_you_less_the_second_time_and_never_everything()
    {
        var had = 0;
        var steps = new List<int>();
        for (var trip = 0; trip < 6; trip++)
        {
            var now = Scouting.Learned(had, quality: 70, home: true, onePlayer: true);
            steps.Add(now - had);
            had = now;
        }
        Assert.All(steps, s => Assert.True(s >= 0));
        Assert.True(steps[0] > steps[2], "the first trip should teach you the most");
        Assert.True(had < 100, "no amount of watching makes you certain");
        Assert.True(had > Scouting.Sure - 20, "but it should get you a long way");

        // a better scout sees more, and so does one working at home
        Assert.True(Scouting.Learned(0, 90, true, true) > Scouting.Learned(0, 30, true, true));
        Assert.True(Scouting.Learned(0, 70, true, true) > Scouting.Learned(0, 70, false, true));
        // and one player is worth more than a sweep of a whole league
        Assert.True(Scouting.Learned(0, 70, true, true) > Scouting.Learned(0, 70, true, false));
    }

    [Fact]
    public void A_trip_abroad_takes_longer_than_one_at_home()
    {
        Assert.True(Scouting.Days(onePlayer: true, home: false) > Scouting.Days(onePlayer: true, home: true));
        Assert.True(Scouting.Days(onePlayer: false, home: true) > Scouting.Days(onePlayer: true, home: true));
    }

    // ---- what a career knows ----

    [Fact]
    public void You_know_your_own_players_and_rather_less_about_everybody_else()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);

        foreach (var mine in game.SquadList())
            Assert.Equal(Scouting.Yours, game.KnowledgeOf(mine.Id));

        // and a man at another club is not a thing you know, he is a thing you have heard about
        var theirs = game.SquadList(clubs[1]).First();
        var known = game.KnowledgeOf(theirs.Id);
        Assert.True(known < Scouting.Yours, "you should not know another club's player perfectly");
        Assert.True(known > 0, "nor should you know nothing at all about a club in your own league");
    }

    [Fact]
    public void The_search_shows_what_you_reckon_rather_than_what_he_is()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);

        var found = game.Search(null, null, null, null, null, limit: 200);
        Assert.NotEmpty(found);
        Assert.All(found, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.LevelRead));
            Assert.InRange(t.Known, 0, 100);
        });

        // nobody has been watched yet: not one level is shown, only what the market makes of them
        Assert.All(found, t => Assert.Equal(Scouting.Unseen, t.LevelRead));

        // watched, they read as ranges — somebody in the list is not the player the database says he is
        foreach (var t in found.Take(80))
            db.Connection.Execute("INSERT INTO career_knowledge (player_id, known, seen) VALUES (@id, 40, '2026-07-01')", new { id = t.Id });
        game.ForgetKnowledge();
        found = game.Search(null, null, null, null, null, limit: 200);
        var wrong = found.Count(t => t.LevelRead.Contains('–', StringComparison.Ordinal));
        Assert.True(wrong > 0, "every single player was read off exactly, so nothing is hidden");

        var truth = db.Connection.Rows<(long Id, long Level)>("SELECT id, level FROM player")
            .ToDictionary(r => r.Id, r => (int)r.Level);
        Assert.Contains(found, t => truth[t.Id] != t.Level);
    }

    [Fact]
    public void A_player_is_worth_the_same_in_the_search_as_on_his_card()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);

        // the list priced your guess and the card priced the truth, so a man your scouts had
        // misread showed €540K in one and €9M in the other — and the card gave his real level away
        var found = game.Search(null, null, null, null, null, limit: 200);
        // his card gives nothing away before a scout has been: no level, no abilities, no ceiling
        var blind = game.Player(found[0].Id);
        Assert.Equal(Scouting.Unseen, blind.LevelRead);
        Assert.All(blind.Abilities, a => Assert.Equal(0, a.Value));
        Assert.Null(blind.Potential);
        foreach (var t in found.Take(60))
            db.Connection.Execute("INSERT INTO career_knowledge (player_id, known, seen) VALUES (@id, 40, '2026-07-01')", new { id = t.Id });
        game.ForgetKnowledge();
        found = game.Search(null, null, null, null, null, limit: 200);
        Assert.Contains(found, t => t.LevelRead.Contains('–', StringComparison.Ordinal));
        foreach (var t in found.Take(60))
        {
            var card = game.Player(t.Id);
            Assert.Equal(t.Value, card.ValueRead);
            Assert.Equal(t.Level, card.Reckon);
        }
    }

    [Fact]
    public void Another_clubs_squad_reads_through_your_scouting_and_yours_does_not()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);

        // yours: the truth, nothing to read through
        Assert.All(game.SquadAsSeen(clubs[0]), r => Assert.Null(r.LevelRead));
        Assert.All(game.SquadAsSeen(), r => Assert.Null(r.LevelRead));

        // theirs, nobody watched: no level, no ceiling, no season's progress
        var theirs = game.SquadAsSeen(clubs[1]);
        Assert.NotEmpty(theirs);
        Assert.All(theirs, r =>
        {
            Assert.Equal(Scouting.Unseen, r.LevelRead);
            Assert.Equal(0, r.Level);
            Assert.Null(r.Potential);
            Assert.Equal(0, r.LevelChange);
        });

        // one of them watched: a reading of him, and still not his level for certain
        var watched = theirs[0].Id;
        db.Connection.Execute("INSERT INTO career_knowledge (player_id, known, seen) VALUES (@watched, 40, '2026-07-01')", new { watched });
        game.ForgetKnowledge();
        var him = game.SquadAsSeen(clubs[1]).Single(r => r.Id == watched);
        Assert.Contains('–', him.LevelRead!);
        Assert.True(him.Level > 0);
        // and the engine's own list keeps the truth
        Assert.All(game.SquadList(clubs[1]), r => Assert.Null(r.LevelRead));
    }

    [Fact]
    public void Unwatched_players_are_ordered_by_value_and_pass_no_level_filter()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);

        var byLevel = game.Find(new SearchQuery(Sort: CareerGame.SearchSorts.Level, PageSize: 200)).Rows;
        Assert.All(byLevel, r => Assert.Equal(0, r.Level));
        Assert.Equal(byLevel.Select(r => r.Value).OrderDescending(), byLevel.Select(r => r.Value));
        Assert.Empty(game.Find(new SearchQuery(MinLevel: 40, PageSize: 200)).Rows);

        // a watched man comes first, and passes the filter on your read of him
        var watched = byLevel[^1].Id;
        db.Connection.Execute("INSERT INTO career_knowledge (player_id, known, seen) VALUES (@watched, 60, '2026-07-01')", new { watched });
        game.ForgetKnowledge();
        Assert.Equal(watched, game.Find(new SearchQuery(Sort: CareerGame.SearchSorts.Level, PageSize: 200)).Rows[0].Id);
        Assert.Contains(game.Find(new SearchQuery(MinLevel: 40, PageSize: 200)).Rows, r => r.Id == watched);
    }

    // ---- sending somebody ----

    /// <summary>A career with a scout on the staff, whatever the club's standing would have given it.</summary>
    static (CareerGame Game, long Scout) WithAScout(WorldDb db, IReadOnlyList<long> clubs, string? structures)
    {
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var id = db.Connection.ExecuteScalar<long>("""
            INSERT INTO staff (name, nation_id, role, quality, wage, born, club_id, contract_ends)
            VALUES ('Tony Scout', (SELECT nation_id FROM club WHERE id = @club), 'scout', 70, 1000, 1975, @club, '2030-06-30')
            RETURNING id
            """, new { club = clubs[0] });
        return (game, id);
    }

    [Fact]
    public void A_scout_sent_at_a_player_is_away_for_days_and_comes_back_knowing_him()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var (game, scout) = WithAScout(db, clubs, structures);
        var him = game.SquadList(clubs[1]).First();
        var before = game.KnowledgeOf(him.Id);

        var said = game.ScoutPlayer(scout, him.Id);
        Assert.Contains(him.Name, said, StringComparison.Ordinal);
        Assert.Single(game.Scouts().Scouts, s => s.Doing != null);
        // he is not back yet, so you know exactly what you knew
        Assert.Equal(before, game.KnowledgeOf(him.Id));
        // and he cannot be in two places at once
        Assert.Throws<InvalidOperationException>(() => game.ScoutPlayer(scout, game.SquadList(clubs[2]).First().Id));

        var day = game.Current!.Date;
        for (var i = 0; i <= Scouting.DaysOnAPlayer + 1; i++) game.ScoutsReport(day.AddDays(i));

        var after = game.KnowledgeOf(him.Id);
        Assert.True(after > before, $"he knew {before} before and {after} after");
        Assert.DoesNotContain(game.Scouts().Scouts, s => s.Doing != null);
        Assert.Contains(game.Scouts().Reports, r => r.PlayerId == him.Id);
    }

    [Fact]
    public void A_sweep_of_a_competition_brings_back_a_little_on_everybody_in_it()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var (game, scout) = WithAScout(db, clubs, structures);
        var far = db.Connection.ExecuteScalar<long>("""
            SELECT competition_id FROM club WHERE id = @club
            """, new { club = clubs[^1] });

        var watch = game.SquadList(clubs[^1]).Take(5).Select(p => (p.Id, Was: game.KnowledgeOf(p.Id))).ToList();
        game.ScoutCompetition(scout, far);
        var day = game.Current!.Date;
        for (var i = 0; i <= Scouting.DaysOnACompetition * 2 + 2; i++) game.ScoutsReport(day.AddDays(i));

        Assert.All(watch, w => Assert.True(game.KnowledgeOf(w.Id) >= w.Was));
        Assert.Contains(watch, w => game.KnowledgeOf(w.Id) > w.Was);
    }

    [Fact]
    public void You_cannot_send_a_scout_to_watch_your_own_player_or_send_somebody_elses()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var (game, scout) = WithAScout(db, clubs, structures);

        Assert.Throws<InvalidOperationException>(() => game.ScoutPlayer(scout, game.SquadList().First().Id));
        Assert.Throws<InvalidOperationException>(() => game.ScoutPlayer(-1, game.SquadList(clubs[1]).First().Id));
        // and calling back a man who is not out is not a thing either
        Assert.Throws<InvalidOperationException>(() => game.RecallScout(scout));
    }

    [Fact]
    public void Calling_him_back_early_is_worth_nothing()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var (game, scout) = WithAScout(db, clubs, structures);
        var him = game.SquadList(clubs[1]).First();
        var before = game.KnowledgeOf(him.Id);

        game.ScoutPlayer(scout, him.Id);
        game.RecallScout(scout);
        var day = game.Current!.Date;
        for (var i = 0; i <= Scouting.DaysOnAPlayer + 1; i++) game.ScoutsReport(day.AddDays(i));

        Assert.Equal(before, game.KnowledgeOf(him.Id));
        Assert.DoesNotContain(game.Scouts().Reports, r => r.PlayerId == him.Id);
    }

    [Fact]
    public void Nothing_the_world_does_reads_any_of_this()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var (game, scout) = WithAScout(db, clubs, structures);

        // the one guarantee that makes hiding the truth safe: what a club would ask for a player
        // is worked out on what he IS, not on what you think he is
        var him = game.Player(game.SquadList(clubs[1]).OrderByDescending(p => p.Level).First().Id);
        var asking = him.Asking;
        var truth = db.Connection.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id = him.Id });
        Assert.Equal((int)truth, him.Level);

        game.ScoutPlayer(scout, him.Id);
        var day = game.Current!.Date;
        for (var i = 0; i <= Scouting.DaysOnAPlayer + 1; i++) game.ScoutsReport(day.AddDays(i));

        var after = game.Player(him.Id);
        Assert.Equal(asking, after.Asking);
        Assert.Equal(him.Value, after.Value);
        Assert.Equal((int)truth, after.Level);
        // what changed is what you are TOLD about him
        Assert.True(after.Known > him.Known, $"{him.Known} -> {after.Known}");
    }
}
