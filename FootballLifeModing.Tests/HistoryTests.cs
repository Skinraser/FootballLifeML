using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// A sense of history (docs/history.md): runs, firsts, records since the career began and the
/// season looked back on, all read from what the save already keeps.
/// </summary>
public class HistoryTests
{
    static readonly (int, int) W = (2, 0), D = (1, 1), L = (0, 1);

    [Fact]
    public void Runs_are_counted_back_from_the_latest_result()
    {
        var runs = History.Runs([L, W, D, W, W, W]);
        Assert.Equal(5, runs[RunKind.Unbeaten]);
        Assert.Equal(3, runs[RunKind.Winning]);
        Assert.Equal(0, runs[RunKind.Winless]);
        Assert.Equal(0, runs[RunKind.Losing]);
        Assert.Equal(3, runs[RunKind.CleanSheets]);

        var bad = History.Runs([W, D, L, (0, 0), L]);
        Assert.Equal(4, bad[RunKind.Winless]);
        Assert.Equal(1, bad[RunKind.Losing]);
        Assert.Equal(3, bad[RunKind.NoGoals]);

        // the longest run anywhere, and where it ended
        var (n, last) = History.Longest([W, W, L, W, W, W, D, L], RunKind.Unbeaten);
        Assert.Equal((4, 6), (n, last));
    }

    [Fact]
    public void A_run_is_news_at_its_milestones_not_every_match()
    {
        Assert.False(History.Milestone(RunKind.Unbeaten, 9));
        Assert.True(History.Milestone(RunKind.Unbeaten, 10));
        Assert.False(History.Milestone(RunKind.Unbeaten, 11));
        Assert.True(History.Milestone(RunKind.Unbeaten, 15));
        Assert.True(History.Milestone(RunKind.Winning, 6));
        Assert.False(History.Milestone(RunKind.Winning, 7));
        Assert.True(History.Milestone(RunKind.Winning, 8));
        // a short run ending is nothing; a long one is
        Assert.False(History.EndIsNews(RunKind.Unbeaten, 6));
        Assert.True(History.EndIsNews(RunKind.Unbeaten, 12));
        // and the world's bar is higher than your own
        Assert.False(History.WorldMilestone(RunKind.Unbeaten, 10));
        Assert.True(History.WorldMilestone(RunKind.Unbeaten, 15));
        Assert.False(History.WorldEndIsNews(RunKind.Losing, 20));
    }

    [Fact]
    public void A_scoring_run_is_games_in_a_row_with_a_goal()
    {
        Assert.Equal(3, History.ScoringRun([1, 0, 2, 1, 1]));
        Assert.Equal(0, History.ScoringRun([1, 1, 0]));
        Assert.True(History.ScoringMilestone(5));
        Assert.False(History.ScoringMilestone(6));
        Assert.True(History.ScoringMilestone(7));
    }

    [Fact]
    public void A_season_leaves_runs_firsts_records_and_a_review_behind()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[0];
        game.Start("Manager", mine, seed: 7);
        SharedPhaseTests.PlayOut(game, mine, keepTheJob: db);
        var conn = db.Connection;

        // every match of yours had its lines worked out; a season always has a few
        Assert.True(conn.ExecuteScalar<long>("SELECT count(*) FROM match_note WHERE club_id = @mine", new { mine }) > 0,
            "a whole season of yours and not one run, debut or first goal to mention");

        var last = conn.Rows<(long Id, long Home)>($"""
            SELECT id, home_club_id FROM fixture f WHERE (home_club_id = @mine OR away_club_id = @mine) AND home_goals IS NOT NULL
              AND {CareerGame.NotFriendly("f")} AND international_id IS NULL ORDER BY date DESC LIMIT 7
            """, new { mine });
        Assert.Equal(7, last.Count);
        // the one before the six is lost, so the run is exactly six
        var seventh = last[^1];
        conn.Execute(seventh.Home == mine ? "UPDATE fixture SET home_goals = 0, away_goals = 1 WHERE id = @id"
                                          : "UPDATE fixture SET home_goals = 1, away_goals = 0 WHERE id = @id", new { id = seventh.Id });
        last = last.Take(6).ToList();

        // six wins to finish, the last of them by ten: a winning run worth news, and a record win
        foreach (var f in last)
            conn.Execute(f.Home == mine ? "UPDATE fixture SET home_goals = 3, away_goals = 0 WHERE id = @id"
                                        : "UPDATE fixture SET home_goals = 0, away_goals = 3 WHERE id = @id", new { id = f.Id });
        var latest = last[0];
        conn.Execute(latest.Home == mine ? "UPDATE fixture SET home_goals = 10, away_goals = 0 WHERE id = @id"
                                         : "UPDATE fixture SET home_goals = 0, away_goals = 10 WHERE id = @id", new { id = latest.Id });

        // and one of the men who played in it made his debut in it: a boy, new to the club
        var boy = conn.Rows<(long Id, string Name)>("""
            SELECT m.player_id, p.name FROM player_match m JOIN player p ON p.id = m.player_id
            WHERE m.fixture_id = @id AND m.club_id = @mine AND m.goals = 0 LIMIT 1
            """, new { id = latest.Id, mine }).First();
        conn.Execute("DELETE FROM player_season WHERE player_id = @id", new { id = boy.Id });
        conn.Execute("""
            INSERT INTO player_season (player_id, season, club_id, apps, starts, minutes, goals) VALUES (@id, @s, @mine, 1, 1, 90, 0)
            """, new { id = boy.Id, s = WorldSeasonTests.Season, mine });
        conn.Execute("UPDATE player SET generated = 1, birth_date = @b WHERE id = @id",
            new { id = boy.Id, b = DateOnly.Parse(game.Info().Date!).AddYears(-18).ToString("yyyy-MM-dd") });

        var notes = game.KeepMatchNotes(latest.Id, mine);
        Assert.Contains(notes, n => n.Kind == "run" && n.Text == "6 wins in a row" && n.News);
        Assert.Contains(notes, n => n.Kind == "debut" && n.Text.Contains(boy.Name, StringComparison.Ordinal) && n.News);
        Assert.Contains(notes, n => n.Kind == "record" && n.Text.StartsWith("Record win: 10–0", StringComparison.Ordinal));
        // and the report reads back what was written
        Assert.Equal(notes.Select(n => n.Text), game.Match(latest.Id).Notes!.Select(n => n.Text));

        var records = game.ClubRecords(mine);
        Assert.Equal("10–0", records.Records.Single(r => r.Key == "win").Value.Split(' ')[0]);
        Assert.Contains(records.Records, r => r.Key == "scorer");

        // the season looked back on: the board's own figures, and who did what
        var review = game.SeasonReview(WorldSeasonTests.Season, mine);
        Assert.NotNull(review);
        var points = conn.ExecuteScalar<long>("SELECT points FROM career_season WHERE season = @s AND club_id = @mine",
            new { s = WorldSeasonTests.Season, mine });
        Assert.Equal(points, review!.Points);
        Assert.Contains(review.Players, p => p.Award == "Most appearances");
        Assert.Contains(review.Records, r => r.Key == "win");
        Assert.NotNull(review.BestWin);
        Assert.Equal(10, review.BestWin!.For);
    }

    [Fact]
    public void A_famous_clubs_long_unbeaten_run_reaches_the_round_up()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = top[0];
        game.Start("Manager", mine, seed: 7);
        SharedPhaseTests.PlayOut(game, mine, keepTheJob: db);
        var conn = db.Connection;
        var club = conn.ExecuteScalar<long>($"""
            SELECT home_club_id FROM fixture f WHERE home_goals IS NOT NULL AND home_club_id <> @mine AND away_club_id <> @mine
              AND {CareerGame.NotFriendly("f")} GROUP BY home_club_id ORDER BY count(*) DESC LIMIT 1
            """, new { mine });
        var played = conn.Rows<(long Id, long Home, string Date)>($"""
            SELECT id, home_club_id, date FROM fixture f WHERE (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
              AND {CareerGame.NotFriendly("f")} AND international_id IS NULL ORDER BY date DESC LIMIT 15
            """, new { club });
        Assert.Equal(15, played.Count);
        // fifteen unbeaten, the one before that lost: the run is exactly fifteen today
        foreach (var f in played)
            conn.Execute("UPDATE fixture SET home_goals = 1, away_goals = 1 WHERE id = @id", new { id = f.Id });
        var before = conn.Rows<(long Id, long Home)>($"""
            SELECT id, home_club_id FROM fixture f WHERE (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
              AND {CareerGame.NotFriendly("f")} AND international_id IS NULL AND date < @d ORDER BY date DESC LIMIT 1
            """, new { club, d = played[^1].Date }).FirstOrDefault();
        if (before.Id != 0)
            conn.Execute(before.Home == club ? "UPDATE fixture SET home_goals = 0, away_goals = 2 WHERE id = @id"
                                             : "UPDATE fixture SET home_goals = 2, away_goals = 0 WHERE id = @id", new { id = before.Id });
        conn.Execute("UPDATE career_strength SET strength = 86 WHERE club_id = @club", new { club });
        conn.Execute("DELETE FROM message WHERE kind = 'news'");

        game.WorldNewsFor(DateOnly.Parse(played[0].Date));

        var name = conn.ExecuteScalar<string>("SELECT name FROM club WHERE id = @club", new { club });
        var body = conn.ExecuteScalar<string?>("SELECT body FROM message WHERE kind = 'news' ORDER BY id DESC LIMIT 1");
        Assert.NotNull(body);
        Assert.Contains($"{name} are unbeaten in 15 matches.", body!, StringComparison.Ordinal);
    }
}
